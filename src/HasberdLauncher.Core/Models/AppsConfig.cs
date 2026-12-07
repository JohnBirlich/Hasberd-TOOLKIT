using System.Text.Json.Serialization;

namespace HasberdLauncher.Core.Models;

/// <summary>
/// Root JSON document stored in apps.json next to HASBERD.exe.
/// </summary>
public sealed class AppsConfig
{
    [JsonPropertyName("applications")]
    public List<AppEntry> Applications { get; set; } = [];
}
