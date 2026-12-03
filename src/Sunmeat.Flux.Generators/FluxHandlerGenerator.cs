using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Sunmeat.Flux.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class FluxHandlerGenerator : IIncrementalGenerator
{
    private const string RequestHandler = "Sunmeat.Flux.IRequestHandler<TRequest, TResponse>";
    private const string CommandHandler = "Sunmeat.Flux.ICommandHandler<TCommand>";
    private const string CommandResultHandler = "Sunmeat.Flux.ICommandHandler<TCommand, TResult>";
    private const string QueryHandler = "Sunmeat.Flux.IQueryHandler<TQuery, TResult>";
    private const string EventHandler = "Sunmeat.Flux.IEventHandler<TEvent>";
    private const string StreamHandler = "Sunmeat.Flux.IStreamRequestHandler<TRequest, TItem>";

    private static readonly DiagnosticDescriptor UnsupportedHandler = new(
        "FXG001",
        "Handler cannot be generated",
        "Handler '{0}' is not generated because it must be a non-abstract, non-open-generic type with an accessible public parameterless constructor",
        "Sunmeat.Flux.Generators",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor DuplicateHandler = new(
        "FXG002",
        "Duplicate generated handler",
        "Message '{0}' has multiple generated handlers: {1}",
        "Sunmeat.Flux.Generators",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly SymbolDisplayFormat FullyQualifiedFormat = new(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var candidates = context.SyntaxProvider
            .CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax { BaseList: not null },
                static (syntaxContext, cancellationToken) =>
                    syntaxContext.SemanticModel.GetDeclaredSymbol(
                        (TypeDeclarationSyntax)syntaxContext.Node,
                        cancellationToken) as INamedTypeSymbol)
            .Where(static symbol => symbol is not null)
            .Select(static (symbol, _) => symbol!)
            .WithTrackingName("HandlerCandidates");

        context.RegisterSourceOutput(
            candidates.Collect().WithTrackingName("CollectedHandlers"),
            static (productionContext, source) => Generate(productionContext, source));
    }

    private static void Generate(
        SourceProductionContext context,
        ImmutableArray<INamedTypeSymbol> candidates)
    {
        var distinctTypes = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        var handlers = new List<HandlerRegistration>();
        var reportedUnsupported = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var candidate in candidates)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (!distinctTypes.Add(candidate))
            {
                continue;
            }

            if (candidate.TypeKind == TypeKind.Interface)
            {
                continue;
            }

            var registrations = GetRegistrations(candidate);
            if (registrations.Count == 0)
            {
                continue;
            }

            if (!CanGenerate(candidate))
            {
                if (reportedUnsupported.Add(candidate))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        UnsupportedHandler,
                        candidate.Locations.FirstOrDefault(),
                        candidate.ToDisplayString(FullyQualifiedFormat)));
                }

                continue;
            }

            handlers.AddRange(registrations);
        }

        handlers.Sort(HandlerRegistrationComparer.Instance);
        ReportDuplicates(context, handlers);

        var source = Render(handlers, context.CancellationToken);
        context.AddSource("Sunmeat.Flux.GeneratedHandlers.g.cs", SourceText.From(source, Encoding.UTF8));
    }

    private static List<HandlerRegistration> GetRegistrations(INamedTypeSymbol type)
    {
        var registrations = new List<HandlerRegistration>();

        foreach (var implementedInterface in type.AllInterfaces)
        {
            var definition = implementedInterface.OriginalDefinition.ToDisplayString();
            var arguments = implementedInterface.TypeArguments;

            if (definition == CommandHandler)
            {
                registrations.Add(new HandlerRegistration(
                    HandlerKind.Command,
                    arguments[0],
                    null,
                    type));
            }
            else if (definition == CommandResultHandler)
            {
                registrations.Add(new HandlerRegistration(
                    HandlerKind.Request,
                    arguments[0],
                    arguments[1],
                    type));
            }
            else if (definition == QueryHandler)
            {
                registrations.Add(new HandlerRegistration(
                    HandlerKind.Request,
                    arguments[0],
                    arguments[1],
                    type));
            }
            else if (definition == RequestHandler)
            {
                registrations.Add(new HandlerRegistration(
                    HandlerKind.Request,
                    arguments[0],
                    arguments[1],
                    type));
            }
            else if (definition == EventHandler)
            {
                registrations.Add(new HandlerRegistration(
                    HandlerKind.Event,
                    arguments[0],
                    null,
                    type));
            }
            else if (definition == StreamHandler)
            {
                registrations.Add(new HandlerRegistration(
                    HandlerKind.Stream,
                    arguments[0],
                    arguments[1],
                    type));
            }
        }

        return registrations
            .GroupBy(static registration => registration.Identity, StringComparer.Ordinal)
            .Select(static group => group.First())
            .ToList();
    }

    private static bool CanGenerate(INamedTypeSymbol type)
    {
        if (type.IsAbstract || type.IsStatic)
        {
            return false;
        }

        for (var containingType = type; containingType is not null; containingType = containingType.ContainingType)
        {
            if (containingType.TypeParameters.Length > 0
                || containingType.DeclaredAccessibility is Accessibility.Private
                or Accessibility.Protected
                or Accessibility.ProtectedAndInternal
                or Accessibility.ProtectedOrInternal)
            {
                return false;
            }
        }

        if (type.TypeKind == TypeKind.Struct)
        {
            return true;
        }

        return type.InstanceConstructors.Any(static constructor =>
            constructor.Parameters.Length == 0
            && constructor.DeclaredAccessibility == Accessibility.Public);
    }

    private static void ReportDuplicates(
        SourceProductionContext context,
        IReadOnlyCollection<HandlerRegistration> handlers)
    {
        foreach (var group in handlers
                     .Where(static handler =>
                         handler.Kind is HandlerKind.Command or HandlerKind.Request or HandlerKind.Stream)
                     .GroupBy(static handler => (
                         DispatchKind: handler.Kind == HandlerKind.Stream ? HandlerKind.Stream : HandlerKind.Request,
                         Message: handler.Message.ToDisplayString(FullyQualifiedFormat)))
                     .Where(static group => group.Select(static handler => handler.Handler)
                         .Distinct(SymbolEqualityComparer.Default).Count() > 1)
                     .OrderBy(static group => group.Key.DispatchKind)
                     .ThenBy(static group => group.Key.Message, StringComparer.Ordinal))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            var names = group.Select(static handler => handler.Handler.ToDisplayString(FullyQualifiedFormat))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static name => name, StringComparer.Ordinal);
            var location = group.First().Handler.Locations.FirstOrDefault();
            context.ReportDiagnostic(Diagnostic.Create(
                DuplicateHandler,
                location,
                group.Key.Message,
                string.Join(", ", names)));
        }
    }

    private static string Render(
        IReadOnlyCollection<HandlerRegistration> handlers,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        builder.AppendLine("// <auto-generated/>");
        builder.AppendLine("#nullable enable");
        builder.AppendLine("namespace Sunmeat.Flux;");
        builder.AppendLine();
        builder.AppendLine("internal static class FluxGeneratedHandlerRegistrations");
        builder.AppendLine("{");
        builder.AppendLine("    public static global::Sunmeat.Flux.FluxBuilder AddGeneratedHandlers(");
        builder.AppendLine("        this global::Sunmeat.Flux.FluxBuilder builder)");
        builder.AppendLine("    {");
        builder.AppendLine("        global::System.ArgumentNullException.ThrowIfNull(builder);");

        foreach (var handler in handlers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var message = handler.Message.ToDisplayString(FullyQualifiedFormat);
            var type = handler.Handler.ToDisplayString(FullyQualifiedFormat);
            switch (handler.Kind)
            {
                case HandlerKind.Command:
                    builder.Append("        builder.Register<").Append(message).Append(", ").Append(type).AppendLine(">();");
                    break;
                case HandlerKind.Request:
                    builder.Append("        builder.Register<").Append(message).Append(", ")
                        .Append(handler.Result!.ToDisplayString(FullyQualifiedFormat)).Append(", ")
                        .Append(type).AppendLine(">();");
                    break;
                case HandlerKind.Event:
                    builder.Append("        builder.RegisterEvent<").Append(message).Append(", ")
                        .Append(type).AppendLine(">();");
                    break;
                case HandlerKind.Stream:
                    builder.Append("        builder.RegisterStream<").Append(message).Append(", ")
                        .Append(handler.Result!.ToDisplayString(FullyQualifiedFormat)).Append(", ")
                        .Append(type).AppendLine(">();");
                    break;
                default:
                    throw new InvalidOperationException("Unsupported handler kind.");
            }
        }

        builder.AppendLine("        return builder;");
        builder.AppendLine("    }");
        builder.AppendLine("}");
        return builder.ToString();
    }

    private enum HandlerKind
    {
        Command,
        Request,
        Event,
        Stream
    }

    private sealed class HandlerRegistration(
        HandlerKind kind,
        ITypeSymbol message,
        ITypeSymbol? result,
        INamedTypeSymbol handler)
    {
        public HandlerKind Kind { get; } = kind;
        public ITypeSymbol Message { get; } = message;
        public ITypeSymbol? Result { get; } = result;
        public INamedTypeSymbol Handler { get; } = handler;
        public string Identity { get; } =
            $"{kind}:{message.ToDisplayString(FullyQualifiedFormat)}:{result?.ToDisplayString(FullyQualifiedFormat)}";
    }

    private sealed class HandlerRegistrationComparer : IComparer<HandlerRegistration>
    {
        public static HandlerRegistrationComparer Instance { get; } = new();

        public int Compare(HandlerRegistration? left, HandlerRegistration? right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }

            if (left is null)
            {
                return -1;
            }

            if (right is null)
            {
                return 1;
            }

            var result = StringComparer.Ordinal.Compare(left.Identity, right.Identity);
            return result != 0
                ? result
                : StringComparer.Ordinal.Compare(
                    left.Handler.ToDisplayString(FullyQualifiedFormat),
                    right.Handler.ToDisplayString(FullyQualifiedFormat));
        }
    }
}
