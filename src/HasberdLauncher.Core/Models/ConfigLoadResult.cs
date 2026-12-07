namespace HasberdLauncher.Core.Models;

/// <summary>
/// Result returned when loading apps.json, preserving migration and recovery metadata.
/// </summary>
public sealed record ConfigLoadResult(
    AppsConfig Config,
    bool Success,
    bool WasCreated,
    bool WasCorrupted,
    string? BackupPath,
    string? WarningMessage,
    int SkippedInvalidEntries,
    bool WasMigrated = false,
    int MigratedFromVersion = 0);
