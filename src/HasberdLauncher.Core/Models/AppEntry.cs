using System.Text.Json.Serialization;

namespace HasberdLauncher.Core.Models;

/// <summary>
/// Represents a single portable application entry in apps.json.
/// </summary>
public sealed class AppEntry
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = "Other";

    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = string.Empty;

    [JsonPropertyName("runAsAdmin")]
    public bool RunAsAdmin { get; set; }

    /// <summary>
    /// Creates a deep copy of this entry for safe editing.
    /// </summary>
    public AppEntry Clone() => new()
    {
        Name = Name,
        Description = Description,
        Category = Category,
        Path = Path,
        Arguments = Arguments,
        RunAsAdmin = RunAsAdmin
    };
}
