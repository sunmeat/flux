using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Sunmeat.Flux.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class FluxDiagnosticsAnalyzer : DiagnosticAnalyzer
{
    public const string MultipleHandlersId = "FLUX001";
    public const string MissingHandlerId = "FLUX002";
    public const string UnsupportedHandlerShapeId = "FLUX003";
    public const string InvalidMessageTypeId = "FLUX004";
    public const string CancellationNotForwardedId = "FLUX005";
    public const string UnsupportedHandlerTypeId = "FLUX006";
    public const string DuplicateGeneratedRegistrationId = "FLUX007";
    public const string UnobservedDispatchId = "FLUX008";
    public const string UnsafeLifetimeId = "FLUX009";
    public const string RecursiveDispatchId = "FLUX010";

    private const string FluxBuilderName = "Sunmeat.Flux.FluxBuilder";
    private const string FluxOptionsName = "Sunmeat.Flux.DependencyInjection.FluxOptions";
    private const string CancellationTokenName = "System.Threading.CancellationToken";

    private static readonly DiagnosticDescriptor MultipleHandlers = Rule(
        MultipleHandlersId,
        "Multiple request handlers",
        "Closed Flux registry registers more than one handler for '{0}'",
        DiagnosticSeverity.Error);
    private static readonly DiagnosticDescriptor MissingHandler = Rule(
        MissingHandlerId,
        "Missing request handler",
        "Closed Flux registry has no handler for '{0}'",
        DiagnosticSeverity.Warning);
    private static readonly DiagnosticDescriptor UnsupportedHandlerShape = Rule(
        UnsupportedHandlerShapeId,
        "Unsupported handler shape",
        "Handler '{0}' has a shape unsupported by its registration API",
        DiagnosticSeverity.Warning);
    private static readonly DiagnosticDescriptor InvalidMessageType = Rule(
        InvalidMessageTypeId,
        "Conflicting message contracts",
        "Message '{0}' has incompatible request-result or stream-item contracts",
        DiagnosticSeverity.Error);
    private static readonly DiagnosticDescriptor CancellationNotForwarded = Rule(
        CancellationNotForwardedId,
        "Cancellation token is not forwarded",
        "Forward the handler cancellation token to this nested Flux dispatch",
        DiagnosticSeverity.Warning);
    private static readonly DiagnosticDescriptor UnsupportedHandlerType = Rule(
        UnsupportedHandlerTypeId,
        "Unsupported handler type",
        "Handler '{0}' is generic, inaccessible, or cannot be constructed by this registration API",
        DiagnosticSeverity.Warning);
    private static readonly DiagnosticDescriptor DuplicateGeneratedRegistration = Rule(
        DuplicateGeneratedRegistrationId,
        "Duplicate generated registration",
        "AddGeneratedHandlers() is called more than once for the same closed builder",
        DiagnosticSeverity.Error);
    private static readonly DiagnosticDescriptor UnobservedDispatch = Rule(
        UnobservedDispatchId,
        "Dispatch awaitable is not observed",
        "Observe the awaitable returned by this Flux dispatch",
        DiagnosticSeverity.Warning);
    private static readonly DiagnosticDescriptor UnsafeLifetime = Rule(
        UnsafeLifetimeId,
        "Unsafe singleton handler lifetime",
        "Singleton handler '{0}' directly depends on scoped service '{1}' registered in this compilation",
        DiagnosticSeverity.Warning);
    private static readonly DiagnosticDescriptor RecursiveDispatch = Rule(
        RecursiveDispatchId,
        "Direct recursive dispatch",
        "Handler for '{0}' directly dispatches the same message type",
        DiagnosticSeverity.Warning);

    private static readonly ImmutableArray<DiagnosticDescriptor> SupportedRules =
    [
        MultipleHandlers,
        MissingHandler,
        UnsupportedHandlerShape,
        InvalidMessageType,
        CancellationNotForwarded,
        UnsupportedHandlerType,
        DuplicateGeneratedRegistration,
        UnobservedDispatch,
        UnsafeLifetime,
        RecursiveDispatch
    ];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => SupportedRules;

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(
            AnalyzeMessageType,
            SyntaxKind.ClassDeclaration,
            SyntaxKind.StructDeclaration,
            SyntaxKind.RecordDeclaration,
            SyntaxKind.RecordStructDeclaration);
        context.RegisterSyntaxNodeAction(AnalyzeHandlerMethod, SyntaxKind.MethodDeclaration);
    }

    private static DiagnosticDescriptor Rule(
        string id,
        string title,
        string message,
        DiagnosticSeverity severity) =>
        new(id, title, message, "Sunmeat.Flux", severity, isEnabledByDefault: true);

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (GetInvocationMethod(context.SemanticModel, invocation, context.CancellationToken) is not IMethodSymbol method)
        {
            return;
        }

        if (method.Name == "Build" && IsType(method.ContainingType, FluxBuilderName))
        {
            AnalyzeClosedRegistry(context, invocation);
        }

        if (IsDirectBuilderRegistration(method))
        {
            AnalyzeDirectHandlerType(context, invocation, method);
        }

        if (IsDispatchMethod(method))
        {
            AnalyzeUnobservedDispatch(context, invocation, method);
        }

        if (method.Name == "AddFlux"
            && method.ContainingNamespace.ToDisplayString() == "Sunmeat.Flux.DependencyInjection")
        {
            AnalyzeFluxOptionsRegistry(context, invocation);
        }
    }

    private static void AnalyzeClosedRegistry(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax buildInvocation)
    {
        if (buildInvocation.Expression is not MemberAccessExpressionSyntax buildAccess
            || !HasFluxCreateRoot(buildAccess.Expression, context.SemanticModel, context.CancellationToken))
        {
            return;
        }

        var chainInvocations = buildAccess.Expression.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .ToArray();
        var generatedCalls = chainInvocations
            .Where(node => IsGeneratedRegistrationCall(
                context.SemanticModel.GetSymbolInfo(node, context.CancellationToken).Symbol as IMethodSymbol))
            .ToArray();

        for (var index = 1; index < generatedCalls.Length; index++)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DuplicateGeneratedRegistration,
                generatedCalls[index].GetLocation()));
        }

        var registrations = new List<RegisteredMessage>();
        foreach (var registrationCall in chainInvocations)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (GetInvocationMethod(context.SemanticModel, registrationCall, context.CancellationToken) is not IMethodSymbol registrationMethod
                || !TryGetRegisteredMessage(registrationMethod, out var message, out var kind))
            {
                continue;
            }

            var duplicate = registrations.FirstOrDefault(registration =>
                registration.Kind == kind
                && SymbolEqualityComparer.Default.Equals(registration.Message, message));
            if (duplicate is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    MultipleHandlers,
                    registrationCall.GetLocation(),
                    message.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            }
            else
            {
                registrations.Add(new RegisteredMessage(message, kind, registrationCall));
            }
        }

        if (generatedCalls.Length > 0
            || !TryGetBuiltFluxLocal(buildInvocation, context.SemanticModel, out var fluxLocal, out var containingBody))
        {
            return;
        }

        var handledMessages = new HashSet<ITypeSymbol>(
            registrations.Select(static registration => registration.Message),
            SymbolEqualityComparer.Default);
        foreach (var dispatch in containingBody.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (!BelongsToExecutable(dispatch, containingBody)
                || context.SemanticModel.GetSymbolInfo(dispatch, context.CancellationToken).Symbol is not IMethodSymbol dispatchMethod
                || dispatchMethod.Name is not ("SendAsync" or "QueryAsync" or "StreamAsync")
                || !IsFluxDispatchMethod(dispatchMethod)
                || !ReferencesLocal(dispatch, fluxLocal, context.SemanticModel, context.CancellationToken)
                || dispatch.ArgumentList.Arguments.Count == 0)
            {
                continue;
            }

            var argument = dispatch.ArgumentList.Arguments[0].Expression;
            var messageType = context.SemanticModel.GetTypeInfo(argument, context.CancellationToken).Type;
            if (messageType is null
                || messageType.TypeKind == TypeKind.Interface
                || messageType is INamedTypeSymbol { IsAbstract: true }
                || !IsStaticallyExactMessage(argument, messageType)
                || handledMessages.Contains(messageType))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                MissingHandler,
                argument.GetLocation(),
                messageType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static bool TryGetBuiltFluxLocal(
        InvocationExpressionSyntax buildInvocation,
        SemanticModel semanticModel,
        out ILocalSymbol fluxLocal,
        out SyntaxNode containingBody)
    {
        fluxLocal = null!;
        containingBody = null!;
        if (buildInvocation.Parent is not EqualsValueClauseSyntax equalsValue
            || equalsValue.Parent is not VariableDeclaratorSyntax variable
            || semanticModel.GetDeclaredSymbol(variable) is not ILocalSymbol local)
        {
            return false;
        }

        var body = variable.Ancestors().FirstOrDefault(static node =>
            node is BaseMethodDeclarationSyntax
                or LocalFunctionStatementSyntax
                or AccessorDeclarationSyntax
                or LambdaExpressionSyntax
                or GlobalStatementSyntax);
        if (body is null)
        {
            return false;
        }

        fluxLocal = local;
        containingBody = body;
        return true;
    }

    private static bool BelongsToExecutable(InvocationExpressionSyntax invocation, SyntaxNode executable)
    {
        var nearest = invocation.Ancestors().FirstOrDefault(static node =>
            node is BaseMethodDeclarationSyntax
                or LocalFunctionStatementSyntax
                or AccessorDeclarationSyntax
                or LambdaExpressionSyntax);
        return ReferenceEquals(nearest, executable);
    }

    private static bool ReferencesLocal(
        InvocationExpressionSyntax invocation,
        ILocalSymbol local,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
        {
            return false;
        }

        return SymbolEqualityComparer.Default.Equals(
            semanticModel.GetSymbolInfo(memberAccess.Expression, cancellationToken).Symbol,
            local);
    }

    private static bool IsStaticallyExactMessage(ExpressionSyntax expression, ITypeSymbol messageType) =>
        expression is ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax
        || messageType.IsSealed
        || messageType.IsValueType;

    private static bool HasFluxCreateRoot(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken cancellationToken) =>
        expression.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Any(invocation =>
                GetInvocationMethod(semanticModel, invocation, cancellationToken) is IMethodSymbol method
                && method.Name == "Create"
                && IsType(method.ContainingType, "Sunmeat.Flux.Flux"));

    private static bool TryGetRegisteredMessage(
        IMethodSymbol method,
        out ITypeSymbol message,
        out DispatchKind kind)
    {
        message = null!;
        kind = DispatchKind.Request;
        if (!IsType(method.ContainingType, FluxBuilderName))
        {
            return false;
        }

        switch (method.Name)
        {
            case "Register":
                if (method.TypeArguments.Length is 2 or 3)
                {
                    message = method.TypeArguments[0];
                    return true;
                }

                return false;
            case "Handle":
            case "HandleSync":
                if (method.TypeArguments.Length is 1 or 2)
                {
                    message = method.TypeArguments[0];
                    return true;
                }

                return false;
            case "RegisterStream":
            case "HandleStream":
                if (method.TypeArguments.Length == 3
                    || method.TypeArguments.Length == 2 && method.Parameters.Length > 0)
                {
                    message = method.TypeArguments[0];
                    kind = DispatchKind.Stream;
                    return true;
                }

                return false;
            default:
                return false;
        }
    }

    private static void AnalyzeDirectHandlerType(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method)
    {
        if (!TryGetDirectHandlerArgumentIndex(method, out var handlerIndex)
            || method.TypeArguments[handlerIndex] is not INamedTypeSymbol handler)
        {
            return;
        }

        var handlerLocation = invocation.Expression is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Name is GenericNameSyntax genericName
            && genericName.TypeArgumentList.Arguments.Count > handlerIndex
            ? genericName.TypeArgumentList.Arguments[handlerIndex].GetLocation()
            : invocation.GetLocation();

        if (handler.IsAbstract || handler.IsRefLikeType || handler.TypeKind is not (TypeKind.Class or TypeKind.Struct))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnsupportedHandlerShape,
                handlerLocation,
                handler.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            return;
        }

        var hasOpenType = HasOpenTypeParameters(handler);
        var within = context.SemanticModel.GetEnclosingSymbol(invocation.SpanStart, context.CancellationToken);
        var accessScope = (ISymbol?)within?.ContainingType ?? context.SemanticModel.Compilation.Assembly;
        var accessible = context.SemanticModel.Compilation.IsSymbolAccessibleWithin(handler, accessScope);
        var hasPublicConstructor = handler.TypeKind == TypeKind.Struct
            || handler.InstanceConstructors.Any(static constructor =>
                constructor.Parameters.Length == 0
                && constructor.DeclaredAccessibility == Accessibility.Public);

        if (hasOpenType || !accessible || !hasPublicConstructor)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnsupportedHandlerType,
                handlerLocation,
                handler.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static void AnalyzeDiRegistrationType(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method)
    {
        var handlerIndex = GetDiHandlerArgumentIndex(method);
        if (handlerIndex < 0 || method.TypeArguments[handlerIndex] is not INamedTypeSymbol handler)
        {
            return;
        }

        var location = GetTypeArgumentLocation(invocation, handlerIndex);
        if (handler.IsAbstract || handler.IsRefLikeType || handler.TypeKind is not (TypeKind.Class or TypeKind.Struct))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnsupportedHandlerShape,
                location,
                handler.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            return;
        }

        var within = context.SemanticModel.GetEnclosingSymbol(invocation.SpanStart, context.CancellationToken);
        var accessScope = (ISymbol?)within?.ContainingType ?? context.SemanticModel.Compilation.Assembly;
        if (HasOpenTypeParameters(handler)
            || !context.SemanticModel.Compilation.IsSymbolAccessibleWithin(handler, accessScope))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnsupportedHandlerType,
                location,
                handler.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static int GetDiHandlerArgumentIndex(IMethodSymbol method) =>
        method.Name switch
        {
            "RegisterHandler" when method.TypeArguments.Length == 3 => 2,
            "RegisterCommandHandler" when method.TypeArguments.Length == 2 => 1,
            "RegisterStreamHandler" when method.TypeArguments.Length == 3 => 2,
            "RegisterEventHandler" when method.TypeArguments.Length == 2 => 1,
            "RegisterBehavior" when method.TypeArguments.Length == 3 => 2,
            "RegisterStreamBehavior" when method.TypeArguments.Length == 3 => 2,
            _ => -1
        };

    private static Location GetTypeArgumentLocation(InvocationExpressionSyntax invocation, int index) =>
        invocation.Expression is MemberAccessExpressionSyntax memberAccess
        && memberAccess.Name is GenericNameSyntax genericName
        && genericName.TypeArgumentList.Arguments.Count > index
            ? genericName.TypeArgumentList.Arguments[index].GetLocation()
            : invocation.GetLocation();

    private static void AnalyzeFluxOptionsRegistry(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax addFluxInvocation)
    {
        var configure = addFluxInvocation.ArgumentList.Arguments
            .Select(static argument => argument.Expression)
            .OfType<LambdaExpressionSyntax>()
            .FirstOrDefault();
        if (configure?.Body is not InvocationExpressionSyntax expressionBody
            || expressionBody.DescendantNodesAndSelf().Any(static node =>
                node is ConditionalExpressionSyntax or SwitchExpressionSyntax))
        {
            return;
        }

        var configurationCalls = expressionBody.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Select(call => GetInvocationMethod(context.SemanticModel, call, context.CancellationToken))
            .Where(static method => method is not null && IsType(method.ContainingType, FluxOptionsName))
            .ToArray();
        if (configurationCalls.Any(static method => method!.Name == "Scan"))
        {
            return;
        }

        var calls = expressionBody.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Select(call => (
                Call: call,
                Method: GetInvocationMethod(context.SemanticModel, call, context.CancellationToken)))
            .Where(static item => item.Method is not null && IsFluxOptionsRegistration(item.Method))
            .ToArray();
        var registrations = new List<RegisteredMessage>();
        foreach (var (call, method) in calls)
        {
            if (method is not null)
            {
                AnalyzeDiRegistrationType(context, call, method);
            }

            if (method is null
                || !TryGetOptionsMessage(method, out var message, out var kind))
            {
                continue;
            }

            var duplicate = registrations.FirstOrDefault(registration =>
                registration.Kind == kind
                && SymbolEqualityComparer.Default.Equals(registration.Message, message));
            if (duplicate is not null)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    MultipleHandlers,
                    call.GetLocation(),
                    message.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
            }
            else
            {
                registrations.Add(new RegisteredMessage(message, kind, call));
            }
        }

        ReportUnsafeSingletonLifetimes(context, addFluxInvocation, calls);
    }

    private static bool TryGetOptionsMessage(
        IMethodSymbol method,
        out ITypeSymbol message,
        out DispatchKind kind)
    {
        message = null!;
        kind = DispatchKind.Request;
        switch (method.Name)
        {
            case "RegisterHandler" when method.TypeArguments.Length == 3:
            case "RegisterHandler" when method.TypeArguments.Length == 2 && method.Parameters.Length > 0:
            case "RegisterCommandHandler" when method.TypeArguments.Length is 1 or 2:
                message = method.TypeArguments[0];
                return true;
            case "RegisterStreamHandler" when method.TypeArguments.Length == 3:
            case "RegisterStreamHandler" when method.TypeArguments.Length == 2 && method.Parameters.Length > 0:
                message = method.TypeArguments[0];
                kind = DispatchKind.Stream;
                return true;
            default:
                return false;
        }
    }

    private static bool TryGetDirectHandlerArgumentIndex(IMethodSymbol method, out int index)
    {
        index = -1;
        if (!IsType(method.ContainingType, FluxBuilderName) || method.Parameters.Length > 0)
        {
            return false;
        }

        if (method.Name == "Register" && method.TypeArguments.Length == 3)
        {
            index = 2;
        }
        else if (method.Name == "Register" && method.TypeArguments.Length == 2)
        {
            index = 1;
        }
        else if (method.Name == "RegisterEvent" && method.TypeArguments.Length == 2)
        {
            index = 1;
        }
        else if ((method.Name == "RegisterStream" || method.Name == "RegisterBehavior"
                    || method.Name == "RegisterStreamBehavior")
                 && method.TypeArguments.Length == 3)
        {
            index = 2;
        }

        return index >= 0;
    }

    private static bool HasOpenTypeParameters(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.TypeParameters.Length > 0
                || current.TypeArguments.Any(static argument => argument.TypeKind == TypeKind.TypeParameter))
            {
                return true;
            }
        }

        return false;
    }

    private static void AnalyzeMessageType(SyntaxNodeAnalysisContext context)
    {
        var declaration = (TypeDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not INamedTypeSymbol type)
        {
            return;
        }

        var requestResults = type.AllInterfaces
            .Where(static implemented => IsGenericDefinition(implemented, "Sunmeat.Flux.IRequest<TResponse>"))
            .Select(static implemented => implemented.TypeArguments[0])
            .Distinct(SymbolEqualityComparer.Default)
            .Count();
        var streamItems = type.AllInterfaces
            .Where(static implemented => IsGenericDefinition(implemented, "Sunmeat.Flux.IStreamRequest<TItem>"))
            .Select(static implemented => implemented.TypeArguments[0])
            .Distinct(SymbolEqualityComparer.Default)
            .Count();

        if (requestResults > 1 || streamItems > 1)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                InvalidMessageType,
                declaration.Identifier.GetLocation(),
                type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static void AnalyzeHandlerMethod(SyntaxNodeAnalysisContext context)
    {
        var declaration = (MethodDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not IMethodSymbol method
            || method.ContainingType is not INamedTypeSymbol handlerType
            || !IsFluxHandlerType(handlerType)
            || !method.Parameters.Any(static parameter =>
                parameter.Name == "cancellationToken"
                && parameter.Type.ToDisplayString() == CancellationTokenName))
        {
            return;
        }

        var cancellationParameter = method.Parameters.First(static parameter =>
            parameter.Name == "cancellationToken"
            && parameter.Type.ToDisplayString() == CancellationTokenName);
        var handledMessages = GetHandledMessageTypes(handlerType).ToArray();
        foreach (var invocation in declaration.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol dispatchMethod
                || !IsFluxDispatchMethod(dispatchMethod))
            {
                continue;
            }

            if (!IsCancellationForwarded(invocation, dispatchMethod, cancellationParameter, context.SemanticModel, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    CancellationNotForwarded,
                    invocation.GetLocation()));
            }

            if (dispatchMethod.Name is "SendAsync" or "QueryAsync" or "StreamAsync" or "PublishAsync"
                && invocation.ArgumentList.Arguments.Count > 0)
            {
                var argumentType = context.SemanticModel.GetTypeInfo(
                    invocation.ArgumentList.Arguments[0].Expression,
                    context.CancellationToken).Type;
                if (argumentType is not null
                    && handledMessages.Any(message => SymbolEqualityComparer.Default.Equals(message, argumentType)))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        RecursiveDispatch,
                        invocation.GetLocation(),
                        argumentType.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                }
            }
        }
    }

    private static bool IsFluxHandlerType(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static implemented =>
            IsGenericDefinition(implemented, "Sunmeat.Flux.IRequestHandler<TRequest, TResponse>")
            || IsGenericDefinition(implemented, "Sunmeat.Flux.ICommandHandler<TCommand>")
            || IsGenericDefinition(implemented, "Sunmeat.Flux.IEventHandler<TEvent>")
            || IsGenericDefinition(implemented, "Sunmeat.Flux.IStreamRequestHandler<TRequest, TItem>")
            || IsGenericDefinition(implemented, "Sunmeat.Flux.IFluxBehavior<TMessage, TResult>")
            || IsGenericDefinition(implemented, "Sunmeat.Flux.IFluxStreamBehavior<TRequest, TItem>"));

    private static IEnumerable<ITypeSymbol> GetHandledMessageTypes(INamedTypeSymbol type)
    {
        foreach (var implemented in type.AllInterfaces)
        {
            var definition = implemented.OriginalDefinition.ToDisplayString();
            if (definition is "Sunmeat.Flux.IRequestHandler<TRequest, TResponse>"
                or "Sunmeat.Flux.ICommandHandler<TCommand>"
                or "Sunmeat.Flux.IEventHandler<TEvent>"
                or "Sunmeat.Flux.IStreamRequestHandler<TRequest, TItem>"
                or "Sunmeat.Flux.IFluxBehavior<TMessage, TResult>"
                or "Sunmeat.Flux.IFluxStreamBehavior<TRequest, TItem>")
            {
                yield return implemented.TypeArguments[0];
            }
        }
    }

    private static bool IsCancellationForwarded(
        InvocationExpressionSyntax invocation,
        IMethodSymbol dispatchMethod,
        IParameterSymbol cancellationParameter,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var tokenParameter = dispatchMethod.Parameters.FirstOrDefault(static parameter =>
            parameter.Name == "cancellationToken");
        if (tokenParameter is null)
        {
            return true;
        }

        var tokenArgument = invocation.ArgumentList.Arguments.FirstOrDefault(argument =>
            SymbolEqualityComparer.Default.Equals(
                GetArgumentParameter(invocation, argument, dispatchMethod),
                tokenParameter));
        if (tokenArgument is null)
        {
            return false;
        }

        if (SymbolEqualityComparer.Default.Equals(
                semanticModel.GetSymbolInfo(tokenArgument.Expression, cancellationToken).Symbol,
                cancellationParameter))
        {
            return true;
        }

        return !IsDefaultCancellationValue(
            tokenArgument.Expression,
            semanticModel,
            cancellationToken);
    }

    private static bool IsDefaultCancellationValue(
        ExpressionSyntax expression,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (expression.IsKind(SyntaxKind.DefaultLiteralExpression)
            || expression is DefaultExpressionSyntax)
        {
            return true;
        }

        if (expression is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Name.Identifier.ValueText == "None"
            && semanticModel.GetTypeInfo(expression, cancellationToken).Type?.ToDisplayString() == CancellationTokenName)
        {
            return true;
        }

        return semanticModel.GetSymbolInfo(expression, cancellationToken).Symbol is IFieldSymbol field
            && field.Name == "None"
            && field.ContainingType.ToDisplayString() == CancellationTokenName;
    }

    private static IParameterSymbol? GetArgumentParameter(
        InvocationExpressionSyntax invocation,
        ArgumentSyntax argument,
        IMethodSymbol method)
    {
        if (argument.NameColon is not null)
        {
            return method.Parameters.FirstOrDefault(parameter =>
                parameter.Name == argument.NameColon.Name.Identifier.ValueText);
        }

        var index = invocation.ArgumentList.Arguments.IndexOf(argument);
        return method.Parameters.ElementAtOrDefault(index);
    }

    private static void AnalyzeUnobservedDispatch(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        IMethodSymbol method)
    {
        if (invocation.Parent is not ExpressionStatementSyntax statement
            || statement.Expression != invocation
            || !IsAwaitable(method.ReturnType))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(UnobservedDispatch, invocation.GetLocation()));
    }

    private static bool IsAwaitable(ITypeSymbol returnType) =>
        returnType is INamedTypeSymbol named
        && named.ContainingNamespace.ToDisplayString() == "System.Threading.Tasks"
        && named.Name is "Task" or "ValueTask";

    private static bool IsFluxOptionsRegistration(IMethodSymbol method) =>
        IsType(method.ContainingType, FluxOptionsName)
        && method.Name.StartsWith("Register", StringComparison.Ordinal);

    private static bool TryGetSingletonLifetime(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        var lifetimeParameter = method.Parameters.FirstOrDefault(static parameter => parameter.Name == "lifetime");
        if (lifetimeParameter is null)
        {
            return false;
        }

        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            var parameter = argument.NameColon is not null
                ? method.Parameters.FirstOrDefault(candidate => candidate.Name == argument.NameColon.Name.Identifier.ValueText)
                : method.Parameters.ElementAtOrDefault(invocation.ArgumentList.Arguments.IndexOf(argument));
            if (!SymbolEqualityComparer.Default.Equals(parameter, lifetimeParameter))
            {
                continue;
            }

            return semanticModel.GetSymbolInfo(argument.Expression, cancellationToken).Symbol is IFieldSymbol field
                && field.Name == "Singleton"
                && field.ContainingType.Name == "ServiceLifetime"
                && field.ContainingNamespace.ToDisplayString() == "Microsoft.Extensions.DependencyInjection";
        }

        return false;
    }

    private static void ReportUnsafeSingletonLifetimes(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax addFluxInvocation,
        (InvocationExpressionSyntax Call, IMethodSymbol? Method)[] registrations)
    {
        var methodBody = addFluxInvocation.Ancestors().OfType<MethodDeclarationSyntax>()
            .FirstOrDefault()?.Body;
        if (methodBody is null)
        {
            return;
        }

        var targetCollection = GetRootReceiverSymbol(addFluxInvocation, context.SemanticModel, context.CancellationToken);
        if (targetCollection is null)
        {
            return;
        }

        var scopedTypes = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var scopedCall in methodBody.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (GetDirectStatement(scopedCall, methodBody) is null
                || GetInvocationMethod(context.SemanticModel, scopedCall, context.CancellationToken) is not IMethodSymbol scopedMethod
                || scopedMethod.Name != "AddScoped"
                || scopedMethod.TypeArguments.Length == 0
                || scopedMethod.ContainingNamespace.ToDisplayString() != "Microsoft.Extensions.DependencyInjection"
                || !SymbolEqualityComparer.Default.Equals(
                    GetRootReceiverSymbol(scopedCall, context.SemanticModel, context.CancellationToken),
                    targetCollection))
            {
                continue;
            }

            scopedTypes.Add(scopedMethod.TypeArguments[0]);
        }

        foreach (var (call, method) in registrations)
        {
            if (method is null
                || !TryGetSingletonLifetime(call, method, context.SemanticModel, context.CancellationToken))
            {
                continue;
            }

            var handlerIndex = GetDiHandlerArgumentIndex(method);
            if (handlerIndex < 0 || method.TypeArguments[handlerIndex] is not INamedTypeSymbol handler)
            {
                continue;
            }

            foreach (var constructor in handler.InstanceConstructors)
            {
                foreach (var parameter in constructor.Parameters)
                {
                    if (scopedTypes.Contains(parameter.Type))
                    {
                        context.ReportDiagnostic(Diagnostic.Create(
                            UnsafeLifetime,
                            call.GetLocation(),
                            handler.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat),
                            parameter.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
                    }
                }
            }
        }
    }

    private static StatementSyntax? GetDirectStatement(SyntaxNode node, BlockSyntax body) =>
        node.Ancestors().OfType<StatementSyntax>()
            .FirstOrDefault(statement => ReferenceEquals(statement.Parent, body));

    private static ISymbol? GetRootReceiverSymbol(
        InvocationExpressionSyntax invocation,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
        {
            return null;
        }

        ExpressionSyntax receiver = memberAccess.Expression;
        while (receiver is InvocationExpressionSyntax nested
               && nested.Expression is MemberAccessExpressionSyntax nestedAccess)
        {
            receiver = nestedAccess.Expression;
        }

        return semanticModel.GetSymbolInfo(receiver, cancellationToken).Symbol;
    }

    private static bool IsGeneratedRegistrationCall(IMethodSymbol? method) =>
        method is not null
        && method.Name == "AddGeneratedHandlers"
        && method.IsExtensionMethod
        && method.ContainingType.Name == "FluxGeneratedHandlerRegistrations"
        && method.ContainingNamespace.ToDisplayString() == "Sunmeat.Flux";

    private static bool IsDirectBuilderRegistration(IMethodSymbol method) =>
        IsType(method.ContainingType, FluxBuilderName)
        && method.Name is "Register" or "RegisterEvent" or "RegisterStream";

    private static bool IsDispatchMethod(IMethodSymbol method) =>
        IsFluxDispatchMethod(method)
        && method.Name is "SendAsync" or "QueryAsync" or "PublishAsync" or "StreamAsync";

    private static bool IsFluxDispatchMethod(IMethodSymbol method) =>
        method.ContainingNamespace.ToDisplayString() == "Sunmeat.Flux"
        && method.ContainingType.Name is "ISender" or "IFlux" or "IPublisher" or "IEventBus";

    private static bool IsType(INamedTypeSymbol type, string metadataName) =>
        type.ToDisplayString() == metadataName;

    private static bool IsGenericDefinition(INamedTypeSymbol type, string displayName) =>
        type.OriginalDefinition.ToDisplayString() == displayName;

    private static IMethodSymbol? GetInvocationMethod(
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        CancellationToken cancellationToken)
    {
        var info = semanticModel.GetSymbolInfo(invocation, cancellationToken);
        return info.Symbol as IMethodSymbol
            ?? info.CandidateSymbols.OfType<IMethodSymbol>().FirstOrDefault();
    }

    private enum DispatchKind
    {
        Request,
        Stream
    }

    private sealed class RegisteredMessage(ITypeSymbol message, DispatchKind kind, SyntaxNode location)
    {
        public ITypeSymbol Message { get; } = message;
        public DispatchKind Kind { get; } = kind;
        public SyntaxNode Location { get; } = location;
    }

}
