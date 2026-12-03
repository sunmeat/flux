using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Sunmeat.Flux.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(FluxDispatchCodeFixProvider)), Shared]
public sealed class FluxDispatchCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds =>
        [FluxDiagnosticsAnalyzer.CancellationNotForwardedId, FluxDiagnosticsAnalyzer.UnobservedDispatchId];

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return;
        }

        var diagnostic = context.Diagnostics[0];
        var node = root.FindNode(diagnostic.Location.SourceSpan);
        var invocation = node.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (diagnostic.Id == FluxDiagnosticsAnalyzer.CancellationNotForwardedId
            && invocation is not null)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Forward cancellationToken",
                    cancellationToken => AddCancellationTokenAsync(context.Document, invocation, cancellationToken),
                    equivalenceKey: "ForwardCancellationToken"),
                diagnostic);
        }
        else if (diagnostic.Id == FluxDiagnosticsAnalyzer.UnobservedDispatchId
                 && invocation?.Parent is ExpressionStatementSyntax statement
                 && invocation.Ancestors().OfType<MethodDeclarationSyntax>()
                     .FirstOrDefault()?.Modifiers.Any(SyntaxKind.AsyncKeyword) == true)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    "Await Flux dispatch",
                    cancellationToken => AddAwaitAsync(context.Document, statement, invocation, cancellationToken),
                    equivalenceKey: "AwaitFluxDispatch"),
                diagnostic);
        }
    }

    private static async Task<Document> AddCancellationTokenAsync(
        Document document,
        InvocationExpressionSyntax invocation,
        CancellationToken cancellationToken)
    {
        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var method = semanticModel?.GetSymbolInfo(invocation, cancellationToken).Symbol as IMethodSymbol;
        var tokenParameter = method?.Parameters.FirstOrDefault(static parameter => parameter.Name == "cancellationToken");
        if (tokenParameter is null)
        {
            return document;
        }

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var existingArgument = invocation.ArgumentList.Arguments.FirstOrDefault(argument =>
            GetArgumentParameter(invocation, argument, method!)?.Name == "cancellationToken");
        var tokenName = SyntaxFactory.IdentifierName("cancellationToken");
        var replacementArgument = SyntaxFactory.Argument(tokenName)
            .WithNameColon(SyntaxFactory.NameColon("cancellationToken"));
        if (existingArgument is not null)
        {
            replacementArgument = replacementArgument.WithTriviaFrom(existingArgument);
        }

        var arguments = existingArgument is null
            ? invocation.ArgumentList.Arguments.Add(replacementArgument)
            : invocation.ArgumentList.Arguments.Replace(existingArgument, replacementArgument);
        var updatedInvocation = invocation.WithArgumentList(invocation.ArgumentList.WithArguments(arguments))
            .WithAdditionalAnnotations(Formatter.Annotation);
        return document.WithSyntaxRoot(root.ReplaceNode(invocation, updatedInvocation));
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

        return method.Parameters.ElementAtOrDefault(invocation.ArgumentList.Arguments.IndexOf(argument));
    }

    private static async Task<Document> AddAwaitAsync(
        Document document,
        ExpressionStatementSyntax statement,
        InvocationExpressionSyntax invocation,
        CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
        {
            return document;
        }

        var awaited = SyntaxFactory.ExpressionStatement(
                SyntaxFactory.AwaitExpression(invocation.WithoutTrivia())
                    .WithTriviaFrom(invocation))
            .WithTriviaFrom(statement)
            .WithAdditionalAnnotations(Formatter.Annotation);
        return document.WithSyntaxRoot(root.ReplaceNode(statement, awaited));
    }
}
