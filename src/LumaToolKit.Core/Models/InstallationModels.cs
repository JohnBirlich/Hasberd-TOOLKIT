using System.Text.Json.Serialization;

namespace LumaToolKit.Core.Models;

/// <summary>
/// Execution state of an item inside the sequential Installation Center queue.
/// </summary>
public enum InstallItemStatus
{
    Queued = 0,
    Running = 1,
    Succeeded = 2,
    SucceededRebootRequired = 3,
    LaunchedUnverified = 4,
    SkippedMissing = 5,
    CancelledByUser = 6,
    StoppedBeforeStart = 7,
    Failed = 8,
    BlockedSecurity = 9
}

/// <summary>
/// Options controlling a batch installation run.
/// </summary>
public sealed record InstallExecutionOptions(
    bool PreferSilentWhenSupported,
    bool SkipMissingInstallers = true,
    bool DownloadMissingFromOfficialSources = false,
    bool AutoExtractPortableZips = true);

/// <summary>
/// Single executable or package item placed inside the installation queue.
/// </summary>
public sealed class InstallQueueItem
{
    public string QueueItemId { get; } = Guid.NewGuid().ToString("N");
    public required AppEntry Entry { get; init; }
    public required string ProfileKey { get; init; }
    public string? OverrideExecutableRelativePath { get; set; }
    public bool UseSilentMode { get; set; }
    public bool RunAsAdmin { get; set; }
    public InstallItemStatus Status { get; set; } = InstallItemStatus.Queued;
    public string StatusMessage { get; set; } = "Ожидает в очереди";
    public string? ResolvedExecutablePath { get; set; }
    public string? WorkingDirectory { get; set; }
    public string AppliedArguments { get; set; } = string.Empty;
    public string? ExpectedSha256 { get; set; }
    public string? ResolvedVariantProgramType { get; set; }
    public string? ResolvedVariantArguments { get; set; }
    public string? ResolvedVariantSilentArguments { get; set; }
    public bool? ResolvedVariantSupportsSilentInstall { get; set; }
    public bool? ResolvedVariantRunAsAdmin { get; set; }
    public FileVerificationResult? VerificationResult { get; set; }
    public int? ExitCode { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public double DurationSeconds =>
        StartedAt.HasValue && CompletedAt.HasValue
            ? Math.Max(0, (CompletedAt.Value - StartedAt.Value).TotalSeconds)
            : 0;
}

/// <summary>
/// Progress snapshot emitted while the installation queue executes sequentially.
/// </summary>
public sealed record InstallQueueProgress(
    int CurrentIndex,
    int TotalCount,
    int SucceededCount,
    int FailedCount,
    int SkippedCount,
    double Percent,
    InstallQueueItem? ActiveItem,
    bool IsRunning,
    bool StopRequested);

/// <summary>
/// Persistent record saved to Data/Logs/install-history.json after each operation.
/// </summary>
public sealed class InstallHistoryRecord
{
    [JsonPropertyName("timestamp")]
    public string Timestamp { get; set; } = string.Empty;

    [JsonPropertyName("profile")]
    public string Profile { get; set; } = ProfileKeys.Basic;

    [JsonPropertyName("appId")]
    public string AppId { get; set; } = string.Empty;

    [JsonPropertyName("appName")]
    public string AppName { get; set; } = string.Empty;

    [JsonPropertyName("programType")]
    public string ProgramType { get; set; } = string.Empty;

    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "Interactive";

    [JsonPropertyName("relativePath")]
    public string RelativePath { get; set; } = string.Empty;

    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("exitCode")]
    public int? ExitCode { get; set; }

    [JsonPropertyName("durationSeconds")]
    public double DurationSeconds { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = string.Empty;
}

public sealed class InstallHistoryConfig
{
    [JsonPropertyName("records")]
    public List<InstallHistoryRecord> Records { get; set; } = [];
}

/// <summary>
/// Inspection snapshot of Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/.
/// </summary>
public sealed record RuntimePackageStatus(
    bool FolderExists,
    bool InstallBatExists,
    bool HasCompanionFiles,
    bool IsReady,
    string FolderPath,
    string RelativeFolderPath,
    string InstallBatPath,
    int CompanionFileCount,
    int ExecutableCount,
    long TotalSizeBytes,
    string FormattedTotalSize,
    string BatScriptContent,
    IReadOnlyList<string> DetectedFiles,
    IReadOnlyList<string> Warnings,
    string Summary);

/// <summary>
/// Result returned after executing install_all.bat for Visual C++ Runtimes.
/// </summary>
public sealed record RuntimeRunResult(
    bool Succeeded,
    bool CancelledByUser,
    int? ExitCode,
    string WorkingDirectory,
    string Arguments,
    bool RanElevated,
    double DurationSeconds,
    string OutputLog,
    string? SavedOutputLogPath,
    string Summary)
{
    public bool VerificationBlocked { get; init; }
    public bool ProcessStarted { get; init; }
}

/// <summary>
/// Metadata describing a file located inside ../Scripts/.
/// </summary>
public sealed record ScriptFileInfo(
    string FileName,
    string RelativePath,
    string FullPath,
    string Extension,
    long SizeBytes,
    string FormattedSize);
