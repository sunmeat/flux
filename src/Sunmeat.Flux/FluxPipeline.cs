namespace Sunmeat.Flux;

/// <summary>
/// Configures maximum dispatch nesting and an optional cooperative timeout.
/// </summary>
public sealed record FluxRuntimeOptions
{
    /// <summary>Gets or initializes the maximum nested dispatch depth. The default is 32.</summary>
    public int MaxDispatchDepth { get; init; } = 32;

    /// <summary>Gets or initializes an optional timeout for each dispatched message.</summary>
    public TimeSpan? Timeout { get; init; }

    internal void Validate()
    {
        if (MaxDispatchDepth < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxDispatchDepth),
                MaxDispatchDepth,
                "The maximum dispatch depth must be greater than zero.");
        }

        if (Timeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Timeout),
                timeout,
                "The dispatch timeout must be greater than zero.");
        }
    }
}

/// <summary>
/// Configures explicit, bounded retry behavior for a dispatch pipeline.
/// </summary>
public sealed record FluxRetryOptions
{
    /// <summary>Gets or initializes the maximum total attempts, including the first attempt.</summary>
    public int MaxAttempts { get; init; } = 1;

    /// <summary>Gets or initializes the optional predicate that permits retrying an exception.</summary>
    public Func<Exception, bool>? ShouldRetry { get; init; }

    internal void Validate()
    {
        if (MaxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxAttempts),
                MaxAttempts,
                "The maximum number of attempts must be greater than zero.");
        }

        if (MaxAttempts > 1 && ShouldRetry is null)
        {
            throw new ArgumentException(
                "An explicit retry predicate is required when more than one attempt is enabled.",
                nameof(ShouldRetry));
        }
    }
}

internal interface IBehaviorRegistration
{
    string ImplementationType { get; }

    string? Lifetime { get; }

    IFluxBehavior<TMessage, TResult>? Create<TMessage, TResult>();
}

internal sealed class InstanceBehaviorRegistration(IFluxBehavior behavior) : IBehaviorRegistration
{
    public string ImplementationType => behavior.GetType().FullName ?? behavior.GetType().Name;

    public string? Lifetime => "Instance";

    public IFluxBehavior<TMessage, TResult>? Create<TMessage, TResult>() =>
        behavior is IFluxBehavior<TMessage, TResult> typed ? typed : null;
}

internal sealed class ClosedBehaviorRegistration<TMessage, TResult>(
    IFluxBehavior<TMessage, TResult> behavior,
    string? implementationType = null,
    string? lifetime = "Instance") : IBehaviorRegistration
{
    public string ImplementationType { get; } =
        implementationType ?? behavior.GetType().FullName ?? behavior.GetType().Name;

    public string? Lifetime { get; } = lifetime;

    public IFluxBehavior<TRequestedMessage, TRequestedResult>? Create<TRequestedMessage, TRequestedResult>() =>
        typeof(TMessage) == typeof(TRequestedMessage) && typeof(TResult) == typeof(TRequestedResult)
            ? (IFluxBehavior<TRequestedMessage, TRequestedResult>)(object)behavior
            : null;
}

internal sealed class OpenGenericBehaviorRegistration(Type openBehaviorType) : IBehaviorRegistration
{
    public string ImplementationType => openBehaviorType.FullName ?? openBehaviorType.Name;

    public string? Lifetime => "PerDispatcher";

    public IFluxBehavior<TMessage, TResult>? Create<TMessage, TResult>()
    {
        var closedType = openBehaviorType.MakeGenericType(typeof(TMessage), typeof(TResult));
        if (!typeof(IFluxBehavior<TMessage, TResult>).IsAssignableFrom(closedType))
        {
            throw new InvalidOperationException(
                $"Open behavior '{openBehaviorType}' must implement " +
                $"'{typeof(IFluxBehavior<TMessage, TResult>)}'.");
        }

        if (Activator.CreateInstance(closedType) is not IFluxBehavior<TMessage, TResult> behavior)
        {
            throw new InvalidOperationException(
                $"Open behavior '{closedType}' must have a public parameterless constructor.");
        }

        return behavior;
    }
}

internal interface IValidatorBehaviorRegistration : IBehaviorRegistration
{
}

internal sealed class ValidatorBehaviorRegistration<TMessage, TResult>(
    IFluxValidator<TMessage> validator) : IValidatorBehaviorRegistration
{
    public string ImplementationType => validator.GetType().FullName ?? validator.GetType().Name;

    public string? Lifetime => "Instance";

    public IFluxBehavior<TRequestedMessage, TRequestedResult>? Create<TRequestedMessage, TRequestedResult>() =>
        typeof(TMessage) == typeof(TRequestedMessage) && typeof(TResult) == typeof(TRequestedResult)
            ? (IFluxBehavior<TRequestedMessage, TRequestedResult>)(object)
                new ValidatorBehavior<TMessage, TResult>(validator)
            : null;
}

internal sealed class ValidatorBehavior<TMessage, TResult>(
    IFluxValidator<TMessage> validator) : IFluxBehavior<TMessage, TResult>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        FluxContext context,
        FluxNext<TResult> next,
        CancellationToken cancellationToken)
    {
        await validator.Validate(message, context, cancellationToken).ConfigureAwait(false);
        return await next(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class RetryBehavior<TMessage, TResult>(
    int maxAttempts,
    Func<Exception, bool> shouldRetry) : IFluxBehavior<TMessage, TResult>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        FluxContext context,
        FluxNext<TResult> next,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await next(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (attempt < maxAttempts && shouldRetry(exception))
            {
            }
        }
    }
}

internal interface IStreamBehaviorRegistration
{
    string ImplementationType { get; }

    string? Lifetime { get; }

    IFluxStreamBehavior<TRequest, TItem>? Create<TRequest, TItem>()
        where TRequest : IStreamRequest<TItem>;
}

internal sealed class InstanceStreamBehaviorRegistration(IFluxStreamBehavior behavior) :
    IStreamBehaviorRegistration
{
    public string ImplementationType => behavior.GetType().FullName ?? behavior.GetType().Name;

    public string? Lifetime => "Instance";

    public IFluxStreamBehavior<TRequest, TItem>? Create<TRequest, TItem>()
        where TRequest : IStreamRequest<TItem> =>
        behavior is IFluxStreamBehavior<TRequest, TItem> typed ? typed : null;
}

internal sealed class ClosedStreamBehaviorRegistration<TRequest, TItem>(
    IFluxStreamBehavior<TRequest, TItem> behavior,
    string? implementationType = null,
    string? lifetime = "Instance") : IStreamBehaviorRegistration
    where TRequest : IStreamRequest<TItem>
{
    public string ImplementationType { get; } =
        implementationType ?? behavior.GetType().FullName ?? behavior.GetType().Name;

    public string? Lifetime { get; } = lifetime;

    public IFluxStreamBehavior<TRequestedRequest, TRequestedItem>? Create<TRequestedRequest, TRequestedItem>()
        where TRequestedRequest : IStreamRequest<TRequestedItem> =>
        typeof(TRequest) == typeof(TRequestedRequest) && typeof(TItem) == typeof(TRequestedItem)
            ? (IFluxStreamBehavior<TRequestedRequest, TRequestedItem>)(object)behavior
            : null;
}

internal static class FluxDispatchScope
{
    private static readonly AsyncLocal<DispatchScopeState?> CurrentState = new();

    internal static FluxContext? CurrentContext => CurrentState.Value?.Context;

    internal static CancellationToken CurrentCancellationToken =>
        CurrentState.Value?.CancellationToken ?? CancellationToken.None;

    internal static IDisposable Enter(FluxContext context, CancellationToken cancellationToken)
    {
        var previous = CurrentState.Value;
        CurrentState.Value = new DispatchScopeState(context, cancellationToken);
        return new Scope(previous);
    }

    private sealed record DispatchScopeState(FluxContext Context, CancellationToken CancellationToken);

    private sealed class Scope(DispatchScopeState? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            CurrentState.Value = previous;
            _disposed = true;
        }
    }
}
