using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Read-only catalog for USB ../Drivers/ and ../Scripts/ directories.
/// </summary>
public sealed class DriverCatalogService : IDriverCatalogService
{
    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix"
    };

    private readonly IPathService _paths;

    public DriverCatalogService(IPathService paths)
    {
        _paths = paths;
    }

    public IReadOnlyList<DriverFileInfo> ListDrivers(string? categoryFilter = null)
    {
        if (!Directory.Exists(_paths.DriversDirectory))
        {
            return [];
        }

        var results = new List<DriverFileInfo>();
        bool filterAll = string.IsNullOrWhiteSpace(categoryFilter) ||
                         string.Equals(categoryFilter, "All", StringComparison.OrdinalIgnoreCase);

        try
        {
            foreach (string file in Directory.EnumerateFiles(_paths.DriversDirectory, "*", SearchOption.AllDirectories))
            {
                string fileName = Path.GetFileName(file);
                if (fileName.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string relInside = Path.GetRelativePath(_paths.DriversDirectory, file).Replace('\\', '/');
                string[] parts = relInside.Split('/', StringSplitOptions.RemoveEmptyEntries);
                string category = parts.Length > 1 ? parts[0] : "Other";

                if (!filterAll && !string.Equals(category, categoryFilter, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                long size = 0;
                try { size = new FileInfo(file).Length; } catch { /* ignore */ }
                string ext = Path.GetExtension(file).ToLowerInvariant();

                results.Add(new DriverFileInfo(
                    Category: category,
                    FileName: fileName,
                    RelativePath: _paths.ToPortablePath(file).Path,
                    FullPath: file,
                    Extension: string.IsNullOrEmpty(ext) ? "—" : ext,
                    SizeBytes: size,
                    FormattedSize: ByteSizeFormatter.Format(size),
                    IsExecutable: ExecutableExtensions.Contains(ext)));
            }
        }
        catch
        {
            // Ignore unreadable directories on removable storage.
        }

        return results
            .OrderBy(d => d.Category, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(d => d.IsExecutable)
            .ThenBy(d => d.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<DriverFileInfo> ListScripts()
    {
        if (!Directory.Exists(_paths.ScriptsDirectory))
        {
            return [];
        }

        var results = new List<DriverFileInfo>();
        try
        {
            foreach (string file in Directory.EnumerateFiles(_paths.ScriptsDirectory, "*", SearchOption.AllDirectories))
            {
                string fileName = Path.GetFileName(file);
                if (fileName.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                long size = 0;
                try { size = new FileInfo(file).Length; } catch { /* ignore */ }
                string ext = Path.GetExtension(file).ToLowerInvariant();

                results.Add(new DriverFileInfo(
                    Category: "Scripts",
                    FileName: fileName,
                    RelativePath: _paths.ToPortablePath(file).Path,
                    FullPath: file,
                    Extension: string.IsNullOrEmpty(ext) ? "—" : ext,
                    SizeBytes: size,
                    FormattedSize: ByteSizeFormatter.Format(size),
                    IsExecutable: false));
            }
        }
        catch
        {
            // Ignore inaccessible directories.
        }

        return results.OrderBy(s => s.FileName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public IReadOnlyDictionary<string, int> GetCategoryCounts()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string sub in PortablePathService.DriverSubfolders)
        {
            counts[sub] = 0;
        }

        foreach (var item in ListDrivers())
        {
            if (counts.TryGetValue(item.Category, out int current))
            {
                counts[item.Category] = current + 1;
            }
            else
            {
                counts[item.Category] = 1;
            }
        }

        return counts;
    }
}
