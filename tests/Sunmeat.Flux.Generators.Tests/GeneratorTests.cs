using System.Reflection;
using System.Runtime.Loader;
using System.Collections.Immutable;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sunmeat.Flux.Generators;
using Xunit;

namespace Sunmeat.Flux.Generators.Tests;

public sealed class GeneratorTests
{
    [Fact]
    public async Task Generated_registrations_compile_and_dispatch_to_handlers()
    {
        var (output, generatorDiagnostics, hintName, _) = Generate(RuntimeSource);

        Assert.Equal("Sunmeat.Flux.GeneratedHandlers.g.cs", hintName);
        Assert.DoesNotContain(generatorDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        using var assemblyStream = new MemoryStream();
        var emitResult = output.Emit(assemblyStream);
        Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
        assemblyStream.Position = 0;
        var assembly = AssemblyLoadContext.Default.LoadFromStream(assemblyStream);
        var entryPoint = assembly.GetType("Sample.Entry", throwOnError: true)!
            .GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!;

        var execution = (Task<string>)entryPoint.Invoke(null, null)!;
        Assert.Equal("7:1:12:1:3", await execution);
    }

    [Fact]
    public void Generator_output_is_stable_for_duplicate_simple_type_names()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Threading;
            using System.Threading.Tasks;
            namespace First
            {
                public sealed record Notice : IEvent;
                public sealed class Handler : IEventHandler<Notice>
                {
                    public ValueTask Handle(Notice message, CancellationToken cancellationToken) => ValueTask.CompletedTask;
                }
            }
            namespace Second
            {
                public sealed record Notice : IEvent;
                public sealed class Handler : IEventHandler<Notice>
                {
                    public ValueTask Handle(Notice message, CancellationToken cancellationToken) => ValueTask.CompletedTask;
                }
            }
            """;

        var first = Generate(source);
        var second = Generate(source);

        Assert.Equal(first.HintName, second.HintName);
        Assert.Equal(first.GeneratedSource, second.GeneratedSource);
        Assert.Empty(first.Output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Duplicate_request_handlers_are_reported_at_compile_time()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Threading;
            using System.Threading.Tasks;
            namespace Sample;
            public sealed record Read : IQuery<int>;
            public sealed class FirstHandler : IQueryHandler<Read, int>
            {
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(1);
            }
            public sealed class SecondHandler : IQueryHandler<Read, int>
            {
                public ValueTask<int> Handle(Read request, CancellationToken cancellationToken) => new(2);
            }
            """;

        var (_, diagnostics, _, _) = Generate(source);

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FXG002");
    }

    [Fact]
    public void Duplicate_stream_handlers_are_reported_at_compile_time()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Collections.Generic;
            using System.Runtime.CompilerServices;
            using System.Threading;
            using System.Threading.Tasks;
            namespace Sample;
            public sealed record ReadStream : IStreamRequest<int>;
            public sealed class FirstHandler : IStreamRequestHandler<ReadStream, int>
            {
                public async IAsyncEnumerable<int> Handle(
                    ReadStream request,
                    [EnumeratorCancellation] CancellationToken cancellationToken)
                {
                    await Task.Yield();
                    yield break;
                }
            }
            public sealed class SecondHandler : IStreamRequestHandler<ReadStream, int>
            {
                public async IAsyncEnumerable<int> Handle(
                    ReadStream request,
                    [EnumeratorCancellation] CancellationToken cancellationToken)
                {
                    await Task.Yield();
                    yield break;
                }
            }
            """;

        var (_, diagnostics, _, _) = Generate(source);

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FXG002");
    }

    [Fact]
    public void Scalar_and_stream_handlers_for_the_same_message_are_independent()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            public sealed record ReadBoth : IQuery<int>, IStreamRequest<int>;
            public sealed class QueryHandler : IQueryHandler<ReadBoth, int>
            {
                public ValueTask<int> Handle(ReadBoth request, CancellationToken cancellationToken) => new(1);
            }
            public sealed class StreamHandler : IStreamRequestHandler<ReadBoth, int>
            {
                public async IAsyncEnumerable<int> Handle(ReadBoth request, CancellationToken cancellationToken)
                {
                    await Task.Yield();
                    yield return 2;
                }
            }
            """;

        var (output, diagnostics, _, _) = Generate(source);

        Assert.DoesNotContain(diagnostics, diagnostic => diagnostic.Id == "FXG002");
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Open_generic_handlers_receive_a_diagnostic_instead_of_invalid_generated_code()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Threading;
            using System.Threading.Tasks;
            namespace Sample;
            public sealed record Read<T>(T Value) : IQuery<T>;
            public sealed class GenericHandler<T> : IQueryHandler<Read<T>, T>
            {
                public ValueTask<T> Handle(Read<T> request, CancellationToken cancellationToken) => new(request.Value);
            }
            """;

        var (output, diagnostics, _, _) = Generate(source);

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FXG001");
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Handler_nested_in_generic_container_is_not_emitted_with_unbound_type_parameters()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Threading;
            using System.Threading.Tasks;
            namespace Sample;
            public sealed record Read<T>(T Value) : IQuery<T>;
            public class GenericContainer<T>
            {
                public sealed class Handler : IQueryHandler<Read<T>, T>
                {
                    public ValueTask<T> Handle(Read<T> request, CancellationToken cancellationToken) => new(request.Value);
                }
            }
            """;

        var (output, diagnostics, _, _) = Generate(source);

        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == "FXG001");
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Unchanged_handler_candidates_are_reused_by_incremental_steps()
    {
        const string source = """
            using Sunmeat.Flux;
            using System.Threading;
            using System.Threading.Tasks;
            public sealed record Notice : IEvent;
            public sealed class Handler : IEventHandler<Notice>
            {
                public ValueTask Handle(Notice message, CancellationToken cancellationToken) => ValueTask.CompletedTask;
            }
            """;
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
        var compilation = CreateCompilation(source, parseOptions);
        GeneratorDriver driver = CreateDriver(parseOptions, trackIncrementalGeneratorSteps: true);

        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out _);

        var candidateSteps = driver.GetRunResult().Results.Single().TrackedSteps["HandlerCandidates"];
        Assert.Contains(
            candidateSteps,
            step => step.Outputs.Any(output => output.Reason == IncrementalStepRunReason.Cached));
    }

    [Fact]
    public void Canceled_generator_execution_observes_cancellation()
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
        var compilation = CreateCompilation(RuntimeSource, parseOptions);
        GeneratorDriver driver = CreateDriver(parseOptions);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            driver.RunGeneratorsAndUpdateCompilation(
                compilation,
                out _,
                out _,
                cancellationToken: cancellation.Token));
    }

    private static (
        Compilation Output,
        ImmutableArray<Diagnostic> Diagnostics,
        string HintName,
        string GeneratedSource) Generate(string source)
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp12);
        var compilation = CreateCompilation(source, parseOptions);
        GeneratorDriver driver = CreateDriver(parseOptions);
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        var generatedSource = driver.GetRunResult().Results.Single().GeneratedSources.Single();
        return (output, diagnostics, generatedSource.HintName, generatedSource.SourceText.ToString());
    }

    private static CSharpCompilation CreateCompilation(string source, CSharpParseOptions parseOptions)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions);
        var references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
            ?.Split(Path.PathSeparator)
            .Select(static path => MetadataReference.CreateFromFile(path))
            .Append(MetadataReference.CreateFromFile(typeof(IFlux).Assembly.Location))
            .ToArray()
            ?? throw new InvalidOperationException("The runtime reference assemblies are not available.");

        return CSharpCompilation.Create(
            $"Generated_{Guid.NewGuid():N}",
            new[] { syntaxTree },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));
    }

    private static GeneratorDriver CreateDriver(
        CSharpParseOptions parseOptions,
        bool trackIncrementalGeneratorSteps = false) =>
        CSharpGeneratorDriver.Create(
            new[] { new FluxHandlerGenerator().AsSourceGenerator() },
            parseOptions: parseOptions,
            driverOptions: new GeneratorDriverOptions(
                IncrementalGeneratorOutputKind.None,
                trackIncrementalGeneratorSteps));

    private const string RuntimeSource = """
        using System;
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using Sunmeat.Flux;

        namespace Sample
        {
            public sealed record Read<T>(T Value) : IQuery<T>;
            public sealed record Save : ICommand;
            public sealed record Add(int Value) : ICommand<int>;
            public sealed record Changed : IEvent;
            public sealed record Numbers : IStreamRequest<int>;

            public static class State
            {
                public static int Saved;
                public static int Seen;
            }

            public static class HandlerContainer
            {
                public sealed class ReadHandler : IQueryHandler<Read<int>, int>
                {
                    public ValueTask<int> Handle(Read<int> request, CancellationToken cancellationToken) => new(request.Value);
                }

                public sealed class SaveHandler : ICommandHandler<Save>
                {
                    public ValueTask Handle(Save command, CancellationToken cancellationToken)
                    {
                        State.Saved++;
                        return ValueTask.CompletedTask;
                    }
                }

                public sealed class AddHandler : ICommandHandler<Add, int>
                {
                    public ValueTask<int> Handle(Add command, CancellationToken cancellationToken) => new(command.Value + 1);
                }

                public sealed class ChangedHandler : IEventHandler<Changed>
                {
                    public ValueTask Handle(Changed message, CancellationToken cancellationToken)
                    {
                        State.Seen++;
                        return ValueTask.CompletedTask;
                    }
                }

                public sealed class NumbersHandler : IStreamRequestHandler<Numbers, int>
                {
                    public async IAsyncEnumerable<int> Handle(
                        Numbers request,
                        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
                    {
                        yield return 1;
                        await Task.Yield();
                        yield return 2;
                    }
                }
            }

            public static class Entry
            {
                public static async Task<string> Run()
                {
                    var flux = Flux.Create().AddGeneratedHandlers().Build();
                    var read = await flux.QueryAsync(new Read<int>(7));
                    await flux.SendAsync(new Save());
                    var added = await flux.SendAsync<int>(new Add(11));
                    await flux.PublishAsync(new Changed());
                    var total = 0;
                    await foreach (var item in flux.StreamAsync(new Numbers()))
                    {
                        total += item;
                    }

                    return $"{read}:{State.Saved}:{added}:{State.Seen}:{total}";
                }
            }
        }
        """;
}
