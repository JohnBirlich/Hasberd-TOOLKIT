using System.Diagnostics;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Passively enumerates .exe files inside ../Programs/ (skipping obvious uninstallers/updaters/helpers)
/// so users can conveniently add portable tools into apps.json after clicking "Сканировать".
/// Never executes any discovered file.
/// </summary>
public sealed class ProgramScannerService : IProgramScannerService
{
    private static readonly string[] IgnoredNameFragments =
    [
        "unins0",
        "uninstall",
        "crashreporter",
        "crashhandler",
        "updatechecker",
        "updater",
        "vcredist",
        "dxsetup",
        "elevate"
    ];

    private readonly IPathService _paths;

    public ProgramScannerService(IPathService paths)
    {
        _paths = paths;
    }

    public IReadOnlyList<DiscoveredExecutable> ScanProgramsDirectory(
        IEnumerable<AppEntry> existingEntries,
        int maxDepth = 4)
    {
        if (!Directory.Exists(_paths.ProgramsDirectory))
        {
            return [];
        }

        var existingResolved = new HashSet<string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        foreach (var entry in existingEntries)
        {
            string? resolved = _paths.TryResolvePath(entry.Path);
            if (resolved is not null)
            {
                existingResolved.Add(resolved);
            }
        }

        var found = new List<DiscoveredExecutable>();
        ScanRecursive(_paths.ProgramsDirectory, depth: 0, Math.Clamp(maxDepth, 1, 8), existingResolved, found);

        return found
            .OrderBy(item => item.SuggestedCategory, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.SuggestedName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private void ScanRecursive(
        string directory,
        int depth,
        int maxDepth,
        HashSet<string> existingResolved,
        List<DiscoveredExecutable> results)
    {
        if (depth > maxDepth)
        {
            return;
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*.exe", SearchOption.TopDirectoryOnly))
            {
                string fullPath = Path.GetFullPath(file);
                if (existingResolved.Contains(fullPath))
                {
                    continue;
                }

                string fileNameNoExt = Path.GetFileNameWithoutExtension(fullPath);
                if (IsLikelyHelperExecutable(fileNameNoExt))
                {
                    continue;
                }

                (string relativePath, _) = _paths.ToPortablePath(fullPath);
                string category = CategoryCatalog.DetectFromPath(relativePath);
                (string name, string description) = ReadMetadataSafely(fullPath, fileNameNoExt);

                long size = 0;
                try
                {
                    size = new FileInfo(fullPath).Length;
                }
                catch
                {
                    // Ignore transient IO error.
                }

                results.Add(new DiscoveredExecutable(
                    name,
                    description,
                    category,
                    relativePath,
                    fullPath,
                    size));
            }

            if (depth == maxDepth)
            {
                return;
            }

            foreach (string subDir in Directory.EnumerateDirectories(directory))
            {
                string folderName = Path.GetFileName(subDir);
                if (folderName.StartsWith('.') ||
                    string.Equals(folderName, "AppData", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(folderName, "Data", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(folderName, "cache", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                ScanRecursive(subDir, depth + 1, maxDepth, existingResolved, results);
            }
        }
        catch
        {
            // Skip inaccessible subdirectories cleanly.
        }
    }

    private static bool IsLikelyHelperExecutable(string fileNameWithoutExtension)
    {
        foreach (string fragment in IgnoredNameFragments)
        {
            if (fileNameWithoutExtension.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static (string Name, string Description) ReadMetadataSafely(string fullExePath, string fallbackName)
    {
        try
        {
            if (OperatingSystem.IsWindows() && File.Exists(fullExePath))
            {
                var info = FileVersionInfo.GetVersionInfo(fullExePath);
                string? product = info.ProductName?.Trim();
                string? desc = info.FileDescription?.Trim();

                string suggestedName = !string.IsNullOrWhiteSpace(product) && product.Length <= 60
                    ? product
                    : (!string.IsNullOrWhiteSpace(desc) && desc.Length <= 60 ? desc : fallbackName);

                string suggestedDesc = !string.IsNullOrWhiteSpace(desc) &&
                                       !string.Equals(desc, suggestedName, StringComparison.OrdinalIgnoreCase)
                    ? desc
                    : string.Empty;

                return (suggestedName, suggestedDesc);
            }
        }
        catch
        {
            // Ignore malformed PE version resource.
        }

        return (fallbackName, string.Empty);
    }
}
