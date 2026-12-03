namespace Sunmeat.Flux;

/// <summary>
/// Identifies the kind of message associated with a handler registration error.
/// </summary>
public enum HandlerKind
{
    /// <summary>A general request or command-shaped request.</summary>
    Request,

    /// <summary>A state-changing command.</summary>
    Command,

    /// <summary>A read-only query.</summary>
    Query,

    /// <summary>A streaming request.</summary>
    Stream,

    /// <summary>A published event.</summary>
    Event
}

/// <summary>
/// The requested message has no registered handler.
/// </summary>
public sealed class MissingHandlerException : InvalidOperationException
{
    /// <summary>
    /// Initializes a missing-handler exception.
    /// </summary>
    /// <param name="messageType">The concrete message type.</param>
    /// <param name="responseType">The requested response type, if any.</param>
    /// <param name="handlerKind">The message category.</param>
    public MissingHandlerException(Type messageType, Type? responseType, HandlerKind handlerKind)
        : base($"No {handlerKind} handler is registered for message '{messageType}'.")
    {
        MessageType = messageType;
        ResponseType = responseType;
        HandlerKind = handlerKind;
    }

    /// <summary>Gets the concrete type of the message without a handler.</summary>
    public Type MessageType { get; }

    /// <summary>Gets the requested response type, if any.</summary>
    public Type? ResponseType { get; }

    /// <summary>Gets the category of the message without a handler.</summary>
    public HandlerKind HandlerKind { get; }
}

/// <summary>
/// A request message type has more than one handler registration.
/// </summary>
public sealed class DuplicateHandlerException : InvalidOperationException
{
    /// <summary>
    /// Initializes a duplicate-handler exception.
    /// </summary>
    /// <param name="messageType">The concrete message type with duplicate registrations.</param>
    /// <param name="handlerKind">The message category.</param>
    public DuplicateHandlerException(Type messageType, HandlerKind handlerKind)
        : base($"A {handlerKind} handler is already registered for message '{messageType}'.")
    {
        MessageType = messageType;
        HandlerKind = handlerKind;
    }

    /// <summary>Gets the concrete type with duplicate registrations.</summary>
    public Type MessageType { get; }

    /// <summary>Gets the category of the message with duplicate registrations.</summary>
    public HandlerKind HandlerKind { get; }
}

/// <summary>
/// A registered handler has an incompatible response type or its factory returned null.
/// </summary>
public sealed class InvalidHandlerRegistrationException : InvalidOperationException
{
    /// <summary>
    /// Initializes an invalid-handler-registration exception.
    /// </summary>
    /// <param name="messageType">The concrete message type.</param>
    /// <param name="expectedResponseType">The response type expected by the call.</param>
    /// <param name="registeredResponseType">The response type of the registered handler.</param>
    /// <param name="handlerType">The registered handler type, if known.</param>
    /// <param name="reason">The registration failure details.</param>
    public InvalidHandlerRegistrationException(
        Type messageType,
        Type? expectedResponseType,
        Type? registeredResponseType,
        Type? handlerType,
        string reason)
        : base($"Invalid handler registration for message '{messageType}': {reason}")
    {
        MessageType = messageType;
        ExpectedResponseType = expectedResponseType;
        RegisteredResponseType = registeredResponseType;
        HandlerType = handlerType;
        Reason = reason;
    }

    /// <summary>Gets the concrete message type.</summary>
    public Type MessageType { get; }

    /// <summary>Gets the response type expected by the call.</summary>
    public Type? ExpectedResponseType { get; }

    /// <summary>Gets the response type of the registered handler.</summary>
    public Type? RegisteredResponseType { get; }

    /// <summary>Gets the registered handler type, if known.</summary>
    public Type? HandlerType { get; }

    /// <summary>Gets the reason the registration is invalid.</summary>
    public string Reason { get; }
}

/// <summary>
/// The nested message dispatch exceeded the configured maximum depth.
/// </summary>
public sealed class FluxRecursionLimitException : InvalidOperationException
{
    /// <summary>Initializes an exception for a dispatch that exceeded the nesting limit.</summary>
    public FluxRecursionLimitException(int maximumDepth, int actualDepth)
        : base($"Message dispatch depth {actualDepth} exceeds the configured maximum of {maximumDepth}.")
    {
        MaximumDepth = maximumDepth;
        ActualDepth = actualDepth;
    }

    /// <summary>Gets the configured maximum dispatch depth.</summary>
    public int MaximumDepth { get; }

    /// <summary>Gets the rejected dispatch depth.</summary>
    public int ActualDepth { get; }
}

/// <summary>
/// A cooperative message timeout expired before the pipeline completed.
/// </summary>
public sealed class FluxTimeoutException : TimeoutException
{
    /// <summary>Initializes an exception for a timed-out message dispatch.</summary>
    public FluxTimeoutException(Type messageType, TimeSpan timeout)
        : base($"Message '{messageType}' did not complete within {timeout}.")
    {
        MessageType = messageType;
        Timeout = timeout;
    }

    /// <summary>Gets the concrete type of the message that timed out.</summary>
    public Type MessageType { get; }

    /// <summary>Gets the configured timeout.</summary>
    public TimeSpan Timeout { get; }
}
