namespace LumaToolKit.Core.Models;

/// <summary>
/// Read-only snapshot of an OS logical drive used for scanning existing Programs/ folders.
/// </summary>
public sealed record DetectedDriveInfo(
    string RootPath,
    string VolumeLabel,
    string DriveTypeLabel,
    string FileSystem,
    long FreeSpaceBytes,
    long TotalSpaceBytes,
    bool IsReady,
    bool IsLauncherDrive,
    bool IsRemovableByOs = false,
    bool HasPortableMarkers = false,
    bool HasProgramsFolder = false);

/// <summary>
/// Audit and optional auto-creation outcome for a single drive's Programs/ hierarchy.
/// </summary>
public sealed record DriveProgramsAuditResult(
    string DriveRoot,
    string ProgramsPath,
    string VolumeLabel,
    string DriveTypeLabel,
    string FileSystem,
    string FormattedFreeSpace,
    bool IsLauncherDrive,
    bool HasProgramsFolder,
    bool IsActiveStorageRoot,
    int ExpectedFolderCount,
    int ExistingFolderCount,
    IReadOnlyList<string> MissingFolders,
    IReadOnlyList<string> CreatedFolders,
    IReadOnlyList<string> FailedFolders,
    bool GuideFileCreated,
    string Summary,
    string? ErrorMessage = null,
    IReadOnlyList<string>? EmptyProgramFolders = null)
{
    public IReadOnlyList<string> EmptyProgramFoldersSafe => EmptyProgramFolders ?? [];
    public int CreatedCount => CreatedFolders.Count;
    public int MissingCount => MissingFolders.Count;
    public int FailedCount => FailedFolders.Count;
    public int EmptyProgramFolderCount => EmptyProgramFoldersSafe.Count;
    public bool HasEmptyProgramFolders => EmptyProgramFolderCount > 0;
    public bool IsComplete => HasProgramsFolder && MissingFolders.Count == 0 && FailedFolders.Count == 0;
    public string DisplayTitle => string.IsNullOrWhiteSpace(VolumeLabel)
        ? DriveRoot
        : $"{DriveRoot} ({VolumeLabel})";
    public string CompletenessText => HasProgramsFolder
        ? $"{ExistingFolderCount}/{ExpectedFolderCount} папок"
        : "Нет папки Programs";
    public string BadgeText => IsActiveStorageRoot
        ? "Активно"
        : IsLauncherDrive
            ? "Диск лаунчера"
            : HasProgramsFolder
                ? "Найдена Programs"
                : "Не используется";
    public string BadgeAccentHex => IsActiveStorageRoot
        ? "#34D399"
        : HasProgramsFolder
            ? "#22D3EE"
            : "#94A3B8";
    public string BadgeBgHex => IsActiveStorageRoot
        ? "#2410B981"
        : HasProgramsFolder
            ? "#2206B6D4"
            : "#2264748B";
    public bool CanActivate => HasProgramsFolder && !IsActiveStorageRoot;
    public bool CanRepair => HasProgramsFolder && MissingFolders.Count > 0;
    public bool CanInitialize => !HasProgramsFolder;
}

/// <summary>
/// Aggregate result across all connected ready drives audited for Programs/ hierarchies.
/// </summary>
public sealed record AllDrivesAuditSummary(
    IReadOnlyList<DriveProgramsAuditResult> Drives,
    int DrivesWithProgramsCount,
    int TotalCreatedFolders,
    int TotalMissingBefore,
    int TotalMissingAfter,
    int TotalFailedFolders,
    string ActiveStorageRoot,
    string Summary,
    int TotalEmptyProgramFolders = 0);
