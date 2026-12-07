using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Performs an explicit, read-only recursive scan of ../Programs/ (both v2 profile trees and legacy v1 folders)
/// to discover executable programs not yet registered in apps.json.
/// Groups multiple EXEs inside the same program/Package directory for manual main-EXE selection.
/// Never executes any scanned file.
/// </summary>
public interface IProgramScannerService
{
    IReadOnlyList<DiscoveredExecutable> ScanProgramsDirectory(IEnumerable<AppEntry> existingEntries, int maxDepth = 6);
}
