using System.Threading;
using System.Threading.Tasks;

namespace Sunmeat.Flux;

/// <summary>
/// Sends requests to their single registered handler.
/// </summary>
public interface ISender
{
    /// <summary>
    /// Sends a request and returns its response.
    /// </summary>
    /// <typeparam name="TResponse">The response type.</typeparam>
    /// <param name="request">The request to send.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The response.</returns>
    ValueTask<TResponse> Send<TResponse>(
        IRequest<TResponse> request,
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
    /// <typeparam name="TNotification">The notification type.</typeparam>
    /// <param name="notification">The notification to publish.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A value task that represents the publish operation.</returns>
    ValueTask Publish<TNotification>(
        TNotification notification,
        CancellationToken cancellationToken = default)
        where TNotification : INotification;
}

/// <summary>
/// Combines request sending and notification publishing.
/// </summary>
public interface IMediator : ISender, IPublisher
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
