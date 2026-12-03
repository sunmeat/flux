using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Sunmeat.Flux;

internal interface IRequestInvoker
{
    Type MessageType { get; }

    Type ResponseType { get; }

    HandlerKind Kind { get; }

    FluxRegistrationMetadata Metadata { get; }

    IReadOnlyList<FluxBehaviorMetadata> Behaviors { get; }

    IRequestInvoker BindPipeline(
        IBehaviorRegistration[] globalBehaviors,
        IBehaviorRegistration[] messageBehaviors,
        FluxRuntimeOptions options,
        FluxRetryOptions? retryOptions);
}

internal interface IRequestInvoker<TResult> : IRequestInvoker
{
    ValueTask<TResult> Invoke(object request, FluxContext context, CancellationToken cancellationToken);
}

internal sealed class RequestInvoker<TRequest, TResult> : IRequestInvoker<TResult>
    where TRequest : IRequest<TResult>
{
    private readonly Func<TRequest, CancellationToken, ValueTask<TResult>> _handler;
    private readonly Func<TRequest, FluxContext, CancellationToken, ValueTask<TResult>> _pipeline;
    private readonly FluxRuntimeOptions _options;

    internal RequestInvoker(
        Func<TRequest, CancellationToken, ValueTask<TResult>> handler,
        Func<TRequest, FluxContext, CancellationToken, ValueTask<TResult>>? pipeline = null,
        FluxRuntimeOptions? options = null,
        FluxRegistrationMetadata? metadata = null,
        IReadOnlyList<FluxBehaviorMetadata>? behaviors = null)
    {
        _handler = handler;
        _pipeline = pipeline ?? ((request, _, cancellationToken) => handler(request, cancellationToken));
        _options = options ?? new FluxRuntimeOptions();
        Metadata = metadata ?? new FluxRegistrationMetadata("Delegate", Lifetime: "PerDispatcher");
        Behaviors = behaviors ?? Array.Empty<FluxBehaviorMetadata>();
    }

    internal static HandlerKind MessageKind =>
        typeof(ICommand<TResult>).IsAssignableFrom(typeof(TRequest)) || typeof(ICommand).IsAssignableFrom(typeof(TRequest))
            ? HandlerKind.Command
            : typeof(IQuery<TResult>).IsAssignableFrom(typeof(TRequest)) ? HandlerKind.Query : HandlerKind.Request;

    public HandlerKind Kind => MessageKind;

    public Type MessageType => typeof(TRequest);

    public Type ResponseType => typeof(TResult);

    public FluxRegistrationMetadata Metadata { get; }

    public IReadOnlyList<FluxBehaviorMetadata> Behaviors { get; }

    public IRequestInvoker BindPipeline(
        IBehaviorRegistration[] globalBehaviors,
        IBehaviorRegistration[] messageBehaviors,
        FluxRuntimeOptions options,
        FluxRetryOptions? retryOptions)
    {
        var behaviors = new List<IFluxBehavior<TRequest, TResult>>();
        var behaviorMetadata = new List<FluxBehaviorMetadata>();
        if (retryOptions is { MaxAttempts: > 1, ShouldRetry: not null } retry)
        {
            behaviors.Add(new RetryBehavior<TRequest, TResult>(retry.MaxAttempts, retry.ShouldRetry));
            behaviorMetadata.Add(new FluxBehaviorMetadata(typeof(RetryBehavior<TRequest, TResult>).FullName!, null, false));
        }

        AddBehaviors(globalBehaviors, behaviors, behaviorMetadata, isInferred: true);
        AddBehaviors(messageBehaviors, behaviors, behaviorMetadata, isInferred: false);

        Func<TRequest, FluxContext, CancellationToken, ValueTask<TResult>> pipeline =
            (request, context, cancellationToken) => _handler(request, cancellationToken);
        for (var index = behaviors.Count - 1; index >= 0; index--)
        {
            var behavior = behaviors[index];
            var next = pipeline;
            pipeline = (request, context, cancellationToken) =>
                behavior.Handle(
                    request,
                    context,
                    nextToken => next(request, context, nextToken),
                    cancellationToken);
        }

        return new RequestInvoker<TRequest, TResult>(_handler, pipeline, options, Metadata, behaviorMetadata);
    }

    public ValueTask<TResult> Invoke(object request, FluxContext context, CancellationToken cancellationToken)
    {
        if (context.DispatchDepth > _options.MaxDispatchDepth)
        {
            throw new FluxRecursionLimitException(_options.MaxDispatchDepth, context.DispatchDepth);
        }

        cancellationToken.ThrowIfCancellationRequested();
        CancellationTokenSource? timeoutSource = null;
        var effectiveCancellationToken = cancellationToken;
        if (_options.Timeout is { } timeout)
        {
            timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            effectiveCancellationToken = timeoutSource.Token;
        }

        var scope = FluxDispatchScope.Enter(context, effectiveCancellationToken);
        ValueTask<TResult> operation;
        try
        {
            operation = _pipeline((TRequest)request, context, effectiveCancellationToken);
        }
        catch
        {
            scope.Dispose();
            timeoutSource?.Dispose();
            throw;
        }

        scope.Dispose();

        if (operation.IsCompletedSuccessfully)
        {
            try
            {
                var result = operation.GetAwaiter().GetResult();
                timeoutSource?.Dispose();
                return new ValueTask<TResult>(result);
            }
            catch
            {
                timeoutSource?.Dispose();
                throw;
            }
        }

        return AwaitOperation(operation, timeoutSource, cancellationToken, _options.Timeout, typeof(TRequest));
    }

    private static void AddBehaviors(
        IBehaviorRegistration[] registrations,
        List<IFluxBehavior<TRequest, TResult>> behaviors,
        List<FluxBehaviorMetadata> metadata,
        bool isInferred)
    {
        foreach (var registration in registrations)
        {
            if (registration.Create<TRequest, TResult>() is { } behavior)
            {
                behaviors.Add(behavior);
                metadata.Add(new FluxBehaviorMetadata(
                    registration.ImplementationType,
                    registration.Lifetime,
                    isInferred));
            }
        }
    }

    private static async ValueTask<TResult> AwaitOperation(
        ValueTask<TResult> operation,
        CancellationTokenSource? timeoutSource,
        CancellationToken callerCancellationToken,
        TimeSpan? timeout,
        Type messageType)
    {
        try
        {
            return await operation.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (
            timeoutSource is not null
            && timeoutSource.IsCancellationRequested
            && !callerCancellationToken.IsCancellationRequested)
        {
            throw new FluxTimeoutException(messageType, timeout!.Value);
        }
        finally
        {
            timeoutSource?.Dispose();
        }
    }
}

internal interface IStreamInvoker
{
    Type MessageType { get; }

    Type ItemType { get; }

    FluxRegistrationMetadata Metadata { get; }

    IReadOnlyList<FluxBehaviorMetadata> Behaviors { get; }

    IStreamInvoker BindPipeline(
        IStreamBehaviorRegistration[] globalBehaviors,
        IStreamBehaviorRegistration[] messageBehaviors,
        FluxRuntimeOptions options);
}

internal interface IStreamInvoker<TItem> : IStreamInvoker
{
    IAsyncEnumerable<TItem> Invoke(object request, FluxContext context, CancellationToken cancellationToken);
}

internal sealed class StreamInvoker<TRequest, TItem> : IStreamInvoker<TItem>
    where TRequest : IStreamRequest<TItem>
{
    private readonly Func<TRequest, CancellationToken, IAsyncEnumerable<TItem>> _handler;
    private readonly Func<TRequest, FluxContext, CancellationToken, IAsyncEnumerable<TItem>> _pipeline;
    private readonly FluxRuntimeOptions _options;

    internal StreamInvoker(
        Func<TRequest, CancellationToken, IAsyncEnumerable<TItem>> handler,
        Func<TRequest, FluxContext, CancellationToken, IAsyncEnumerable<TItem>>? pipeline = null,
        FluxRuntimeOptions? options = null,
        FluxRegistrationMetadata? metadata = null,
        IReadOnlyList<FluxBehaviorMetadata>? behaviors = null)
    {
        _handler = handler;
        _pipeline = pipeline ?? ((request, _, cancellationToken) => handler(request, cancellationToken));
        _options = options ?? new FluxRuntimeOptions();
        Metadata = metadata ?? new FluxRegistrationMetadata("Delegate", Lifetime: "PerDispatcher");
        Behaviors = behaviors ?? Array.Empty<FluxBehaviorMetadata>();
    }

    public Type MessageType => typeof(TRequest);

    public Type ItemType => typeof(TItem);

    public FluxRegistrationMetadata Metadata { get; }

    public IReadOnlyList<FluxBehaviorMetadata> Behaviors { get; }

    public IStreamInvoker BindPipeline(
        IStreamBehaviorRegistration[] globalBehaviors,
        IStreamBehaviorRegistration[] messageBehaviors,
        FluxRuntimeOptions options)
    {
        var behaviors = new List<IFluxStreamBehavior<TRequest, TItem>>();
        var behaviorMetadata = new List<FluxBehaviorMetadata>();
        AddBehaviors(globalBehaviors, behaviors, behaviorMetadata, isInferred: true);
        AddBehaviors(messageBehaviors, behaviors, behaviorMetadata, isInferred: false);

        Func<TRequest, FluxContext, CancellationToken, IAsyncEnumerable<TItem>> pipeline =
            (request, _, cancellationToken) => _handler(request, cancellationToken);
        for (var index = behaviors.Count - 1; index >= 0; index--)
        {
            var behavior = behaviors[index];
            var next = pipeline;
            pipeline = (request, context, cancellationToken) =>
                behavior.Handle(request, context, nextToken => next(request, context, nextToken), cancellationToken);
        }

        return new StreamInvoker<TRequest, TItem>(_handler, pipeline, options, Metadata, behaviorMetadata);
    }

    public IAsyncEnumerable<TItem> Invoke(
        object request,
        FluxContext context,
        CancellationToken cancellationToken) =>
        Enumerate((TRequest)request, context, cancellationToken);

    private async IAsyncEnumerable<TItem> Enumerate(
        TRequest request,
        FluxContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (context.DispatchDepth > _options.MaxDispatchDepth)
        {
            throw new FluxRecursionLimitException(_options.MaxDispatchDepth, context.DispatchDepth);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var callerCancellationToken = cancellationToken;
        CancellationTokenSource? timeoutSource = null;
        if (_options.Timeout is { } timeout)
        {
            timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            cancellationToken = timeoutSource.Token;
        }

        using var dispatchScope = FluxDispatchScope.Enter(context, cancellationToken);
        IAsyncEnumerator<TItem> enumerator;
        try
        {
            var stream = _pipeline(request, context, cancellationToken)
                ?? throw new InvalidHandlerRegistrationException(
                    typeof(TRequest),
                    typeof(IAsyncEnumerable<TItem>),
                    null,
                    null,
                    "the streaming handler or behavior returned null.");
            enumerator = stream.GetAsyncEnumerator(cancellationToken);
        }
        catch (OperationCanceledException) when (
            timeoutSource is not null
            && timeoutSource.IsCancellationRequested
            && !callerCancellationToken.IsCancellationRequested)
        {
            timeoutSource.Dispose();
            throw new FluxTimeoutException(typeof(TRequest), _options.Timeout!.Value);
        }
        catch
        {
            timeoutSource?.Dispose();
            throw;
        }

        try
        {
            await using (enumerator.ConfigureAwait(false))
            {
                while (true)
                {
                    bool hasNext;
                    try
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                    catch (OperationCanceledException) when (
                        timeoutSource is not null
                        && timeoutSource.IsCancellationRequested
                        && !callerCancellationToken.IsCancellationRequested)
                    {
                        throw new FluxTimeoutException(typeof(TRequest), _options.Timeout!.Value);
                    }

                    if (!hasNext)
                    {
                        break;
                    }

                    yield return enumerator.Current;
                }
            }
        }
        finally
        {
            timeoutSource?.Dispose();
        }
    }

    private static void AddBehaviors(
        IStreamBehaviorRegistration[] registrations,
        List<IFluxStreamBehavior<TRequest, TItem>> behaviors,
        List<FluxBehaviorMetadata> metadata,
        bool isInferred)
    {
        foreach (var registration in registrations)
        {
            if (registration.Create<TRequest, TItem>() is { } behavior)
            {
                behaviors.Add(behavior);
                metadata.Add(new FluxBehaviorMetadata(
                    registration.ImplementationType,
                    registration.Lifetime,
                    isInferred));
            }
        }
    }
}

internal interface IEventInvoker
{
    Type MessageType { get; }

    FluxRegistrationMetadata Metadata { get; }
}

internal interface IEventInvoker<in TEvent> : IEventInvoker
    where TEvent : IEvent
{
    ValueTask Invoke(TEvent @event, CancellationToken cancellationToken);
}

internal sealed class EventInvoker<TEvent> : IEventInvoker<TEvent>
    where TEvent : IEvent
{
    private readonly Func<TEvent, CancellationToken, ValueTask> _handler;

    internal EventInvoker(
        Func<TEvent, CancellationToken, ValueTask> handler,
        FluxRegistrationMetadata? metadata = null)
    {
        _handler = handler;
        Metadata = metadata ?? new FluxRegistrationMetadata("Delegate", Lifetime: "PerDispatcher");
    }

    public Type MessageType => typeof(TEvent);

    public FluxRegistrationMetadata Metadata { get; }

    public ValueTask Invoke(TEvent @event, CancellationToken cancellationToken) =>
        _handler(@event, cancellationToken);
}

internal sealed class FluxRuntime : IFlux, IFluxArchitectureProvider
{
    private readonly FrozenDictionary<Type, IRequestInvoker> _requestHandlers;
    private readonly FrozenDictionary<Type, IStreamInvoker> _streamHandlers;
    private readonly ConcurrentDictionary<Type, EventSubscriptionSet> _eventHandlers = new();
    private readonly EventPublicationOptions _eventPublicationOptions;
    private readonly FluxRuntimeOptions _runtimeOptions;

    internal FluxRuntime(
        FrozenDictionary<Type, IRequestInvoker> requestHandlers,
        FrozenDictionary<Type, IStreamInvoker> streamHandlers,
        FrozenDictionary<Type, IEventInvoker[]> eventHandlers,
        EventPublicationOptions eventPublicationOptions,
        FluxRuntimeOptions runtimeOptions,
        IBehaviorRegistration[] globalBehaviors,
        IReadOnlyDictionary<Type, IBehaviorRegistration[]> messageBehaviors,
        FluxRetryOptions? retryOptions)
    {
        var boundHandlers = new Dictionary<Type, IRequestInvoker>(requestHandlers.Count);
        foreach (var (messageType, handler) in requestHandlers)
        {
            messageBehaviors.TryGetValue(messageType, out var registeredBehaviors);
            boundHandlers.Add(messageType, handler.BindPipeline(
                globalBehaviors,
                registeredBehaviors ?? Array.Empty<IBehaviorRegistration>(),
                runtimeOptions,
                retryOptions));
        }

        _requestHandlers = boundHandlers.ToFrozenDictionary();
        _streamHandlers = streamHandlers;
        _eventPublicationOptions = eventPublicationOptions;
        _runtimeOptions = runtimeOptions;
        foreach (var (eventType, handlers) in eventHandlers)
        {
            _eventHandlers.TryAdd(eventType, new EventSubscriptionSet(handlers));
        }
    }

    public ValueTask SendAsync<TCommand>(
        TCommand command,
        CancellationToken cancellationToken = default,
        FluxContext? context = null)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = SendRequest<Unit>(command, HandlerKind.Command, cancellationToken, context);
        if (result.IsCompletedSuccessfully)
        {
            result.GetAwaiter().GetResult();
            return ValueTask.CompletedTask;
        }

        return AwaitCommand(result);
    }

    public ValueTask<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken = default,
        FluxContext? context = null) =>
        SendRequest<TResult>(command, HandlerKind.Command, cancellationToken, context);

    public ValueTask<TResult> SendAsync<TResult>(
        IRequest<TResult> request,
        CancellationToken cancellationToken = default,
        FluxContext? context = null) =>
        SendRequest<TResult>(request, HandlerKind.Request, cancellationToken, context);

    public ValueTask<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken = default,
        FluxContext? context = null) =>
        SendRequest<TResult>(query, HandlerKind.Query, cancellationToken, context);

    public IAsyncEnumerable<TItem> StreamAsync<TItem>(
        IStreamRequest<TItem> request,
        CancellationToken cancellationToken = default,
        FluxContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StreamRequest(request, cancellationToken, context);
    }

    FluxArchitectureDescription IFluxArchitectureProvider.DescribeArchitecture()
    {
        var nodes = new Dictionary<string, FluxArchitectureNode>(StringComparer.Ordinal);
        var edges = new List<FluxArchitectureEdge>();

        foreach (var (messageType, invoker) in _requestHandlers.OrderBy(
            pair => GetTypeName(pair.Key),
            StringComparer.Ordinal))
        {
            AddRequestArchitecture(messageType, invoker, "request-response", nodes, edges);
        }

        foreach (var (messageType, invoker) in _streamHandlers.OrderBy(
            pair => GetTypeName(pair.Key),
            StringComparer.Ordinal))
        {
            AddStreamArchitecture(messageType, invoker, nodes, edges);
        }

        foreach (var (eventType, subscriptions) in _eventHandlers.OrderBy(
            pair => GetTypeName(pair.Key),
            StringComparer.Ordinal))
        {
            var messageId = $"message:event:{GetTypeName(eventType)}";
            nodes.TryAdd(messageId, new FluxArchitectureNode(
                messageId,
                GetTypeName(eventType),
                FluxArchitectureNodeKind.Message,
                "event",
                DispatchMode: "publish"));

            var handlers = subscriptions.Snapshot;
            for (var index = 0; index < handlers.Length; index++)
            {
                var metadata = handlers[index].Handler.Metadata;
                var subscriberId = $"subscriber:{GetTypeName(eventType)}:{index:D4}";
                nodes.Add(subscriberId, new FluxArchitectureNode(
                    subscriberId,
                    metadata.ImplementationType ?? $"{metadata.DispatchMode} subscriber",
                    FluxArchitectureNodeKind.Subscriber,
                    "event",
                    metadata.ImplementationType,
                    "publish",
                    metadata.Lifetime,
                    index));
                edges.Add(new FluxArchitectureEdge(
                    messageId,
                    subscriberId,
                    "publishes-to",
                    index));
            }
        }

        return new FluxArchitectureDescription(
            nodes.Values.OrderBy(node => node.Id, StringComparer.Ordinal).ToArray(),
            edges.OrderBy(edge => edge.From, StringComparer.Ordinal)
                .ThenBy(edge => edge.Order ?? -1)
                .ThenBy(edge => edge.To, StringComparer.Ordinal)
                .ToArray());
    }

    private static void AddRequestArchitecture(
        Type messageType,
        IRequestInvoker invoker,
        string dispatchMode,
        Dictionary<string, FluxArchitectureNode> nodes,
        List<FluxArchitectureEdge> edges)
    {
        var typeName = GetTypeName(messageType);
        var messageKind = invoker.Kind switch
        {
            HandlerKind.Command => "command",
            HandlerKind.Query => "query",
            _ => "request"
        };
        var messageId = $"message:{messageKind}:{typeName}";
        nodes.TryAdd(messageId, new FluxArchitectureNode(
            messageId,
            typeName,
            FluxArchitectureNodeKind.Message,
            messageKind,
            DispatchMode: dispatchMode));

        var handlerId = $"handler:{typeName}";
        nodes.Add(handlerId, new FluxArchitectureNode(
            handlerId,
            invoker.Metadata.ImplementationType ?? "Handler",
            FluxArchitectureNodeKind.Handler,
            messageKind,
            invoker.Metadata.ImplementationType,
            dispatchMode,
            invoker.Metadata.Lifetime,
            RegistrationMode: invoker.Metadata.DispatchMode));

        AddBehaviorEdges(messageId, handlerId, invoker.Behaviors, nodes, edges);
    }

    private static void AddStreamArchitecture(
        Type messageType,
        IStreamInvoker invoker,
        Dictionary<string, FluxArchitectureNode> nodes,
        List<FluxArchitectureEdge> edges)
    {
        var typeName = GetTypeName(messageType);
        var messageId = $"message:stream:{typeName}";
        nodes.TryAdd(messageId, new FluxArchitectureNode(
            messageId,
            typeName,
            FluxArchitectureNodeKind.Message,
            "stream",
            DispatchMode: "stream"));

        var handlerId = $"handler:stream:{typeName}";
        nodes.Add(handlerId, new FluxArchitectureNode(
            handlerId,
            invoker.Metadata.ImplementationType ?? "Stream handler",
            FluxArchitectureNodeKind.Handler,
            "stream",
            invoker.Metadata.ImplementationType,
            "stream",
            invoker.Metadata.Lifetime,
            RegistrationMode: invoker.Metadata.DispatchMode));

        AddBehaviorEdges(messageId, handlerId, invoker.Behaviors, nodes, edges);
    }

    private static void AddBehaviorEdges(
        string messageId,
        string handlerId,
        IReadOnlyList<FluxBehaviorMetadata> behaviors,
        Dictionary<string, FluxArchitectureNode> nodes,
        List<FluxArchitectureEdge> edges)
    {
        var previousId = messageId;
        for (var index = 0; index < behaviors.Count; index++)
        {
            var behavior = behaviors[index];
            var behaviorId = $"behavior:{messageId}:{index:D4}";
            nodes.Add(behaviorId, new FluxArchitectureNode(
                behaviorId,
                behavior.ImplementationType,
                FluxArchitectureNodeKind.Behavior,
                ImplementationType: behavior.ImplementationType,
                DispatchMode: "pipeline",
                Lifetime: behavior.Lifetime,
                Order: index,
                IsInferred: false));
            edges.Add(new FluxArchitectureEdge(
                previousId,
                behaviorId,
                "runs-before",
                index,
                behavior.IsInferred));
            previousId = behaviorId;
        }

        edges.Add(new FluxArchitectureEdge(
            previousId,
            handlerId,
            behaviors.Count == 0 ? "dispatches-to" : "runs-before",
            behaviors.Count));
    }

    private static string GetTypeName(Type type) => type.FullName ?? type.Name;

    public IDisposable Subscribe<TEvent>(IEventHandler<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>(handler.Handle);
    }

    public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscriptions = _eventHandlers.GetOrAdd(
            typeof(TEvent),
            static _ => new EventSubscriptionSet());
        return subscriptions.Add(new EventInvoker<TEvent>(handler));
    }

    public IDisposable SubscribeSync<TEvent>(Action<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>((@event, _) =>
        {
            handler(@event);
            return ValueTask.CompletedTask;
        });
    }

    public IDisposable SubscribeSync<TEvent>(Action<TEvent, CancellationToken> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>((@event, cancellationToken) =>
        {
            handler(@event, cancellationToken);
            return ValueTask.CompletedTask;
        });
    }

    public ValueTask<PublicationReport> PublishAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(@event);
        _eventHandlers.TryGetValue(typeof(TEvent), out var subscriptions);
        var handlers = subscriptions?.Snapshot ?? Array.Empty<EventSubscriptionEntry>();

        var measurement = FluxDiagnostics.StartPublication();
        var linkedCancellation = InheritCancellation(ref cancellationToken);
        try
        {
            var context = FluxDispatchScope.CurrentContext?.CreateChild() ?? FluxContext.Create();
            if (context.DispatchDepth > _runtimeOptions.MaxDispatchDepth)
            {
                throw new FluxRecursionLimitException(_runtimeOptions.MaxDispatchDepth, context.DispatchDepth);
            }

            using var scope = FluxDispatchScope.Enter(context, cancellationToken);
            var operation = _eventPublicationOptions.Strategy switch
            {
                EventPublicationStrategy.SequentialFailFast =>
                    PublishSequential(@event, handlers, cancellationToken, continueOnError: false),
                EventPublicationStrategy.SequentialContinueOnError =>
                    PublishSequential(@event, handlers, cancellationToken, continueOnError: true),
                EventPublicationStrategy.BoundedParallel =>
                    PublishParallel(@event, handlers, cancellationToken, _eventPublicationOptions.MaxDegreeOfParallelism),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(_eventPublicationOptions.Strategy),
                    _eventPublicationOptions.Strategy,
                    "Unknown event publication strategy.")
            };

            if (linkedCancellation is not null)
            {
                operation = DisposeLinkedCancellation(operation, linkedCancellation);
                linkedCancellation = null;
            }

            if (operation.IsCompletedSuccessfully)
            {
                var report = operation.GetAwaiter().GetResult();
                measurement.Complete(report);
                measurement.Dispose();
                return new ValueTask<PublicationReport>(report);
            }

            return CompletePublication(operation, measurement);
        }
        catch (Exception exception)
        {
            linkedCancellation?.Dispose();
            measurement.Fail(exception);
            measurement.Dispose();
            throw;
        }
    }

    private ValueTask<TResult> SendRequest<TResult>(
        object request,
        HandlerKind kind,
        CancellationToken cancellationToken,
        FluxContext? context)
    {
        ArgumentNullException.ThrowIfNull(request);
        var measurement = FluxDiagnostics.StartRequest(kind, streaming: false);
        try
        {
            var operation = SendRequestCore<TResult>(request, kind, cancellationToken, context);
            if (operation.IsCompletedSuccessfully)
            {
                var result = operation.GetAwaiter().GetResult();
                measurement.Complete();
                measurement.Dispose();
                return new ValueTask<TResult>(result);
            }

            return CompleteRequest(operation, measurement);
        }
        catch (OperationCanceledException exception)
        {
            measurement.Fail(exception, canceled: true);
            measurement.Dispose();
            throw;
        }
        catch (Exception exception)
        {
            measurement.Fail(exception, canceled: false);
            measurement.Dispose();
            throw;
        }
    }

    private ValueTask<TResult> SendRequestCore<TResult>(
        object request,
        HandlerKind kind,
        CancellationToken cancellationToken,
        FluxContext? context)
    {
        ArgumentNullException.ThrowIfNull(request);
        var linkedCancellation = InheritCancellation(ref cancellationToken);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var messageType = request.GetType();
            if (!_requestHandlers.TryGetValue(messageType, out var registered))
            {
                throw new MissingHandlerException(messageType, typeof(TResult), kind);
            }

            if (registered is not IRequestInvoker<TResult> invoker)
            {
                throw new InvalidHandlerRegistrationException(
                    messageType,
                    typeof(TResult),
                    registered.ResponseType,
                    null,
                    "the registered handler response type does not match the requested response type.");
            }

            var dispatchContext = context
                ?? FluxDispatchScope.CurrentContext?.CreateChild()
                ?? FluxContext.Create();
            var operation = invoker.Invoke(request, dispatchContext, cancellationToken);
            return linkedCancellation is null
                ? operation
                : DisposeLinkedCancellation(operation, linkedCancellation);
        }
        catch
        {
            linkedCancellation?.Dispose();
            throw;
        }
    }

    private async IAsyncEnumerable<TItem> StreamRequest<TItem>(
        IStreamRequest<TItem> request,
        CancellationToken dispatchCancellationToken,
        FluxContext? context,
        [EnumeratorCancellation] CancellationToken enumerationCancellationToken = default)
    {
        using var measurement = FluxDiagnostics.StartRequest(HandlerKind.Stream, streaming: true);
        var (linkedCancellation, cancellationToken) = LinkCancellationTokens(
            FluxDispatchScope.CurrentCancellationToken,
            dispatchCancellationToken,
            enumerationCancellationToken);
        using (linkedCancellation)
        {
            IStreamInvoker<TItem> invoker;
            FluxContext dispatchContext;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var messageType = request.GetType();
                if (!_streamHandlers.TryGetValue(messageType, out var registered))
                {
                    throw new MissingHandlerException(
                        messageType,
                        typeof(TItem),
                        HandlerKind.Stream);
                }

                if (registered is not IStreamInvoker<TItem> typedInvoker)
                {
                    throw new InvalidHandlerRegistrationException(
                        messageType,
                        typeof(TItem),
                        registered.ItemType,
                        null,
                        "the registered streaming handler item type does not match the requested item type.");
                }

                invoker = typedInvoker;
                dispatchContext = context
                    ?? FluxDispatchScope.CurrentContext?.CreateChild()
                    ?? FluxContext.Create();
            }
            catch (OperationCanceledException exception)
            {
                measurement.Fail(exception, canceled: true);
                throw;
            }
            catch (Exception exception)
            {
                measurement.Fail(exception, canceled: false);
                throw;
            }
            IAsyncEnumerator<TItem> enumerator;
            var failed = false;
            try
            {
                var stream = invoker.Invoke(request, dispatchContext, cancellationToken);
                enumerator = stream.GetAsyncEnumerator(cancellationToken);
            }
            catch (OperationCanceledException exception)
            {
                failed = true;
                measurement.Fail(exception, canceled: true);
                throw;
            }
            catch (Exception exception)
            {
                failed = true;
                measurement.Fail(exception, canceled: false);
                throw;
            }

            try
            {
                while (true)
                {
                    bool hasNext;
                    try
                    {
                        hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException exception)
                    {
                        failed = true;
                        measurement.Fail(exception, canceled: true);
                        throw;
                    }
                    catch (Exception exception)
                    {
                        failed = true;
                        measurement.Fail(exception, canceled: false);
                        throw;
                    }

                    if (!hasNext)
                    {
                        break;
                    }

                    yield return enumerator.Current;
                }
            }
            finally
            {
                try
                {
                    await enumerator.DisposeAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException exception)
                {
                    failed = true;
                    measurement.Fail(exception, canceled: true);
                    throw;
                }
                catch (Exception exception)
                {
                    failed = true;
                    measurement.Fail(exception, canceled: false);
                    throw;
                }

                if (!failed)
                {
                    measurement.Complete();
                }
            }
        }
    }

    private static (CancellationTokenSource? Source, CancellationToken Token) LinkCancellationTokens(
        CancellationToken first,
        CancellationToken second,
        CancellationToken third)
    {
        var tokens = new CancellationToken[3];
        var count = 0;
        AddToken(first);
        AddToken(second);
        AddToken(third);

        return count switch
        {
            0 => (null, CancellationToken.None),
            1 => (null, tokens[0]),
            2 => CreateLinkedPair(tokens[0], tokens[1]),
            _ => CreateLinkedMany(tokens)
        };

        static (CancellationTokenSource Source, CancellationToken Token) CreateLinkedMany(
            CancellationToken[] cancellationTokens)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationTokens);
            return (source, source.Token);
        }

        static (CancellationTokenSource Source, CancellationToken Token) CreateLinkedPair(
            CancellationToken firstToken,
            CancellationToken secondToken)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(firstToken, secondToken);
            return (source, source.Token);
        }

        void AddToken(CancellationToken token)
        {
            if (!token.CanBeCanceled)
            {
                return;
            }

            for (var index = 0; index < count; index++)
            {
                if (tokens[index] == token)
                {
                    return;
                }
            }

            tokens[count++] = token;
        }
    }

    private static async ValueTask<TResult> CompleteRequest<TResult>(
        ValueTask<TResult> operation,
        FluxDiagnostics.FluxOperationMeasurement measurement)
    {
        try
        {
            var result = await operation.ConfigureAwait(false);
            measurement.Complete();
            return result;
        }
        catch (OperationCanceledException exception)
        {
            measurement.Fail(exception, canceled: true);
            throw;
        }
        catch (Exception exception)
        {
            measurement.Fail(exception, canceled: false);
            throw;
        }
        finally
        {
            measurement.Dispose();
        }
    }

    private static async ValueTask<PublicationReport> CompletePublication(
        ValueTask<PublicationReport> operation,
        FluxDiagnostics.FluxPublicationMeasurement measurement)
    {
        try
        {
            var report = await operation.ConfigureAwait(false);
            measurement.Complete(report);
            return report;
        }
        catch (Exception exception)
        {
            measurement.Fail(exception);
            throw;
        }
        finally
        {
            measurement.Dispose();
        }
    }

    private static CancellationTokenSource? InheritCancellation(ref CancellationToken token)
    {
        var parent = FluxDispatchScope.CurrentCancellationToken;
        if (!parent.CanBeCanceled || parent == token)
        {
            return null;
        }

        if (!token.CanBeCanceled)
        {
            token = parent;
            return null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(parent, token);
        token = linked.Token;
        return linked;
    }

    private static ValueTask<TResult> DisposeLinkedCancellation<TResult>(
        ValueTask<TResult> operation,
        CancellationTokenSource linkedCancellation)
    {
        if (operation.IsCompletedSuccessfully)
        {
            try
            {
                var result = operation.GetAwaiter().GetResult();
                linkedCancellation.Dispose();
                return new ValueTask<TResult>(result);
            }
            catch
            {
                linkedCancellation.Dispose();
                throw;
            }
        }

        return AwaitAndDispose(operation, linkedCancellation);
    }

    private static async ValueTask<TResult> AwaitAndDispose<TResult>(
        ValueTask<TResult> operation,
        CancellationTokenSource linkedCancellation)
    {
        try
        {
            return await operation.ConfigureAwait(false);
        }
        finally
        {
            linkedCancellation.Dispose();
        }
    }

    private static ValueTask<PublicationReport> PublishSequential<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        CancellationToken cancellationToken,
        bool continueOnError)
        where TEvent : IEvent
    {
        var results = new PublicationResult[handlers.Length];
        for (var index = 0; index < handlers.Length; index++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                FillCanceled(results, index, cancellationToken);
                return new ValueTask<PublicationReport>(new PublicationReport(results, cancellationRequested: true));
            }

            ValueTask operation;
            try
            {
                operation = ((IEventInvoker<TEvent>)handlers[index].Handler).Invoke(@event, cancellationToken);
            }
            catch (OperationCanceledException exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
                FillAfterStop(results, index + 1, cancellationToken);
                return new ValueTask<PublicationReport>(
                    new PublicationReport(results, cancellationToken.IsCancellationRequested));
            }
            catch (Exception exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
                if (!continueOnError)
                {
                    FillSkipped(results, index + 1);
                    return new ValueTask<PublicationReport>(new PublicationReport(results, false));
                }

                continue;
            }

            if (operation.IsCompletedSuccessfully)
            {
                operation.GetAwaiter().GetResult();
                results[index] = new PublicationResult(index, PublicationStatus.Succeeded, null);
                continue;
            }

            return AwaitSequential(
                @event,
                handlers,
                results,
                index,
                operation,
                cancellationToken,
                continueOnError);
        }

        return new ValueTask<PublicationReport>(
            new PublicationReport(results, cancellationToken.IsCancellationRequested));
    }

    private static async ValueTask<PublicationReport> AwaitSequential<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        PublicationResult[] results,
        int firstIndex,
        ValueTask currentOperation,
        CancellationToken cancellationToken,
        bool continueOnError)
        where TEvent : IEvent
    {
        for (var index = firstIndex; index < handlers.Length; index++)
        {
            if (index != firstIndex && cancellationToken.IsCancellationRequested)
            {
                FillCanceled(results, index, cancellationToken);
                break;
            }

            var operation = currentOperation;
            if (index != firstIndex)
            {
                try
                {
                    operation = ((IEventInvoker<TEvent>)handlers[index].Handler)
                        .Invoke(@event, cancellationToken);
                }
                catch (OperationCanceledException exception)
                {
                    results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
                    FillAfterStop(results, index + 1, cancellationToken);
                    break;
                }
                catch (Exception exception)
                {
                    results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
                    if (!continueOnError)
                    {
                        FillSkipped(results, index + 1);
                        break;
                    }

                    continue;
                }
            }

            try
            {
                await operation.ConfigureAwait(false);
                results[index] = new PublicationResult(index, PublicationStatus.Succeeded, null);
            }
            catch (OperationCanceledException exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
                FillAfterStop(results, index + 1, cancellationToken);
                break;
            }
            catch (Exception exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
                if (!continueOnError)
                {
                    FillSkipped(results, index + 1);
                    break;
                }
            }
        }

        return new PublicationReport(results, cancellationToken.IsCancellationRequested);
    }

    private static ValueTask<PublicationReport> PublishParallel<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        CancellationToken cancellationToken,
        int maxDegreeOfParallelism)
        where TEvent : IEvent
    {
        if (handlers.Length == 0)
        {
            return new ValueTask<PublicationReport>(
                new PublicationReport(Array.Empty<PublicationResult>(), cancellationToken.IsCancellationRequested));
        }

        var results = new PublicationResult[handlers.Length];
        var workerCount = Math.Min(handlers.Length, maxDegreeOfParallelism);
        return RunParallel(@event, handlers, results, cancellationToken, workerCount);
    }

    private static async ValueTask<PublicationReport> RunParallel<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        PublicationResult[] results,
        CancellationToken cancellationToken,
        int workerCount)
        where TEvent : IEvent
    {
        var nextIndex = -1;
        var workers = new Task[workerCount];
        for (var worker = 0; worker < workers.Length; worker++)
        {
            workers[worker] = ParallelWorker(@event, handlers, results, cancellationToken, () =>
                Interlocked.Increment(ref nextIndex));
        }

        await Task.WhenAll(workers).ConfigureAwait(false);
        return new PublicationReport(results, cancellationToken.IsCancellationRequested);
    }

    private static async Task ParallelWorker<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        PublicationResult[] results,
        CancellationToken cancellationToken,
        Func<int> getNextIndex)
        where TEvent : IEvent
    {
        // Each worker must start independently even when a handler completes synchronously or blocks.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        while (true)
        {
            var index = getNextIndex();
            if (index >= handlers.Length)
            {
                return;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                results[index] = new PublicationResult(
                    index,
                    PublicationStatus.Canceled,
                    new OperationCanceledException(cancellationToken));
                continue;
            }

            try
            {
                await ((IEventInvoker<TEvent>)handlers[index].Handler)
                    .Invoke(@event, cancellationToken)
                    .ConfigureAwait(false);
                results[index] = new PublicationResult(index, PublicationStatus.Succeeded, null);
            }
            catch (OperationCanceledException exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
            }
            catch (Exception exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
            }
        }
    }

    private static void FillSkipped(PublicationResult[] results, int startIndex)
    {
        for (var index = startIndex; index < results.Length; index++)
        {
            results[index] = new PublicationResult(index, PublicationStatus.Skipped, null);
        }
    }

    private static void FillCanceled(
        PublicationResult[] results,
        int startIndex,
        CancellationToken cancellationToken)
    {
        for (var index = startIndex; index < results.Length; index++)
        {
            results[index] = new PublicationResult(
                index,
                PublicationStatus.Canceled,
                new OperationCanceledException(cancellationToken));
        }
    }

    private static void FillAfterStop(
        PublicationResult[] results,
        int startIndex,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            FillCanceled(results, startIndex, cancellationToken);
        }
        else
        {
            FillSkipped(results, startIndex);
        }
    }

    private static async ValueTask AwaitCommand(ValueTask<Unit> operation)
    {
        await operation.ConfigureAwait(false);
    }
}
