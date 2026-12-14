using System.Text.Json;
using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// Source priority mode per application entry.
/// </summary>
public enum SourceOriginKind
{
    Official = 0,
    Alternative = 1,
    Local = 2
}

/// <summary>
/// Metadata describing verified official / optional alternative sources for an application.
/// Stored in sources.json next to Luma-ToolKit.exe. No fabricated download URLs are included.
/// </summary>
public sealed class SourceEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("officialWebsite")]
    public string OfficialWebsite { get; set; } = string.Empty;

    [JsonPropertyName("directDownloadUrl")]
    public string DirectDownloadUrl { get; set; } = string.Empty;

    /// <summary>
    /// Optional ordered list of verified secondary/fallback official HTTPS download URLs
    /// tried automatically when primary GitHub/winget/direct download fails or times out.
    /// </summary>
    [JsonPropertyName("fallbackDownloadUrls")]
    public List<string> FallbackDownloadUrls { get; set; } = [];

    /// <summary>
    /// Marks applications/scripts supplied strictly by the user on the USB drive
    /// (e.g. Office Pro Plus, StarDesk, install_all.bat) — skipped during automatic online fallback.
    /// </summary>
    [JsonPropertyName("isUserFile")]
    public bool IsUserFile { get; set; }

    [JsonPropertyName("alternativeSource")]
    public string AlternativeSource { get; set; } = string.Empty;

    [JsonPropertyName("alternativeSourceName")]
    public string AlternativeSourceName { get; set; } = "SoftPortal";

    [JsonPropertyName("publisher")]
    public string Publisher { get; set; } = string.Empty;

    [JsonPropertyName("licenseType")]
    public string LicenseType { get; set; } = "Freeware";

    [JsonPropertyName("architecture")]
    public string Architecture { get; set; } = "x64";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("requiresAdmin")]
    public bool RequiresAdmin { get; set; }

    /// <summary>
    /// Optional official GitHub repository in "owner/repo" format for live GitHub Releases lookup.
    /// </summary>
    [JsonPropertyName("githubRepo")]
    public string GitHubRepo { get; set; } = string.Empty;

    /// <summary>
    /// Optional official Microsoft winget-pkgs identifier (e.g. "Valve.Steam", "Mozilla.Firefox")
    /// for live verified installer URL and SHA-256 lookup.
    /// </summary>
    [JsonPropertyName("wingetId")]
    public string WingetId { get; set; } = string.Empty;

    /// <summary>
    /// Whether the vendor publishes an official Portable build (false e.g. for Steam, Chrome, VS Code).
    /// </summary>
    [JsonPropertyName("hasPortableVersion")]
    public bool? HasPortableVersion { get; set; }

    /// <summary>
    /// Short user-facing note explaining distribution format (e.g. installer-only vs portable ZIP).
    /// </summary>
    [JsonPropertyName("distributionNote")]
    public string DistributionNote { get; set; } = string.Empty;

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = string.Empty;

    /// <summary>Preserves unknown custom JSON properties across load/save cycles.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    public SourceEntry Clone() => new()
    {
        Id = Id,
        Name = Name,
        OfficialWebsite = OfficialWebsite,
        DirectDownloadUrl = DirectDownloadUrl,
        FallbackDownloadUrls = [.. FallbackDownloadUrls],
        IsUserFile = IsUserFile,
        AlternativeSource = AlternativeSource,
        AlternativeSourceName = AlternativeSourceName,
        Publisher = Publisher,
        LicenseType = LicenseType,
        Architecture = Architecture,
        Sha256 = Sha256,
        RequiresAdmin = RequiresAdmin,
        GitHubRepo = GitHubRepo,
        WingetId = WingetId,
        HasPortableVersion = HasPortableVersion,
        DistributionNote = DistributionNote,
        Notes = Notes,
        ExtensionData = ExtensionData is not null ? new Dictionary<string, JsonElement>(ExtensionData) : null
    };
}

/// <summary>
/// Root JSON document stored in sources.json next to Luma-ToolKit.exe.
/// </summary>
public sealed class SourcesConfig
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("sources")]
    public List<SourceEntry> Sources { get; set; } = [];

    /// <summary>Preserves unknown top-level JSON metadata (e.g. updatedBy, updatedAt, custom comments).</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>
/// Signature validation status for a local installer or executable.
/// Distinguishes missing signature from tampered/invalid, revoked, untrusted publisher, and verification errors.
/// </summary>
public enum SignatureStatus
{
    NotChecked = 0,
    ValidTrusted = 1,
    Unsigned = 2,
    UntrustedOrInvalid = 3,
    FileNotFound = 4,
    UnsupportedOnPlatform = 5,
    Error = 6,
    Revoked = 7,
    UntrustedPublisher = 8,
    RevocationStatusUnknown = 9
}

/// <summary>
/// Combined SHA-256 and Windows Authenticode signature verification outcome.
/// </summary>
public sealed record FileVerificationResult(
    string FilePath,
    bool FileExists,
    long FileSizeBytes,
    string? ActualSha256,
    string? ExpectedSha256,
    bool? HashMatches,
    SignatureStatus SignatureStatus,
    string? SignerSubject,
    string? SignerIssuer,
    bool? PublisherMatches,
    string Summary,
    uint? NativeTrustCode = null,
    string? TrustDiagnostic = null,
    bool ExpectedHashMalformed = false,
    string? ExpectedPublisher = null);

/// <summary>
/// Result of an explicit HTTP HEAD/metadata probe prior to downloading a file.
/// </summary>
public sealed record RemoteFileProbeResult(
    bool Success,
    string Url,
    string Host,
    string SuggestedFileName,
    long? ContentLengthBytes,
    string? ContentType,
    string? ErrorMessage);

/// <summary>
/// Progress snapshot emitted while streaming a user-approved file download.
/// </summary>
public sealed record DownloadProgressInfo(
    long BytesReceived,
    long? TotalBytes,
    double? Percent);

/// <summary>
/// Result of an explicit user-approved download to USB.
/// </summary>
public sealed record DownloadResult(
    bool Success,
    bool Cancelled,
    string? SavedFilePath,
    long BytesDownloaded,
    string? ErrorMessage);
