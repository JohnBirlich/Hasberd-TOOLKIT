namespace HasberdLauncher.Core.Models;

/// <summary>
/// Operational mode describing how a program entry is stored and executed.
/// </summary>
public enum ProgramType
{
    Portable = 0,
    Installer = 1,
    Package = 2,
    System = 3
}

/// <summary>
/// Runtime detection state of a program or browser.
/// </summary>
public enum ProgramState
{
    Unknown = 0,
    NotDownloaded = 1,
    InstallerFound = 2,
    PortableFound = 3,
    PackageFound = 4,
    Installed = 5,
    UpdateAvailable = 6,
    Missing = 7,
    SystemAvailable = 8,
    SystemMissing = 9
}

public static class ProgramTypeHelper
{
    public static ProgramType Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ProgramType.Portable;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "installer" or "setup" => ProgramType.Installer,
            "package" or "bundle" => ProgramType.Package,
            "system" or "builtin" => ProgramType.System,
            _ => ProgramType.Portable
        };
    }

    public static string ToKey(ProgramType type) => type.ToString();

    public static string GetDisplayName(ProgramType type) => type switch
    {
        ProgramType.Portable => "Portable",
        ProgramType.Installer => "Installer",
        ProgramType.Package => "Package",
        ProgramType.System => "System",
        _ => "Portable"
    };

    public static string GetBadgeHex(ProgramType type) => type switch
    {
        ProgramType.Portable => "#22D3EE",
        ProgramType.Installer => "#A78BFA",
        ProgramType.Package => "#60A5FA",
        ProgramType.System => "#34D399",
        _ => "#94A3B8"
    };

    public static string GetBadgeBgHex(ProgramType type) => type switch
    {
        ProgramType.Portable => "#2206B6D4",
        ProgramType.Installer => "#247C3AED",
        ProgramType.Package => "#243B82F6",
        ProgramType.System => "#2410B981",
        _ => "#2294A3B8"
    };

    public static string GetStateDisplayName(ProgramState state) => state switch
    {
        ProgramState.NotDownloaded => "Не загружен",
        ProgramState.InstallerFound => "Установщик найден",
        ProgramState.PortableFound => "Portable найден",
        ProgramState.PackageFound => "Пакет найден",
        ProgramState.Installed => "Установлен",
        ProgramState.UpdateAvailable => "Требуется обновление",
        ProgramState.Missing => "Файл не найден",
        ProgramState.SystemAvailable => "Встроен в Windows",
        ProgramState.SystemMissing => "Не найден в Windows",
        _ => "Неизвестно"
    };

    public static string GetStateAccentHex(ProgramState state) => state switch
    {
        ProgramState.Installed or ProgramState.SystemAvailable => "#34D399",
        ProgramState.PortableFound => "#22D3EE",
        ProgramState.InstallerFound => "#A78BFA",
        ProgramState.PackageFound => "#60A5FA",
        ProgramState.UpdateAvailable => "#FBBF24",
        ProgramState.NotDownloaded => "#94A3B8",
        ProgramState.Missing or ProgramState.SystemMissing => "#F87171",
        _ => "#94A3B8"
    };

    public static string GetStateBgHex(ProgramState state) => state switch
    {
        ProgramState.Installed or ProgramState.SystemAvailable => "#2410B981",
        ProgramState.PortableFound => "#2206B6D4",
        ProgramState.InstallerFound => "#247C3AED",
        ProgramState.PackageFound => "#243B82F6",
        ProgramState.UpdateAvailable => "#26F59E0B",
        ProgramState.NotDownloaded => "#2264748B",
        ProgramState.Missing or ProgramState.SystemMissing => "#2AEF4444",
        _ => "#2264748B"
    };
}

/// <summary>
/// Runtime inspection snapshot for an AppEntry across Installer/, Portable/, Package/, and Windows install paths.
/// </summary>
public sealed record AppAvailabilitySnapshot(
    ProgramState State,
    bool IsPrimaryAvailable,
    bool IsPortablePath,
    string? ResolvedPrimaryExecutable,
    string? ResolvedProgramFolder,
    string? ResolvedWorkingDirectory,
    long PrimaryFileSizeBytes,
    string? PrimaryFileVersion,
    bool HasInstaller,
    string? InstallerExecutablePath,
    string? InstallerRelativePath,
    bool HasPortable,
    string? PortableExecutablePath,
    string? PortableRelativePath,
    bool HasPackage,
    string? PackageFolderPath,
    IReadOnlyList<string> DiscoveredPackageExecutables,
    bool IsInstalledOnWindows,
    string? InstalledExecutablePath,
    string? InstalledVersion,
    bool CanUpdate);
