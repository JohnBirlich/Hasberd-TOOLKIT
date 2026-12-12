using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Read-only catalog for USB ../Scripts/ directory.
/// </summary>
public sealed class ScriptCatalogService : IScriptCatalogService
{
    private readonly IPathService _paths;

    public ScriptCatalogService(IPathService paths)
    {
        _paths = paths;
    }

    public IReadOnlyList<ScriptFileInfo> ListScripts()
    {
        if (!Directory.Exists(_paths.ScriptsDirectory))
        {
            return [];
        }

        var results = new List<ScriptFileInfo>();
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

                results.Add(new ScriptFileInfo(
                    FileName: fileName,
                    RelativePath: _paths.ToPortablePath(file).Path,
                    FullPath: file,
                    Extension: string.IsNullOrEmpty(ext) ? "—" : ext,
                    SizeBytes: size,
                    FormattedSize: ByteSizeFormatter.Format(size)));
            }
        }
        catch
        {
            // Ignore inaccessible directories.
        }

        return results.OrderBy(s => s.FileName, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
