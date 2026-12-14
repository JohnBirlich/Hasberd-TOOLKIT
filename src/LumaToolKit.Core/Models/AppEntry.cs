using System.Text.Json;
using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// Represents a single application entry in apps.json (v2.0 schema with full v1.0 backward compatibility).
/// All filesystem paths stored here are relative to Luma-ToolKit.exe.
/// </summary>
public sealed class AppEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = "Other";

    /// <summary>
    /// Profiles in which this entry is visible ("Basic", "Advanced").
    /// Null in legacy v1.0.0 files — automatically migrated to ["Basic", "Advanced"].
    /// </summary>
    [JsonPropertyName("profiles")]
    public List<string>? Profiles { get; set; }

    /// <summary>
    /// Operational storage type: Portable, Installer, Package, or System.
    /// </summary>
    [JsonPropertyName("programType")]
    public string ProgramType { get; set; } = nameof(Models.ProgramType.Portable);

    /// <summary>
    /// Relative root folder of the application (v2) or direct executable relative path (legacy v1).
    /// </summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    /// <summary>
    /// Relative path to the primary EXE/MSI/BAT to execute or install.
    /// When empty, Path is treated as the executable or searched inside Installer/Portable/Package.
    /// </summary>
    [JsonPropertyName("mainExecutable")]
    public string MainExecutable { get; set; } = string.Empty;

    /// <summary>
    /// Additional selectable executables inside a Package or multi-binary folder (relative paths).
    /// </summary>
    [JsonPropertyName("additionalExecutables")]
    public List<string> AdditionalExecutables { get; set; } = [];

    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = string.Empty;

    /// <summary>
    /// Verified silent installation arguments (empty when only interactive mode is documented).
    /// </summary>
    [JsonPropertyName("silentArguments")]
    public string SilentArguments { get; set; } = string.Empty;

    /// <summary>
    /// Indicates whether SilentArguments contains documented unattended flags for this installer.
    /// </summary>
    [JsonPropertyName("supportsSilentInstall")]
    public bool SupportsSilentInstall { get; set; }

    /// <summary>
    /// Optional relative Working Directory override. When empty, uses the executable's own folder.
    /// </summary>
    [JsonPropertyName("workingDirectory")]
    public string WorkingDirectory { get; set; } = string.Empty;

    [JsonPropertyName("runAsAdmin")]
    public bool RunAsAdmin { get; set; }

    /// <summary>
    /// Reference key linking to sources.json (defaults to Id).
    /// </summary>
    [JsonPropertyName("sourceId")]
    public string SourceId { get; set; } = string.Empty;

    [JsonPropertyName("architecture")]
    public string Architecture { get; set; } = "x64";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>
    /// Persisted/informational last known state (re-evaluated live on startup and refresh).
    /// </summary>
    [JsonPropertyName("state")]
    public string State { get; set; } = nameof(ProgramState.Unknown);

    [JsonPropertyName("isBrowser")]
    public bool IsBrowser { get; set; }

    [JsonPropertyName("isRuntime")]
    public bool IsRuntime { get; set; }

    [JsonPropertyName("isRecommended")]
    public bool IsRecommended { get; set; }

    /// <summary>
    /// Optional read-only Windows installation probe paths using environment variable placeholders
    /// such as %ProgramFiles%, %ProgramFiles(x86)%, or %LocalAppData%.
    /// </summary>
    [JsonPropertyName("installedDetectPaths")]
    public List<string> InstalledDetectPaths { get; set; } = [];

    /// <summary>
    /// Optional alternative variants for the same app (e.g. Installer + Portable).
    /// When present, the app can be launched/installed from any matching variant.
    /// The top-level Path/MainExecutable/ProgramType remains the primary/default variant for backward compatibility.
    /// </summary>
    [JsonPropertyName("variants")]
    public List<AppVariant> Variants { get; set; } = [];

    [JsonIgnore]
    public ProgramType ParsedProgramType => ProgramTypeHelper.Parse(ProgramType);

    [JsonIgnore]
    public string EffectiveExecutablePath =>
        !string.IsNullOrWhiteSpace(MainExecutable) ? MainExecutable : Path;

    [JsonIgnore]
    public string EffectiveSourceId =>
        !string.IsNullOrWhiteSpace(SourceId) ? SourceId : Id;

    /// <summary>
    /// Returns the primary variant plus any configured alternative variants.
    /// The primary is always first (backward compat with single-variant entries).
    /// </summary>
    public IReadOnlyList<AppVariant> GetEffectiveVariants()
    {
        var result = new List<AppVariant>(1 + (Variants?.Count ?? 0));
        result.Add(new AppVariant
        {
            ProgramType = ProgramType,
            Path = Path,
            MainExecutable = MainExecutable,
            Label = ProgramTypeHelper.Parse(ProgramType) switch
            {
                Models.ProgramType.Installer => "Installer",
                Models.ProgramType.Package => "Package",
                _ => "Portable"
            },
            Arguments = Arguments,
            SilentArguments = SilentArguments,
            SupportsSilentInstall = SupportsSilentInstall,
            RunAsAdmin = RunAsAdmin
        });

        if (Variants is null) return result;

        foreach (AppVariant v in Variants)
        {
            if (v is null) continue;
            bool duplicate = result.Any(x =>
                string.Equals((x.MainExecutable ?? string.Empty).Trim(), (v.MainExecutable ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals((x.Path ?? string.Empty).Trim(), (v.Path ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals((x.ProgramType ?? string.Empty).Trim(), (v.ProgramType ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
            if (!duplicate) result.Add(v);
        }

        return result;
    }

    [JsonIgnore]
    public bool IsShared
    {
        get
        {
            if (Profiles is null || Profiles.Count == 0)
            {
                return true;
            }

            if (Profiles.Any(p =>
                    string.Equals(p, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p, ProfileKeys.All, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            bool hasBasic = Profiles.Any(p => string.Equals(p, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase));
            bool hasAdv = Profiles.Any(p => string.Equals(p, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase));
            return hasBasic && hasAdv;
        }
    }

    public bool BelongsToProfile(string profileKey)
    {
        if (Profiles is null || Profiles.Count == 0)
        {
            return true;
        }

        string target = ProfileKeys.NormalizeFilter(profileKey);
        if (string.Equals(target, ProfileKeys.All, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Shared/All marker on the app means visible in every profile.
        if (Profiles.Any(p =>
                string.Equals(p, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, ProfileKeys.All, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // Built-in Advanced profile keeps legacy rule: includes Basic-tagged apps.
        if (string.Equals(target, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase))
        {
            return Profiles.Any(p =>
                string.Equals(p, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase));
        }

        // Built-in Basic profile.
        if (string.Equals(target, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase))
        {
            return Profiles.Any(p =>
                string.Equals(p, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase));
        }

        // Custom profile: strict membership by key.
        return Profiles.Any(p => string.Equals(p, target, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Preserves unknown custom JSON properties on user entries across load/migration/save.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    /// <summary>
    /// Creates a deep copy of this entry for safe editing.
    /// </summary>
    public AppEntry Clone() => new()
    {
        Id = Id,
        Name = Name,
        Description = Description,
        Category = Category,
        Profiles = Profiles is null ? [ProfileKeys.Basic, ProfileKeys.Advanced] : [.. Profiles],
        ProgramType = ProgramType,
        Path = Path,
        MainExecutable = MainExecutable,
        AdditionalExecutables = [.. AdditionalExecutables],
        Arguments = Arguments,
        SilentArguments = SilentArguments,
        SupportsSilentInstall = SupportsSilentInstall,
        WorkingDirectory = WorkingDirectory,
        RunAsAdmin = RunAsAdmin,
        SourceId = SourceId,
        Architecture = Architecture,
        Sha256 = Sha256,
        State = State,
        IsBrowser = IsBrowser,
        IsRuntime = IsRuntime,
        IsRecommended = IsRecommended,
        InstalledDetectPaths = [.. InstalledDetectPaths],
        Variants = Variants.Select(v => v.Clone()).ToList(),
        ExtensionData = ExtensionData is not null ? new Dictionary<string, JsonElement>(ExtensionData) : null
    };
}
