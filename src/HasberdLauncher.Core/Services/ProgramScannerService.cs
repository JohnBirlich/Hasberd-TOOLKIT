using System.Diagnostics;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Passively enumerates .exe / .msi files inside ../Programs/ (skipping uninstallers, crash reporters,
/// updaters, and redistributable helpers).
/// Supports:
/// - v2 tree: Programs/{Shared|Basic|Advanced}/{Category}/{ProgramName}/{Installer|Portable|Package}/...
/// - Legacy v1 tree: Programs/{Category}/{ProgramName}/app.exe or Programs/{Category}/app.exe
/// Profile folder names (Shared, Basic, Advanced) are NEVER returned as categories.
/// Multiple EXEs inside a single program/Package folder are grouped into one candidate with CandidateExecutables.
/// Never executes any discovered file.
/// </summary>
public sealed class ProgramScannerService : IProgramScannerService
{
    private static readonly string[] IgnoredNameFragments =
    [
        "unins0",
        "uninst",
        "uninstall",
        "crashreporter",
        "crashhandler",
        "crashpad",
        "updatechecker",
        "updater",
        "vcredist",
        "dxsetup",
        "elevate",
        "createdump",
        "notification_helper",
        "squirrel",
        "wow_helper",
        "default-browser-agent",
        "pingsender",
        "maintenanceservice"
    ];

    private static readonly HashSet<string> StorageSubfolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Installer",
        "Installers",
        "Portable",
        "Package",
        "Packages"
    };

    private static readonly HashSet<string> IgnoredSubfolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "AppData",
        "Data",
        "cache",
        "locales",
        "resources",
        "__pycache__",
        "logs",
        "temp",
        "tmp"
    };

    private static readonly HashSet<string> ScannedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe",
        ".msi"
    };

    private readonly IPathService _paths;

    public ProgramScannerService(IPathService paths)
    {
        _paths = paths;
    }

    public IReadOnlyList<DiscoveredExecutable> ScanProgramsDirectory(
        IEnumerable<AppEntry> existingEntries,
        int maxDepth = 6)
    {
        if (!Directory.Exists(_paths.ProgramsDirectory))
        {
            return [];
        }

        StringComparer pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        var existingFiles = new HashSet<string>(pathComparer);
        var existingProgramFolders = new HashSet<string>(pathComparer);

        foreach (AppEntry entry in existingEntries)
        {
            if (entry is null) continue;

            AddResolved(entry.Path, existingFiles, existingProgramFolders);
            AddResolved(entry.MainExecutable, existingFiles, existingProgramFolders);

            if (entry.AdditionalExecutables is not null)
            {
                foreach (string extra in entry.AdditionalExecutables)
                {
                    AddResolved(extra, existingFiles, existingProgramFolders);
                }
            }
        }

        var rawOptions = new List<(string GroupKey, string ProgramFolderFull, string SuggestedFolderName, string Profile, string Category, DiscoveredExeOption Option)>();
        ScanRecursive(_paths.ProgramsDirectory, depth: 0, Math.Clamp(maxDepth, 1, 8), existingFiles, rawOptions);

        // Group candidates belonging to the same program directory (especially Package/ multi-EXE bundles).
        var grouped = new List<DiscoveredExecutable>();
        foreach (var group in rawOptions.GroupBy(x => x.GroupKey, pathComparer))
        {
            var first = group.First();

            // Skip whole group if that exact program root directory is already registered in apps.json
            // AND at least one candidate sits inside a standard v2 subfolder of a registered entry.
            bool folderAlreadyRegistered = existingProgramFolders.Contains(first.ProgramFolderFull);
            var options = group
                .Select(x => x.Option)
                .DistinctBy(o => o.FullPath, pathComparer)
                .OrderBy(o => StoragePriority(o.StorageFolder))
                .ThenBy(o => o.RelativePath.Count(c => c == '/'))
                .ThenByDescending(o => o.FileSizeBytes)
                .ToList();

            if (options.Count == 0)
            {
                continue;
            }

            if (folderAlreadyRegistered)
            {
                // Avoid flooding scan results with companion EXEs of an already-registered program folder.
                continue;
            }

            DiscoveredExeOption primary = SelectBestPrimaryOption(options, first.SuggestedFolderName);
            string fileStem = Path.GetFileNameWithoutExtension(primary.FullPath);
            (string metaName, string metaDesc) = ReadMetadataSafely(primary.FullPath, string.IsNullOrWhiteSpace(first.SuggestedFolderName) ? fileStem : first.SuggestedFolderName);

            // Prefer readable folder name when metadata fell back to generic "setup" / "install".
            string displayName = IsGenericExeName(metaName) && !string.IsNullOrWhiteSpace(first.SuggestedFolderName)
                ? first.SuggestedFolderName
                : metaName;

            string folderRel = _paths.ToPortablePath(first.ProgramFolderFull).Path;

            // Detect Package automatically if inside Package/ OR multiple distinct non-installer EXEs share one folder.
            ProgramType inferredType = primary.InferredType;
            if (options.Any(o => string.Equals(o.StorageFolder, "Package", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(o.StorageFolder, "Packages", StringComparison.OrdinalIgnoreCase)))
            {
                inferredType = ProgramType.Package;
            }

            string description = !string.IsNullOrWhiteSpace(metaDesc)
                ? metaDesc
                : options.Count > 1
                    ? $"Найдено исполняемых файлов: {options.Count} (выберите главный EXE)"
                    : string.Empty;

            grouped.Add(new DiscoveredExecutable(
                SuggestedName: displayName,
                SuggestedDescription: description,
                SuggestedCategory: first.Category,
                RelativePath: primary.RelativePath,
                FullPath: primary.FullPath,
                FileSizeBytes: primary.FileSizeBytes,
                SuggestedProfile: first.Profile,
                SuggestedProgramType: inferredType,
                ProgramFolderRelativePath: folderRel,
                CandidateExecutables: options));
        }

        return grouped
            .OrderBy(item => ProfileOrder(item.SuggestedProfile))
            .ThenBy(item => item.SuggestedCategory, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.SuggestedName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private void AddResolved(string? configuredPath, HashSet<string> existingFiles, HashSet<string> existingFolders)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
        {
            return;
        }

        string? resolved = _paths.TryResolvePath(configuredPath);
        if (resolved is null)
        {
            return;
        }

        string normalized = TrimEnd(resolved);
        string ext = Path.GetExtension(normalized);
        if (!string.IsNullOrEmpty(ext) && ScannedExtensions.Contains(ext))
        {
            existingFiles.Add(normalized);
            // If file sits inside Installer/Portable/Package, also mark its parent program folder.
            string? dir = Path.GetDirectoryName(normalized);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                string leaf = Path.GetFileName(TrimEnd(dir));
                if (StorageSubfolders.Contains(leaf))
                {
                    string? programRoot = Path.GetDirectoryName(TrimEnd(dir));
                    if (!string.IsNullOrWhiteSpace(programRoot) && !IsCategoryOrProfileRoot(programRoot))
                    {
                        existingFolders.Add(TrimEnd(programRoot));
                    }
                }
            }
        }
        else if (!ext.Equals(".bat", StringComparison.OrdinalIgnoreCase) &&
                 !ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            if (!IsCategoryOrProfileRoot(normalized))
            {
                existingFolders.Add(normalized);
            }
        }
    }

    private bool IsCategoryOrProfileRoot(string fullFolder)
    {
        string programsRoot = TrimEnd(Path.GetFullPath(_paths.ProgramsDirectory));
        if (string.Equals(fullFolder, programsRoot, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string rel = Path.GetRelativePath(programsRoot, fullFolder).Replace('\\', '/');
        if (rel.StartsWith("..", StringComparison.Ordinal))
        {
            return false;
        }

        string[] segs = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segs.Length == 1)
        {
            return true; // Either profile (Shared/Basic/Advanced) or legacy category (Utilities)
        }

        if (segs.Length == 2 && CategoryCatalog.IsProfileSegment(segs[0]))
        {
            return true; // v2 category folder (Shared/Browsers)
        }

        return false;
    }

    private void ScanRecursive(
        string directory,
        int depth,
        int maxDepth,
        HashSet<string> existingFiles,
        List<(string GroupKey, string ProgramFolderFull, string SuggestedFolderName, string Profile, string Category, DiscoveredExeOption Option)> results)
    {
        if (depth > maxDepth)
        {
            return;
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
            {
                string ext = Path.GetExtension(file);
                if (!ScannedExtensions.Contains(ext))
                {
                    continue;
                }

                string fullPath = Path.GetFullPath(file);
                if (existingFiles.Contains(fullPath))
                {
                    continue;
                }

                string fileNameNoExt = Path.GetFileNameWithoutExtension(fullPath);
                if (IsLikelyHelperExecutable(fileNameNoExt))
                {
                    continue;
                }

                (string relativePath, _) = _paths.ToPortablePath(fullPath);
                string profile = CategoryCatalog.DetectProfileFromPath(relativePath);
                string category = CategoryCatalog.DetectFromPath(relativePath);
                ProgramType inferredType = CategoryCatalog.DetectProgramTypeFromPath(relativePath);

                long size = 0;
                try { size = new FileInfo(fullPath).Length; } catch { /* ignore */ }

                (string groupKey, string programFolderFull, string folderLabel, string storageFolder) =
                    ResolveGrouping(fullPath);

                var option = new DiscoveredExeOption(
                    FileName: Path.GetFileName(fullPath),
                    RelativePath: relativePath,
                    FullPath: fullPath,
                    StorageFolder: storageFolder,
                    InferredType: inferredType,
                    FileSizeBytes: size);

                results.Add((groupKey, programFolderFull, folderLabel, profile, category, option));
            }

            if (depth == maxDepth)
            {
                return;
            }

            foreach (string subDir in Directory.EnumerateDirectories(directory))
            {
                string folderName = Path.GetFileName(subDir);
                if (folderName.StartsWith('.') || IgnoredSubfolders.Contains(folderName))
                {
                    continue;
                }

                ScanRecursive(subDir, depth + 1, maxDepth, existingFiles, results);
            }
        }
        catch
        {
            // Skip inaccessible subdirectories cleanly.
        }
    }

    private (string GroupKey, string ProgramFolderFull, string FolderLabel, string StorageFolder) ResolveGrouping(string fullFilePath)
    {
        string programsRoot = TrimEnd(Path.GetFullPath(_paths.ProgramsDirectory));
        string relFromPrograms = Path.GetRelativePath(programsRoot, fullFilePath).Replace('\\', '/');
        string[] segs = relFromPrograms.Split('/', StringSplitOptions.RemoveEmptyEntries);

        // Identify where the program folder starts inside Programs/:
        // v2:   [Profile] / [Category] / [ProgramName] / ([Installer|Portable|Package] / ...) / file.exe
        // v1:   [Category] / [ProgramName] / file.exe
        // loose:[Category] / file.exe   (or [Profile] / [Category] / file.exe)
        int startIdx = 0;
        if (segs.Length > 0 && CategoryCatalog.IsProfileSegment(segs[0]))
        {
            startIdx = 1;
        }

        // Advance past category folder when present.
        if (segs.Length > startIdx + 1 &&
            CategoryCatalog.AssignableCategories.Any(c =>
                string.Equals(c.FolderName, segs[startIdx], StringComparison.OrdinalIgnoreCase)))
        {
            startIdx++;
        }

        // If the file is sitting directly inside the category or profile root (no per-program folder),
        // treat each loose executable as its own candidate!
        if (startIdx >= segs.Length - 1)
        {
            string parentDir = TrimEnd(Path.GetDirectoryName(fullFilePath) ?? programsRoot);
            string stem = Path.GetFileNameWithoutExtension(fullFilePath);
            return (fullFilePath, parentDir, stem, string.Empty);
        }

        string programFolderName = segs[startIdx];
        string programFolderFull = programsRoot;
        for (int i = 0; i <= startIdx; i++)
        {
            programFolderFull = Path.Combine(programFolderFull, segs[i]);
        }

        string storageFolder = string.Empty;
        for (int i = startIdx + 1; i < segs.Length - 1; i++)
        {
            if (StorageSubfolders.Contains(segs[i]))
            {
                storageFolder = segs[i];
                break;
            }
        }

        return (TrimEnd(programFolderFull), TrimEnd(programFolderFull), programFolderName, storageFolder);
    }

    private static DiscoveredExeOption SelectBestPrimaryOption(List<DiscoveredExeOption> options, string folderName)
    {
        if (options.Count == 1)
        {
            return options[0];
        }

        string cleanFolder = folderName.Replace(" ", string.Empty).Replace("-", string.Empty).Replace("_", string.Empty);

        // Prefer an EXE matching the program folder name (e.g. "Rufus" -> "rufus-4.5.exe").
        DiscoveredExeOption? nameMatch = options.FirstOrDefault(o =>
        {
            string stem = Path.GetFileNameWithoutExtension(o.FileName)
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .Replace("_", string.Empty);
            return !string.IsNullOrEmpty(cleanFolder) &&
                   (stem.Contains(cleanFolder, StringComparison.OrdinalIgnoreCase) ||
                    cleanFolder.Contains(stem, StringComparison.OrdinalIgnoreCase));
        });

        return nameMatch ?? options[0];
    }

    private static int StoragePriority(string storageFolder)
    {
        if (storageFolder.Equals("Portable", StringComparison.OrdinalIgnoreCase)) return 0;
        if (storageFolder.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
            storageFolder.Equals("Installers", StringComparison.OrdinalIgnoreCase)) return 1;
        if (storageFolder.Equals("Package", StringComparison.OrdinalIgnoreCase) ||
            storageFolder.Equals("Packages", StringComparison.OrdinalIgnoreCase)) return 2;
        return 3;
    }

    private static int ProfileOrder(string profile) => profile switch
    {
        ProfileKeys.Shared => 0,
        ProfileKeys.Basic => 1,
        ProfileKeys.Advanced => 2,
        _ => 3
    };

    private static bool IsGenericExeName(string name)
    {
        string lower = name.Trim().ToLowerInvariant();
        return lower is "setup" or "install" or "installer" or "launcher" or "start" or "run" or "autorun" or "app";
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

    private static string TrimEnd(string path) =>
        path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    public static (string Name, string Description) ReadMetadataSafely(string fullExePath, string fallbackName)
    {
        try
        {
            if (OperatingSystem.IsWindows() && File.Exists(fullExePath) &&
                Path.GetExtension(fullExePath).Equals(".exe", StringComparison.OrdinalIgnoreCase))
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
