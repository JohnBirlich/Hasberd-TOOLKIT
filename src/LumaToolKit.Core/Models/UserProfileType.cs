using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// Supported user profiles in Luma-ToolKit v2.0.
/// </summary>
public enum UserProfileType
{
    Basic = 0,
    Advanced = 1
}

/// <summary>
/// Canonical constants for profile keys stored in profiles.json and apps.json.
/// </summary>
public static class ProfileKeys
{
    public const string Basic = "Basic";
    public const string Advanced = "Advanced";
    public const string Shared = "Shared";
    public const string All = "All";

    public static readonly IReadOnlyList<string> AllProfiles = [Basic, Advanced];

    public static string Normalize(string? raw)
    {
        if (string.Equals(raw?.Trim(), Advanced, StringComparison.OrdinalIgnoreCase))
        {
            return Advanced;
        }

        return Basic;
    }

    public static string NormalizeFilter(string? raw)
    {
        string? v = raw?.Trim();
        if (string.Equals(v, Advanced, StringComparison.OrdinalIgnoreCase)) return Advanced;
        if (string.Equals(v, Basic, StringComparison.OrdinalIgnoreCase)) return Basic;
        return All;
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

        var result = new List<string>(2);
        bool hasBasic = false;
        bool hasAdvanced = false;

        foreach (string item in rawProfiles)
        {
            if (string.IsNullOrWhiteSpace(item))
            {
                continue;
            }

            string trimmed = item.Trim();
            if (string.Equals(trimmed, Shared, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "All", StringComparison.OrdinalIgnoreCase))
            {
                hasBasic = true;
                hasAdvanced = true;
            }
            else if (string.Equals(trimmed, Basic, StringComparison.OrdinalIgnoreCase))
            {
                hasBasic = true;
            }
            else if (string.Equals(trimmed, Advanced, StringComparison.OrdinalIgnoreCase))
            {
                hasAdvanced = true;
            }
        }

        if (hasBasic) result.Add(Basic);
        if (hasAdvanced) result.Add(Advanced);

        // Preserve backward compatibility: unspecified profiles remain visible in both.
        if (result.Count == 0)
        {
            result.Add(Basic);
            result.Add(Advanced);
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
