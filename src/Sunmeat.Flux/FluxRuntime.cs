using System.Collections.Concurrent;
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
}

internal interface IEventInvoker<in TEvent> : IEventInvoker
    where TEvent : IEvent
{
    ValueTask Invoke(TEvent @event, CancellationToken cancellationToken);
}

internal sealed class EventInvoker<TEvent> : IEventInvoker<TEvent>
    where TEvent : IEvent
{
    private readonly Func<TEvent, CancellationToken, ValueTask> _handler;

    internal EventInvoker(Func<TEvent, CancellationToken, ValueTask> handler)
    {
        _handler = handler;
    }

    public Type MessageType => typeof(TEvent);

    public ValueTask Invoke(TEvent @event, CancellationToken cancellationToken) =>
        _handler(@event, cancellationToken);
}

internal sealed class FluxRuntime : IFlux
{
    private readonly FrozenDictionary<Type, IRequestInvoker> _requestHandlers;
    private readonly ConcurrentDictionary<Type, EventSubscriptionSet> _eventHandlers = new();
    private readonly EventPublicationOptions _eventPublicationOptions;

    internal FluxRuntime(
        FrozenDictionary<Type, IRequestInvoker> requestHandlers,
        FrozenDictionary<Type, IEventInvoker[]> eventHandlers,
        EventPublicationOptions eventPublicationOptions)
    {
        _requestHandlers = requestHandlers;
        _eventPublicationOptions = eventPublicationOptions;
        foreach (var (eventType, handlers) in eventHandlers)
        {
            _eventHandlers.TryAdd(eventType, new EventSubscriptionSet(handlers));
        }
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

    public IDisposable Subscribe<TEvent>(IEventHandler<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>(handler.Handle);
    }

    public IDisposable Subscribe<TEvent>(Func<TEvent, CancellationToken, ValueTask> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        var subscriptions = _eventHandlers.GetOrAdd(
            typeof(TEvent),
            static _ => new EventSubscriptionSet());
        return subscriptions.Add(new EventInvoker<TEvent>(handler));
    }

    public IDisposable SubscribeSync<TEvent>(Action<TEvent> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>((@event, _) =>
        {
            handler(@event);
            return ValueTask.CompletedTask;
        });
    }

    public IDisposable SubscribeSync<TEvent>(Action<TEvent, CancellationToken> handler)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(handler);
        return Subscribe<TEvent>((@event, cancellationToken) =>
        {
            handler(@event, cancellationToken);
            return ValueTask.CompletedTask;
        });
    }

    public ValueTask<PublicationReport> PublishAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(@event);
        _eventHandlers.TryGetValue(typeof(TEvent), out var subscriptions);
        var handlers = subscriptions?.Snapshot ?? Array.Empty<EventSubscriptionEntry>();

        return _eventPublicationOptions.Strategy switch
        {
            EventPublicationStrategy.SequentialFailFast =>
                PublishSequential(@event, handlers, cancellationToken, continueOnError: false),
            EventPublicationStrategy.SequentialContinueOnError =>
                PublishSequential(@event, handlers, cancellationToken, continueOnError: true),
            EventPublicationStrategy.BoundedParallel =>
                PublishParallel(@event, handlers, cancellationToken, _eventPublicationOptions.MaxDegreeOfParallelism),
            _ => throw new ArgumentOutOfRangeException(
                nameof(_eventPublicationOptions.Strategy),
                _eventPublicationOptions.Strategy,
                "Unknown event publication strategy.")
        };
    }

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

    private static ValueTask<PublicationReport> PublishSequential<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        CancellationToken cancellationToken,
        bool continueOnError)
        where TEvent : IEvent
    {
        var results = new PublicationResult[handlers.Length];
        for (var index = 0; index < handlers.Length; index++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                FillCanceled(results, index, cancellationToken);
                return new ValueTask<PublicationReport>(new PublicationReport(results, cancellationRequested: true));
            }

            ValueTask operation;
            try
            {
                operation = ((IEventInvoker<TEvent>)handlers[index].Handler).Invoke(@event, cancellationToken);
            }
            catch (OperationCanceledException exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
                FillAfterStop(results, index + 1, cancellationToken);
                return new ValueTask<PublicationReport>(
                    new PublicationReport(results, cancellationToken.IsCancellationRequested));
            }
            catch (Exception exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
                if (!continueOnError)
                {
                    FillSkipped(results, index + 1);
                    return new ValueTask<PublicationReport>(new PublicationReport(results, false));
                }

                continue;
            }

            if (operation.IsCompletedSuccessfully)
            {
                operation.GetAwaiter().GetResult();
                results[index] = new PublicationResult(index, PublicationStatus.Succeeded, null);
                continue;
            }

            return AwaitSequential(
                @event,
                handlers,
                results,
                index,
                operation,
                cancellationToken,
                continueOnError);
        }

        return new ValueTask<PublicationReport>(
            new PublicationReport(results, cancellationToken.IsCancellationRequested));
    }

    private static async ValueTask<PublicationReport> AwaitSequential<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        PublicationResult[] results,
        int firstIndex,
        ValueTask currentOperation,
        CancellationToken cancellationToken,
        bool continueOnError)
        where TEvent : IEvent
    {
        for (var index = firstIndex; index < handlers.Length; index++)
        {
            if (index != firstIndex && cancellationToken.IsCancellationRequested)
            {
                FillCanceled(results, index, cancellationToken);
                break;
            }

            var operation = currentOperation;
            if (index != firstIndex)
            {
                try
                {
                    operation = ((IEventInvoker<TEvent>)handlers[index].Handler)
                        .Invoke(@event, cancellationToken);
                }
                catch (OperationCanceledException exception)
                {
                    results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
                    FillAfterStop(results, index + 1, cancellationToken);
                    break;
                }
                catch (Exception exception)
                {
                    results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
                    if (!continueOnError)
                    {
                        FillSkipped(results, index + 1);
                        break;
                    }

                    continue;
                }
            }

            try
            {
                await operation.ConfigureAwait(false);
                results[index] = new PublicationResult(index, PublicationStatus.Succeeded, null);
            }
            catch (OperationCanceledException exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
                FillAfterStop(results, index + 1, cancellationToken);
                break;
            }
            catch (Exception exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
                if (!continueOnError)
                {
                    FillSkipped(results, index + 1);
                    break;
                }
            }
        }

        return new PublicationReport(results, cancellationToken.IsCancellationRequested);
    }

    private static ValueTask<PublicationReport> PublishParallel<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        CancellationToken cancellationToken,
        int maxDegreeOfParallelism)
        where TEvent : IEvent
    {
        if (handlers.Length == 0)
        {
            return new ValueTask<PublicationReport>(
                new PublicationReport(Array.Empty<PublicationResult>(), cancellationToken.IsCancellationRequested));
        }

        var results = new PublicationResult[handlers.Length];
        var workerCount = Math.Min(handlers.Length, maxDegreeOfParallelism);
        return RunParallel(@event, handlers, results, cancellationToken, workerCount);
    }

    private static async ValueTask<PublicationReport> RunParallel<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        PublicationResult[] results,
        CancellationToken cancellationToken,
        int workerCount)
        where TEvent : IEvent
    {
        var nextIndex = -1;
        var workers = new Task[workerCount];
        for (var worker = 0; worker < workers.Length; worker++)
        {
            workers[worker] = Task.Run(() =>
                ParallelWorker(@event, handlers, results, cancellationToken, () =>
                    Interlocked.Increment(ref nextIndex)));
        }

        await Task.WhenAll(workers).ConfigureAwait(false);
        return new PublicationReport(results, cancellationToken.IsCancellationRequested);
    }

    private static async Task ParallelWorker<TEvent>(
        TEvent @event,
        EventSubscriptionEntry[] handlers,
        PublicationResult[] results,
        CancellationToken cancellationToken,
        Func<int> getNextIndex)
        where TEvent : IEvent
    {
        while (true)
        {
            var index = getNextIndex();
            if (index >= handlers.Length)
            {
                return;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                results[index] = new PublicationResult(
                    index,
                    PublicationStatus.Canceled,
                    new OperationCanceledException(cancellationToken));
                continue;
            }

            try
            {
                await ((IEventInvoker<TEvent>)handlers[index].Handler)
                    .Invoke(@event, cancellationToken)
                    .ConfigureAwait(false);
                results[index] = new PublicationResult(index, PublicationStatus.Succeeded, null);
            }
            catch (OperationCanceledException exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Canceled, exception);
            }
            catch (Exception exception)
            {
                results[index] = new PublicationResult(index, PublicationStatus.Failed, exception);
            }
        }
    }

    private static void FillSkipped(PublicationResult[] results, int startIndex)
    {
        for (var index = startIndex; index < results.Length; index++)
        {
            results[index] = new PublicationResult(index, PublicationStatus.Skipped, null);
        }
    }

    private static void FillCanceled(
        PublicationResult[] results,
        int startIndex,
        CancellationToken cancellationToken)
    {
        for (var index = startIndex; index < results.Length; index++)
        {
            results[index] = new PublicationResult(
                index,
                PublicationStatus.Canceled,
                new OperationCanceledException(cancellationToken));
        }
    }

    private static void FillAfterStop(
        PublicationResult[] results,
        int startIndex,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            FillCanceled(results, startIndex, cancellationToken);
        }
        else
        {
            FillSkipped(results, startIndex);
        }
    }

    private static async ValueTask AwaitCommand(ValueTask<Unit> operation)
    {
        await operation.ConfigureAwait(false);
    }
}
