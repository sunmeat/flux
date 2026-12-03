namespace Sunmeat.Flux;

/// <summary>
/// Represents the absence of a response value.
/// </summary>
public readonly record struct Unit
{
    /// <summary>
    /// Gets the single logical unit value.
    /// </summary>
    public static Unit Value => default;
}
