namespace Sunmeat.Flux;

/// <summary>
/// Immutable metadata and nesting information for one message dispatch.
/// </summary>
public sealed record FluxContext
{
    private FluxContext(Guid messageId, Guid correlationId, Guid? causationId, int dispatchDepth)
    {
        MessageId = messageId;
        CorrelationId = correlationId;
        CausationId = causationId;
        DispatchDepth = dispatchDepth;
    }

    /// <summary>Gets the unique identifier of this message.</summary>
    public Guid MessageId { get; }

    /// <summary>Gets the identifier shared by related messages.</summary>
    public Guid CorrelationId { get; }

    /// <summary>Gets the identifier of the message that caused this message, if any.</summary>
    public Guid? CausationId { get; }

    /// <summary>Gets the zero-based nesting depth of this dispatch.</summary>
    public int DispatchDepth { get; }

    /// <summary>Creates a root context with a new message and correlation identifier.</summary>
    public static FluxContext Create()
    {
        var messageId = Guid.NewGuid();
        return new FluxContext(messageId, messageId, null, 0);
    }

    /// <summary>Creates a nested context caused by this message.</summary>
    public FluxContext CreateChild() =>
        new(Guid.NewGuid(), CorrelationId, MessageId, checked(DispatchDepth + 1));

    /// <summary>Creates a root context with a caller-provided correlation identifier.</summary>
    public static FluxContext Create(Guid correlationId)
    {
        if (correlationId == Guid.Empty)
        {
            throw new ArgumentException("Correlation identifier must not be empty.", nameof(correlationId));
        }

        return new FluxContext(Guid.NewGuid(), correlationId, null, 0);
    }
}

/// <summary>
/// The next delegate in a Flux behavior pipeline.
/// </summary>
/// <typeparam name="TResult">The message result type.</typeparam>
/// <param name="cancellationToken">The cancellation token for the remaining pipeline.</param>
/// <returns>The result from the next pipeline stage.</returns>
public delegate ValueTask<TResult> FluxNext<TResult>(CancellationToken cancellationToken);

/// <summary>
/// Middleware that can inspect, transform, short-circuit, or delegate message execution.
/// </summary>
public interface IFluxBehavior
{
}

/// <summary>
/// Typed middleware for a message and its result.
/// </summary>
/// <typeparam name="TMessage">The message type.</typeparam>
/// <typeparam name="TResult">The result type.</typeparam>
public interface IFluxBehavior<TMessage, TResult> : IFluxBehavior
{
    /// <summary>Runs behavior before and/or after the remaining message pipeline.</summary>
    ValueTask<TResult> Handle(
        TMessage message,
        FluxContext context,
        FluxNext<TResult> next,
        CancellationToken cancellationToken);
}

/// <summary>
/// An optional validation extension point that can reject a message before handler execution.
/// </summary>
/// <typeparam name="TMessage">The message type to validate.</typeparam>
public interface IFluxValidator<in TMessage>
{
    /// <summary>Validates a message and throws when it is invalid.</summary>
    ValueTask Validate(TMessage message, FluxContext context, CancellationToken cancellationToken);
}
