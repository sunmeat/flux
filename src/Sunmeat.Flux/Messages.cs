namespace Sunmeat.Flux;

/// <summary>
/// Identifies a message handled by the Flux messaging abstractions.
/// </summary>
public interface IMessage
{
}

/// <summary>
/// A request handled by one handler and producing a response.
/// </summary>
/// <typeparam name="TResponse">The response type.</typeparam>
public interface IRequest<out TResponse> : IMessage
{
}

/// <summary>
/// A command that changes application state.
/// </summary>
public interface ICommand : ICommand<Unit>
{
}

/// <summary>
/// A command that changes application state and produces a response.
/// </summary>
/// <typeparam name="TResponse">The response type.</typeparam>
public interface ICommand<out TResponse> : IRequest<TResponse>
{
}

/// <summary>
/// A query that reads application state and produces a response.
/// </summary>
/// <typeparam name="TResponse">The response type.</typeparam>
public interface IQuery<out TResponse> : IRequest<TResponse>
{
}

/// <summary>
/// A request that produces a lazily enumerated stream of items.
/// </summary>
/// <typeparam name="TItem">The stream item type.</typeparam>
public interface IStreamRequest<out TItem> : IMessage
{
}

/// <summary>
/// A message that can be delivered to multiple local handlers.
/// </summary>
public interface INotification : IMessage
{
}

/// <summary>
/// A domain or integration event that can be published through an event bus.
/// </summary>
public interface IEvent : INotification
{
}
