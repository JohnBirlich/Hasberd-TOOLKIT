using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Injectable drive enumerator wrapping DriveInfo.GetDrives() for deterministic unit testing.
/// </summary>
public interface IDriveEnumerator
{
    IReadOnlyList<DetectedDriveInfo> GetReadyDrives(string launcherDriveRoot);
}

/// <summary>
/// Scans connected drives for existing Programs/ directories (e.g. C:\Programs, G:\Programs),
/// audits the full canonical hierarchy (all 52 built-in program folders + custom apps from apps.json +
/// Runtimes/Drivers/Scripts), and automatically creates missing folders without touching existing files.
/// Never creates a brand-new Programs/ root on unrelated drives unless explicitly requested by the user.
/// </summary>
public interface IProgramsStructureService
{
    /// <summary>
    /// Checks all ready drives (plus the launcher's container directory if not already at a drive root)
    /// for an existing Programs/ folder. When autoCreateMissingOnExistingPrograms is true, automatically
    /// creates missing subfolders inside every drive where Programs/ already exists.
    /// </summary>
    AllDrivesAuditSummary AuditAllDrives(
        IEnumerable<AppEntry>? apps = null,
        bool autoCreateMissingOnExistingPrograms = true,
        bool includeLauncherRootEvenIfMissing = false,
        bool createGuideFile = true);

    /// <summary>
    /// Audits and optionally creates the complete folder hierarchy under a specific drive or folder root
    /// (e.g. G:\ or C:\). Existing files are never overwritten or deleted.
    /// </summary>
    DriveProgramsAuditResult EnsureHierarchyAtRoot(
        string rootDirectory,
        IEnumerable<AppEntry>? apps = null,
        bool createProgramsIfMissing = true,
        bool autoCreateMissing = true,
        bool createGuideFile = true);

    /// <summary>
    /// Ensures the relative folder (including Installer/Portable/Package) for a single AppEntry exists
    /// under ActiveStorageRoot. Returns true if created or already existing.
    /// </summary>
    bool EnsureAppFolder(AppEntry entry, out string? createdOrExistingPath, out string? errorMessage);

    /// <summary>
    /// Ensures Programs\HOW_TO_ADD_APPS.txt exists under the active storage root (never overwrites user edits unless overwrite=true).
    /// </summary>
    string? EnsureGuideFile(string? rootDirectory = null, bool overwrite = false);
}
