namespace Sunmeat.Flux;

/// <summary>
/// Selects how an event publication invokes its subscribers.
/// </summary>
public enum EventPublicationStrategy
{
    /// <summary>Invokes handlers in registration order and stops after the first failure.</summary>
    SequentialFailFast,

    /// <summary>Invokes handlers in registration order and continues after handler failures.</summary>
    SequentialContinueOnError,

    /// <summary>Invokes handlers with a bounded number of concurrent workers.</summary>
    BoundedParallel
}

/// <summary>
/// Configures local event publication behavior.
/// </summary>
public sealed record EventPublicationOptions
{
    /// <summary>Gets or initializes the event publication strategy.</summary>
    public EventPublicationStrategy Strategy { get; init; } =
        EventPublicationStrategy.SequentialFailFast;

    /// <summary>Gets or initializes the maximum number of concurrent handlers.</summary>
    public int MaxDegreeOfParallelism { get; init; } = Math.Max(1, Environment.ProcessorCount);

    internal void Validate()
    {
        if (!Enum.IsDefined(Strategy))
        {
            throw new ArgumentOutOfRangeException(nameof(Strategy), Strategy, "Unknown event publication strategy.");
        }

        if (MaxDegreeOfParallelism < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxDegreeOfParallelism),
                MaxDegreeOfParallelism,
                "The maximum degree of parallelism must be greater than zero.");
        }
    }
}

/// <summary>
/// Describes the outcome of invoking one event subscriber.
/// </summary>
public sealed record PublicationResult
{
    internal PublicationResult(int registrationIndex, PublicationStatus status, Exception? exception)
    {
        RegistrationIndex = registrationIndex;
        Status = status;
        Exception = exception;
    }

    /// <summary>Gets the subscriber's zero-based registration index for this event type.</summary>
    public int RegistrationIndex { get; }

    /// <summary>Gets the subscriber's outcome.</summary>
    public PublicationStatus Status { get; }

    /// <summary>Gets the handler exception, if invocation failed or was canceled.</summary>
    public Exception? Exception { get; }
}

/// <summary>
/// Describes a subscriber's publication outcome.
/// </summary>
public enum PublicationStatus
{
    /// <summary>The handler completed successfully.</summary>
    Succeeded,

    /// <summary>The handler threw an exception.</summary>
    Failed,

    /// <summary>The handler or publication was canceled.</summary>
    Canceled,

    /// <summary>The handler was not invoked because publication stopped earlier.</summary>
    Skipped
}

/// <summary>
/// Contains the outcomes of a local event publication.
/// </summary>
public sealed class PublicationReport
{
    private readonly IReadOnlyList<PublicationResult> _results;

    internal PublicationReport(PublicationResult[] results, bool cancellationRequested)
    {
        _results = Array.AsReadOnly(results);
        CancellationRequested = cancellationRequested;
        var failures = results
            .Where(result => result.Status == PublicationStatus.Failed && result.Exception is not null)
            .Select(result => result.Exception!)
            .ToArray();

        if (failures.Length > 0)
        {
            AggregateException = new AggregateException("One or more event handlers failed.", failures);
        }
    }

    /// <summary>Gets the outcomes in subscriber registration order.</summary>
    public IReadOnlyList<PublicationResult> Results => _results;

    /// <summary>Gets whether publication observed a cancellation request.</summary>
    public bool CancellationRequested { get; }

    /// <summary>Gets all handler failures as an aggregate exception, if any occurred.</summary>
    public AggregateException? AggregateException { get; }

    /// <summary>Gets whether the publication was not canceled and all subscribers completed successfully.</summary>
    public bool Succeeded => !CancellationRequested && _results.All(result => result.Status == PublicationStatus.Succeeded);

    /// <summary>
    /// Throws an aggregate exception for handler failures, or an operation-canceled exception
    /// if publication was canceled.
    /// </summary>
    public void ThrowIfFailed()
    {
        if (AggregateException is not null)
        {
            throw AggregateException;
        }

        var canceled = _results.FirstOrDefault(result => result.Status == PublicationStatus.Canceled);
        if (CancellationRequested || canceled is not null)
        {
            var cancellation = canceled?.Exception as OperationCanceledException;
            throw cancellation ?? new OperationCanceledException("Event publication was canceled.");
        }
    }
}
