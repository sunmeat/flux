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
    /// <returns>A value task that represents command handling.</returns>
    ValueTask SendAsync<TCommand>(
        TCommand command,
        CancellationToken cancellationToken = default)
        where TCommand : ICommand;

    /// <summary>
    /// Sends a command and returns its result.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="command">The command to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The command result.</returns>
    ValueTask<TResult> SendAsync<TResult>(
        ICommand<TResult> command,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a request and returns its result.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="request">The request to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The request result.</returns>
    ValueTask<TResult> SendAsync<TResult>(
        IRequest<TResult> request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a query and returns its result.
    /// </summary>
    /// <typeparam name="TResult">The result type.</typeparam>
    /// <param name="query">The query to execute.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query result.</returns>
    ValueTask<TResult> QueryAsync<TResult>(
        IQuery<TResult> query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Publishes notifications to their registered handlers.
/// </summary>
public interface IPublisher
{
    /// <summary>
    /// Publishes a notification.
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="event">The event to publish.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A value task that represents the publish operation.</returns>
    ValueTask PublishAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent;
}

/// <summary>
/// Combines typed request sending and event publishing.
/// </summary>
public interface IFlux : ISender, IPublisher
{
}

/// <summary>
/// Publishes events independently of request-response dispatch.
/// </summary>
public interface IEventBus
{
    /// <summary>
    /// Publishes an event.
    /// </summary>
    /// <typeparam name="TEvent">The event type.</typeparam>
    /// <param name="event">The event to publish.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A value task that represents the publish operation.</returns>
    ValueTask Publish<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent;
}
