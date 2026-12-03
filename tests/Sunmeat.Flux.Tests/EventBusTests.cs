using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Sunmeat.Flux.Tests;

public sealed class EventBusTests
{
    [Fact]
    public async Task Subscribe_InvokesHandlersInRegistrationOrder()
    {
        var order = new List<int>();
        var bus = Flux.Create().Build() as IEventBus;
        Assert.NotNull(bus);
        bus.SubscribeSync<PublishedEvent>(_ => order.Add(1));
        bus.Subscribe<PublishedEvent>((_, _) =>
        {
            order.Add(2);
            return ValueTask.CompletedTask;
        });
        bus.SubscribeSync<PublishedEvent>(_ => order.Add(3));

        var report = await bus.PublishAsync(new PublishedEvent());

        Assert.Equal(new[] { 1, 2, 3 }, order);
        Assert.Equal(
            new[] { PublicationStatus.Succeeded, PublicationStatus.Succeeded, PublicationStatus.Succeeded },
            report.Results.Select(result => result.Status));
        Assert.True(report.Succeeded);
    }

    [Fact]
    public async Task PublishAsync_UsesExactRuntimeTypeRouting()
    {
        var baseCalls = 0;
        var derivedCalls = 0;
        var bus = (IEventBus)Flux.Create().Build();
        bus.SubscribeSync<BaseEvent>(_ => baseCalls++);
        bus.SubscribeSync<DerivedEvent>(_ => derivedCalls++);

        await bus.PublishAsync(new DerivedEvent());

        Assert.Equal(0, baseCalls);
        Assert.Equal(1, derivedCalls);
    }

    [Fact]
    public async Task PublishAsync_DefaultFailFastMarksRemainingSubscribersSkipped()
    {
        var thirdCalled = false;
        var failure = new InvalidOperationException("subscriber failed");
        var flux = Flux.Create()
            .SubscribeSync<PublishedEvent>(_ => throw failure)
            .SubscribeSync<PublishedEvent>(_ => thirdCalled = true)
            .Build();

        var report = await flux.PublishAsync(new PublishedEvent());

        Assert.False(thirdCalled);
        Assert.Equal(
            new[] { PublicationStatus.Failed, PublicationStatus.Skipped },
            report.Results.Select(result => result.Status));
        Assert.NotNull(report.AggregateException);
        Assert.Same(failure, Assert.Single(report.AggregateException.InnerExceptions));
        Assert.Same(failure, report.Results[0].Exception);
        Assert.Throws<AggregateException>(report.ThrowIfFailed);
    }

    [Fact]
    public async Task PublishAsync_ContinueOnErrorAggregatesFailuresAndContinues()
    {
        var calls = 0;
        var firstFailure = new InvalidOperationException("first");
        var thirdFailure = new ArgumentException("third");
        var flux = Flux.Create(new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.SequentialContinueOnError
            })
            .Subscribe<PublishedEvent>((_, _) => ValueTask.FromException(firstFailure))
            .SubscribeSync<PublishedEvent>(_ => calls++)
            .SubscribeSync<PublishedEvent>(_ => throw thirdFailure)
            .Build();

        var report = await flux.PublishAsync(new PublishedEvent());

        Assert.Equal(1, calls);
        Assert.Equal(
            new[]
            {
                PublicationStatus.Failed,
                PublicationStatus.Succeeded,
                PublicationStatus.Failed
            },
            report.Results.Select(result => result.Status));
        Assert.Collection(
            report.AggregateException!.InnerExceptions,
            exception => Assert.Same(firstFailure, exception),
            exception => Assert.Same(thirdFailure, exception));
    }

    [Fact]
    public async Task PublishAsync_BoundedParallelLimitsActiveHandlersAndKeepsReportOrder()
    {
        var active = 0;
        var maximumActive = 0;
        var completionOrder = new ConcurrentQueue<int>();
        var bus = Flux.Create(new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.BoundedParallel,
                MaxDegreeOfParallelism = 3
            })
            .Build() as IEventBus;
        Assert.NotNull(bus);

        for (var index = 0; index < 12; index++)
        {
            var captured = index;
            bus.Subscribe<PublishedEvent>(async (_, _) =>
            {
                var current = Interlocked.Increment(ref active);
                UpdateMaximum(ref maximumActive, current);
                await Task.Delay(10);
                completionOrder.Enqueue(captured);
                Interlocked.Decrement(ref active);
            });
        }

        var report = await bus.PublishAsync(new PublishedEvent());

        Assert.InRange(maximumActive, 2, 3);
        Assert.Equal(12, completionOrder.Count);
        Assert.Equal(Enumerable.Range(0, 12), report.Results.Select(result => result.RegistrationIndex));
        Assert.All(report.Results, result => Assert.Equal(PublicationStatus.Succeeded, result.Status));
    }

    [Fact]
    public async Task PublishAsync_BoundedParallelRunsSynchronousHandlersConcurrently()
    {
        using var bothStarted = new CountdownEvent(2);
        using var release = new ManualResetEventSlim();
        var active = 0;
        var maximumActive = 0;
        var bus = Flux.Create(new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.BoundedParallel,
                MaxDegreeOfParallelism = 2
            })
            .SubscribeSync<PublishedEvent>(_ => BlockUntilBothWorkersStart())
            .SubscribeSync<PublishedEvent>(_ => BlockUntilBothWorkersStart())
            .Build();

        void BlockUntilBothWorkersStart()
        {
            var current = Interlocked.Increment(ref active);
            UpdateMaximum(ref maximumActive, current);
            bothStarted.Signal();
            try
            {
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                {
                    throw new TimeoutException("Parallel event workers did not overlap.");
                }
            }
            finally
            {
                Interlocked.Decrement(ref active);
            }
        }

        var publish = bus.PublishAsync(new PublishedEvent()).AsTask();
        var overlapped = await Task.Run(() => bothStarted.Wait(TimeSpan.FromSeconds(5)));
        release.Set();
        var report = await publish;

        Assert.True(overlapped);
        Assert.Equal(2, maximumActive);
        Assert.True(report.Succeeded);
    }

    [Fact]
    public async Task PublishAsync_ParallelPublicationReportsEveryFailure()
    {
        var first = new InvalidOperationException("first");
        var second = new ArgumentException("second");
        var bus = Flux.Create(new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.BoundedParallel,
                MaxDegreeOfParallelism = 2
            })
            .SubscribeSync<PublishedEvent>(_ => throw first)
            .SubscribeSync<PublishedEvent>(_ => throw second)
            .Build();

        var report = await bus.PublishAsync(new PublishedEvent());

        Assert.Equal(2, report.AggregateException!.InnerExceptions.Count);
        Assert.Equal(new Exception[] { first, second }, report.AggregateException.InnerExceptions);
        Assert.All(report.Results, result => Assert.Equal(PublicationStatus.Failed, result.Status));
    }

    [Fact]
    public async Task PublishAsync_PreCanceledPublicationMarksEverySubscriberCanceled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var calls = 0;
        var bus = (IEventBus)Flux.Create().Build();
        bus.SubscribeSync<PublishedEvent>(_ => calls++);
        bus.SubscribeSync<PublishedEvent>(_ => calls++);

        var report = await bus.PublishAsync(new PublishedEvent(), source.Token);

        Assert.Equal(0, calls);
        Assert.True(report.CancellationRequested);
        Assert.All(report.Results, result => Assert.Equal(PublicationStatus.Canceled, result.Status));
        Assert.Throws<OperationCanceledException>(report.ThrowIfFailed);
    }

    [Fact]
    public async Task PublishAsync_CancellationStopsSequentialPublication()
    {
        using var source = new CancellationTokenSource();
        var thirdCalled = false;
        var bus = Flux.Create(new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.SequentialContinueOnError
            })
            .Subscribe<PublishedEvent>((_, _) =>
            {
                source.Cancel();
                return ValueTask.CompletedTask;
            })
            .SubscribeSync<PublishedEvent>(_ => thirdCalled = true)
            .Build();

        var report = await bus.PublishAsync(new PublishedEvent(), source.Token);

        Assert.False(thirdCalled);
        Assert.Equal(PublicationStatus.Succeeded, report.Results[0].Status);
        Assert.Equal(PublicationStatus.Canceled, report.Results[1].Status);
        Assert.True(report.CancellationRequested);
    }

    [Fact]
    public async Task PublishAsync_AwaitsInFlightSequentialHandlerAfterCancellation()
    {
        using var source = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bus = Flux.Create()
            .Subscribe<PublishedEvent>(async (_, _) =>
            {
                started.TrySetResult();
                await finish.Task;
            })
            .SubscribeSync<PublishedEvent>(_ => { })
            .Build();

        var publish = bus.PublishAsync(new PublishedEvent(), source.Token).AsTask();
        await started.Task;
        source.Cancel();

        Assert.False(publish.IsCompleted);
        finish.SetResult();

        var report = await publish;

        Assert.Equal(PublicationStatus.Succeeded, report.Results[0].Status);
        Assert.Equal(PublicationStatus.Canceled, report.Results[1].Status);
    }

    [Fact]
    public async Task PublishAsync_AwaitsInFlightParallelHandlersBeforeReturningCanceledReport()
    {
        using var source = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bus = Flux.Create(new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.BoundedParallel,
                MaxDegreeOfParallelism = 1
            })
            .Subscribe<PublishedEvent>(async (_, _) =>
            {
                started.TrySetResult();
                await finish.Task;
            })
            .SubscribeSync<PublishedEvent>(_ => { })
            .Build();

        var publish = bus.PublishAsync(new PublishedEvent(), source.Token).AsTask();
        await started.Task;
        source.Cancel();
        finish.SetResult();

        var report = await publish;

        Assert.Equal(PublicationStatus.Succeeded, report.Results[0].Status);
        Assert.Equal(PublicationStatus.Canceled, report.Results[1].Status);
        Assert.True(report.CancellationRequested);
    }

    [Fact]
    public async Task PublishAsync_AllowsConcurrentPublications()
    {
        var calls = 0;
        var bus = (IEventBus)Flux.Create().Build();
        bus.Subscribe<PublishedEvent>(async (_, _) =>
        {
            await Task.Yield();
            Interlocked.Increment(ref calls);
        });

        var publications = Enumerable.Range(0, 100)
            .Select(_ => bus.PublishAsync(new PublishedEvent()).AsTask());
        var reports = await Task.WhenAll(publications);

        Assert.Equal(100, calls);
        Assert.All(reports, report => Assert.Single(report.Results));
        Assert.All(reports, report => Assert.True(report.Succeeded));
    }

    [Fact]
    public async Task Subscribe_ReturnsDisposableExactTypeSubscription()
    {
        var calls = 0;
        var bus = (IEventBus)Flux.Create().Build();
        var subscription = bus.SubscribeSync<PublishedEvent>(_ => calls++);

        await bus.PublishAsync(new PublishedEvent());
        subscription.Dispose();
        await bus.PublishAsync(new PublishedEvent());

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Subscribe_AcceptsTypedEventHandlerInstance()
    {
        var handler = new CountingEventHandler();
        var bus = (IEventBus)Flux.Create().Build();
        bus.Subscribe(handler);

        await bus.PublishAsync(new PublishedEvent());

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task PublishAsync_StructEventRemainsTyped()
    {
        var observed = 0;
        var bus = (IEventBus)Flux.Create().Build();
        bus.SubscribeSync<StructEvent>(@event => observed = @event.Value);

        var report = await bus.PublishAsync(new StructEvent(17));

        Assert.Equal(17, observed);
        Assert.True(report.Succeeded);
    }

    [Fact]
    public void Create_RejectsInvalidParallelism()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Flux.Create(new EventPublicationOptions { MaxDegreeOfParallelism = 0 }));
    }

    private static void UpdateMaximum(ref int maximum, int value)
    {
        var current = Volatile.Read(ref maximum);
        while (value > current)
        {
            var observed = Interlocked.CompareExchange(ref maximum, value, current);
            if (observed == current)
            {
                return;
            }

            current = observed;
        }
    }

    private sealed record PublishedEvent : IEvent;

    private class BaseEvent : IEvent;

    private sealed class DerivedEvent : BaseEvent;

    private readonly record struct StructEvent(int Value) : IEvent;

    private sealed class CountingEventHandler : IEventHandler<PublishedEvent>
    {
        public int Calls { get; private set; }

        public ValueTask Handle(PublishedEvent notification, CancellationToken cancellationToken)
        {
            Calls++;
            return ValueTask.CompletedTask;
        }
    }
}
