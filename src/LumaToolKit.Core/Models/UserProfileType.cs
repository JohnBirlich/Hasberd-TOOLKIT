using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// Supported user profiles in Luma-ToolKit v2.0.
/// Kept for backward compatibility (legacy enum).
/// </summary>
public enum UserProfileType
{
    Basic = 0,
    Advanced = 1
}

/// <summary>
/// Canonical constants/helpers for profile keys stored in profiles.json and apps.json.
/// Supports built-in Basic/Advanced and custom profile keys.
/// </summary>
public static class ProfileKeys
{
    public const string Basic = "Basic";
    public const string Advanced = "Advanced";
    public const string Shared = "Shared";
    public const string All = "All";

    public static readonly IReadOnlyList<string> DefaultProfiles = [Basic, Advanced];

    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Basic;
        }

        string t = raw.Trim();
        if (string.Equals(t, Advanced, StringComparison.OrdinalIgnoreCase)) return Advanced;
        if (string.Equals(t, Basic, StringComparison.OrdinalIgnoreCase)) return Basic;
        if (string.Equals(t, Shared, StringComparison.OrdinalIgnoreCase)) return Shared;
        if (string.Equals(t, All, StringComparison.OrdinalIgnoreCase)) return All;
        return t; // preserve custom profile key
    }

    public static string NormalizeFilter(string? raw)
    {
        string? v = raw?.Trim();
        if (string.IsNullOrWhiteSpace(v)) return All;
        if (string.Equals(v, All, StringComparison.OrdinalIgnoreCase)) return All;
        if (string.Equals(v, Advanced, StringComparison.OrdinalIgnoreCase)) return Advanced;
        if (string.Equals(v, Basic, StringComparison.OrdinalIgnoreCase)) return Basic;
        return v; // custom profile filter key
    }

    public static UserProfileType ParseEnum(string? raw) =>
        string.Equals(Normalize(raw), Advanced, StringComparison.OrdinalIgnoreCase)
            ? UserProfileType.Advanced
            : UserProfileType.Basic;

    public static List<string> NormalizeProfileList(IEnumerable<string>? rawProfiles)
    {
        if (rawProfiles is null)
        {
            return [Basic, Advanced];
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string item in rawProfiles)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            string trimmed = item.Trim();
            if (string.Equals(trimmed, Shared, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, All, StringComparison.OrdinalIgnoreCase))
            {
                // Legacy "shared/all" marker means visible in all profiles.
                if (seen.Add(Shared)) result.Add(Shared);
                continue;
            }

            string normalized = Normalize(trimmed);
            if (seen.Add(normalized)) result.Add(normalized);
        }

        // Preserve backward compatibility: unspecified profiles remain visible in both defaults.
        if (result.Count == 0)
        {
            return [Basic, Advanced];
        }

        return result;
    }
}

/// <summary>
/// Profile metadata entry stored in profiles.json next to Luma-ToolKit.exe.
/// </summary>
public sealed class UserProfileDefinition
{
    [JsonPropertyName("key")]
    public string Key { get; set; } = ProfileKeys.Basic;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("shortLabel")]
    public string ShortLabel { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("accentHex")]
    public string AccentHex { get; set; } = "#8B5CF6";

    [JsonPropertyName("recommendedAppIds")]
    public List<string> RecommendedAppIds { get; set; } = [];

    [JsonPropertyName("enabledCategories")]
    public List<string> EnabledCategories { get; set; } = [];

    [JsonPropertyName("includeVisualCppRuntimes")]
    public bool IncludeVisualCppRuntimes { get; set; } = true;
}

/// <summary>
/// Root JSON document stored in profiles.json next to Luma-ToolKit.exe.
/// </summary>
public sealed class ProfilesConfig
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("defaultProfile")]
    public string DefaultProfile { get; set; } = ProfileKeys.Basic;

    [JsonPropertyName("profiles")]
    public List<UserProfileDefinition> Profiles { get; set; } = [];
}
