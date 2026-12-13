using System.Text;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Default OS drive enumerator backed by DriveInfo.GetDrives().
/// Skips optical CD-ROM drives and unready volumes safely.
/// </summary>
public sealed class SystemDriveEnumerator : IDriveEnumerator
{
    public IReadOnlyList<DetectedDriveInfo> GetReadyDrives(string launcherDriveRoot)
    {
        var list = new List<DetectedDriveInfo>();
        string normLauncher = TrimRoot(launcherDriveRoot);
        StringComparison cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch
        {
            return list;
        }

        foreach (DriveInfo d in drives)
        {
            try
            {
                if (d.DriveType is DriveType.Network or DriveType.CDRom or DriveType.Ram or DriveType.NoRootDirectory)
                {
                    continue;
                }

                if (!d.IsReady)
                {
                    continue;
                }

                string root = d.RootDirectory.FullName;
                bool isLauncher = string.Equals(TrimRoot(root), normLauncher, cmp);
                bool hasProgramsFolder = Directory.Exists(Path.Combine(root, "Programs"));
                bool hasPortableMarkers = Directory.Exists(Path.Combine(root, "PortableLauncher"))
                    || File.Exists(Path.Combine(root, "PortableLauncher", "apps.json"))
                    || File.Exists(Path.Combine(root, "PortableLauncher", "Luma-ToolKit.exe"));

                // Include removable-by-OS drives. Include fixed drives only when they are the launcher
                // drive or show explicit portable-launcher markers (covers USB devices reported as Fixed
                // without misidentifying a random internal disk that merely happens to have a Programs folder).
                // Programs-folder presence alone is NOT treated as a USB/portable proof.
                bool isRemovableByOs = d.DriveType == DriveType.Removable;
                bool include = isRemovableByOs || isLauncher || hasPortableMarkers;
                if (!include)
                {
                    continue;
                }

                string label = SafeGet(() => d.VolumeLabel, string.Empty);
                string fs = SafeGet(() => d.DriveFormat, "—");
                long free = SafeGet(() => d.AvailableFreeSpace, 0L);
                long total = SafeGet(() => d.TotalSize, 0L);

                string typeLabel = d.DriveType switch
                {
                    DriveType.Removable => "Съёмный накопитель (Removable)",
                    DriveType.Fixed when hasPortableMarkers => "Локальный диск (Fixed) с портативной структурой Luma",
                    DriveType.Fixed when hasProgramsFolder => "Локальный диск (Fixed) с папкой Programs",
                    DriveType.Fixed => "Локальный диск (Fixed)",
                    DriveType.Network => "Сетевой диск",
                    DriveType.Ram => "RAM-диск",
                    _ => d.DriveType.ToString()
                };

                list.Add(new DetectedDriveInfo(
                    root,
                    label,
                    typeLabel,
                    fs,
                    free,
                    total,
                    true,
                    isLauncher,
                    isRemovableByOs,
                    hasPortableMarkers,
                    hasProgramsFolder));
            }
            catch
            {
                // Ignore transient or inaccessible drives (e.g. ejecting USB).
            }
        }

        return list
            .OrderByDescending(x => x.IsLauncherDrive)
            .ThenBy(x => x.RootPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static T SafeGet<T>(Func<T> getter, T fallback)
    {
        try { return getter(); }
        catch { return fallback; }
    }

    private static string TrimRoot(string path) =>
        path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}

/// <summary>
/// Audits all connected ready drives for existing Programs/ hierarchies (e.g. C:\Programs, G:\Programs)
/// and safely creates any missing folders/subfolders + HOW_TO_ADD_APPS.txt without altering user files.
/// </summary>
public sealed class ProgramsStructureService : IProgramsStructureService
{
    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly IDriveEnumerator _driveEnumerator;

    public ProgramsStructureService(
        IPathService paths,
        ILoggerService logger,
        IDriveEnumerator? driveEnumerator = null)
    {
        _paths = paths;
        _logger = logger;
        _driveEnumerator = driveEnumerator ?? new SystemDriveEnumerator();
    }

    public AllDrivesAuditSummary AuditAllDrives(
        IEnumerable<AppEntry>? apps = null,
        bool autoCreateMissingOnExistingPrograms = true,
        bool includeLauncherRootEvenIfMissing = false,
        bool createGuideFile = true)
    {
        IReadOnlyList<AppEntry> appList = apps is null ? [] : apps.Where(a => a is not null).ToArray();
        IReadOnlyList<DetectedDriveInfo> detected = _driveEnumerator.GetReadyDrives(_paths.DriveRoot);

        StringComparer cmp = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        var seenRoots = new HashSet<string>(cmp);
        var results = new List<DriveProgramsAuditResult>();

        // Audit launcher container first when launcher is on a removable-by-OS drive,
        // or when the container already has Programs (portable layout on fixed/external disk).
        string launcherContainer = NormalizeRoot(_paths.UsbContainerDirectory);
        DetectedDriveInfo? launcherDriveMeta = detected.FirstOrDefault(d =>
            cmp.Equals(NormalizeRoot(d.RootPath), launcherContainer))
            ?? detected.FirstOrDefault(d => d.IsLauncherDrive);

        bool launcherIsRemovableByOs = launcherDriveMeta?.IsRemovableByOs == true;
        bool launcherHasPortableMarkers = launcherDriveMeta?.HasPortableMarkers == true;
        bool launcherHasPrograms = Directory.Exists(Path.Combine(_paths.UsbContainerDirectory, "Programs"));
        if (launcherIsRemovableByOs || launcherHasPortableMarkers || launcherHasPrograms || includeLauncherRootEvenIfMissing)
        {
            seenRoots.Add(launcherContainer);
            results.Add(AuditSingleRoot(
                rootDirectory: _paths.UsbContainerDirectory,
                volumeLabel: launcherDriveMeta?.VolumeLabel ?? string.Empty,
                driveTypeLabel: launcherDriveMeta?.DriveTypeLabel ?? (launcherIsRemovableByOs ? "Съёмный накопитель" : "Локальный диск"),
                fileSystem: launcherDriveMeta?.FileSystem ?? "—",
                freeSpaceBytes: launcherDriveMeta?.FreeSpaceBytes ?? 0,
                isLauncherDrive: true,
                apps: appList,
                createProgramsIfMissing: includeLauncherRootEvenIfMissing,
                autoCreateMissing: autoCreateMissingOnExistingPrograms,
                createGuideFile: createGuideFile));
        }

        // Audit other ready removable/portable-layout drives for an existing X:\Programs folder.
        // Do NOT include a plain fixed local disk just because it happens to contain a Programs folder.
        foreach (DetectedDriveInfo drive in detected)
        {
            if (!drive.IsReady || string.IsNullOrWhiteSpace(drive.RootPath))
            {
                continue;
            }

            bool includeDrive = drive.IsRemovableByOs || drive.HasPortableMarkers || drive.IsLauncherDrive;
            if (!includeDrive)
            {
                continue;
            }

            string normRoot = NormalizeRoot(drive.RootPath);
            if (!seenRoots.Add(normRoot))
            {
                continue;
            }

            results.Add(AuditSingleRoot(
                rootDirectory: drive.RootPath,
                volumeLabel: drive.VolumeLabel,
                driveTypeLabel: drive.DriveTypeLabel,
                fileSystem: drive.FileSystem,
                freeSpaceBytes: drive.FreeSpaceBytes,
                isLauncherDrive: false,
                apps: appList,
                createProgramsIfMissing: false, // Never create X:\Programs on unrelated drives automatically!
                autoCreateMissing: autoCreateMissingOnExistingPrograms,
                createGuideFile: createGuideFile));
        }

        int withPrograms = results.Count(r => r.HasProgramsFolder);
        int totalCreated = results.Sum(r => r.CreatedCount);
        int totalMissingAfter = results.Where(r => r.HasProgramsFolder).Sum(r => r.MissingCount);
        int totalFailed = results.Sum(r => r.FailedCount);
        int totalMissingBefore = totalCreated + totalMissingAfter;

        string summary;
        if (withPrograms == 0)
        {
            summary = $"Проверено дисков: {results.Count}. Папка Programs пока не найдена — создайте структуру одной кнопкой.";
        }
        else if (totalCreated > 0 && totalFailed == 0)
        {
            summary = $"Найдено дисков с Programs: {withPrograms}. Автоматически создано недостающих папок: {totalCreated}.";
        }
        else if (totalCreated > 0 && totalFailed > 0)
        {
            summary = $"Найдено дисков с Programs: {withPrograms}. Создано папок: {totalCreated}, ошибок доступа: {totalFailed}.";
        }
        else if (totalMissingAfter > 0)
        {
            summary = $"Найдено дисков с Programs: {withPrograms}. Недостаёт папок: {totalMissingAfter}.";
        }
        else
        {
            summary = $"Найдено дисков с Programs: {withPrograms}. Все папки и подпапки на месте.";
        }

        _logger.Info("Structure", summary);

        return new AllDrivesAuditSummary(
            Drives: results,
            DrivesWithProgramsCount: withPrograms,
            TotalCreatedFolders: totalCreated,
            TotalMissingBefore: totalMissingBefore,
            TotalMissingAfter: totalMissingAfter,
            TotalFailedFolders: totalFailed,
            ActiveStorageRoot: _paths.ActiveStorageRoot,
            Summary: summary);
    }

    public DriveProgramsAuditResult EnsureHierarchyAtRoot(
        string rootDirectory,
        IEnumerable<AppEntry>? apps = null,
        bool createProgramsIfMissing = true,
        bool autoCreateMissing = true,
        bool createGuideFile = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);

        string fullRoot = Path.GetFullPath(rootDirectory.Trim());
        StringComparison cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        bool isLauncher = string.Equals(NormalizeRoot(fullRoot), NormalizeRoot(_paths.UsbContainerDirectory), cmp);

        string label = string.Empty;
        string fs = "—";
        string typeLabel = isLauncher ? "Диск лаунчера" : "Диск";
        long free = 0;

        try
        {
            string? osRoot = Path.GetPathRoot(fullRoot);
            if (!string.IsNullOrEmpty(osRoot))
            {
                var info = new DriveInfo(osRoot);
                if (info.IsReady)
                {
                    label = info.VolumeLabel;
                    fs = info.DriveFormat;
                    free = info.AvailableFreeSpace;
                    typeLabel = info.DriveType == DriveType.Removable ? "USB / Съёмный" : "Локальный диск";
                }
            }
        }
        catch
        {
            // Ignore DriveInfo failures on synthetic/temp paths.
        }

        var result = AuditSingleRoot(
            rootDirectory: fullRoot,
            volumeLabel: label,
            driveTypeLabel: typeLabel,
            fileSystem: fs,
            freeSpaceBytes: free,
            isLauncherDrive: isLauncher,
            apps: apps is null ? [] : apps.Where(a => a is not null).ToArray(),
            createProgramsIfMissing: createProgramsIfMissing,
            autoCreateMissing: autoCreateMissing,
            createGuideFile: createGuideFile);

        _logger.Info("Structure", $"{fullRoot}: {result.Summary}");
        return result;
    }

    public bool EnsureAppFolder(AppEntry entry, out string? createdOrExistingPath, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(entry);
        createdOrExistingPath = null;
        errorMessage = null;

        if (entry.ParsedProgramType == ProgramType.System)
        {
            return true;
        }

        string? rel = UsbHierarchyCatalog.TryExtractRootRelativeFolder(entry, _paths.CurrentFolderOverrides);
        if (string.IsNullOrWhiteSpace(rel))
        {
            return true;
        }

        try
        {
            string targetDir = Path.GetFullPath(Path.Combine(
                _paths.ActiveStorageRoot,
                rel.Replace('/', Path.DirectorySeparatorChar)));

            if (!Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
                _logger.Info("Structure", $"Создана папка для приложения «{entry.Name}»: {rel}");
            }

            createdOrExistingPath = targetDir;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            errorMessage = ex.Message;
            _logger.Warn("Structure", $"Не удалось создать папку для «{entry.Name}» ({rel}): {ex.Message}");
            return false;
        }
    }

    public string? EnsureGuideFile(string? rootDirectory = null, bool overwrite = false)
    {
        string targetRoot = string.IsNullOrWhiteSpace(rootDirectory)
            ? _paths.ActiveStorageRoot
            : Path.GetFullPath(rootDirectory.Trim());

        FolderPathOverrides overrides = _paths.CurrentFolderOverrides;
        string programsDir = Path.Combine(
            targetRoot,
            overrides.Programs.Replace('/', Path.DirectorySeparatorChar));

        if (!Directory.Exists(programsDir))
        {
            return null;
        }

        string guidePath = Path.Combine(programsDir, UsbHierarchyCatalog.HowToAddAppsFileName);
        if (!overwrite && File.Exists(guidePath))
        {
            return guidePath;
        }

        try
        {
            string content = UsbHierarchyCatalog.BuildCustomAppsGuideText();
            File.WriteAllText(guidePath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            return guidePath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Warn("Structure", $"Не удалось записать {guidePath}: {ex.Message}");
            return null;
        }
    }

    private DriveProgramsAuditResult AuditSingleRoot(
        string rootDirectory,
        string volumeLabel,
        string driveTypeLabel,
        string fileSystem,
        long freeSpaceBytes,
        bool isLauncherDrive,
        IReadOnlyList<AppEntry> apps,
        bool createProgramsIfMissing,
        bool autoCreateMissing,
        bool createGuideFile)
    {
        FolderPathOverrides overrides = _paths.CurrentFolderOverrides;
        string programsDir = Path.Combine(
            rootDirectory,
            overrides.Programs.Replace('/', Path.DirectorySeparatorChar));

        StringComparison cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        bool isActive = string.Equals(NormalizeRoot(rootDirectory), NormalizeRoot(_paths.ActiveStorageRoot), cmp);

        IReadOnlyList<string> expected = UsbHierarchyCatalog.GetExpectedRelativeFolders(overrides, apps);
        string freeFormatted = freeSpaceBytes > 0 ? ByteSizeFormatter.Format(freeSpaceBytes) : "—";

        bool hasPrograms = Directory.Exists(programsDir);
        if (!hasPrograms && !createProgramsIfMissing)
        {
            return new DriveProgramsAuditResult(
                DriveRoot: rootDirectory,
                ProgramsPath: programsDir,
                VolumeLabel: volumeLabel,
                DriveTypeLabel: driveTypeLabel,
                FileSystem: fileSystem,
                FormattedFreeSpace: freeFormatted,
                IsLauncherDrive: isLauncherDrive,
                HasProgramsFolder: false,
                IsActiveStorageRoot: isActive,
                ExpectedFolderCount: expected.Count,
                ExistingFolderCount: 0,
                MissingFolders: [],
                CreatedFolders: [],
                FailedFolders: [],
                GuideFileCreated: false,
                Summary: "Папка Programs не найдена (не трогалась).");
        }

        var missing = new List<string>();
        var created = new List<string>();
        var failed = new List<string>();
        int existing = 0;

        foreach (string rel in expected)
        {
            string full = Path.Combine(rootDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(full))
            {
                existing++;
                continue;
            }

            if (autoCreateMissing || createProgramsIfMissing)
            {
                try
                {
                    Directory.CreateDirectory(full);
                    created.Add(rel);
                    existing++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    failed.Add($"{rel}: {ex.Message}");
                    missing.Add(rel);
                }
            }
            else
            {
                missing.Add(rel);
            }
        }

        hasPrograms = Directory.Exists(programsDir);

        bool guideCreated = false;
        if (hasPrograms && createGuideFile)
        {
            string guidePath = Path.Combine(programsDir, UsbHierarchyCatalog.HowToAddAppsFileName);
            if (!File.Exists(guidePath))
            {
                guideCreated = EnsureGuideFile(rootDirectory, overwrite: false) is not null;
            }
        }

        IReadOnlyList<string> emptyProgramFolders = hasPrograms
            ? CollectEmptyProgramFolders(rootDirectory, programsDir)
            : [];

        if (created.Count > 0)
        {
            _logger.Info("Structure", $"[{rootDirectory}] Создано недостающих папок: {created.Count} (всего {existing}/{expected.Count}).");
        }

        if (failed.Count > 0)
        {
            _logger.Warn("Structure", $"[{rootDirectory}] Не удалось создать папок: {failed.Count}. Первая ошибка: {failed[0]}");
        }

        if (emptyProgramFolders.Count > 0)
        {
            _logger.Info("Structure", $"[{rootDirectory}] Папки без приложений: {emptyProgramFolders.Count}.");
        }

        string summary;
        if (!hasPrograms)
        {
            summary = failed.Count > 0
                ? $"Нет прав для создания {programsDir}."
                : "Папка Programs отсутствует.";
        }
        else if (created.Count > 0 && failed.Count == 0)
        {
            summary = $"Создано папок: {created.Count} • Готово {existing}/{expected.Count}.";
        }
        else if (created.Count > 0 && failed.Count > 0)
        {
            summary = $"Создано: {created.Count}, ошибок доступа: {failed.Count} • {existing}/{expected.Count}.";
        }
        else if (missing.Count > 0)
        {
            summary = $"Найдено {existing}/{expected.Count} • Отсутствует: {missing.Count}.";
        }
        else
        {
            summary = $"Структура полная ({existing}/{expected.Count} папок).";
        }

        if (emptyProgramFolders.Count > 0)
        {
            summary += $" • Папок без приложений: {emptyProgramFolders.Count}.";
        }

        return new DriveProgramsAuditResult(
            DriveRoot: rootDirectory,
            ProgramsPath: programsDir,
            VolumeLabel: volumeLabel,
            DriveTypeLabel: driveTypeLabel,
            FileSystem: fileSystem,
            FormattedFreeSpace: freeFormatted,
            IsLauncherDrive: isLauncherDrive,
            HasProgramsFolder: hasPrograms,
            IsActiveStorageRoot: isActive,
            ExpectedFolderCount: expected.Count,
            ExistingFolderCount: existing,
            MissingFolders: missing,
            CreatedFolders: created,
            FailedFolders: failed,
            GuideFileCreated: guideCreated,
            Summary: summary,
            ErrorMessage: failed.Count > 0 ? failed[0] : null,
            EmptyProgramFolders: emptyProgramFolders);
    }

    private static IReadOnlyList<string> CollectEmptyProgramFolders(string rootDirectory, string programsDir)
    {
        var result = new List<string>();

        try
        {
            if (!Directory.Exists(programsDir))
            {
                return result;
            }

            var appExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".exe", ".msi", ".bat", ".cmd", ".ps1", ".lnk"
            };

            foreach (string dir in Directory.EnumerateDirectories(programsDir, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                bool isLeafStorage = name.Equals("Installer", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Portable", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Package", StringComparison.OrdinalIgnoreCase);

                // Also report empty directories (no files and no subdirs) as "no application".
                bool hasAnyEntries = false;
                bool hasAppFile = false;
                try
                {
                    foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                    {
                        hasAnyEntries = true;
                        break;
                    }

                    if (!hasAnyEntries)
                    {
                        // Empty folder - report it (matches "папка без приложений/пустая").
                        string relEmpty = Path.GetRelativePath(rootDirectory, dir).Replace('\\', '/');
                        result.Add(relEmpty);
                        continue;
                    }

                    // For storage leaf folders, check recursively for actual app files.
                    if (isLeafStorage)
                    {
                        foreach (string file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
                        {
                            string ext = Path.GetExtension(file);
                            if (appExtensions.Contains(ext))
                            {
                                hasAppFile = true;
                                break;
                            }
                        }

                        if (!hasAppFile)
                        {
                            string rel = Path.GetRelativePath(rootDirectory, dir).Replace('\\', '/');
                            result.Add(rel);
                        }
                    }
                }
                catch
                {
                    // ignore inaccessible folders
                }
            }
        }
        catch
        {
            // best-effort
        }

        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    private static string NormalizeRoot(string path)
    {
        string full = Path.GetFullPath(path.Trim());
        string? root = Path.GetPathRoot(full);
        if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
