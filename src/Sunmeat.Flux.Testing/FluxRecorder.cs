using System.Runtime.CompilerServices;

namespace Sunmeat.Flux.Testing;

/// <summary>Identifies the entry point used to dispatch a recorded message.</summary>
public enum DispatchOperation
{
    /// <summary>A command or request was sent.</summary>
    Send,
    /// <summary>A query was executed.</summary>
    Query,
    /// <summary>A stream began enumeration.</summary>
    Stream,
    /// <summary>An event publication was attempted.</summary>
    Publish
}

/// <summary>An attempted dispatch in entry order, regardless of its final outcome.</summary>
/// <param name="Operation">The invoked entry point.</param>
/// <param name="Message">The original message reference or boxed value.</param>
public sealed record RecordedDispatch(DispatchOperation Operation, IMessage Message);

/// <summary>
/// Records attempts made through the test sender and publisher. The recorder keeps at most
/// <c>capacity</c> messages and evicts the oldest entry on overflow. It retains payload references
/// until eviction or <see cref="Clear"/> and is intended for synthetic test data.
/// </summary>
public sealed class FluxRecorder : ISender, IPublisher
{
    private readonly object _sync = new();
    private readonly Queue<RecordedDispatch> _entries = new();
    private readonly IFlux _dispatcher;
    private readonly int _capacity;

    private FluxRecorder(IFlux dispatcher, int capacity)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        _dispatcher = dispatcher;
        _capacity = capacity;
    }

    /// <summary>
    /// Builds an isolated dispatcher with optional stub registrations. Use the builder to arrange
    /// results, exceptions and cancellation. Unregistered requests retain the normal missing-handler behavior.
    /// </summary>
    public static FluxRecorder Create(Action<FluxBuilder>? configure = null, int capacity = 1_024)
    {
        var builder = Flux.Create();
        configure?.Invoke(builder);
        return new FluxRecorder(builder.Build(), capacity);
    }

    /// <summary>
    /// Records calls to an existing dispatcher and executes its real pipeline.
    /// The caller retains ownership. Dispatches made directly on the wrapped instance are not recorded.
    /// </summary>
    public static FluxRecorder Wrap(IFlux dispatcher, int capacity = 1_024) => new(dispatcher, capacity);

    /// <summary>Gets a stable snapshot of the retained attempts in entry order.</summary>
    public IReadOnlyList<RecordedDispatch> Snapshot()
    {
        lock (_sync)
        {
            return Array.AsReadOnly(_entries.ToArray());
        }
    }

    /// <summary>Releases every retained message reference.</summary>
    public void Clear()
    {
        lock (_sync)
        {
            _entries.Clear();
        }
    }

    /// <summary>Asserts that the retained attempts have exactly the specified runtime types, in order.</summary>
    public void AssertSequence(params Type[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var actual = Snapshot().Select(entry => entry.Message.GetType()).ToArray();
        if (!actual.SequenceEqual(expected))
        {
            var names = string.Join(", ", actual.Select(type => type.Name));
            throw new InvalidOperationException($"Expected the configured dispatch sequence. Recorded types: [{names}].");
        }
    }

    /// <summary>Asserts the number of attempts with the exact runtime message type.</summary>
    public void AssertCount<TMessage>(int expected) where TMessage : IMessage
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expected);
        var actual = Snapshot().Count(entry => entry.Message.GetType() == typeof(TMessage));
        if (expected != actual)
        {
            throw new InvalidOperationException($"Expected {expected} dispatches of {typeof(TMessage).Name}, but recorded {actual}.");
        }
    }

    /// <summary>Asserts that a publication of the specified type matches the optional predicate.</summary>
    public void AssertPublished<TEvent>(Predicate<TEvent>? matches = null) where TEvent : IEvent
    {
        if (!Snapshot().Any(entry => entry.Operation == DispatchOperation.Publish
            && entry.Message is TEvent message && (matches is null || matches(message))))
        {
            throw new InvalidOperationException($"No matching publication of {typeof(TEvent).Name} was recorded.");
        }
    }

    /// <inheritdoc />
    public ValueTask SendAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default, FluxContext? context = null)
        where TCommand : ICommand
    {
        Record(DispatchOperation.Send, command);
        return _dispatcher.SendAsync(command, cancellationToken, context);
    }

    /// <inheritdoc />
    public ValueTask<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default, FluxContext? context = null)
    {
        Record(DispatchOperation.Send, command);
        return _dispatcher.SendAsync(command, cancellationToken, context);
    }

    /// <inheritdoc />
    public ValueTask<TResult> SendAsync<TResult>(IRequest<TResult> request, CancellationToken cancellationToken = default, FluxContext? context = null)
    {
        Record(DispatchOperation.Send, request);
        return _dispatcher.SendAsync(request, cancellationToken, context);
    }

    /// <inheritdoc />
    public ValueTask<TResult> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default, FluxContext? context = null)
    {
        Record(DispatchOperation.Query, query);
        return _dispatcher.QueryAsync(query, cancellationToken, context);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<TItem> StreamAsync<TItem>(IStreamRequest<TItem> request, CancellationToken cancellationToken = default, FluxContext? context = null) =>
        RecordStream(request, cancellationToken, context);

    /// <inheritdoc />
    public ValueTask<PublicationReport> PublishAsync<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        Record(DispatchOperation.Publish, @event);
        return _dispatcher.PublishAsync(@event, cancellationToken);
    }

    private async IAsyncEnumerable<TItem> RecordStream<TItem>(
        IStreamRequest<TItem> request,
        CancellationToken cancellationToken,
        FluxContext? context,
        [EnumeratorCancellation] CancellationToken enumerationCancellation = default)
    {
        Record(DispatchOperation.Stream, request);
        await foreach (var item in _dispatcher.StreamAsync(request, cancellationToken, context)
            .WithCancellation(enumerationCancellation).ConfigureAwait(false))
        {
            yield return item;
        }
    }

    private void Record(DispatchOperation operation, IMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        lock (_sync)
        {
            if (_entries.Count == _capacity)
            {
                _entries.Dequeue();
            }

            _entries.Enqueue(new(operation, message));
        }
    }
}
