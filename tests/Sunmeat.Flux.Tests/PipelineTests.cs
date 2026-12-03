using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Sunmeat.Flux.Tests;

public sealed class PipelineTests
{
    [Fact]
    public async Task StreamBehavior_RunsAroundLazyEnumerationInRegistrationOrder()
    {
        var calls = new List<string>();
        var flux = Flux.Create()
            .UseStream(new StreamTraceBehavior(calls, "global"))
            .UseStream<NumberStreamRequest, int>(new StreamTraceBehavior(calls, "message"))
            .HandleStream<NumberStreamRequest, int>((_, _) => GenerateStream(calls))
            .Build();
        var stream = flux.StreamAsync(new NumberStreamRequest());

        Assert.Empty(calls);
        var items = new List<int>();
        await foreach (var item in stream)
        {
            items.Add(item);
        }

        Assert.Equal(new[] { 1, 2 }, items);
        Assert.Equal(
            new[]
            {
                "global:before",
                "message:before",
                "handler",
                "message:after",
                "global:after"
            },
            calls);
    }

    [Fact]
    public async Task StreamBehavior_CanShortCircuitHandler()
    {
        var handlerCalled = false;
        var flux = Flux.Create()
            .UseStream<NumberStreamRequest, int>(new ShortStreamBehavior())
            .HandleStream<NumberStreamRequest, int>((_, _) =>
            {
                handlerCalled = true;
                return GenerateStream([]);
            })
            .Build();
        var items = new List<int>();

        await foreach (var item in flux.StreamAsync(new NumberStreamRequest()))
        {
            items.Add(item);
        }

        Assert.Equal(new[] { 0 }, items);
        Assert.False(handlerCalled);
    }

    [Fact]
    public async Task StreamAsync_TranslatesCooperativeTimeout()
    {
        var receivedToken = CancellationToken.None;
        var flux = Flux.Create()
            .WithTimeout(TimeSpan.FromMilliseconds(25))
            .HandleStream<NumberStreamRequest, int>((_, cancellationToken) =>
            {
                receivedToken = cancellationToken;
                return WaitForCancellation(cancellationToken);
            })
            .Build();

        var exception = await Assert.ThrowsAsync<FluxTimeoutException>(async () =>
        {
            await foreach (var _ in flux.StreamAsync(new NumberStreamRequest()))
            {
            }
        });

        Assert.Equal(typeof(NumberStreamRequest), exception.MessageType);
        Assert.True(receivedToken.CanBeCanceled);
    }

    [Fact]
    public async Task Use_ComposesGlobalAndPerMessageBehaviorsInRegistrationOrder()
    {
        var calls = new List<string>();
        var builder = Flux.Create()
            .Use(new GlobalTraceBehavior(calls))
            .Use(new SecondGlobalTraceBehavior(calls))
            .UseValidator<PipelineCommand, int>(new TraceValidator(calls, "validator-1"))
            .UseValidator<PipelineCommand, int>(new TraceValidator(calls, "validator-2"))
            .Use<PipelineCommand, int>(new MessageTraceBehavior(calls))
            .HandleSync<PipelineCommand, int>(command =>
            {
                calls.Add("handler");
                return command.Value;
            });
        var flux = builder.Build();

        Assert.Equal(1, await flux.SendAsync<int>(new PipelineCommand(1)));
        Assert.Equal(
            new[]
            {
                "global-1:before",
                "global-2:before",
                "validator-1",
                "validator-2",
                "message:before",
                "handler",
                "message:after",
                "global-2:after",
                "global-1:after"
            },
            calls);
    }

    [Fact]
    public async Task UseGenericBehaviorType_CachesPipelineAtBuild()
    {
        CountingBehavior.Constructions = 0;
        CountingBehavior.Calls = 0;
        var builder = Flux.Create()
            .Use<CountingBehavior>()
            .HandleSync<PipelineCommand, int>(command => command.Value);
        Assert.Equal(1, CountingBehavior.Constructions);

        var flux = builder.Build();

        Assert.Equal(4, await flux.SendAsync<int>(new PipelineCommand(4)));
        Assert.Equal(5, await flux.SendAsync<int>(new PipelineCommand(5)));
        Assert.Equal(1, CountingBehavior.Constructions);
        Assert.Equal(2, CountingBehavior.Calls);
    }

    [Fact]
    public async Task Behavior_CanShortCircuitHandler()
    {
        var handlerCalled = false;
        var flux = Flux.Create()
            .Use<PipelineCommand, int>(new ShortCircuitBehavior())
            .HandleSync<PipelineCommand, int>(_ =>
            {
                handlerCalled = true;
                return 1;
            })
            .Build();

        var result = await flux.SendAsync<int>(new PipelineCommand(99));

        Assert.Equal(0, result);
        Assert.False(handlerCalled);
    }

    [Fact]
    public async Task UseOpenGeneric_ClosesBehaviorAtBuildAndCachesIt()
    {
        OpenTraceBehavior<PipelineCommand, int>.Constructions = 0;
        OpenTraceBehavior<PipelineCommand, int>.Calls = 0;
        var flux = Flux.Create()
            .UseOpenGeneric(typeof(OpenTraceBehavior<,>))
            .HandleSync<PipelineCommand, int>(command => command.Value)
            .Build();

        Assert.Equal(1, OpenTraceBehavior<PipelineCommand, int>.Constructions);
        Assert.Equal(7, await flux.SendAsync<int>(new PipelineCommand(7)));
        Assert.Equal(8, await flux.SendAsync<int>(new PipelineCommand(8)));
        Assert.Equal(1, OpenTraceBehavior<PipelineCommand, int>.Constructions);
        Assert.Equal(2, OpenTraceBehavior<PipelineCommand, int>.Calls);
    }

    [Fact]
    public async Task UseValidator_ValidatesBeforeHandlerAndPropagatesFailure()
    {
        var handlerCalled = false;
        var flux = Flux.Create()
            .UseValidator<PipelineCommand, int>(new RejectNegativeValidator())
            .HandleSync<PipelineCommand, int>(_ =>
            {
                handlerCalled = true;
                return 1;
            })
            .Build();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await flux.SendAsync<int>(new PipelineCommand(-1)));

        Assert.Equal("negative value", exception.Message);
        Assert.False(handlerCalled);
    }

    [Fact]
    public async Task BehaviorReceivesImmutableRootContextAndExplicitCorrelation()
    {
        FluxContext? observed = null;
        var correlationId = Guid.NewGuid();
        var flux = Flux.Create()
            .Use<PipelineCommand, int>(new ContextCaptureBehavior(context => observed = context))
            .HandleSync<PipelineCommand, int>(command => command.Value)
            .Build();
        var supplied = FluxContext.Create(correlationId);

        await flux.SendAsync<int>(new PipelineCommand(1), context: supplied);

        Assert.Same(supplied, observed);
        Assert.Equal(supplied.MessageId, observed!.MessageId);
        Assert.Equal(correlationId, observed.CorrelationId);
        Assert.Null(observed.CausationId);
        Assert.Equal(0, observed.DispatchDepth);
        Assert.Equal(1, supplied.CreateChild().DispatchDepth);
        Assert.Equal(supplied.MessageId, supplied.CreateChild().CausationId);
    }

    [Fact]
    public async Task NestedDispatch_InheritsCorrelationAndCausationAcrossAsyncBehavior()
    {
        IFlux? flux = null;
        FluxContext? outerContext = null;
        FluxContext? innerContext = null;
        var builder = Flux.Create()
            .Use<OuterCommand, int>(new NestedDispatchBehavior(async (context, cancellationToken) =>
            {
                outerContext = context;
                await Task.Yield();
                return await flux!.QueryAsync<int>(new InnerQuery(context.MessageId), cancellationToken);
            }))
            .Use<InnerQuery, int>(new ContextCaptureBehavior(context => innerContext = context))
            .HandleSync<OuterCommand, int>(_ => 1)
            .HandleSync<InnerQuery, int>(_ => 42);
        flux = builder.Build();

        Assert.Equal(1, await flux.SendAsync<int>(new OuterCommand()));

        Assert.NotNull(outerContext);
        Assert.NotNull(innerContext);
        Assert.Equal(outerContext!.CorrelationId, innerContext!.CorrelationId);
        Assert.Equal(outerContext.MessageId, innerContext.CausationId);
        Assert.Equal(outerContext.DispatchDepth + 1, innerContext.DispatchDepth);
    }

    [Fact]
    public async Task NestedDispatch_EnforcesMaximumDepth()
    {
        IFlux? flux = null;
        var builder = Flux.Create()
            .WithMaxDispatchDepth(3)
            .Use<OuterCommand, int>(new NestedDispatchBehavior(async (_, cancellationToken) =>
                await flux!.SendAsync<int>(new OuterCommand(), cancellationToken)))
            .HandleSync<OuterCommand, int>(_ => 1);
        flux = builder.Build();

        var exception = await Assert.ThrowsAsync<FluxRecursionLimitException>(
            async () => await flux.SendAsync<int>(new OuterCommand()));

        Assert.Equal(3, exception.MaximumDepth);
        Assert.Equal(4, exception.ActualDepth);
    }

    [Fact]
    public async Task WithRetry_RetriesOnlyWhenExplicitlyEnabledAndPredicateAllows()
    {
        var attempts = 0;
        var flux = Flux.Create()
            .WithRetry(new FluxRetryOptions
            {
                MaxAttempts = 3,
                ShouldRetry = exception => exception is InvalidOperationException
            })
            .HandleSync<PipelineCommand, int>(_ =>
            {
                if (Interlocked.Increment(ref attempts) < 3)
                {
                    throw new InvalidOperationException("transient");
                }

                return 9;
            })
            .Build();

        Assert.Equal(9, await flux.SendAsync<int>(new PipelineCommand(1)));
        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task WithRetry_DoesNotRetryCancellation()
    {
        var attempts = 0;
        var flux = Flux.Create()
            .WithRetry(new FluxRetryOptions
            {
                MaxAttempts = 4,
                ShouldRetry = _ => true
            })
            .Handle<PipelineCommand, int>((_, _) =>
            {
                attempts++;
                return ValueTask.FromException<int>(new OperationCanceledException());
            })
            .Build();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await flux.SendAsync<int>(new PipelineCommand(1)));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task WithRetry_RunsTheEntirePipelineForEachAttempt()
    {
        var behaviorCalls = 0;
        var handlerCalls = 0;
        var flux = Flux.Create()
            .WithRetry(new FluxRetryOptions
            {
                MaxAttempts = 3,
                ShouldRetry = exception => exception is InvalidOperationException
            })
            .Use<PipelineCommand, int>(new CountingPipelineBehavior(() => behaviorCalls++))
            .HandleSync<PipelineCommand, int>(_ =>
            {
                if (Interlocked.Increment(ref handlerCalls) < 3)
                {
                    throw new InvalidOperationException("transient");
                }

                return 9;
            })
            .Build();

        Assert.Equal(9, await flux.SendAsync<int>(new PipelineCommand(1)));
        Assert.Equal(3, behaviorCalls);
        Assert.Equal(3, handlerCalls);
    }

    [Fact]
    public void WithRetry_RequiresExplicitPredicate()
    {
        Assert.Throws<ArgumentException>(() =>
            Flux.Create().WithRetry(new FluxRetryOptions { MaxAttempts = 2 }));
    }

    [Fact]
    public async Task WithTimeout_UsesCooperativeCancellationAndReportsTimeout()
    {
        var receivedToken = CancellationToken.None;
        var flux = Flux.Create()
            .WithTimeout(TimeSpan.FromMilliseconds(25))
            .Handle<PipelineCommand, int>(async (_, cancellationToken) =>
            {
                receivedToken = cancellationToken;
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return 1;
            })
            .Build();

        var exception = await Assert.ThrowsAsync<FluxTimeoutException>(
            async () => await flux.SendAsync<int>(new PipelineCommand(1)));

        Assert.Equal(typeof(PipelineCommand), exception.MessageType);
        Assert.Equal(TimeSpan.FromMilliseconds(25), exception.Timeout);
        Assert.True(receivedToken.CanBeCanceled);
    }

    [Fact]
    public async Task CallerCancellationIsNotTranslatedToTimeout()
    {
        using var source = new CancellationTokenSource();
        var flux = Flux.Create()
            .WithTimeout(TimeSpan.FromSeconds(10))
            .Handle<PipelineCommand, int>(async (_, cancellationToken) =>
            {
                source.Cancel();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return 1;
            })
            .Build();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await flux.SendAsync<int>(new PipelineCommand(1), source.Token));
    }

    [Fact]
    public async Task ParentCancellationPropagatesToNestedDispatch()
    {
        using var source = new CancellationTokenSource();
        IFlux? flux = null;
        var builder = Flux.Create()
            .Use<OuterCommand, int>(new NestedDispatchBehavior(async (_, _) =>
                await flux!.QueryAsync<int>(new InnerQuery(Guid.NewGuid()))))
            .Handle<InnerQuery, int>(async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return 1;
            })
            .HandleSync<OuterCommand, int>(_ => 0);
        flux = builder.Build();

        var dispatch = flux.SendAsync<int>(new OuterCommand(), source.Token).AsTask();
        await Task.Delay(25);
        source.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await dispatch);
    }

    [Fact]
    public async Task ParallelNestedDispatchesDoNotLeakContext()
    {
        IFlux? flux = null;
        var observed = new ConcurrentBag<(FluxContext Parent, FluxContext Child)>();
        var innerContexts = new ConcurrentDictionary<Guid, FluxContext>();
        var builder = Flux.Create()
            .Use<OuterCommand, int>(new NestedDispatchBehavior(async (parent, _) =>
            {
                await Task.Yield();
                var result = await flux!.QueryAsync<int>(new InnerQuery(parent.MessageId));
                observed.Add((parent, innerContexts[parent.MessageId]));
                return result;
            }))
            .Use<InnerQuery, int>(new InnerContextMap(innerContexts))
            .HandleSync<OuterCommand, int>(_ => 1)
            .HandleSync<InnerQuery, int>(_ => 2);
        flux = builder.Build();

        await Task.WhenAll(Enumerable.Range(0, 40)
            .Select(_ => flux.SendAsync<int>(new OuterCommand()).AsTask()));

        Assert.Equal(40, observed.Count);
        Assert.All(observed, pair =>
        {
            Assert.Equal(pair.Parent.CorrelationId, pair.Child.CorrelationId);
            Assert.Equal(pair.Parent.MessageId, pair.Child.CausationId);
            Assert.Equal(pair.Parent.DispatchDepth + 1, pair.Child.DispatchDepth);
        });
        Assert.Equal(40, observed.Select(pair => pair.Parent.CorrelationId).Distinct().Count());
    }

    [Fact]
    public async Task PipelineExceptionsPropagateWithoutBeingSwallowed()
    {
        var expected = new InvalidOperationException("behavior failed");
        var flux = Flux.Create()
            .Use<PipelineCommand, int>(new ThrowingBehavior(expected))
            .HandleSync<PipelineCommand, int>(_ => 1)
            .Build();

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await flux.SendAsync<int>(new PipelineCommand(1)));

        Assert.Same(expected, actual);
    }

    private sealed record PipelineCommand(int Value) : ICommand<int>;

    private sealed record OuterCommand : ICommand<int>;

    private sealed record InnerQuery(Guid ParentMessageId) : IQuery<int>;

    private sealed record NumberStreamRequest : IStreamRequest<int>;

    private sealed class StreamTraceBehavior(List<string> calls, string name) :
        IFluxStreamBehavior<NumberStreamRequest, int>
    {
        public IAsyncEnumerable<int> Handle(
            NumberStreamRequest request,
            FluxContext context,
            FluxStreamNext<int> next,
            CancellationToken cancellationToken) =>
            Trace(next, cancellationToken);

        private async IAsyncEnumerable<int> Trace(
            FluxStreamNext<int> next,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            calls.Add($"{name}:before");
            await foreach (var item in next(cancellationToken)
                .WithCancellation(cancellationToken)
                .ConfigureAwait(false))
            {
                yield return item;
            }

            calls.Add($"{name}:after");
        }
    }

    private sealed class ShortStreamBehavior : IFluxStreamBehavior<NumberStreamRequest, int>
    {
        public IAsyncEnumerable<int> Handle(
            NumberStreamRequest request,
            FluxContext context,
            FluxStreamNext<int> next,
            CancellationToken cancellationToken) =>
            YieldZero(cancellationToken);

        private static async IAsyncEnumerable<int> YieldZero(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return 0;
            await Task.CompletedTask;
        }
    }

    private static async IAsyncEnumerable<int> GenerateStream(
        List<string> calls,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        calls.Add("handler");
        yield return 1;
        await Task.Yield();
        cancellationToken.ThrowIfCancellationRequested();
        yield return 2;
    }

    private static async IAsyncEnumerable<int> WaitForCancellation(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return 1;
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private sealed class GlobalTraceBehavior(List<string> calls) : IFluxBehavior<PipelineCommand, int>
    {
        public async ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            calls.Add("global-1:before");
            var result = await next(cancellationToken);
            calls.Add("global-1:after");
            return result;
        }
    }

    private sealed class SecondGlobalTraceBehavior(List<string> calls) : IFluxBehavior<PipelineCommand, int>
    {
        public async ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            calls.Add("global-2:before");
            var result = await next(cancellationToken);
            calls.Add("global-2:after");
            return result;
        }
    }

    private sealed class MessageTraceBehavior(List<string> calls) : IFluxBehavior<PipelineCommand, int>
    {
        public async ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            calls.Add("message:before");
            var result = await next(cancellationToken);
            calls.Add("message:after");
            return result;
        }
    }

    private sealed class CountingBehavior : IFluxBehavior<PipelineCommand, int>
    {
        public static int Constructions { get; set; }

        public static int Calls { get; set; }

        public CountingBehavior()
        {
            Constructions++;
        }

        public ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            Calls++;
            return next(cancellationToken);
        }
    }

    private sealed class ShortCircuitBehavior : IFluxBehavior<PipelineCommand, int>
    {
        public ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken) =>
            new(0);
    }

    private sealed class OpenTraceBehavior<TMessage, TResult> : IFluxBehavior<TMessage, TResult>
    {
        public static int Constructions { get; set; }

        public static int Calls { get; set; }

        public OpenTraceBehavior()
        {
            Constructions++;
        }

        public ValueTask<TResult> Handle(
            TMessage message,
            FluxContext context,
            FluxNext<TResult> next,
            CancellationToken cancellationToken)
        {
            Calls++;
            return next(cancellationToken);
        }
    }

    private sealed class RejectNegativeValidator : IFluxValidator<PipelineCommand>
    {
        public ValueTask Validate(
            PipelineCommand message,
            FluxContext context,
            CancellationToken cancellationToken)
        {
            if (message.Value < 0)
            {
                throw new InvalidOperationException("negative value");
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class TraceValidator(List<string> calls, string name) : IFluxValidator<PipelineCommand>
    {
        public ValueTask Validate(
            PipelineCommand message,
            FluxContext context,
            CancellationToken cancellationToken)
        {
            calls.Add(name);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class CountingPipelineBehavior(Action count) : IFluxBehavior<PipelineCommand, int>
    {
        public ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            count();
            return next(cancellationToken);
        }
    }

    private sealed class ContextCaptureBehavior(Action<FluxContext> capture) :
        IFluxBehavior<PipelineCommand, int>,
        IFluxBehavior<InnerQuery, int>
    {
        public ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            capture(context);
            return next(cancellationToken);
        }

        ValueTask<int> IFluxBehavior<InnerQuery, int>.Handle(
            InnerQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            capture(context);
            return next(cancellationToken);
        }
    }

    private sealed class NestedDispatchBehavior(
        Func<FluxContext, CancellationToken, ValueTask<int>> dispatch) :
        IFluxBehavior<OuterCommand, int>
    {
        public async ValueTask<int> Handle(
            OuterCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            await dispatch(context, cancellationToken);
            return await next(cancellationToken);
        }
    }

    private sealed class InnerContextMap(ConcurrentDictionary<Guid, FluxContext> contexts) :
        IFluxBehavior<InnerQuery, int>
    {
        public ValueTask<int> Handle(
            InnerQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            contexts[message.ParentMessageId] = context;
            return next(cancellationToken);
        }
    }

    private sealed class ThrowingBehavior(Exception exception) : IFluxBehavior<PipelineCommand, int>
    {
        public ValueTask<int> Handle(
            PipelineCommand message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken) =>
            ValueTask.FromException<int>(exception);
    }
}
