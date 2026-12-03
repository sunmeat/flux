using System.Collections.Frozen;
using System.Threading;
using System.Threading.Tasks;

namespace Sunmeat.Flux;

internal interface IRequestInvoker
{
    Type MessageType { get; }

    Type ResponseType { get; }
}

internal interface IRequestInvoker<TResult> : IRequestInvoker
{
    ValueTask<TResult> Invoke(object request, CancellationToken cancellationToken);
}

internal sealed class RequestInvoker<TRequest, TResult> : IRequestInvoker<TResult>
    where TRequest : IRequest<TResult>
{
    private readonly Func<TRequest, CancellationToken, ValueTask<TResult>> _handler;

    internal RequestInvoker(Func<TRequest, CancellationToken, ValueTask<TResult>> handler)
    {
        _handler = handler;
    }

    public Type MessageType => typeof(TRequest);

    public Type ResponseType => typeof(TResult);

    public ValueTask<TResult> Invoke(object request, CancellationToken cancellationToken) =>
        _handler((TRequest)request, cancellationToken);
}

internal interface IEventInvoker
{
    Type MessageType { get; }

    ValueTask Invoke(object @event, CancellationToken cancellationToken);
}

internal sealed class EventInvoker<TEvent> : IEventInvoker
    where TEvent : IEvent
{
    private readonly Func<TEvent, CancellationToken, ValueTask> _handler;

    internal EventInvoker(Func<TEvent, CancellationToken, ValueTask> handler)
    {
        _handler = handler;
    }

    public Type MessageType => typeof(TEvent);

    public ValueTask Invoke(object @event, CancellationToken cancellationToken) =>
        _handler((TEvent)@event, cancellationToken);
}

internal sealed class FluxRuntime : IFlux, IEventBus
{
    private readonly FrozenDictionary<Type, IRequestInvoker> _requestHandlers;
    private readonly FrozenDictionary<Type, IEventInvoker[]> _eventHandlers;

    internal FluxRuntime(
        FrozenDictionary<Type, IRequestInvoker> requestHandlers,
        FrozenDictionary<Type, IEventInvoker[]> eventHandlers)
    {
        _requestHandlers = requestHandlers;
        _eventHandlers = eventHandlers;
    }

    public ValueTask SendAsync<TCommand>(
        TCommand command,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(command);
        var result = SendRequest<Unit>(command, HandlerKind.Command, cancellationToken);
        if (result.IsCompletedSuccessfully)
        {
            result.GetAwaiter().GetResult();
            return ValueTask.CompletedTask;
        }

        return AwaitCommand(result);
    }

    public ValueTask<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken = default) =>
        SendRequest<TResult>(command, HandlerKind.Command, cancellationToken);

    public ValueTask<TResult> SendAsync<TResult>(
        IRequest<TResult> request,
        CancellationToken cancellationToken = default) =>
        SendRequest<TResult>(request, HandlerKind.Request, cancellationToken);

    public ValueTask<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken = default) =>
        SendRequest<TResult>(query, HandlerKind.Query, cancellationToken);

    public ValueTask PublishAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(@event);
        return PublishEvent(@event, cancellationToken);
    }

    public ValueTask Publish<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent =>
        PublishAsync(@event, cancellationToken);

    private ValueTask<TResult> SendRequest<TResult>(
        object request,
        HandlerKind kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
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

        return invoker.Invoke(request, cancellationToken);
    }

    private ValueTask PublishEvent<TEvent>(TEvent @event, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        if (!_eventHandlers.TryGetValue(@event.GetType(), out var handlers) || handlers.Length == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.CompletedTask;
        }

        cancellationToken.ThrowIfCancellationRequested();
        for (var index = 0; index < handlers.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var operation = handlers[index].Invoke(@event, cancellationToken);
            if (!operation.IsCompletedSuccessfully)
            {
                return PublishRemaining(@event, handlers, index, operation, cancellationToken);
            }

            operation.GetAwaiter().GetResult();
        }

        return ValueTask.CompletedTask;
    }

    private static async ValueTask PublishRemaining<TEvent>(
        TEvent @event,
        IEventInvoker[] handlers,
        int currentIndex,
        ValueTask currentOperation,
        CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        await currentOperation.ConfigureAwait(false);
        for (var index = currentIndex + 1; index < handlers.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await handlers[index].Invoke(@event, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask AwaitCommand(ValueTask<Unit> operation)
    {
        await operation.ConfigureAwait(false);
    }
}
