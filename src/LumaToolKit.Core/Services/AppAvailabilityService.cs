using System.Diagnostics;
using System.Linq;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Passive inspector for application and browser availability across USB subfolders and Windows install paths.
/// </summary>
public sealed class AppAvailabilityService : IAppAvailabilityService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix", ".bat", ".cmd"
    };

    private static readonly string[] IgnoredHelperNames =
    [
        "unins000", "uninst", "uninstall", "crashpad", "crashreporter",
        "elevate", "updater", "notification_helper", "createdump"
    ];

    private readonly IPathService _paths;

    public AppAvailabilityService(IPathService paths)
    {
        _paths = paths;
    }

    public AppAvailabilitySnapshot Inspect(AppEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        ProgramType type = entry.ParsedProgramType;

        // 1. Probe read-only Windows installed paths (for Browsers, Installers, and System apps like Edge).
        string? installedExe = FindInstalledWindowsExecutable(entry);
        bool isInstalled = installedExe is not null;
        Version? installedVer = isInstalled ? TryReadFileVersion(installedExe!) : null;
        string? installedVerText = installedVer?.ToString();

        // System built-in Windows entry (e.g. Microsoft Edge)
        if (type == ProgramType.System)
        {
            string? explicitSys = !string.IsNullOrWhiteSpace(entry.MainExecutable)
                ? _paths.TryResolveEnvironmentPath(entry.MainExecutable)
                : null;
            string? targetSys = (explicitSys is not null && File.Exists(explicitSys))
                ? explicitSys
                : installedExe;

            bool available = targetSys is not null && File.Exists(targetSys);
            long size = available ? SafeFileLength(targetSys!) : 0;
            Version? sysVer = available ? TryReadFileVersion(targetSys!) : null;

            return new AppAvailabilitySnapshot(
                State: available ? ProgramState.SystemAvailable : ProgramState.SystemMissing,
                IsPrimaryAvailable: available,
                IsPortablePath: false,
                ResolvedPrimaryExecutable: targetSys,
                ResolvedProgramFolder: available ? Path.GetDirectoryName(targetSys) : null,
                ResolvedWorkingDirectory: available ? Path.GetDirectoryName(targetSys) : null,
                PrimaryFileSizeBytes: size,
                PrimaryFileVersion: sysVer?.ToString(),
                HasInstaller: false,
                InstallerExecutablePath: null,
                InstallerRelativePath: null,
                HasPortable: false,
                PortableExecutablePath: null,
                PortableRelativePath: null,
                HasPackage: false,
                PackageFolderPath: null,
                DiscoveredPackageExecutables: [],
                IsInstalledOnWindows: available,
                InstalledExecutablePath: targetSys,
                InstalledVersion: sysVer?.ToString(),
                CanUpdate: false);
        }

        // 2. Resolve configured program root folder and primary executable on USB.
        string? resolvedPath = _paths.TryResolvePath(entry.Path);
        string? resolvedMainExe = !string.IsNullOrWhiteSpace(entry.MainExecutable)
            ? _paths.TryResolvePath(entry.MainExecutable)
            : null;

        bool isPortablePath = _paths.IsOnSameDrive(resolvedMainExe ?? resolvedPath);

        string? programFolder = DetermineProgramFolder(resolvedPath, resolvedMainExe);

        // 3. Probe standard v2 subfolders (Installer/, Portable/, Package/) if programFolder exists.
        string? installerExe = null;
        string? portableExe = null;
        string? packageFolder = null;
        var packageExecutables = new List<string>();

        if (!string.IsNullOrWhiteSpace(programFolder) && Directory.Exists(programFolder))
        {
            string instDir = Path.Combine(programFolder, "Installer");
            if (Directory.Exists(instDir))
            {
                installerExe = FindBestExecutableInFolder(instDir, preferInstaller: true, maxDepth: 2);
            }

            string portDir = Path.Combine(programFolder, "Portable");
            if (Directory.Exists(portDir))
            {
                portableExe = FindBestExecutableInFolder(portDir, preferInstaller: false, maxDepth: 2);
            }

            string pkgDir = Path.Combine(programFolder, "Package");
            if (Directory.Exists(pkgDir))
            {
                packageFolder = pkgDir;
                packageExecutables.AddRange(EnumerateCandidateExecutables(pkgDir, maxDepth: 3));
            }
        }

        // Also include explicit AdditionalExecutables if present on disk.
        foreach (string extraRel in entry.AdditionalExecutables)
        {
            string? resolvedExtra = _paths.TryResolvePath(extraRel);
            if (resolvedExtra is not null && File.Exists(resolvedExtra))
            {
                string portableRel = _paths.ToPortablePath(resolvedExtra).Path;
                if (!packageExecutables.Contains(portableRel, StringComparer.OrdinalIgnoreCase))
                {
                    packageExecutables.Add(portableRel);
                }
            }
        }

        // Check explicit MainExecutable / Path file directly.
        string? explicitFile = null;
        if (resolvedMainExe is not null && File.Exists(resolvedMainExe))
        {
            explicitFile = resolvedMainExe;
        }
        else if (resolvedPath is not null && File.Exists(resolvedPath))
        {
            explicitFile = resolvedPath;
        }

        if (explicitFile is not null)
        {
            if (type == ProgramType.Installer && installerExe is null)
            {
                installerExe = explicitFile;
            }
            else if (type == ProgramType.Portable && portableExe is null)
            {
                portableExe = explicitFile;
            }
            else if (type == ProgramType.Package)
            {
                packageFolder ??= Path.GetDirectoryName(explicitFile);
                string rel = _paths.ToPortablePath(explicitFile).Path;
                if (!packageExecutables.Contains(rel, StringComparer.OrdinalIgnoreCase))
                {
                    packageExecutables.Insert(0, rel);
                }
            }
        }

        // Probe alternative variants (Installer/Portable/etc.) for the same app.
        foreach (AppVariant variant in entry.GetEffectiveVariants().Skip(1))
        {
            string? vMain = !string.IsNullOrWhiteSpace(variant.MainExecutable)
                ? _paths.TryResolvePath(variant.MainExecutable)
                : null;
            string? vPath = !string.IsNullOrWhiteSpace(variant.Path)
                ? _paths.TryResolvePath(variant.Path)
                : null;
            string? vFile = (vMain is not null && File.Exists(vMain)) ? vMain
                : (vPath is not null && File.Exists(vPath)) ? vPath
                : null;

            if (vFile is null)
            {
                // Try to find by folder + variant type.
                string? vFolder = DetermineProgramFolder(vPath, vMain);
                if (!string.IsNullOrWhiteSpace(vFolder) && Directory.Exists(vFolder))
                {
                    ProgramType vType = variant.ParsedProgramType;
                    if (vType == ProgramType.Installer)
                        vFile ??= FindBestExecutableInFolder(Path.Combine(vFolder, "Installer"), preferInstaller: true, maxDepth: 2)
                               ?? FindBestExecutableInFolder(vFolder, preferInstaller: true, maxDepth: 1);
                    else if (vType == ProgramType.Portable)
                        vFile ??= FindBestExecutableInFolder(Path.Combine(vFolder, "Portable"), preferInstaller: false, maxDepth: 2)
                               ?? FindBestExecutableInFolder(vFolder, preferInstaller: false, maxDepth: 1);
                    else
                        vFile ??= FindBestExecutableInFolder(vFolder, preferInstaller: false, maxDepth: 2);
                }
            }

            if (vFile is null || !File.Exists(vFile)) continue;

            ProgramType vt = variant.ParsedProgramType;
            if (vt == ProgramType.Installer && installerExe is null) installerExe = vFile;
            if (vt == ProgramType.Portable && portableExe is null) portableExe = vFile;
            if (vt == ProgramType.Package)
            {
                packageFolder ??= Path.GetDirectoryName(vFile);
                string rel = _paths.ToPortablePath(vFile).Path;
                if (!packageExecutables.Contains(rel, StringComparer.OrdinalIgnoreCase))
                    packageExecutables.Add(rel);
            }

            explicitFile ??= vFile;
        }

        // Choose the best primary executable without mutating apps.json.
        string? primaryExe = explicitFile;
        if (primaryExe is null)
        {
            primaryExe = type switch
            {
                ProgramType.Installer => installerExe ?? portableExe ?? FirstResolved(packageExecutables),
                ProgramType.Package => FirstResolved(packageExecutables) ?? portableExe ?? installerExe,
                _ => portableExe ?? installerExe ?? FirstResolved(packageExecutables)
            };
        }

        // Fallback: if folder exists directly (e.g. legacy drop without subfolder), search top level safely.
        if (primaryExe is null && !string.IsNullOrWhiteSpace(programFolder) && Directory.Exists(programFolder))
        {
            string? looseExe = FindBestExecutableInFolder(programFolder, preferInstaller: type == ProgramType.Installer, maxDepth: 1);
            if (looseExe is not null)
            {
                primaryExe = looseExe;
                if (type == ProgramType.Installer && installerExe is null) installerExe = looseExe;
                if (type == ProgramType.Portable && portableExe is null) portableExe = looseExe;
            }
        }

        // Resolve working directory: explicit override if valid, otherwise executable's own directory.
        string? resolvedWorkDir = null;
        if (!string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            string? candidateWork = _paths.TryResolvePath(entry.WorkingDirectory);
            if (candidateWork is not null && Directory.Exists(candidateWork))
            {
                resolvedWorkDir = candidateWork;
            }
        }

        resolvedWorkDir ??= primaryExe is not null
            ? Path.GetDirectoryName(primaryExe)
            : (programFolder is not null && Directory.Exists(programFolder) ? programFolder : null);

        bool hasInstaller = installerExe is not null && File.Exists(installerExe);
        bool hasPortable = portableExe is not null && File.Exists(portableExe);
        bool hasPackage = packageFolder is not null && Directory.Exists(packageFolder) &&
                          (packageExecutables.Count > 0 || (explicitFile is not null && type == ProgramType.Package));

        // Reliable update check: ONLY when both USB installer and installed Windows EXE expose valid parseable versions
        // and the local USB installer version is strictly newer than the installed version.
        bool canUpdate = false;
        if (isInstalled && hasInstaller && installedVer is not null)
        {
            Version? instVer = TryReadFileVersion(installerExe!);
            if (instVer is not null && CompareNormalizedVersions(instVer, installedVer) > 0)
            {
                canUpdate = true;
            }
        }

        bool isPrimaryAvailable = primaryExe is not null && File.Exists(primaryExe);
        long primarySize = isPrimaryAvailable ? SafeFileLength(primaryExe!) : 0;
        string? primaryVer = isPrimaryAvailable ? TryReadFileVersion(primaryExe!)?.ToString() : null;

        ProgramState state = ComputeState(
            entry,
            type,
            isInstalled,
            canUpdate,
            hasInstaller,
            hasPortable,
            hasPackage,
            isPrimaryAvailable);

        return new AppAvailabilitySnapshot(
            State: state,
            IsPrimaryAvailable: isPrimaryAvailable || (entry.IsBrowser && isInstalled),
            IsPortablePath: isPortablePath,
            ResolvedPrimaryExecutable: primaryExe ?? (entry.IsBrowser ? installedExe : null),
            ResolvedProgramFolder: programFolder,
            ResolvedWorkingDirectory: resolvedWorkDir,
            PrimaryFileSizeBytes: primarySize,
            PrimaryFileVersion: primaryVer,
            HasInstaller: hasInstaller,
            InstallerExecutablePath: hasInstaller ? installerExe : null,
            InstallerRelativePath: hasInstaller ? _paths.ToPortablePath(installerExe!).Path : null,
            HasPortable: hasPortable,
            PortableExecutablePath: hasPortable ? portableExe : null,
            PortableRelativePath: hasPortable ? _paths.ToPortablePath(portableExe!).Path : null,
            HasPackage: hasPackage,
            PackageFolderPath: packageFolder,
            DiscoveredPackageExecutables: packageExecutables,
            IsInstalledOnWindows: isInstalled,
            InstalledExecutablePath: installedExe,
            InstalledVersion: installedVerText,
            CanUpdate: canUpdate);
    }

    public Version? TryReadFileVersion(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        string ext = Path.GetExtension(filePath);
        if (!ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var fvi = FileVersionInfo.GetVersionInfo(filePath);
            if (fvi.FileMajorPart == 0 && fvi.FileMinorPart == 0 && fvi.FileBuildPart == 0 && fvi.FilePrivatePart == 0)
            {
                if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                {
                    return TryParseVersionPrefix(fvi.ProductVersion);
                }

                return null;
            }

            return new Version(
                Math.Max(0, fvi.FileMajorPart),
                Math.Max(0, fvi.FileMinorPart),
                Math.Max(0, fvi.FileBuildPart),
                Math.Max(0, fvi.FilePrivatePart));
        }
        catch
        {
            return null;
        }
    }

    private static ProgramState ComputeState(
        AppEntry entry,
        ProgramType type,
        bool isInstalled,
        bool canUpdate,
        bool hasInstaller,
        bool hasPortable,
        bool hasPackage,
        bool isPrimaryAvailable)
    {
        if (canUpdate)
        {
            return ProgramState.UpdateAvailable;
        }

        if (entry.IsBrowser)
        {
            if (isInstalled) return ProgramState.Installed;
            if (hasPortable) return ProgramState.PortableFound;
            if (hasInstaller) return ProgramState.InstallerFound;
            return ProgramState.NotDownloaded;
        }

        if (type == ProgramType.Installer)
        {
            if (isInstalled) return ProgramState.Installed;
            if (hasInstaller) return ProgramState.InstallerFound;
            if (hasPortable) return ProgramState.PortableFound;
            return ProgramState.NotDownloaded;
        }

        if (type == ProgramType.Package)
        {
            if (hasPackage || isPrimaryAvailable) return ProgramState.PackageFound;
            if (isInstalled) return ProgramState.Installed;
            return ProgramState.NotDownloaded;
        }

        // Portable default
        if (hasPortable || isPrimaryAvailable) return ProgramState.PortableFound;
        if (hasInstaller) return ProgramState.InstallerFound;
        if (isInstalled) return ProgramState.Installed;
        return ProgramState.Missing;
    }

    private string? FindInstalledWindowsExecutable(AppEntry entry)
    {
        if (entry.InstalledDetectPaths is null || entry.InstalledDetectPaths.Count == 0)
        {
            return null;
        }

        foreach (string template in entry.InstalledDetectPaths)
        {
            string? resolved = _paths.TryResolveEnvironmentPath(template);
            if (resolved is not null && File.Exists(resolved))
            {
                return resolved;
            }
        }

        return null;
    }

    private string? DetermineProgramFolder(string? resolvedPath, string? resolvedMainExe)
    {
        if (!string.IsNullOrWhiteSpace(resolvedPath))
        {
            if (Directory.Exists(resolvedPath))
            {
                return resolvedPath;
            }

            string ext = Path.GetExtension(resolvedPath);
            if (!string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext))
            {
                string? dir = Path.GetDirectoryName(resolvedPath);
                return UnwrapStorageSubfolder(dir);
            }

            // Directory path that doesn't exist yet on USB.
            return resolvedPath;
        }

        if (!string.IsNullOrWhiteSpace(resolvedMainExe))
        {
            return UnwrapStorageSubfolder(Path.GetDirectoryName(resolvedMainExe));
        }

        return null;
    }

    private static string? UnwrapStorageSubfolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        string leaf = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (leaf.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("Portable", StringComparison.OrdinalIgnoreCase) ||
            leaf.Equals("Package", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetDirectoryName(folder) ?? folder;
        }

        return folder;
    }

    private string? FirstResolved(List<string> relativePaths)
    {
        foreach (string rel in relativePaths)
        {
            string? full = _paths.TryResolvePath(rel);
            if (full is not null && File.Exists(full))
            {
                return full;
            }
        }

        return null;
    }

    private List<string> EnumerateCandidateExecutables(string rootFolder, int maxDepth)
    {
        var results = new List<string>();
        CollectFiles(rootFolder, 0, maxDepth, results);
        return results
            .OrderBy(p => p.Count(c => c == '/'))
            .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private void CollectFiles(string dir, int depth, int maxDepth, List<string> results)
    {
        if (depth > maxDepth)
        {
            return;
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                string ext = Path.GetExtension(file);
                if (!SupportedExtensions.Contains(ext))
                {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(file);
                if (IsIgnoredHelper(stem))
                {
                    continue;
                }

                string rel = _paths.ToPortablePath(file).Path;
                if (!results.Contains(rel, StringComparer.OrdinalIgnoreCase))
                {
                    results.Add(rel);
                }
            }

            if (depth < maxDepth)
            {
                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    CollectFiles(sub, depth + 1, maxDepth, results);
                }
            }
        }
        catch
        {
            // Ignore unreadable folders.
        }
    }

    private string? FindBestExecutableInFolder(string folder, bool preferInstaller, int maxDepth)
    {
        var candidates = new List<(string Path, int Depth, long Size, bool LooksInstaller)>();
        CollectRankedFiles(folder, 0, maxDepth, candidates);
        if (candidates.Count == 0)
        {
            return null;
        }

        return candidates
            .OrderBy(c => c.Depth)
            .ThenByDescending(c => preferInstaller ? c.LooksInstaller : !c.LooksInstaller)
            .ThenByDescending(c => c.Size)
            .First()
            .Path;
    }

    private static void CollectRankedFiles(
        string dir,
        int depth,
        int maxDepth,
        List<(string Path, int Depth, long Size, bool LooksInstaller)> results)
    {
        if (depth > maxDepth) return;

        try
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                string ext = Path.GetExtension(file);
                if (!SupportedExtensions.Contains(ext)) continue;

                string stem = Path.GetFileNameWithoutExtension(file);
                if (IsIgnoredHelper(stem)) continue;

                string lower = Path.GetFileName(file).ToLowerInvariant();
                bool looksInstaller = ext.Equals(".msi", StringComparison.OrdinalIgnoreCase) ||
                                      lower.Contains("setup", StringComparison.Ordinal) ||
                                      lower.Contains("install", StringComparison.Ordinal);

                results.Add((file, depth, SafeFileLength(file), looksInstaller));
            }

            if (depth < maxDepth)
            {
                foreach (string sub in Directory.EnumerateDirectories(dir))
                {
                    CollectRankedFiles(sub, depth + 1, maxDepth, results);
                }
            }
        }
        catch
        {
            // Ignore inaccessible directories.
        }
    }

    private static bool IsIgnoredHelper(string stem)
    {
        foreach (string token in IgnoredHelperNames)
        {
            if (stem.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static long SafeFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }

    private static int CompareNormalizedVersions(Version a, Version b)
    {
        int maj = a.Major.CompareTo(b.Major);
        if (maj != 0) return maj;
        int min = a.Minor.CompareTo(b.Minor);
        if (min != 0) return min;
        int bld = Math.Max(0, a.Build).CompareTo(Math.Max(0, b.Build));
        if (bld != 0) return bld;
        return Math.Max(0, a.Revision).CompareTo(Math.Max(0, b.Revision));
    }

    private static Version? TryParseVersionPrefix(string raw)
    {
        string cleaned = raw.Trim();
        int end = 0;
        while (end < cleaned.Length && (char.IsDigit(cleaned[end]) || cleaned[end] == '.'))
        {
            end++;
        }

        string token = cleaned[..end].Trim('.');
        return Version.TryParse(token, out Version? ver) ? ver : null;
    }
}
