namespace Sunmeat.Flux;

/// <summary>
/// The next streaming pipeline stage.
/// </summary>
/// <typeparam name="TItem">The stream item type.</typeparam>
/// <param name="cancellationToken">The cancellation token for the remaining pipeline.</param>
/// <returns>The remaining lazy stream.</returns>
public delegate IAsyncEnumerable<TItem> FluxStreamNext<TItem>(CancellationToken cancellationToken);

/// <summary>
/// Marks a behavior that participates in streaming request pipelines.
/// </summary>
public interface IFluxStreamBehavior
{
}

/// <summary>
/// Middleware for a streaming request and its items.
/// </summary>
/// <typeparam name="TRequest">The streaming request type.</typeparam>
/// <typeparam name="TItem">The stream item type.</typeparam>
public interface IFluxStreamBehavior<in TRequest, TItem> : IFluxStreamBehavior
    where TRequest : IStreamRequest<TItem>
{
    /// <summary>
    /// Runs before and/or after the remaining stream pipeline, or returns a replacement stream.
    /// </summary>
    /// <param name="request">The request being handled.</param>
    /// <param name="context">The immutable dispatch context.</param>
    /// <param name="next">The remaining pipeline.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A lazy stream of items.</returns>
    IAsyncEnumerable<TItem> Handle(
        TRequest request,
        FluxContext context,
        FluxStreamNext<TItem> next,
        CancellationToken cancellationToken);
}
