namespace Sunmeat.Flux;

/// <summary>Identifies a node in a Flux application architecture map.</summary>
public enum FluxArchitectureNodeKind
{
    /// <summary>A command, query, stream request, or event contract.</summary>
    Message,

    /// <summary>A single-handler request or stream handler.</summary>
    Handler,

    /// <summary>An event subscriber.</summary>
    Subscriber,

    /// <summary>A scalar or streaming pipeline behavior.</summary>
    Behavior
}

/// <summary>One handler, subscriber, message, or behavior in the registered Flux architecture.</summary>
public sealed record FluxArchitectureNode(
    string Id,
    string Name,
    FluxArchitectureNodeKind Kind,
    string? MessageKind = null,
    string? ImplementationType = null,
    string? DispatchMode = null,
    string? Lifetime = null,
    int? Order = null,
    bool IsInferred = false,
    string? RegistrationMode = null);

/// <summary>A directed relationship between two architecture nodes.</summary>
public sealed record FluxArchitectureEdge(
    string From,
    string To,
    string Relationship,
    int? Order = null,
    bool IsInferred = false);

/// <summary>An immutable, payload-free snapshot of the Flux registrations used to build a dispatcher.</summary>
public sealed class FluxArchitectureDescription
{
    internal FluxArchitectureDescription(
        FluxArchitectureNode[] nodes,
        FluxArchitectureEdge[] edges)
    {
        Nodes = Array.AsReadOnly(nodes);
        Edges = Array.AsReadOnly(edges);
    }

    /// <summary>Gets architecture nodes in deterministic identifier order.</summary>
    public IReadOnlyList<FluxArchitectureNode> Nodes { get; }

    /// <summary>Gets architecture edges in deterministic source, order, and target order.</summary>
    public IReadOnlyList<FluxArchitectureEdge> Edges { get; }

    /// <summary>
    /// Creates a description from explicitly supplied, payload-free architecture data.
    /// Intended for adapters and formatters that need to preserve inferred relationships.
    /// </summary>
    public static FluxArchitectureDescription Create(
        IEnumerable<FluxArchitectureNode> nodes,
        IEnumerable<FluxArchitectureEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        var orderedNodes = nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToArray();
        var orderedEdges = edges.OrderBy(edge => edge.From, StringComparer.Ordinal)
            .ThenBy(edge => edge.Order ?? -1)
            .ThenBy(edge => edge.To, StringComparer.Ordinal)
            .ThenBy(edge => edge.Relationship, StringComparer.Ordinal)
            .ThenBy(edge => edge.IsInferred)
            .ToArray();
        if (orderedNodes.Any(node => string.IsNullOrWhiteSpace(node.Id)
            || string.IsNullOrWhiteSpace(node.Name)))
        {
            throw new ArgumentException("Architecture nodes must have non-empty identifiers and names.", nameof(nodes));
        }

        var nodeIds = orderedNodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        if (nodeIds.Count != orderedNodes.Length)
        {
            throw new ArgumentException("Architecture node identifiers must be unique.", nameof(nodes));
        }

        if (orderedEdges.Any(edge => !nodeIds.Contains(edge.From) || !nodeIds.Contains(edge.To)))
        {
            throw new ArgumentException("Architecture edges must reference existing node identifiers.", nameof(edges));
        }

        return new FluxArchitectureDescription(orderedNodes, orderedEdges);
    }
}

/// <summary>Provides a safe snapshot of the actual registry behind an <see cref="IFlux"/> instance.</summary>
public static class FluxArchitectureExtensions
{
    /// <summary>
    /// Describes the actual registrations and effective pipeline relationships without invoking handlers.
    /// The result excludes message instances, payloads, and dispatch-time data.
    /// </summary>
    /// <param name="flux">The Flux dispatcher to describe.</param>
    /// <returns>A deterministic snapshot of the registered architecture.</returns>
    public static FluxArchitectureDescription Describe(this IFlux flux)
    {
        ArgumentNullException.ThrowIfNull(flux);
        if (flux is not IFluxArchitectureProvider provider)
        {
            throw new NotSupportedException(
                $"The '{flux.GetType()}' implementation does not expose its architecture registry.");
        }

        return provider.DescribeArchitecture();
    }
}

internal interface IFluxArchitectureProvider
{
    FluxArchitectureDescription DescribeArchitecture();
}

internal sealed record FluxRegistrationMetadata(
    string DispatchMode,
    string? ImplementationType = null,
    string? Lifetime = null);

internal sealed record FluxBehaviorMetadata(
    string ImplementationType,
    string? Lifetime,
    bool IsInferred);
