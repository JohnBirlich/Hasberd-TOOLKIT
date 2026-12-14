using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Injectable drive enumerator wrapping DriveInfo.GetDrives() for deterministic unit testing.
/// </summary>
public interface IDriveEnumerator
{
    IReadOnlyList<DetectedDriveInfo> GetReadyDrives(string launcherDriveRoot);
}

/// <summary>
/// Scans connected drives for existing Programs/ directories (e.g. C:\Programs, G:\Programs),
/// audits the canonical Programs hierarchy plus Runtimes/Scripts. Audits are read-only by default;
/// repair and initialization are explicit user actions. Drivers folders are never generated.
/// </summary>
public interface IProgramsStructureService
{
    /// <summary>
    /// Checks all ready drives (plus the launcher's container directory if not already at a drive root)
    /// for an existing Programs/ folder. Folder creation and guide generation are opt-in.
    /// </summary>
    AllDrivesAuditSummary AuditAllDrives(
        IEnumerable<AppEntry>? apps = null,
        bool autoCreateMissingOnExistingPrograms = false,
        bool includeLauncherRootEvenIfMissing = false,
        bool createGuideFile = false);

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
