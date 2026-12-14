using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// An alternative launch/install variant for the same app (e.g. Installer + Portable).
/// Top-level AppEntry fields remain the primary/default variant for backward compatibility.
/// </summary>
public sealed class AppVariant
{
    [JsonPropertyName("programType")]
    public string ProgramType { get; set; } = nameof(Models.ProgramType.Portable);

    /// <summary>Relative folder or direct path for this variant.</summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    /// <summary>Relative path to the main executable/installer for this variant.</summary>
    [JsonPropertyName("mainExecutable")]
    public string MainExecutable { get; set; } = string.Empty;

    /// <summary>Optional UI label (e.g. "Portable", "Installer").</summary>
    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = string.Empty;

    [JsonPropertyName("silentArguments")]
    public string SilentArguments { get; set; } = string.Empty;

    [JsonPropertyName("supportsSilentInstall")]
    public bool SupportsSilentInstall { get; set; }

    [JsonPropertyName("runAsAdmin")]
    public bool? RunAsAdmin { get; set; }

    [JsonIgnore]
    public ProgramType ParsedProgramType => ProgramTypeHelper.Parse(ProgramType);

    [JsonIgnore]
    public string EffectiveExecutablePath =>
        !string.IsNullOrWhiteSpace(MainExecutable) ? MainExecutable : Path;

    [JsonIgnore]
    public string DisplayLabel
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Label)) return Label.Trim();
            return ParsedProgramType switch
            {
                Models.ProgramType.Installer => "Установщик",
                Models.ProgramType.Package => "Пакет",
                _ => "Портативная"
            };
        }
    }

    public AppVariant Clone() => new()
    {
        ProgramType = ProgramType,
        Path = Path,
        MainExecutable = MainExecutable,
        Label = Label,
        Arguments = Arguments,
        SilentArguments = SilentArguments,
        SupportsSilentInstall = SupportsSilentInstall,
        RunAsAdmin = RunAsAdmin
    };
}
