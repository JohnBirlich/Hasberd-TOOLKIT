using System.Text.Json;
using System.Text.Json.Serialization;

namespace HasberdLauncher.Core.Models;

/// <summary>
/// Root JSON document stored in apps.json next to HASBERD.exe.
/// Legacy v1.0.0 documents omit schemaVersion and are migrated safely to v2.
/// </summary>
public sealed class AppsConfig
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("applications")]
    public List<AppEntry> Applications { get; set; } = [];

    /// <summary>Preserves unknown top-level JSON metadata across load/migration/save cycles.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
