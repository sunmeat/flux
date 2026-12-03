using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Flux.DependencyInjection;
using Xunit;

namespace Sunmeat.Flux.DependencyInjection.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public async Task StreamHandlerScope_LivesUntilEnumerationIsDisposedAndIsFreshPerEnumeration()
    {
        StreamingResource.DisposalCount = 0;
        ScopedStreamingBehavior.ResourceIds.Clear();
        var services = new ServiceCollection();
        services.AddScoped<StreamingResource>();
        services.AddFlux(options =>
        {
            options.RegisterStreamBehavior<StreamingRequest, Guid, ScopedStreamingBehavior>();
            options.RegisterStreamHandler<StreamingRequest, Guid, ScopedStreamingHandler>();
        });

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        var sender = provider.GetRequiredService<ISender>();

        var firstId = Guid.Empty;
        await foreach (var id in sender.StreamAsync(new StreamingRequest()))
        {
            firstId = id;
            Assert.NotEqual(Guid.Empty, id);
            Assert.Equal(0, StreamingResource.DisposalCount);
            break;
        }

        Assert.Equal(firstId, Assert.Single(ScopedStreamingBehavior.ResourceIds));
        Assert.Equal(1, StreamingResource.DisposalCount);
        var secondPass = new List<Guid>();
        await foreach (var id in sender.StreamAsync(new StreamingRequest()))
        {
            secondPass.Add(id);
        }

        Assert.Equal(2, secondPass.Count);
        Assert.All(secondPass, id => Assert.Equal(secondPass[0], id));
        Assert.NotEqual(Guid.Empty, secondPass[0]);
        Assert.NotEqual(firstId, secondPass[0]);
        Assert.Equal(2, ScopedStreamingBehavior.ResourceIds.Count);
        Assert.Equal(2, StreamingResource.DisposalCount);
    }

    [Fact]
    public async Task AddFlux_ResolvesScopedHandlerAndDependenciesWithoutRootScopeCapture()
    {
        var observed = new ConcurrentBag<Guid>();
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options => options.RegisterHandler<ScopedQuery, Guid, ScopedQueryHandler>());

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        var sender = provider.GetRequiredService<ISender>();

        await Task.WhenAll(Enumerable.Range(0, 40).Select(async _ =>
        {
            var id = await sender.QueryAsync<Guid>(new ScopedQuery());
            observed.Add(id);
        }));

        Assert.Equal(40, observed.Count);
        Assert.Equal(40, observed.Distinct().Count());
        var flux = provider.GetRequiredService<IFlux>();
        Assert.Same(flux, provider.GetRequiredService<ISender>());
        Assert.Same(flux, provider.GetRequiredService<IPublisher>());
        Assert.Same(flux, provider.GetRequiredService<IEventBus>());
    }

    [Fact]
    public async Task RequestHandlerScope_DisposesAsyncAndSyncDependenciesAfterDispatch()
    {
        AsyncDisposalHandler.DisposalCount = 0;
        ScopedResource.SyncDisposalCount = 0;
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options => options.RegisterHandler<ScopedQuery, Guid, AsyncDisposalHandler>());

        await using (var provider = services.BuildServiceProvider())
        {
            var result = await provider.GetRequiredService<ISender>().QueryAsync<Guid>(new ScopedQuery());
            Assert.NotEqual(Guid.Empty, result);
            Assert.Equal(1, AsyncDisposalHandler.DisposalCount);
            Assert.Equal(1, ScopedResource.SyncDisposalCount);
        }
    }

    [Fact]
    public async Task HandlerLifetimes_AreHonoredByThePerDispatchScopes()
    {
        TransientHandler.ConstructionCount = 0;
        TransientHandler.DisposalCount = 0;
        SingletonHandler.ConstructionCount = 0;
        SingletonHandler.DisposalCount = 0;
        var services = new ServiceCollection();
        services.AddFlux(options =>
        {
            options.RegisterHandler<TransientQuery, int, TransientHandler>(ServiceLifetime.Transient);
            options.RegisterHandler<SingletonQuery, int, SingletonHandler>(ServiceLifetime.Singleton);
        });

        await using (var provider = services.BuildServiceProvider())
        {
            var sender = provider.GetRequiredService<ISender>();
            Assert.Equal(1, await sender.QueryAsync<int>(new TransientQuery()));
            Assert.Equal(2, await sender.QueryAsync<int>(new TransientQuery()));
            Assert.Equal(1, await sender.QueryAsync<int>(new SingletonQuery()));
            Assert.Equal(1, await sender.QueryAsync<int>(new SingletonQuery()));
            Assert.Equal(2, TransientHandler.ConstructionCount);
            Assert.Equal(2, TransientHandler.DisposalCount);
            Assert.Equal(1, SingletonHandler.ConstructionCount);
            Assert.Equal(0, SingletonHandler.DisposalCount);
        }

        Assert.Equal(1, SingletonHandler.DisposalCount);
    }

    [Fact]
    public void ScopeValidation_RejectsSingletonHandlerWithScopedDependency()
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options =>
            options.RegisterHandler<ScopedQuery, Guid, InvalidSingletonHandler>(ServiceLifetime.Singleton));

        var exception = Assert.Throws<AggregateException>(() =>
            services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateScopes = true,
                ValidateOnBuild = true
            }));

        Assert.Contains(exception.InnerExceptions, inner => inner is InvalidOperationException
            && inner.Message.Contains("Cannot consume scoped service", StringComparison.Ordinal));
    }

    [Fact]
    public async Task HandlerFactory_ReceivesDispatchScopeProvider()
    {
        FactoryScopedResource.ConstructionCount = 0;
        var seen = new ConcurrentBag<Guid>();
        var services = new ServiceCollection();
        services.AddScoped<FactoryScopedResource>();
        services.AddFlux(options => options.RegisterHandler<FactoryQuery, Guid>((provider) =>
        {
            var resource = provider.GetRequiredService<FactoryScopedResource>();
            seen.Add(resource.Id);
            return new FactoryQueryHandler(resource);
        }));

        await using var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var sender = root.GetRequiredService<ISender>();

        var results = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => sender.QueryAsync<Guid>(new FactoryQuery()).AsTask()));

        Assert.Equal(12, seen.Count);
        Assert.Equal(12, seen.Distinct().Count());
        Assert.Equal(seen.Order().ToArray(), results.Order().ToArray());
    }

    [Fact]
    public async Task CommandHandler_IsResolvedAndDisposedFromItsOwnScope()
    {
        CommandHandler.DisposalCount = 0;
        var services = new ServiceCollection();
        services.AddFlux(options => options.RegisterCommandHandler<WriteCommand, CommandHandler>());

        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<ISender>().SendAsync(new WriteCommand());

        Assert.Equal(1, CommandHandler.DisposalCount);
    }

    [Fact]
    public async Task EventHandlers_GetIndependentScopesAndSequentialPublicationByDefault()
    {
        EventMetrics.Reset();
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options =>
        {
            options.RegisterEventHandler<ScopedEvent, FirstScopedEventHandler>();
            options.RegisterEventHandler<ScopedEvent, SecondScopedEventHandler>();
        });

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });
        var publisher = provider.GetRequiredService<IPublisher>();

        var report = await publisher.PublishAsync(new ScopedEvent());

        Assert.True(report.Succeeded);
        Assert.Equal(new[] { "first", "second" }, EventMetrics.Order.ToArray());
        Assert.True(EventMetrics.SecondSawFirstCompleted);
        Assert.Equal(2, EventMetrics.ResourceIds.Distinct().Count());
        Assert.Equal(2, ScopedResource.SyncDisposalCount);
        Assert.Equal(EventPublicationStrategy.SequentialFailFast, new EventPublicationOptions().Strategy);
    }

    [Fact]
    public async Task BoundedParallelEventHandlers_UseAndDisposeSeparateScopes()
    {
        EventMetrics.Reset();
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options =>
        {
            options.EventPublicationOptions = new EventPublicationOptions
            {
                Strategy = EventPublicationStrategy.BoundedParallel,
                MaxDegreeOfParallelism = 2
            };
            options.RegisterEventHandler<ScopedEvent, ParallelScopedEventHandlerA>();
            options.RegisterEventHandler<ScopedEvent, ParallelScopedEventHandlerB>();
        });

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var report = await provider.GetRequiredService<IPublisher>().PublishAsync(new ScopedEvent());

        Assert.True(report.Succeeded);
        Assert.Equal(2, EventMetrics.ResourceIds.Distinct().Count());
        Assert.Equal(2, ScopedResource.SyncDisposalCount);
        Assert.Equal(2, EventMetrics.MaximumConcurrency);
    }

    [Fact]
    public async Task ScopedBehavior_IsResolvedAndDisposedForEachDispatch()
    {
        ScopedBehaviorImplementation.DisposalCount = 0;
        ScopedBehaviorImplementation.InvocationCount = 0;
        SecondScopedBehaviorImplementation.DisposalCount = 0;
        SecondScopedBehaviorImplementation.InvocationCount = 0;
        ScopedBehaviorImplementation.Order.Clear();
        ScopedBehaviorImplementation.ResourceIds.Clear();
        ScopedResource.SyncDisposalCount = 0;
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options =>
        {
            options.RegisterBehavior<ScopedQuery, Guid, ScopedBehaviorImplementation>();
            options.RegisterBehavior<ScopedQuery, Guid, SecondScopedBehaviorImplementation>();
            options.RegisterHandler<ScopedQuery, Guid, ImmediateScopedQueryHandler>();
        });

        await using var provider = services.BuildServiceProvider();
        var sender = provider.GetRequiredService<ISender>();

        var firstResult = await sender.QueryAsync<Guid>(new ScopedQuery());
        var secondResult = await sender.QueryAsync<Guid>(new ScopedQuery());

        Assert.Equal(2, ScopedBehaviorImplementation.InvocationCount);
        Assert.Equal(2, ScopedBehaviorImplementation.DisposalCount);
        Assert.Equal(2, SecondScopedBehaviorImplementation.InvocationCount);
        Assert.Equal(2, SecondScopedBehaviorImplementation.DisposalCount);
        Assert.NotEqual(firstResult, secondResult);
        Assert.Equal(2, ScopedResource.SyncDisposalCount);
        Assert.Equal(
            new[] { "first", "second", "first", "second" },
            ScopedBehaviorImplementation.Order.ToArray());
        Assert.Equal(
            new[] { firstResult, firstResult, secondResult, secondResult },
            ScopedBehaviorImplementation.ResourceIds.ToArray());
    }

    [Fact]
    public async Task AssemblyScanning_RegistersMatchingHandlersAndBehaviors()
    {
        var services = new ServiceCollection();
        services.AddFlux(options => options.Scan(
            type => type == typeof(ScannedQueryHandler) || type == typeof(ScannedBehavior),
            typeof(ScannedQueryHandler).Assembly));

        await using var provider = services.BuildServiceProvider();
        var result = await provider.GetRequiredService<ISender>().QueryAsync<int>(new ScannedQuery());

        Assert.Equal(24, result);
    }

    [Fact]
    public async Task AssemblyScanning_RegistersStreamingHandlers()
    {
        var services = new ServiceCollection();
        services.AddFlux(options => options.Scan(
            type => type == typeof(ScannedStreamingHandler),
            typeof(ScannedStreamingHandler).Assembly));

        await using var provider = services.BuildServiceProvider();
        var items = new List<int>();
        await foreach (var item in provider.GetRequiredService<ISender>()
            .StreamAsync(new ScannedStreamingRequest()))
        {
            items.Add(item);
        }

        Assert.Equal(new[] { 24 }, items);
    }

    [Fact]
    public async Task NestedDispatch_ResolvesHandlersInIndependentScopesAndInheritsContext()
    {
        NestedDispatchState.ParentContext = null;
        NestedDispatchState.ChildContext = null;
        NestedDispatchState.ParentResourceId = null;
        NestedDispatchState.ParentResourceIdAfterNestedCall = null;
        NestedDispatchState.ParentBehaviorResourceId = null;
        NestedDispatchState.ChildResourceId = null;
        NestedDispatchState.ChildBehaviorResourceId = null;
        var services = new ServiceCollection();
        services.AddScoped<ScopedResource>();
        services.AddFlux(options =>
        {
            options.RegisterHandler<ParentQuery, int, ParentHandler>();
            options.RegisterHandler<ChildQuery, int, ChildHandler>();
            options.RegisterBehavior<ParentQuery, int, ParentContextBehavior>();
            options.RegisterBehavior<ChildQuery, int, ChildContextBehavior>();
        });

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var result = await provider.GetRequiredService<ISender>().QueryAsync<int>(new ParentQuery());

        Assert.Equal(64, result);
        Assert.NotNull(NestedDispatchState.ParentContext);
        Assert.NotNull(NestedDispatchState.ChildContext);
        Assert.Equal(
            NestedDispatchState.ParentContext!.CorrelationId,
            NestedDispatchState.ChildContext!.CorrelationId);
        Assert.Equal(
            NestedDispatchState.ParentContext.MessageId,
            NestedDispatchState.ChildContext.CausationId);
        Assert.Equal(
            NestedDispatchState.ParentContext.DispatchDepth + 1,
            NestedDispatchState.ChildContext.DispatchDepth);
        Assert.Equal(NestedDispatchState.ParentResourceId, NestedDispatchState.ParentBehaviorResourceId);
        Assert.Equal(NestedDispatchState.ParentResourceId, NestedDispatchState.ParentResourceIdAfterNestedCall);
        Assert.Equal(NestedDispatchState.ChildResourceId, NestedDispatchState.ChildBehaviorResourceId);
        Assert.NotEqual(NestedDispatchState.ParentResourceId, NestedDispatchState.ChildResourceId);
    }

    [Fact]
    public async Task NestedDispatchAcrossFluxInstances_UsesTheMatchingContainerScope()
    {
        var foreignServices = new ServiceCollection();
        foreignServices.AddFlux(options =>
            options.RegisterHandler<ForeignQuery, int, ForeignQueryHandler>());
        await using var foreignProvider = foreignServices.BuildServiceProvider();
        var foreignSender = foreignProvider.GetRequiredService<ISender>();

        var primaryServices = new ServiceCollection();
        primaryServices.AddFlux(options =>
            options.RegisterHandler<ForeignParentQuery, int>(
                _ => new ForeignParentHandler(foreignSender)));
        await using var primaryProvider = primaryServices.BuildServiceProvider();

        var result = await primaryProvider.GetRequiredService<ISender>()
            .QueryAsync<int>(new ForeignParentQuery());

        Assert.Equal(106, result);
    }

    [Fact]
    public async Task OpenGenericBehavior_IsClosedForRegisteredMessageTypes()
    {
        OpenGenericBehavior<OpenBehaviorQuery, int>.InvocationCount = 0;
        OpenGenericBehavior<OpenBehaviorQuery, int>.Order.Clear();
        var services = new ServiceCollection();
        services.AddFlux(options =>
        {
            options.RegisterOpenGenericBehavior(typeof(OpenGenericBehavior<,>));
            options.RegisterBehavior<OpenBehaviorQuery, int, ClosedOpenBehavior>();
            options.RegisterHandler<OpenBehaviorQuery, int, OpenBehaviorQueryHandler>();
        });

        await using var provider = services.BuildServiceProvider();

        var result = await provider.GetRequiredService<ISender>().QueryAsync<int>(new OpenBehaviorQuery());

        Assert.Equal(83, result);
        Assert.Equal(1, OpenGenericBehavior<OpenBehaviorQuery, int>.InvocationCount);
        Assert.Equal(new[] { "open", "closed" }, OpenGenericBehavior<OpenBehaviorQuery, int>.Order.ToArray());
    }

    [Fact]
    public async Task OpenGenericBehavior_SkipsMessageTypesThatDoNotMeetItsConstraints()
    {
        ReferenceOnlyBehavior<OpenBehaviorQuery, int>.InvocationCount = 0;
        var services = new ServiceCollection();
        services.AddFlux(options =>
        {
            options.RegisterOpenGenericBehavior(typeof(ReferenceOnlyBehavior<,>));
            options.RegisterHandler<OpenBehaviorQuery, int, OpenBehaviorQueryHandler>();
            options.RegisterHandler<StructBehaviorQuery, int, StructBehaviorQueryHandler>();
        });

        await using var provider = services.BuildServiceProvider();
        var sender = provider.GetRequiredService<ISender>();

        Assert.Equal(83, await sender.QueryAsync<int>(new OpenBehaviorQuery()));
        Assert.Equal(106, await sender.QueryAsync<int>(new StructBehaviorQuery()));
        Assert.Equal(1, ReferenceOnlyBehavior<OpenBehaviorQuery, int>.InvocationCount);
    }

    private sealed record ScopedQuery : IQuery<Guid>;

    private sealed record StreamingRequest : IStreamRequest<Guid>;

    private sealed record ScannedStreamingRequest : IStreamRequest<int>;

    private sealed record WriteCommand : ICommand;

    private sealed record TransientQuery : IQuery<int>;

    private sealed record SingletonQuery : IQuery<int>;

    private sealed record FactoryQuery : IQuery<Guid>;

    private sealed record ParentQuery : IQuery<int>;

    private sealed record ChildQuery : IQuery<int>;

    private sealed record OpenBehaviorQuery : IQuery<int>;

    private sealed record ForeignParentQuery : IQuery<int>;

    private sealed record ForeignQuery : IQuery<int>;

    private readonly record struct StructBehaviorQuery : IQuery<int>;

    private sealed record ScopedEvent : IEvent;

    private sealed class ScopedResource : IDisposable
    {
        public static int SyncDisposalCount;

        public Guid Id { get; } = Guid.NewGuid();

        public void Dispose() => Interlocked.Increment(ref SyncDisposalCount);
    }

    private sealed class StreamingResource : IAsyncDisposable
    {
        public static int DisposalCount;

        public Guid Id { get; } = Guid.NewGuid();

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref DisposalCount);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ScopedStreamingHandler(StreamingResource resource) :
        IStreamRequestHandler<StreamingRequest, Guid>
    {
        public IAsyncEnumerable<Guid> Handle(
            StreamingRequest request,
            CancellationToken cancellationToken) =>
            Generate(resource.Id, cancellationToken);

        private static async IAsyncEnumerable<Guid> Generate(
            Guid id,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            yield return id;
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return id;
        }
    }

    private sealed class ScopedStreamingBehavior(StreamingResource resource) :
        IFluxStreamBehavior<StreamingRequest, Guid>
    {
        public static ConcurrentQueue<Guid> ResourceIds { get; } = new();

        public IAsyncEnumerable<Guid> Handle(
            StreamingRequest request,
            FluxContext context,
            FluxStreamNext<Guid> next,
            CancellationToken cancellationToken)
        {
            ResourceIds.Enqueue(resource.Id);
            return next(cancellationToken);
        }
    }

    private sealed class ScannedStreamingHandler : IStreamRequestHandler<ScannedStreamingRequest, int>
    {
        public IAsyncEnumerable<int> Handle(
            ScannedStreamingRequest request,
            CancellationToken cancellationToken) =>
            Generate(cancellationToken);

        private static async IAsyncEnumerable<int> Generate(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return 24;
        }
    }

    private sealed class FactoryScopedResource
    {
        public static int ConstructionCount;

        public FactoryScopedResource()
        {
            Interlocked.Increment(ref ConstructionCount);
        }

        public Guid Id { get; } = Guid.NewGuid();
    }

    private sealed class ScopedQueryHandler(ScopedResource resource) : IQueryHandler<ScopedQuery, Guid>
    {
        public async ValueTask<Guid> Handle(ScopedQuery query, CancellationToken cancellationToken)
        {
            await Task.Delay(1, cancellationToken);
            return resource.Id;
        }
    }

    private sealed class ImmediateScopedQueryHandler(ScopedResource resource) : IQueryHandler<ScopedQuery, Guid>
    {
        public ValueTask<Guid> Handle(ScopedQuery query, CancellationToken cancellationToken) =>
            new(resource.Id);
    }

    private sealed class AsyncDisposalHandler(ScopedResource resource) :
        IQueryHandler<ScopedQuery, Guid>,
        IAsyncDisposable
    {
        public static int DisposalCount;

        public async ValueTask<Guid> Handle(ScopedQuery query, CancellationToken cancellationToken)
        {
            await Task.Delay(1, cancellationToken);
            return resource.Id;
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref DisposalCount);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TransientHandler : IQueryHandler<TransientQuery, int>, IDisposable
    {
        public static int ConstructionCount;

        public static int DisposalCount;

        private readonly int _instance = Interlocked.Increment(ref ConstructionCount);

        public ValueTask<int> Handle(TransientQuery query, CancellationToken cancellationToken) =>
            new(_instance);

        public void Dispose() => Interlocked.Increment(ref DisposalCount);
    }

    private sealed class SingletonHandler : IQueryHandler<SingletonQuery, int>, IDisposable
    {
        public static int ConstructionCount;

        public static int DisposalCount;

        private readonly int _instance = Interlocked.Increment(ref ConstructionCount);

        public ValueTask<int> Handle(SingletonQuery query, CancellationToken cancellationToken) =>
            new(_instance);

        public void Dispose() => Interlocked.Increment(ref DisposalCount);
    }

    private sealed class InvalidSingletonHandler(ScopedResource resource) : IQueryHandler<ScopedQuery, Guid>
    {
        public ValueTask<Guid> Handle(ScopedQuery query, CancellationToken cancellationToken) =>
            new(resource.Id);
    }

    private sealed class FactoryQueryHandler(FactoryScopedResource resource) : IQueryHandler<FactoryQuery, Guid>
    {
        public ValueTask<Guid> Handle(FactoryQuery query, CancellationToken cancellationToken) =>
            new(resource.Id);
    }

    private sealed class CommandHandler : ICommandHandler<WriteCommand>, IDisposable
    {
        public static int DisposalCount;

        public ValueTask Handle(WriteCommand command, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public void Dispose() => Interlocked.Increment(ref DisposalCount);
    }

    private sealed class FirstScopedEventHandler(ScopedResource resource) : IEventHandler<ScopedEvent>
    {
        public async ValueTask Handle(ScopedEvent @event, CancellationToken cancellationToken)
        {
            EventMetrics.Order.Enqueue("first");
            EventMetrics.ResourceIds.Enqueue(resource.Id);
            await Task.Delay(20, cancellationToken);
            EventMetrics.FirstCompleted = true;
        }
    }

    private sealed class SecondScopedEventHandler(ScopedResource resource) : IEventHandler<ScopedEvent>
    {
        public ValueTask Handle(ScopedEvent @event, CancellationToken cancellationToken)
        {
            EventMetrics.Order.Enqueue("second");
            EventMetrics.ResourceIds.Enqueue(resource.Id);
            EventMetrics.SecondSawFirstCompleted = EventMetrics.FirstCompleted;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class ParallelScopedEventHandlerA(ScopedResource resource) : IEventHandler<ScopedEvent>
    {
        public async ValueTask Handle(ScopedEvent @event, CancellationToken cancellationToken)
        {
            await EventMetrics.EnterAsync(resource.Id, cancellationToken);
        }
    }

    private sealed class ParallelScopedEventHandlerB(ScopedResource resource) : IEventHandler<ScopedEvent>
    {
        public async ValueTask Handle(ScopedEvent @event, CancellationToken cancellationToken)
        {
            await EventMetrics.EnterAsync(resource.Id, cancellationToken);
        }
    }

    private sealed class ScopedBehaviorImplementation(ScopedResource resource) :
        IFluxBehavior<ScopedQuery, Guid>,
        IDisposable
    {
        public static int InvocationCount;

        public static int DisposalCount;

        public static ConcurrentQueue<string> Order { get; } = new();

        public static ConcurrentQueue<Guid> ResourceIds { get; } = new();

        public ValueTask<Guid> Handle(
            ScopedQuery message,
            FluxContext context,
            FluxNext<Guid> next,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref InvocationCount);
            Order.Enqueue("first");
            ResourceIds.Enqueue(resource.Id);
            return next(cancellationToken);
        }

        public void Dispose() => Interlocked.Increment(ref DisposalCount);
    }

    private sealed class SecondScopedBehaviorImplementation(ScopedResource resource) :
        IFluxBehavior<ScopedQuery, Guid>,
        IDisposable
    {
        public static int InvocationCount;

        public static int DisposalCount;

        public ValueTask<Guid> Handle(
            ScopedQuery message,
            FluxContext context,
            FluxNext<Guid> next,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref InvocationCount);
            ScopedBehaviorImplementation.Order.Enqueue("second");
            ScopedBehaviorImplementation.ResourceIds.Enqueue(resource.Id);
            return next(cancellationToken);
        }

        public void Dispose() => Interlocked.Increment(ref DisposalCount);
    }

    private sealed class ParentHandler(ISender sender, ScopedResource resource) : IQueryHandler<ParentQuery, int>
    {
        public async ValueTask<int> Handle(ParentQuery query, CancellationToken cancellationToken)
        {
            NestedDispatchState.ParentResourceId = resource.Id;
            var result = await sender.QueryAsync<int>(new ChildQuery(), cancellationToken);
            NestedDispatchState.ParentResourceIdAfterNestedCall = resource.Id;
            return result;
        }
    }

    private sealed class ChildHandler(ScopedResource resource) : IQueryHandler<ChildQuery, int>
    {
        public ValueTask<int> Handle(ChildQuery query, CancellationToken cancellationToken)
        {
            NestedDispatchState.ChildResourceId = resource.Id;
            return new(64);
        }

    }

    private sealed class ForeignParentHandler(ISender foreignSender) : IQueryHandler<ForeignParentQuery, int>
    {
        public async ValueTask<int> Handle(
            ForeignParentQuery query,
            CancellationToken cancellationToken) =>
            await foreignSender.QueryAsync<int>(new ForeignQuery(), cancellationToken);
    }

    private sealed class ForeignQueryHandler : IQueryHandler<ForeignQuery, int>
    {
        public ValueTask<int> Handle(ForeignQuery query, CancellationToken cancellationToken) => new(106);
    }

    private sealed class ParentContextBehavior(ScopedResource resource) : IFluxBehavior<ParentQuery, int>
    {
        public ValueTask<int> Handle(
            ParentQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            NestedDispatchState.ParentContext = context;
            NestedDispatchState.ParentBehaviorResourceId = resource.Id;
            return next(cancellationToken);
        }
    }

    private sealed class ChildContextBehavior(ScopedResource resource) : IFluxBehavior<ChildQuery, int>
    {
        public ValueTask<int> Handle(
            ChildQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            NestedDispatchState.ChildContext = context;
            NestedDispatchState.ChildBehaviorResourceId = resource.Id;
            return next(cancellationToken);
        }
    }

    private sealed class OpenBehaviorQueryHandler : IQueryHandler<OpenBehaviorQuery, int>
    {
        public ValueTask<int> Handle(OpenBehaviorQuery query, CancellationToken cancellationToken) => new(83);
    }

    private sealed class StructBehaviorQueryHandler : IQueryHandler<StructBehaviorQuery, int>
    {
        public ValueTask<int> Handle(StructBehaviorQuery query, CancellationToken cancellationToken) => new(106);
    }

    private sealed class OpenGenericBehavior<TMessage, TResult> : IFluxBehavior<TMessage, TResult>
    {
        public static int InvocationCount;

        public static ConcurrentQueue<string> Order { get; } = new();

        public ValueTask<TResult> Handle(
            TMessage message,
            FluxContext context,
            FluxNext<TResult> next,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref InvocationCount);
            Order.Enqueue("open");
            return next(cancellationToken);
        }
    }

    private sealed class ClosedOpenBehavior : IFluxBehavior<OpenBehaviorQuery, int>
    {
        public ValueTask<int> Handle(
            OpenBehaviorQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken)
        {
            OpenGenericBehavior<OpenBehaviorQuery, int>.Order.Enqueue("closed");
            return next(cancellationToken);
        }
    }

    private sealed class ReferenceOnlyBehavior<TMessage, TResult> : IFluxBehavior<TMessage, TResult>
        where TMessage : class
    {
        public static int InvocationCount;

        public ValueTask<TResult> Handle(
            TMessage message,
            FluxContext context,
            FluxNext<TResult> next,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref InvocationCount);
            return next(cancellationToken);
        }
    }

    public sealed record ScannedQuery : IQuery<int>;

    public sealed class ScannedQueryHandler : IQueryHandler<ScannedQuery, int>
    {
        public ValueTask<int> Handle(ScannedQuery query, CancellationToken cancellationToken) => new(24);
    }

    public sealed class ScannedBehavior : IFluxBehavior<ScannedQuery, int>
    {
        public ValueTask<int> Handle(
            ScannedQuery message,
            FluxContext context,
            FluxNext<int> next,
            CancellationToken cancellationToken) =>
            next(cancellationToken);
    }

    private static class NestedDispatchState
    {
        public static FluxContext? ParentContext { get; set; }

        public static FluxContext? ChildContext { get; set; }

        public static Guid? ParentResourceId { get; set; }

        public static Guid? ParentResourceIdAfterNestedCall { get; set; }

        public static Guid? ParentBehaviorResourceId { get; set; }

        public static Guid? ChildResourceId { get; set; }

        public static Guid? ChildBehaviorResourceId { get; set; }
    }

    private static class EventMetrics
    {
        private static int _currentConcurrency;
        private static int _maximumConcurrency;
        private static TaskCompletionSource _bothEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public static ConcurrentQueue<string> Order { get; } = new();

        public static ConcurrentQueue<Guid> ResourceIds { get; } = new();

        public static bool FirstCompleted { get; set; }

        public static bool SecondSawFirstCompleted { get; set; }

        public static int MaximumConcurrency => Volatile.Read(ref _maximumConcurrency);

        public static void Reset()
        {
            Order.Clear();
            ResourceIds.Clear();
            FirstCompleted = false;
            SecondSawFirstCompleted = false;
            _bothEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref _currentConcurrency, 0);
            Volatile.Write(ref _maximumConcurrency, 0);
            ScopedResource.SyncDisposalCount = 0;
        }

        public static async ValueTask EnterAsync(Guid resourceId, CancellationToken cancellationToken)
        {
            ResourceIds.Enqueue(resourceId);
            var current = Interlocked.Increment(ref _currentConcurrency);
            UpdateMaximum(current);
            try
            {
                if (current == 2)
                {
                    _bothEntered.TrySetResult();
                }

                await _bothEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _currentConcurrency);
            }
        }

        private static void UpdateMaximum(int current)
        {
            while (true)
            {
                var previous = Volatile.Read(ref _maximumConcurrency);
                if (current <= previous
                    || Interlocked.CompareExchange(ref _maximumConcurrency, current, previous) == previous)
                {
                    return;
                }
            }
        }
    }
}
