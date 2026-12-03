using System.Collections.Frozen;
using System.Threading;
using System.Threading.Tasks;

namespace Sunmeat.Flux;

/// <summary>
/// Creates and configures a Flux instance.
/// </summary>
public static class Flux
{
    /// <summary>
    /// Creates a new handler registry builder.
    /// </summary>
    /// <returns>A new builder.</returns>
    public static FluxBuilder Create(EventPublicationOptions? eventPublicationOptions = null) =>
        new(eventPublicationOptions);
}

/// <summary>
/// Configures request, stream, and event handlers before building an immutable Flux instance.
/// </summary>
public sealed class FluxBuilder
{
    private readonly Dictionary<Type, IRequestInvoker> _requestHandlers = new();
    private readonly Dictionary<Type, IStreamInvoker> _streamHandlers = new();
    private readonly Dictionary<Type, List<IEventInvoker>> _eventHandlers = new();
    private readonly List<IBehaviorRegistration> _globalBehaviors = new();
    private readonly Dictionary<Type, List<IBehaviorRegistration>> _messageBehaviors = new();
    private readonly List<IStreamBehaviorRegistration> _globalStreamBehaviors = new();
    private readonly Dictionary<Type, List<IStreamBehaviorRegistration>> _streamMessageBehaviors = new();
    private EventPublicationOptions _eventPublicationOptions;
    private FluxRuntimeOptions _runtimeOptions;
    private FluxRetryOptions? _retryOptions;

    internal FluxBuilder(
        EventPublicationOptions? eventPublicationOptions,
        FluxRuntimeOptions? runtimeOptions = null)
    {
        _eventPublicationOptions = eventPublicationOptions ?? new EventPublicationOptions();
        _eventPublicationOptions.Validate();
        _runtimeOptions = runtimeOptions ?? new FluxRuntimeOptions();
        _runtimeOptions.Validate();
    }

    /// <summary>
    /// Sets event publication strategy and concurrency options.
    /// </summary>
    public FluxBuilder WithEventPublicationOptions(EventPublicationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _eventPublicationOptions = options;
        return this;
    }

    /// <summary>
    /// Sets maximum nested dispatch depth and an optional cooperative timeout.
    /// </summary>
    public FluxBuilder WithRuntimeOptions(FluxRuntimeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _runtimeOptions = options;
        return this;
    }

    /// <summary>
    /// Sets the maximum allowed nested dispatch depth.
    /// </summary>
    public FluxBuilder WithMaxDispatchDepth(int maximumDepth) =>
        WithRuntimeOptions(_runtimeOptions with { MaxDispatchDepth = maximumDepth });

    /// <summary>
    /// Sets a cooperative timeout for each dispatched message.
    /// </summary>
    public FluxBuilder WithTimeout(TimeSpan timeout) =>
        WithRuntimeOptions(_runtimeOptions with { Timeout = timeout });

    /// <summary>
    /// Enables explicit bounded retry for every request pipeline.
    /// No retry occurs unless this method is called with more than one attempt and a predicate.
    /// </summary>
    public FluxBuilder WithRetry(FluxRetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _retryOptions = options;
        return this;
    }

    /// <summary>
    /// Registers a global behavior instance. It participates in pipelines for message/result
    /// types implemented by the behavior.
    /// </summary>
    public FluxBuilder Use<TBehavior>(TBehavior behavior)
        where TBehavior : IFluxBehavior
    {
        ArgumentNullException.ThrowIfNull(behavior);
        _globalBehaviors.Add(new InstanceBehaviorRegistration(behavior));
        return this;
    }

    /// <summary>
    /// Registers a global behavior type with a public parameterless constructor.
    /// It participates in pipelines for message/result types implemented by the behavior.
    /// </summary>
    public FluxBuilder Use<TBehavior>()
        where TBehavior : IFluxBehavior, new() =>
        Use(new TBehavior());

    /// <summary>
    /// Registers a behavior for one message/result pair.
    /// </summary>
    public FluxBuilder Use<TMessage, TResult>(
        IFluxBehavior<TMessage, TResult> behavior)
    {
        ArgumentNullException.ThrowIfNull(behavior);
        GetMessageBehaviors(typeof(TMessage)).Add(
            new ClosedBehaviorRegistration<TMessage, TResult>(behavior));
        return this;
    }

    /// <summary>
    /// Registers a behavior type for one message/result pair.
    /// </summary>
    public FluxBuilder Use<TMessage, TResult, TBehavior>()
        where TBehavior : IFluxBehavior<TMessage, TResult>, new() =>
        Use<TMessage, TResult>(new TBehavior());

    /// <summary>
    /// Registers a global streaming behavior instance for stream request/item pairs it implements.
    /// </summary>
    public FluxBuilder UseStream<TBehavior>(TBehavior behavior)
        where TBehavior : IFluxStreamBehavior
    {
        ArgumentNullException.ThrowIfNull(behavior);
        _globalStreamBehaviors.Add(new InstanceStreamBehaviorRegistration(behavior));
        return this;
    }

    /// <summary>
    /// Registers a global streaming behavior type with a public parameterless constructor.
    /// </summary>
    public FluxBuilder UseStream<TBehavior>()
        where TBehavior : IFluxStreamBehavior, new() =>
        UseStream(new TBehavior());

    /// <summary>
    /// Registers a streaming behavior for one request/item pair.
    /// </summary>
    public FluxBuilder UseStream<TRequest, TItem>(
        IFluxStreamBehavior<TRequest, TItem> behavior)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(behavior);
        if (!_streamMessageBehaviors.TryGetValue(typeof(TRequest), out var behaviors))
        {
            behaviors = new List<IStreamBehaviorRegistration>();
            _streamMessageBehaviors.Add(typeof(TRequest), behaviors);
        }

        behaviors.Add(new ClosedStreamBehaviorRegistration<TRequest, TItem>(behavior));
        return this;
    }

    /// <summary>
    /// Registers a streaming behavior type for one request/item pair.
    /// </summary>
    public FluxBuilder UseStream<TRequest, TItem, TBehavior>()
        where TRequest : IStreamRequest<TItem>
        where TBehavior : IFluxStreamBehavior<TRequest, TItem>, new() =>
        UseStream<TRequest, TItem>(new TBehavior());

    /// <summary>
    /// Registers a closed generic behavior type definition, such as <c>AuditBehavior&lt;,&gt;</c>,
    /// globally. It is closed and constructed once per request pipeline during <see cref="Build"/>.
    /// </summary>
    public FluxBuilder UseOpenGeneric(Type openBehaviorType)
    {
        ArgumentNullException.ThrowIfNull(openBehaviorType);
        if (!openBehaviorType.IsGenericTypeDefinition
            || openBehaviorType.GetGenericArguments().Length != 2
            || openBehaviorType.IsAbstract)
        {
            throw new ArgumentException(
                "The behavior must be a non-abstract open generic type with two type parameters.",
                nameof(openBehaviorType));
        }

        _globalBehaviors.Add(new OpenGenericBehaviorRegistration(openBehaviorType));
        return this;
    }

    /// <summary>
    /// Registers a per-message validation extension point.
    /// Validators run after global behaviors and before other per-message behaviors and the handler.
    /// </summary>
    public FluxBuilder UseValidator<TMessage, TResult>(IFluxValidator<TMessage> validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        var behaviors = GetMessageBehaviors(typeof(TMessage));
        var insertionIndex = 0;
        while (insertionIndex < behaviors.Count
            && behaviors[insertionIndex] is IValidatorBehaviorRegistration)
        {
            insertionIndex++;
        }

        behaviors.Insert(insertionIndex, new ValidatorBehaviorRegistration<TMessage, TResult>(validator));
        return this;
    }

    /// <summary>
    /// Registers an asynchronous handler for a command that does not return a result.
    /// </summary>
    public FluxBuilder Handle<TCommand>(
        Func<TCommand, CancellationToken, ValueTask> handler)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TCommand, Unit>(
            (command, cancellationToken) => ToUnit(handler(command, cancellationToken))),
            HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers an asynchronous handler for a request.
    /// </summary>
    public FluxBuilder Handle<TRequest, TResult>(
        Func<TRequest, CancellationToken, ValueTask<TResult>> handler)
        where TRequest : IRequest<TResult>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TRequest, TResult>(handler), GetHandlerKind<TRequest>());
        return this;
    }

    internal FluxBuilder HandleWithMetadata<TRequest, TResult>(
        Func<TRequest, CancellationToken, ValueTask<TResult>> handler,
        FluxRegistrationMetadata metadata)
        where TRequest : IRequest<TResult>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(
            new RequestInvoker<TRequest, TResult>(handler, metadata: metadata),
            GetHandlerKind<TRequest>());
        return this;
    }

    /// <summary>
    /// Registers a lazy asynchronous stream handler.
    /// </summary>
    public FluxBuilder HandleStream<TRequest, TItem>(
        Func<TRequest, CancellationToken, IAsyncEnumerable<TItem>> handler)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddStream(new StreamInvoker<TRequest, TItem>(handler));
        return this;
    }

    internal FluxBuilder HandleStreamWithMetadata<TRequest, TItem>(
        Func<TRequest, CancellationToken, IAsyncEnumerable<TItem>> handler,
        FluxRegistrationMetadata metadata)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddStream(new StreamInvoker<TRequest, TItem>(handler, metadata: metadata));
        return this;
    }

    internal FluxBuilder UseWithMetadata<TMessage, TResult>(
        IFluxBehavior<TMessage, TResult> behavior,
        string implementationType,
        string? lifetime)
    {
        ArgumentNullException.ThrowIfNull(behavior);
        GetMessageBehaviors(typeof(TMessage)).Add(
            new ClosedBehaviorRegistration<TMessage, TResult>(behavior, implementationType, lifetime));
        return this;
    }

    internal FluxBuilder UseStreamWithMetadata<TRequest, TItem>(
        IFluxStreamBehavior<TRequest, TItem> behavior,
        string implementationType,
        string? lifetime)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(behavior);
        if (!_streamMessageBehaviors.TryGetValue(typeof(TRequest), out var behaviors))
        {
            behaviors = new List<IStreamBehaviorRegistration>();
            _streamMessageBehaviors.Add(typeof(TRequest), behaviors);
        }

        behaviors.Add(
            new ClosedStreamBehaviorRegistration<TRequest, TItem>(behavior, implementationType, lifetime));
        return this;
    }

    internal FluxBuilder HandleEventWithMetadata<TEvent>(
        Func<TEvent, CancellationToken, ValueTask> handler,
        FluxRegistrationMetadata metadata)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddEvent(new EventInvoker<TEvent>(handler, metadata));
        return this;
    }

    /// <summary>
    /// Registers a synchronous handler for a command that does not return a result.
    /// </summary>
    public FluxBuilder HandleSync<TCommand>(Action<TCommand> handler)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TCommand, Unit>(
            (command, _) =>
            {
                handler(command);
                return new ValueTask<Unit>(Unit.Value);
            }), HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers a synchronous handler for a request.
    /// </summary>
    public FluxBuilder HandleSync<TRequest, TResult>(Func<TRequest, TResult> handler)
        where TRequest : IRequest<TResult>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TRequest, TResult>(
            (request, _) => new ValueTask<TResult>(handler(request))), GetHandlerKind<TRequest>());
        return this;
    }

    /// <summary>
    /// Registers an asynchronous handler for a published event.
    /// Multiple handlers may be registered for the same event type.
    /// </summary>
    public FluxBuilder HandleEvent<TEvent>(
        Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddEvent(new EventInvoker<TEvent>(handler));
        return this;
    }

    /// <summary>
    /// Registers an asynchronous event handler.
    /// </summary>
    public FluxBuilder Subscribe<TEvent>(IEventHandler<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>(handler.Handle);
    }

    /// <summary>
    /// Registers an asynchronous event handler.
    /// </summary>
    public FluxBuilder Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : IEvent =>
        HandleEvent(handler);

    /// <summary>
    /// Registers a synchronous event handler.
    /// </summary>
    public FluxBuilder SubscribeSync<TEvent>(Action<TEvent> handler)
        where TEvent : IEvent =>
        HandleEventSync(handler);

    /// <summary>
    /// Registers a synchronous event handler that receives a cancellation token.
    /// </summary>
    public FluxBuilder SubscribeSync<TEvent>(Action<TEvent, CancellationToken> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddEvent(new EventInvoker<TEvent>((@event, cancellationToken) =>
        {
            handler(@event, cancellationToken);
            return ValueTask.CompletedTask;
        }));
        return this;
    }

    /// <summary>
    /// Registers a synchronous handler for a published event.
    /// Multiple handlers may be registered for the same event type.
    /// </summary>
    public FluxBuilder HandleEventSync<TEvent>(Action<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddEvent(new EventInvoker<TEvent>((@event, _) =>
        {
            handler(@event);
            return ValueTask.CompletedTask;
        }));
        return this;
    }

    /// <summary>
    /// Registers a request handler type. A new handler is constructed for each request.
    /// </summary>
    public FluxBuilder Register<TRequest, TResult, THandler>()
        where TRequest : IRequest<TResult>
        where THandler : IRequestHandler<TRequest, TResult>, new()
    {
        AddRequest(new RequestInvoker<TRequest, TResult>(
            (request, cancellationToken) => new THandler().Handle(request, cancellationToken),
            metadata: new FluxRegistrationMetadata(
                "HandlerType",
                typeof(THandler).FullName,
                "PerDispatch")),
            GetHandlerKind<TRequest>());
        return this;
    }

    /// <summary>
    /// Registers an existing request handler instance.
    /// </summary>
    public FluxBuilder Register<TRequest, TResult>(IRequestHandler<TRequest, TResult> handler)
        where TRequest : IRequest<TResult>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TRequest, TResult>(
            handler.Handle,
            metadata: new FluxRegistrationMetadata(
                "Instance",
                handler.GetType().FullName,
                "CallerOwned")), GetHandlerKind<TRequest>());
        return this;
    }

    /// <summary>
    /// Registers a request-handler factory. The factory is called for every request.
    /// </summary>
    public FluxBuilder Register<TRequest, TResult>(
        Func<IRequestHandler<TRequest, TResult>> factory)
        where TRequest : IRequest<TResult>
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddRequest(new RequestInvoker<TRequest, TResult>((request, cancellationToken) =>
        {
            var handler = factory();
            if (handler is null)
            {
                throw NullFactoryResult(typeof(TRequest), typeof(TResult), typeof(IRequestHandler<TRequest, TResult>));
            }

            return handler.Handle(request, cancellationToken);
        }, metadata: new FluxRegistrationMetadata("Factory", null, "PerDispatch")), GetHandlerKind<TRequest>());
        return this;
    }

    /// <summary>
    /// Registers a streaming handler type. A new handler is constructed for each enumeration.
    /// </summary>
    public FluxBuilder RegisterStream<TRequest, TItem, THandler>()
        where TRequest : IStreamRequest<TItem>
        where THandler : IStreamRequestHandler<TRequest, TItem>, new()
    {
        AddStream(new StreamInvoker<TRequest, TItem>(
            (request, cancellationToken) => new THandler().Handle(request, cancellationToken),
            metadata: new FluxRegistrationMetadata(
                "HandlerType",
                typeof(THandler).FullName,
                "PerEnumeration")));
        return this;
    }

    /// <summary>
    /// Registers an existing streaming handler instance.
    /// </summary>
    public FluxBuilder RegisterStream<TRequest, TItem>(
        IStreamRequestHandler<TRequest, TItem> handler)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddStream(new StreamInvoker<TRequest, TItem>(
            handler.Handle,
            metadata: new FluxRegistrationMetadata(
                "Instance",
                handler.GetType().FullName,
                "CallerOwned")));
        return this;
    }

    /// <summary>
    /// Registers a streaming-handler factory. The factory is called for every enumeration.
    /// </summary>
    public FluxBuilder RegisterStream<TRequest, TItem>(
        Func<IStreamRequestHandler<TRequest, TItem>> factory)
        where TRequest : IStreamRequest<TItem>
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddStream(new StreamInvoker<TRequest, TItem>((request, cancellationToken) =>
        {
            var handler = factory();
            if (handler is null)
            {
                throw NullFactoryResult(
                    typeof(TRequest), typeof(IAsyncEnumerable<TItem>), typeof(IStreamRequestHandler<TRequest, TItem>));
            }

            return handler.Handle(request, cancellationToken);
        }, metadata: new FluxRegistrationMetadata("Factory", null, "PerEnumeration")));
        return this;
    }

    /// <summary>
    /// Registers a command-handler type. A new handler is constructed for each command.
    /// </summary>
    public FluxBuilder Register<TCommand, THandler>()
        where TCommand : ICommand
        where THandler : ICommandHandler<TCommand>, new()
    {
        AddRequest(new RequestInvoker<TCommand, Unit>(
            (command, cancellationToken) => ToUnit(new THandler().Handle(command, cancellationToken)),
            metadata: new FluxRegistrationMetadata(
                "HandlerType",
                typeof(THandler).FullName,
                "PerDispatch")),
            HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers an existing command-handler instance.
    /// </summary>
    public FluxBuilder Register<TCommand>(ICommandHandler<TCommand> handler)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TCommand, Unit>(
            (command, cancellationToken) => ToUnit(handler.Handle(command, cancellationToken)),
            metadata: new FluxRegistrationMetadata(
                "Instance",
                handler.GetType().FullName,
                "CallerOwned")),
            HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers a command-handler factory. The factory is called for every command.
    /// </summary>
    public FluxBuilder Register<TCommand>(Func<ICommandHandler<TCommand>> factory)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddRequest(new RequestInvoker<TCommand, Unit>((command, cancellationToken) =>
        {
            var handler = factory();
            if (handler is null)
            {
                throw NullFactoryResult(typeof(TCommand), typeof(Unit), typeof(ICommandHandler<TCommand>));
            }

            return ToUnit(handler.Handle(command, cancellationToken));
        }, metadata: new FluxRegistrationMetadata("Factory", null, "PerDispatch")), HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers an existing command-handler instance that returns a result.
    /// </summary>
    public FluxBuilder Register<TCommand, TResult>(ICommandHandler<TCommand, TResult> handler)
        where TCommand : ICommand<TResult>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TCommand, TResult>(
            handler.Handle,
            metadata: new FluxRegistrationMetadata(
                "Instance",
                handler.GetType().FullName,
                "CallerOwned")), HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers a result-producing command-handler factory. The factory is called for every command.
    /// </summary>
    public FluxBuilder Register<TCommand, TResult>(
        Func<ICommandHandler<TCommand, TResult>> factory)
        where TCommand : ICommand<TResult>
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddRequest(new RequestInvoker<TCommand, TResult>((command, cancellationToken) =>
        {
            var handler = factory();
            if (handler is null)
            {
                throw NullFactoryResult(
                    typeof(TCommand), typeof(TResult), typeof(ICommandHandler<TCommand, TResult>));
            }

            return handler.Handle(command, cancellationToken);
        }, metadata: new FluxRegistrationMetadata("Factory", null, "PerDispatch")), HandlerKind.Command);
        return this;
    }

    /// <summary>
    /// Registers an existing query-handler instance.
    /// </summary>
    public FluxBuilder Register<TQuery, TResult>(IQueryHandler<TQuery, TResult> handler)
        where TQuery : IQuery<TResult>
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddRequest(new RequestInvoker<TQuery, TResult>(
            handler.Handle,
            metadata: new FluxRegistrationMetadata(
                "Instance",
                handler.GetType().FullName,
                "CallerOwned")), HandlerKind.Query);
        return this;
    }

    /// <summary>
    /// Registers a query-handler factory. The factory is called for every query.
    /// </summary>
    public FluxBuilder Register<TQuery, TResult>(Func<IQueryHandler<TQuery, TResult>> factory)
        where TQuery : IQuery<TResult>
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddRequest(new RequestInvoker<TQuery, TResult>((query, cancellationToken) =>
        {
            var handler = factory();
            if (handler is null)
            {
                throw NullFactoryResult(
                    typeof(TQuery), typeof(TResult), typeof(IQueryHandler<TQuery, TResult>));
            }

            return handler.Handle(query, cancellationToken);
        }, metadata: new FluxRegistrationMetadata("Factory", null, "PerDispatch")), HandlerKind.Query);
        return this;
    }

    /// <summary>
    /// Registers an event-handler type. A new handler is constructed for each event.
    /// </summary>
    public FluxBuilder RegisterEvent<TEvent, THandler>()
        where TEvent : IEvent
        where THandler : IEventHandler<TEvent>, new()
    {
        AddEvent(new EventInvoker<TEvent>(
            (message, cancellationToken) => new THandler().Handle(message, cancellationToken),
            new FluxRegistrationMetadata(
                "HandlerType",
                typeof(THandler).FullName,
                "PerPublication")));
        return this;
    }

    /// <summary>
    /// Registers an existing event-handler instance.
    /// </summary>
    public FluxBuilder RegisterEvent<TEvent>(IEventHandler<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        AddEvent(new EventInvoker<TEvent>(
            handler.Handle,
            new FluxRegistrationMetadata(
                "Instance",
                handler.GetType().FullName,
                "CallerOwned")));
        return this;
    }

    /// <summary>
    /// Registers an event-handler factory. The factory is called for every event.
    /// </summary>
    public FluxBuilder RegisterEvent<TEvent>(Func<IEventHandler<TEvent>> factory)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(factory);
        AddEvent(new EventInvoker<TEvent>((message, cancellationToken) =>
        {
            var handler = factory();
            if (handler is null)
            {
                throw NullFactoryResult(
                    typeof(TEvent), null, typeof(IEventHandler<TEvent>));
            }

            return handler.Handle(message, cancellationToken);
        }, new FluxRegistrationMetadata("Factory", null, "PerPublication")));
        return this;
    }

    /// <summary>
    /// Builds a Flux instance backed by an immutable snapshot of the current registrations.
    /// </summary>
    public IFlux Build()
    {
        var requests = _requestHandlers.ToFrozenDictionary();
        var events = _eventHandlers.ToFrozenDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray());
        var globalBehaviors = _globalBehaviors.ToArray();
        var messageBehaviors = _messageBehaviors.ToFrozenDictionary(
            pair => pair.Key,
            pair => pair.Value.ToArray());
        var globalStreamBehaviors = _globalStreamBehaviors.ToArray();
        var streams = new Dictionary<Type, IStreamInvoker>(_streamHandlers.Count);
        foreach (var (messageType, handler) in _streamHandlers)
        {
            _streamMessageBehaviors.TryGetValue(messageType, out var registeredBehaviors);
            streams.Add(messageType, handler.BindPipeline(
                globalStreamBehaviors,
                registeredBehaviors?.ToArray() ?? Array.Empty<IStreamBehaviorRegistration>(),
                _runtimeOptions));
        }
        return new FluxRuntime(
            requests,
            streams.ToFrozenDictionary(),
            events,
            _eventPublicationOptions,
            _runtimeOptions,
            globalBehaviors,
            messageBehaviors,
            _retryOptions);
    }

    private void AddRequest(IRequestInvoker invoker, HandlerKind kind)
    {
        var messageType = invoker.MessageType;
        if (!_requestHandlers.TryAdd(messageType, invoker))
        {
            throw new DuplicateHandlerException(messageType, kind);
        }
    }

    private void AddStream(IStreamInvoker invoker)
    {
        if (!_streamHandlers.TryAdd(invoker.MessageType, invoker))
        {
            throw new DuplicateHandlerException(invoker.MessageType, HandlerKind.Stream);
        }
    }

    private void AddEvent(IEventInvoker invoker)
    {
        if (!_eventHandlers.TryGetValue(invoker.MessageType, out var handlers))
        {
            handlers = new List<IEventInvoker>();
            _eventHandlers.Add(invoker.MessageType, handlers);
        }

        handlers.Add(invoker);
    }

    private List<IBehaviorRegistration> GetMessageBehaviors(Type messageType)
    {
        if (!_messageBehaviors.TryGetValue(messageType, out var behaviors))
        {
            behaviors = new List<IBehaviorRegistration>();
            _messageBehaviors.Add(messageType, behaviors);
        }

        return behaviors;
    }

    private static HandlerKind GetHandlerKind<TRequest>()
    {
        if (typeof(ICommand).IsAssignableFrom(typeof(TRequest)))
        {
            return HandlerKind.Command;
        }

        if (typeof(ICommand<>).IsAssignableFromGeneric(typeof(TRequest)))
        {
            return HandlerKind.Command;
        }

        if (typeof(IQuery<>).IsAssignableFromGeneric(typeof(TRequest)))
        {
            return HandlerKind.Query;
        }

        return HandlerKind.Request;
    }

    private static InvalidHandlerRegistrationException NullFactoryResult(
        Type messageType,
        Type? responseType,
        Type handlerType) =>
        new(messageType, responseType, null, handlerType, "the handler factory returned null.");

    private static ValueTask<Unit> ToUnit(ValueTask operation)
    {
        if (operation.IsCompletedSuccessfully)
        {
            operation.GetAwaiter().GetResult();
            return new ValueTask<Unit>(Unit.Value);
        }

        return AwaitUnit(operation);
    }

    private static async ValueTask<Unit> AwaitUnit(ValueTask operation)
    {
        await operation.ConfigureAwait(false);
        return Unit.Value;
    }
}

internal static class TypeExtensions
{
    internal static bool IsAssignableFromGeneric(this Type genericTypeDefinition, Type type)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == genericTypeDefinition)
        {
            return true;
        }

        foreach (var implementedInterface in type.GetInterfaces())
        {
            if (implementedInterface.IsGenericType
                && implementedInterface.GetGenericTypeDefinition() == genericTypeDefinition)
            {
                return true;
            }
        }

        return false;
    }
}
