using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Performs an explicit, read-only scan of ../Programs/ to list EXE files
/// not yet registered in apps.json. Never executes any scanned file.
/// </summary>
public interface IProgramScannerService
{
    IReadOnlyList<DiscoveredExecutable> ScanProgramsDirectory(IEnumerable<AppEntry> existingEntries, int maxDepth = 4);
}
