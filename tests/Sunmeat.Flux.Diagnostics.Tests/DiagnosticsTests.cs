using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Flux;
using Sunmeat.Flux.DependencyInjection;
using Sunmeat.Flux.Diagnostics;
using Xunit;

namespace Sunmeat.Flux.Diagnostics.Tests;

public sealed class DiagnosticsTests
{
    [Fact]
    public async Task Describe_ReportsActualRegistryAndDoesNotInvokeHandlers()
    {
        var handlerCalls = 0;
        var flux = Flux.Create()
            .Use(new GlobalBehavior())
            .Use<ArchitectureQuery, int>(new QueryBehavior())
            .UseStream(new GlobalStreamBehavior())
            .HandleSync<ArchitectureQuery, int>(_ =>
            {
                handlerCalls++;
                return 42;
            })
            .HandleSync<ArchitectureCommand>(_ => handlerCalls++)
            .HandleStream<ArchitectureStream, int>((_, _) => StreamItems())
            .RegisterEvent<ArchitectureEvent, ArchitectureEventHandler>()
            .Build();

        var description = flux.Describe();

        Assert.Equal(0, handlerCalls);
        Assert.Contains(description.Nodes, node =>
            node.Kind == FluxArchitectureNodeKind.Message
            && node.Name == typeof(ArchitectureQuery).FullName
            && node.MessageKind == "query");
        var behaviorNodes = description.Nodes
            .Where(node => node.Kind == FluxArchitectureNodeKind.Behavior
                && node.Id.Contains("message:query:", StringComparison.Ordinal))
            .OrderBy(node => node.Order)
            .ToArray();
        Assert.Equal(new[]
        {
            typeof(GlobalBehavior).FullName,
            typeof(QueryBehavior).FullName
        }, behaviorNodes.Select(node => node.Name));
        Assert.False(behaviorNodes[0].IsInferred);
        Assert.False(behaviorNodes[1].IsInferred);
        Assert.Contains(description.Edges, edge =>
            edge.To == behaviorNodes[0].Id && edge.IsInferred);
        Assert.Contains(description.Nodes, node =>
            node.Kind == FluxArchitectureNodeKind.Message
            && node.Name == typeof(ArchitectureCommand).FullName
            && node.MessageKind == "command");
        Assert.Contains(description.Nodes, node =>
            node.Kind == FluxArchitectureNodeKind.Message
            && node.Name == typeof(ArchitectureStream).FullName
            && node.DispatchMode == "stream");
        Assert.Contains(description.Edges, edge =>
            edge.IsInferred
            && edge.To.StartsWith(
                $"behavior:message:stream:{typeof(ArchitectureStream).FullName}",
                StringComparison.Ordinal));
        Assert.Contains(description.Nodes, node =>
            node.Kind == FluxArchitectureNodeKind.Subscriber
            && node.ImplementationType == typeof(ArchitectureEventHandler).FullName
            && node.Lifetime == "PerPublication");

        Assert.Equal(42, await flux.QueryAsync<int>(new ArchitectureQuery()));
        Assert.Equal(1, handlerCalls);
    }

    [Fact]
    public void Describe_ReflectsDynamicSubscriptionChanges()
    {
        var flux = Flux.Create().Build();
        var subscription = flux.Subscribe<ArchitectureEvent>((_, _) => ValueTask.CompletedTask);
        Assert.Single(flux.Describe().Nodes, node => node.Kind == FluxArchitectureNodeKind.Subscriber);

        subscription.Dispose();

        Assert.DoesNotContain(
            flux.Describe().Nodes,
            node => node.Kind == FluxArchitectureNodeKind.Subscriber);
    }

    [Fact]
    public async Task Describe_ReportsDependencyInjectionLifetimesAndDispatchModes()
    {
        var services = new ServiceCollection();
        services.AddFlux(options =>
        {
            options.RegisterHandler<ArchitectureQuery, int, ScopedArchitectureHandler>(
                ServiceLifetime.Scoped);
            options.RegisterBehavior<ArchitectureQuery, int, ScopedArchitectureBehavior>(
                ServiceLifetime.Transient);
            options.RegisterEventHandler<ArchitectureEvent, ScopedArchitectureEventHandler>(
                ServiceLifetime.Singleton);
        });

        await using var provider = services.BuildServiceProvider();
        var flux = provider.GetRequiredService<IFlux>();
        var description = flux.Describe();

        var handler = Assert.Single(
            description.Nodes,
            node => node.Kind == FluxArchitectureNodeKind.Handler);
        Assert.Equal(typeof(ScopedArchitectureHandler).FullName, handler.ImplementationType);
        Assert.Equal("scoped", handler.Lifetime);
        Assert.Equal("dependency-injection", handler.RegistrationMode);
        var behavior = Assert.Single(
            description.Nodes,
            node => node.Kind == FluxArchitectureNodeKind.Behavior
                && node.ImplementationType == typeof(ScopedArchitectureBehavior).FullName);
        Assert.Equal(typeof(ScopedArchitectureBehavior).FullName, behavior.ImplementationType);
        Assert.Equal("transient", behavior.Lifetime);
        var subscriber = Assert.Single(
            description.Nodes,
            node => node.Kind == FluxArchitectureNodeKind.Subscriber);
        Assert.Equal("singleton", subscriber.Lifetime);

        Assert.Equal(42, await flux.QueryAsync<int>(new ArchitectureQuery()));
    }

    [Fact]
    public void Exporters_AreDeterministicAndEscapeUntrustedDisplayNames()
    {
        var description = FluxArchitectureDescription.Create(
            [
                new FluxArchitectureNode(
                    "a",
                    "Query\";click evil()|<script>",
                    FluxArchitectureNodeKind.Message,
                    MessageKind: "query")
            ],
            []);

        var mermaid = description.ToMermaid();
        Assert.Equal(mermaid, description.ToMermaid());
        Assert.Contains("#quot;", mermaid);
        Assert.Contains("&#124;", mermaid);
        Assert.Contains("&lt;script&gt;", mermaid);
        Assert.DoesNotContain("Query\";", mermaid);

        var json = description.ToJson();
        Assert.Equal(json, description.ToJson());
        using var parsedJson = JsonDocument.Parse(json);
        Assert.Equal("Query\";click evil()|<script>",
            parsedJson.RootElement.GetProperty("Nodes")[0].GetProperty("Name").GetString());

        var markdown = description.ToMarkdown();
        Assert.Equal(markdown, description.ToMarkdown());
        Assert.Contains("Query\";click evil()\\|&lt;script&gt;", markdown);
    }

    [Fact]
    public async Task Runtime_InstrumentsRequestsStreamsAndFailedEventSubscribersWithoutPayloadTags()
    {
        var measurements = new Dictionary<string, long>(StringComparer.Ordinal);
        var observedTags = new List<string>();
        const string secretPayload = "do-not-export-this";
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, currentListener) =>
        {
            if (instrument.Meter.Name == FluxDiagnostics.MeterName)
            {
                currentListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            measurements[instrument.Name] = measurements.GetValueOrDefault(instrument.Name) + value;
            foreach (var tag in tags)
            {
                observedTags.Add(tag.Key);
            }
        });
        listener.SetMeasurementEventCallback<double>((instrument, _, tags, _) =>
        {
            measurements[instrument.Name] = measurements.GetValueOrDefault(instrument.Name) + 1;
            foreach (var tag in tags)
            {
                observedTags.Add(tag.Key);
            }
        });
        listener.Start();

        var activities = new List<Activity>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == FluxDiagnostics.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activities.Add
        };
        ActivitySource.AddActivityListener(activityListener);

        var flux = Flux.Create()
            .HandleSync<ArchitectureQuery, int>(_ => 1)
            .HandleSync<SensitiveQuery, int>(_ => 2)
            .Handle<FailedQuery, int>((_, _) => ValueTask.FromException<int>(
                new InvalidOperationException("expected")))
            .Handle<CancelledQuery, int>((_, _) => ValueTask.FromException<int>(
                new OperationCanceledException()))
            .HandleStream<ArchitectureStream, int>((_, _) => StreamItems())
            .HandleEvent<ArchitectureEvent>((_, _) => ValueTask.FromException(
                new InvalidOperationException("subscriber")))
            .Build();
        await flux.QueryAsync<int>(new ArchitectureQuery());
        await flux.QueryAsync<int>(new SensitiveQuery(secretPayload));
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await flux.QueryAsync<int>(new FailedQuery()));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await flux.QueryAsync<int>(new CancelledQuery()));
        await foreach (var _ in flux.StreamAsync(new ArchitectureStream()))
        {
        }

        var report = await flux.PublishAsync(new ArchitectureEvent());

        Assert.False(report.Succeeded);
        Assert.Equal(5, measurements["flux.requests"]);
        Assert.Equal(1, measurements["flux.request.errors"]);
        Assert.Equal(1, measurements["flux.request.cancellations"]);
        Assert.Equal(1, measurements["flux.event.publications"]);
        Assert.Equal(1, measurements["flux.event.subscriber.errors"]);
        Assert.True(measurements.ContainsKey("flux.request.duration"));
        Assert.All(observedTags, tag => Assert.DoesNotContain("payload", tag, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(activities.SelectMany(activity => activity.TagObjects),
            tag => tag.Key.Contains("payload", StringComparison.OrdinalIgnoreCase)
                || tag.Key.Contains("correlation", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            activities.SelectMany(activity => activity.TagObjects),
            tag => string.Equals(tag.Value?.ToString(), secretPayload, StringComparison.Ordinal));
    }

    private sealed record ArchitectureQuery : IQuery<int>;

    private sealed record ArchitectureCommand : ICommand;

    private sealed record SensitiveQuery(string Secret) : IQuery<int>;

    private sealed record FailedQuery : IQuery<int>;

    private sealed record CancelledQuery : IQuery<int>;

    private sealed record ArchitectureStream : IStreamRequest<int>;

    private sealed record ArchitectureEvent : IEvent;

    private sealed class GlobalBehavior : IFluxBehavior<ArchitectureQuery, int>
    {
        public ValueTask<int> Handle(
            ArchitectureQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken) => next(cancellationToken);
    }

    private sealed class QueryBehavior : IFluxBehavior<ArchitectureQuery, int>
    {
        public ValueTask<int> Handle(
            ArchitectureQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken) => next(cancellationToken);
    }

    private sealed class GlobalStreamBehavior : IFluxStreamBehavior<ArchitectureStream, int>
    {
        public IAsyncEnumerable<int> Handle(
            ArchitectureStream request,
            FluxContext context,
            FluxStreamNext<int> next,
            CancellationToken cancellationToken) => next(cancellationToken);
    }

    private sealed class ArchitectureEventHandler : IEventHandler<ArchitectureEvent>
    {
        public ValueTask Handle(ArchitectureEvent notification, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }

    private sealed class ScopedArchitectureHandler : IRequestHandler<ArchitectureQuery, int>
    {
        public ValueTask<int> Handle(ArchitectureQuery request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(42);
    }

    private sealed class ScopedArchitectureBehavior : IFluxBehavior<ArchitectureQuery, int>
    {
        public ValueTask<int> Handle(
            ArchitectureQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken) => next(cancellationToken);
    }

    private sealed class ScopedArchitectureEventHandler : IEventHandler<ArchitectureEvent>
    {
        public ValueTask Handle(ArchitectureEvent notification, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }

    private static async IAsyncEnumerable<int> StreamItems()
    {
        await Task.Yield();
        yield return 7;
    }
}
