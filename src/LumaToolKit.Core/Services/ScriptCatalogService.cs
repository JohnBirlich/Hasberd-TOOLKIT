using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>Read-only catalog for the Scripts directory of the active toolkit.</summary>
public sealed class ScriptCatalogService(IPathService paths) : IScriptCatalogService
{
    public ScriptCatalogResult ListScripts()
    {
        string root = paths.ScriptsDirectory;
        var results = new List<ScriptFileInfo>();
        var warnings = new List<string>();
        var directories = new Stack<string>();
        directories.Push(root);

        while (directories.TryPop(out string? directory))
        {
            try
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                {
                    warnings.Add($"Пропущена ссылка на каталог: {directory}");
                    continue;
                }

                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    try
                    {
                        var attributes = File.GetAttributes(entry);
                        if ((attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            warnings.Add($"Пропущена ссылка: {entry}");
                            continue;
                        }

                        if ((attributes & FileAttributes.Directory) != 0)
                        {
                            directories.Push(entry);
                            continue;
                        }

                        string name = Path.GetFileName(entry);
                        if (name.Equals(".gitkeep", StringComparison.OrdinalIgnoreCase))
                            continue;

                        long size = new FileInfo(entry).Length;
                        string extension = Path.GetExtension(entry).ToLowerInvariant();
                        results.Add(new ScriptFileInfo(
                            FileName: name,
                            RelativePath: paths.ToPortablePath(entry).Path,
                            FullPath: entry,
                            Extension: string.IsNullOrEmpty(extension) ? "—" : extension,
                            SizeBytes: size,
                            FormattedSize: ByteSizeFormatter.Format(size)));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        warnings.Add($"Не удалось прочитать файл или каталог {entry}: {ex.Message}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Не удалось прочитать каталог {directory}: {ex.Message}");
            }
        }

        return new ScriptCatalogResult(
            results.OrderBy(s => s.FileName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => s.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray(),
            warnings.ToArray());
    }
}
