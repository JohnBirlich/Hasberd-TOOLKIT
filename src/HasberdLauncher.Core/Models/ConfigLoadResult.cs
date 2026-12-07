namespace HasberdLauncher.Core.Models;

/// <summary>
/// Result returned when loading apps.json, preserving recovery metadata on errors.
/// </summary>
public sealed record ConfigLoadResult(
    AppsConfig Config,
    bool Success,
    bool WasCreated,
    bool WasCorrupted,
    string? BackupPath,
    string? WarningMessage,
    int SkippedInvalidEntries);
