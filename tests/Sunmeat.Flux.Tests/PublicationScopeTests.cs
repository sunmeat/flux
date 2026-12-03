using Sunmeat.Flux;
using Xunit;

namespace Sunmeat.Flux.Tests;

public class PublicationScopeTests
{
    [Theory]
    [InlineData(EventPublicationStrategy.SequentialFailFast)]
    [InlineData(EventPublicationStrategy.BoundedParallel)]
    public async Task RecursivePublicationStopsAtConfiguredDepth(EventPublicationStrategy strategy)
    {
        var flux = Flux.Create(new EventPublicationOptions { Strategy = strategy })
            .WithMaxDispatchDepth(2)
            .Build();
        var invocations = 0;
        using var subscription = flux.Subscribe<Outer>(async (message, _) =>
        {
            Interlocked.Increment(ref invocations);
            (await flux.PublishAsync(message)).ThrowIfFailed();
        });

        var report = await flux.PublishAsync(new Outer());
        Assert.Equal(3, invocations);
        Assert.IsType<FluxRecursionLimitException>(Assert.Single(report.AggregateException!.Flatten().InnerExceptions));
    }

    [Fact]
    public async Task NestedPublicationInheritsCancellationEvenWithoutSubscribers()
    {
        using var cancellation = new CancellationTokenSource();
        var flux = Flux.Create().Build();
        using var subscription = flux.Subscribe<Outer>(async (_, _) =>
        {
            cancellation.Cancel();
            var nested = await flux.PublishAsync(new Inner());
            Assert.True(nested.CancellationRequested);
            Assert.False(nested.Succeeded);
            Assert.Throws<OperationCanceledException>(nested.ThrowIfFailed);
        });

        var report = await flux.PublishAsync(new Outer(), cancellation.Token);
        Assert.True(report.CancellationRequested);
        Assert.False(report.Succeeded);
        Assert.Null(report.AggregateException);
        Assert.True((await flux.PublishAsync(new Inner())).Succeeded);
    }

    private sealed record Outer : IEvent;
    private sealed record Inner : IEvent;
}
