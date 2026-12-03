using System.Threading;
using System.Threading.Tasks;

namespace Sunmeat.Flux;

/// <summary>
/// Sends requests to their single registered handler.
/// </summary>
public interface ISender
{
    /// <summary>
    /// Sends a command that does not return a result.
    /// </summary>
    /// <typeparam name="TCommand">The command type.</typeparam>
    /// <param name="command">The command to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="context">Optional immutable dispatch context.</param>
    /// <returns>A value task that represents command handling.</returns>
    ValueTask SendAsync<TCommand>(
        TCommand command,
        CancellationToken cancellationToken = default,
        FluxContext? context = null)
        where TCommand : ICommand;

    /// <summary>
    /// Sends a command and returns its result.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="command">The command to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="context">Optional immutable dispatch context.</param>
    /// <returns>The command result.</returns>
    ValueTask<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken = default,
        FluxContext? context = null);

    /// <summary>
    /// Sends a request and returns its result.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="request">The request to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="context">Optional immutable dispatch context.</param>
    /// <returns>The request result.</returns>
    ValueTask<TResult> SendAsync<TResult>(
        IRequest<TResult> request,
        CancellationToken cancellationToken = default,
        FluxContext? context = null);

    /// <summary>
    /// Executes a query and returns its result.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="query">The query to execute.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="context">Optional immutable dispatch context.</param>
    /// <returns>The query result.</returns>
    ValueTask<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken = default,
        FluxContext? context = null);

    /// <summary>
    /// Starts a lazy stream request. Each enumeration invokes the handler again.
    /// </summary>
    /// <typeparam name="TItem">The stream item type.</typeparam>
    /// <param name="request">The streaming request.</param>
    /// <param name="cancellationToken">The dispatch cancellation token.</param>
    /// <param name="context">Optional immutable dispatch context.</param>
    /// <returns>A lazily enumerated stream.</returns>
    /// <exception cref="NotSupportedException">
    /// The sender implementation does not support streaming requests.
    /// </exception>
    IAsyncEnumerable<TItem> StreamAsync<TItem>(
        IStreamRequest<TItem> request,
        CancellationToken cancellationToken = default,
        FluxContext? context = null) =>
        throw new NotSupportedException("This sender implementation does not support stream requests.");
}

/// <summary>
/// Publishes events to their registered handlers.
/// </summary>
public interface IPublisher
{
    /// <summary>
    /// Publishes an event.
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="event">The event to publish.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A value task containing the outcome report for all subscribers.</returns>
    ValueTask<PublicationReport> PublishAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent;
}

/// <summary>
/// Combines typed request sending and event publishing.
/// </summary>
public interface IFlux : ISender, IEventBus
{
}

/// <summary>
/// Publishes events independently of request-response dispatch.
/// </summary>
public interface IEventBus : IPublisher
{
    /// <summary>
    /// Subscribes an event handler.
    /// </summary>
    /// <typeparam name="TEvent">The exact event type to subscribe to.</typeparam>
    /// <param name="handler">The event handler instance.</param>
    /// <returns>A subscription that can be disposed to unsubscribe.</returns>
    IDisposable Subscribe<TEvent>(IEventHandler<TEvent> handler)
        where TEvent : IEvent;

    /// <summary>
    /// Subscribes an asynchronous event handler.
    /// </summary>
    /// <typeparam name="TEvent">The exact event type to subscribe to.</typeparam>
    /// <param name="handler">The event handler delegate.</param>
    /// <returns>A subscription that can be disposed to unsubscribe.</returns>
    IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : IEvent;

    /// <summary>
    /// Subscribes a synchronous event handler.
    /// </summary>
    /// <typeparam name="TEvent">The exact event type to subscribe to.</typeparam>
    /// <param name="handler">The event handler delegate.</param>
    /// <returns>A subscription that can be disposed to unsubscribe.</returns>
    IDisposable SubscribeSync<TEvent>(Action<TEvent> handler)
        where TEvent : IEvent;

    /// <summary>
    /// Subscribes a synchronous event handler that receives a cancellation token.
    /// </summary>
    /// <typeparam name="TEvent">The exact event type to subscribe to.</typeparam>
    /// <param name="handler">The event handler delegate.</param>
    /// <returns>A subscription that can be disposed to unsubscribe.</returns>
    IDisposable SubscribeSync<TEvent>(Action<TEvent, CancellationToken> handler)
        where TEvent : IEvent;
}
