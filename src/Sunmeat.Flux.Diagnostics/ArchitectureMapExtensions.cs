using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sunmeat.Flux;

namespace Sunmeat.Flux.Diagnostics;

/// <summary>Exports a registry snapshot to Mermaid, JSON, or Markdown without running application code.</summary>
public static class ArchitectureMapExtensions
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    static ArchitectureMapExtensions() =>
        JsonOptions.Converters.Add(new JsonStringEnumConverter());

    /// <summary>Exports the actual Flux registry as a deterministic Mermaid flowchart.</summary>
    public static string ToMermaid(this FluxArchitectureDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);
        var builder = new StringBuilder("flowchart LR\n");
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < description.Nodes.Count; index++)
        {
            var node = description.Nodes[index];
            var diagramId = $"n{index:D4}";
            ids.Add(node.Id, diagramId);
            builder.Append("  ").Append(diagramId).Append("[\"")
                .Append(EscapeMermaid(FormatNode(node)))
                .AppendLine("\"]");
        }

        foreach (var edge in description.Edges)
        {
            builder.Append("  ").Append(ids[edge.From]).Append(" -->|")
                .Append(EscapeMermaid(FormatEdge(edge)))
                .Append("| ").AppendLine(ids[edge.To]);
        }

        return builder.ToString();
    }

    /// <summary>Exports the architecture snapshot as deterministic, indented JSON.</summary>
    public static string ToJson(this FluxArchitectureDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);
        return JsonSerializer.Serialize(description, JsonOptions);
    }

    /// <summary>Exports the architecture snapshot as a deterministic Markdown document.</summary>
    public static string ToMarkdown(this FluxArchitectureDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);
        var builder = new StringBuilder();
        builder.AppendLine("# Sunmeat.Flux Architecture Map");
        builder.AppendLine();
        builder.AppendLine("## Registrations");
        builder.AppendLine();
        builder.AppendLine("| Kind | Name | Message kind | Dispatch mode | Registration mode | Lifetime | Order | Relationship source |");
        builder.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- |");
        foreach (var node in description.Nodes)
        {
            builder.Append("| ").Append(EscapeMarkdown(node.Kind.ToString()))
                .Append(" | ").Append(EscapeMarkdown(node.Name))
                .Append(" | ").Append(EscapeMarkdown(node.MessageKind))
                .Append(" | ").Append(EscapeMarkdown(node.DispatchMode))
                .Append(" | ").Append(EscapeMarkdown(node.RegistrationMode))
                .Append(" | ").Append(EscapeMarkdown(node.Lifetime))
                .Append(" | ").Append(node.Order?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "")
                .Append(" | ").Append(node.IsInferred ? "Inferred" : "Registered")
                .AppendLine(" |");
        }

        builder.AppendLine();
        builder.AppendLine("## Relationships");
        builder.AppendLine();
        builder.AppendLine("| From | Relationship | To | Order | Relationship source |");
        builder.AppendLine("| --- | --- | --- | --- | --- |");
        foreach (var edge in description.Edges)
        {
            builder.Append("| ").Append(EscapeMarkdown(edge.From))
                .Append(" | ").Append(EscapeMarkdown(edge.Relationship))
                .Append(" | ").Append(EscapeMarkdown(edge.To))
                .Append(" | ").Append(edge.Order?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "")
                .Append(" | ").Append(edge.IsInferred ? "Inferred" : "Registered")
                .AppendLine(" |");
        }

        return builder.ToString();
    }

    private static string FormatNode(FluxArchitectureNode node)
    {
        var parts = new List<string> { node.Name, node.Kind.ToString() };
        Add(parts, "message", node.MessageKind);
        Add(parts, "dispatch", node.DispatchMode);
        Add(parts, "registration", node.RegistrationMode);
        Add(parts, "lifetime", node.Lifetime);
        if (node.Order is { } order)
        {
            parts.Add($"order={order}");
        }

        if (node.IsInferred)
        {
            parts.Add("inferred");
        }

        return string.Join("\n", parts);
    }

    private static string FormatEdge(FluxArchitectureEdge edge)
    {
        var label = edge.Relationship;
        if (edge.Order is { } order)
        {
            label += $" order={order}";
        }

        return edge.IsInferred ? $"{label} inferred" : label;
    }

    private static void Add(List<string> parts, string label, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            parts.Add($"{label}={value}");
        }
    }

    private static string EscapeMermaid(string value) =>
        value.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("\"", "#quot;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("[", "&#91;", StringComparison.Ordinal)
            .Replace("]", "&#93;", StringComparison.Ordinal)
            .Replace("|", "&#124;", StringComparison.Ordinal)
            .Replace("\r", "", StringComparison.Ordinal)
            .Replace("\n", "<br/>", StringComparison.Ordinal);

    private static string EscapeMarkdown(string? value) =>
        (value ?? "")
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("|", "\\|", StringComparison.Ordinal)
        .Replace("[", "\\[", StringComparison.Ordinal)
        .Replace("]", "\\]", StringComparison.Ordinal)
        .Replace("`", "\\`", StringComparison.Ordinal)
        .Replace("\r", "", StringComparison.Ordinal)
        .Replace("\n", "<br>", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
