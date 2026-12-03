namespace Sunmeat.Flux;

internal sealed record EventSubscriptionEntry(long Id, IEventInvoker Handler);

internal sealed class EventSubscriptionSet
{
    private readonly object _gate = new();
    private EventSubscriptionEntry[] _handlers;
    private long _nextId;

    internal EventSubscriptionSet(IEventInvoker[]? handlers = null)
    {
        _handlers = handlers is null
            ? Array.Empty<EventSubscriptionEntry>()
            : handlers.Select((handler, index) => new EventSubscriptionEntry(index, handler)).ToArray();
        _nextId = _handlers.Length;
    }

    internal EventSubscriptionEntry[] Snapshot => Volatile.Read(ref _handlers);

    internal IDisposable Add(IEventInvoker handler)
    {
        lock (_gate)
        {
            var id = _nextId++;
            var handlers = _handlers;
            var next = new EventSubscriptionEntry[handlers.Length + 1];
            Array.Copy(handlers, next, handlers.Length);
            next[^1] = new EventSubscriptionEntry(id, handler);
            Volatile.Write(ref _handlers, next);
            return new EventSubscription(this, id);
        }
    }

    internal void Remove(long id)
    {
        lock (_gate)
        {
            if (id < 0 || id >= _nextId)
            {
                return;
            }

            var handlers = _handlers;
            var index = Array.FindIndex(handlers, handler => handler.Id == id);
            if (index < 0)
            {
                return;
            }

            var next = new EventSubscriptionEntry[handlers.Length - 1];
            if (index > 0)
            {
                Array.Copy(handlers, 0, next, 0, index);
            }

            if (index < handlers.Length - 1)
            {
                Array.Copy(handlers, index + 1, next, index, handlers.Length - index - 1);
            }

            Volatile.Write(ref _handlers, next);
        }
    }

    private sealed class EventSubscription(EventSubscriptionSet owner, long id) : IDisposable
    {
        private EventSubscriptionSet? _owner = owner;

        public void Dispose()
        {
            Interlocked.Exchange(ref _owner, null)?.Remove(id);
        }
    }
}
