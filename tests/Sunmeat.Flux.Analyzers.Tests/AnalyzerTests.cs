using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Sunmeat.Flux.Analyzers;
using Sunmeat.Flux.DependencyInjection;
using Xunit;

namespace Sunmeat.Flux.Analyzers.Tests;

public sealed class AnalyzerTests
{
    [Theory]
    [InlineData("FLUX001", DiagnosticSeverity.Error, "HandleSync")]
    [InlineData("FLUX002", DiagnosticSeverity.Warning, "new Missing")]
    [InlineData("FLUX003", DiagnosticSeverity.Warning, "AbstractHandler")]
    [InlineData("FLUX004", DiagnosticSeverity.Error, "Invalid")]
    [InlineData("FLUX005", DiagnosticSeverity.Warning, "QueryAsync")]
    [InlineData("FLUX006", DiagnosticSeverity.Warning, "GenericHandler")]
    [InlineData("FLUX007", DiagnosticSeverity.Error, "AddGeneratedHandlers")]
    [InlineData("FLUX008", DiagnosticSeverity.Warning, "QueryAsync")]
    [InlineData("FLUX009", DiagnosticSeverity.Warning, "RegisterHandler")]
    [InlineData("FLUX010", DiagnosticSeverity.Warning, "QueryAsync")]
    public async Task Diagnostic_has_expected_severity_and_source_location(
        string id,
        DiagnosticSeverity expectedSeverity,
        string expectedLocationText)
    {
        var source = GetSample(id);
        var diagnostics = await AnalyzeAsync(source);
        var matches = diagnostics.Where(item => item.Id == id).ToArray();
        Assert.True(matches.Length == 1, $"Expected {id}; got: {string.Join(", ", diagnostics.Select(item => $"{item.Id}: {item.GetMessage()}"))}");
        var diagnostic = matches[0];

        Assert.Equal(expectedSeverity, diagnostic.Severity);
        Assert.True(diagnostic.Location.SourceSpan.Length > 0);
        var locatedText = diagnostic.Location.SourceTree!.GetText()
            .ToString(diagnostic.Location.SourceSpan);
        Assert.Contains(expectedLocationText, locatedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task External_registrations_and_event_publication_without_subscribers_are_not_reported_missing()
    {
        const string source = """
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public sealed record Notice : IEvent;
            public static class Calls
            {
                public static Task<int> External(ISender sender) => sender.QueryAsync(new Read()).AsTask();
                public static async Task Local()
                {
                    var flux = Flux.Create().Build();
                    await flux.PublishAsync(new Notice());
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        Assert.DoesNotContain(diagnostics, diagnostic =>
            diagnostic.Id is "FLUX001" or "FLUX002" or "FLUX007");
    }

    [Fact]
    public async Task Separate_closed_registries_do_not_conflict()
    {
        const string source = """
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public static class Registries
            {
                public static IFlux First() => Flux.Create().HandleSync<Read, int>(_ => 1).Build();
                public static IFlux Second() => Flux.Create().HandleSync<Read, int>(_ => 2).Build();
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "FLUX001");
    }

    [Fact]
    public async Task Duplicate_handlers_in_one_DI_configuration_are_reported()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.Extensions.DependencyInjection;
            using Sunmeat.Flux;
            using Sunmeat.Flux.DependencyInjection;
            public sealed record Read : IQuery<int>;
            public sealed class FirstHandler : IQueryHandler<Read, int>
            {
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(1);
            }
            public sealed class SecondHandler : IQueryHandler<Read, int>
            {
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(2);
            }
            public static class Setup
            {
                public static IServiceCollection Configure(IServiceCollection services)
                {
                    services.AddFlux(options =>
                        options.RegisterHandler<Read, int, FirstHandler>()
                            .RegisterHandler<Read, int, SecondHandler>());
                    return services;
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FLUX001");
    }

    [Fact]
    public async Task Forwarded_cancellation_and_awaited_dispatch_are_not_reported()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public sealed class Handler : IQueryHandler<Read, int>
            {
                private readonly ISender sender;
                public Handler(ISender sender) => this.sender = sender;
                public async ValueTask<int> Handle(Read request, CancellationToken cancellationToken) =>
                    await sender.QueryAsync(request, cancellationToken);
            }
            public static class Calls
            {
                public static async Task<int> Run(ISender sender, Read read)
                {
                    return await sender.QueryAsync(read);
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id is "FLUX005" or "FLUX008");
    }

    [Fact]
    public async Task Explicit_default_cancellation_is_reported_as_not_forwarded()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public sealed record Other : IQuery<int>;
            public sealed class Handler : IQueryHandler<Read, int>
            {
                private readonly ISender sender;
                public Handler(ISender sender) => this.sender = sender;
                public async ValueTask<int> Handle(Read request, CancellationToken cancellationToken) =>
                    await sender.QueryAsync(new Other(), CancellationToken.None);
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FLUX005");
    }

    [Fact]
    public async Task Singleton_lifetime_without_a_locally_proven_scoped_dependency_is_not_reported()
    {
        const string source = """
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.Extensions.DependencyInjection;
            using Sunmeat.Flux;
            using Sunmeat.Flux.DependencyInjection;
            public sealed record Read : IQuery<int>;
            public sealed class ExternalDependency { }
            public sealed class Handler : IQueryHandler<Read, int>
            {
                public Handler(ExternalDependency dependency) { }
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(1);
            }
            public static class Setup
            {
                public static IServiceCollection Configure(IServiceCollection services)
                {
                    services.AddFlux(options => options.RegisterHandler<Read, int, Handler>(ServiceLifetime.Singleton));
                    return services;
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "FLUX009");
    }

    [Theory]
    [InlineData("FLUX005", "cancellationToken: cancellationToken")]
    [InlineData("FLUX008", "await flux.QueryAsync")]
    public async Task Code_fix_applies_only_the_safe_local_rewrite(string diagnosticId, string expectedText)
    {
        var source = diagnosticId == "FLUX005" ? CancellationSource : UnobservedSource;
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("CodeFix", LanguageNames.CSharp)
            .WithParseOptions(new CSharpParseOptions(LanguageVersion.CSharp12))
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(GetReferences());
        var document = project.AddDocument("Source.cs", SourceText.From(source));
        var diagnostics = await AnalyzeAsync(source);
        var diagnostic = Assert.Single(diagnostics.Where(item => item.Id == diagnosticId));
        var actions = new List<CodeAction>();
        var context = new CodeFixContext(
            document,
            diagnostic,
            (action, _) => actions.Add(action),
            CancellationToken.None);

        await new FluxDispatchCodeFixProvider().RegisterCodeFixesAsync(context);

        var actionToApply = Assert.Single(actions);
        var operations = await actionToApply.GetOperationsAsync(CancellationToken.None);
        var changedSolution = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution;
        var changedDocument = changedSolution.GetDocument(document.Id)!;
        var changedText = (await changedDocument.GetTextAsync()).ToString();
        Assert.Contains(expectedText, changedText, StringComparison.Ordinal);
    }

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source)
    {
        var compilation = CreateCompilation(source);
        var analyzer = new FluxDiagnosticsAnalyzer();
        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(analyzer))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static CSharpCompilation CreateCompilation(string source) =>
        CSharpCompilation.Create(
            "FluxAnalyzerTest",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            GetReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));

    private static ImmutableArray<MetadataReference> GetReferences()
    {
        var trustedAssemblies = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;
        return trustedAssemblies.Split(System.IO.Path.PathSeparator)
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(IFlux).Assembly.Location))
            .Append(MetadataReference.CreateFromFile(typeof(FluxOptions).Assembly.Location))
            .ToImmutableArray();
    }

    private static string GetSample(string id) => id switch
    {
        "FLUX001" => """
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public static class Registrations
            {
                public static IFlux Build() => Flux.Create()
                    .HandleSync<Read, int>(_ => 1)
                    .HandleSync<Read, int>(_ => 2)
                    .Build();
            }
            """,
        "FLUX002" => """
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Registered : IQuery<int>;
            public sealed record Missing : IQuery<int>;
            public static class Calls
            {
                public static async Task<int> Run()
                {
                    var flux = Flux.Create().HandleSync<Registered, int>(_ => 1).Build();
                    return await flux.QueryAsync(new Missing());
                }
            }
            """,
        "FLUX003" => """
            using System.Threading;
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public abstract class AbstractHandler : IRequestHandler<Read, int>
            {
                public abstract ValueTask<int> Handle(Read request, CancellationToken cancellationToken);
            }
            public static class Registrations
            {
                public static IFlux Build() => Flux.Create().Register<Read, int, AbstractHandler>().Build();
            }
            """,
        "FLUX004" => """
            using Sunmeat.Flux;
            public sealed record Invalid : IQuery<int>, IQuery<string>;
            """,
        "FLUX005" => CancellationSource,
        "FLUX006" => """
            using System.Threading;
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public sealed class GenericHandler<T> : IRequestHandler<Read, int>
            {
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(1);
            }
            public static class Registrations
            {
                public static IFlux Build<T>() => Flux.Create().Register<Read, int, GenericHandler<T>>().Build();
            }
            """,
        "FLUX007" => """
            using Sunmeat.Flux;
            namespace Sunmeat.Flux
            {
                public static class FluxGeneratedHandlerRegistrations
                {
                    public static FluxBuilder AddGeneratedHandlers(this FluxBuilder builder) => builder;
                }
            }
            public static class Registrations
            {
                public static IFlux Build() => Flux.Create().AddGeneratedHandlers().AddGeneratedHandlers().Build();
            }
            """,
        "FLUX008" => UnobservedSource,
        "FLUX009" => """
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.Extensions.DependencyInjection;
            using Sunmeat.Flux;
            using Sunmeat.Flux.DependencyInjection;
            public sealed record Read : IQuery<int>;
            public sealed class ScopedDependency { }
            public sealed class Handler : IQueryHandler<Read, int>
            {
                public Handler(ScopedDependency dependency) { }
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(1);
            }
            public static class Setup
            {
                public static IServiceCollection Configure(IServiceCollection services)
                {
                    services.AddScoped<ScopedDependency>();
                    services.AddFlux(options => options.RegisterHandler<Read, int, Handler>(ServiceLifetime.Singleton));
                    return services;
                }
            }
            """,
        "FLUX010" => """
            using System.Threading;
            using System.Threading.Tasks;
            using Sunmeat.Flux;
            public sealed record Read : IQuery<int>;
            public sealed class Handler : IQueryHandler<Read, int>
            {
                private readonly ISender sender;
                public Handler(ISender sender) => this.sender = sender;
                public async ValueTask<int> Handle(Read request, CancellationToken cancellationToken) =>
                    await sender.QueryAsync(request, cancellationToken);
            }
            """,
        _ => throw new System.ArgumentOutOfRangeException(nameof(id))
    };

    private const string CancellationSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Sunmeat.Flux;
        public sealed record Read : IQuery<int>;
        public sealed record Other : IQuery<int>;
        public sealed class Handler : IQueryHandler<Read, int>
        {
            private readonly ISender sender;
            public Handler(ISender sender) => this.sender = sender;
            public async ValueTask<int> Handle(Read request, CancellationToken cancellationToken) =>
                await sender.QueryAsync(new Other());
        }
        """;

    private const string UnobservedSource = """
        using System.Threading.Tasks;
        using Sunmeat.Flux;
        public sealed record Read : IQuery<int>;
        public static class Calls
        {
            public static async Task Run(IFlux flux)
            {
                flux.QueryAsync(new Read());
                await Task.Yield();
            }
        }
        """;
}
