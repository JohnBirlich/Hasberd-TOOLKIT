namespace LumaToolKit.Core.Models;

public enum TweakerProfileScope
{
    Common = 0,
    Basic = 1,
    Advanced = 2
}

public enum TweakerDangerLevel
{
    Normal = 0,
    Confirm = 1,
    Dangerous = 2
}

public enum TweakerRegistryValueKind
{
    DWord = 0,
    QWord = 1,
    String = 2,
    ExpandString = 3,
    MultiString = 4,
    Binary = 5
}

public enum TweakerOffAction
{
    /// <summary>Remove the value (or restore original if a backup exists).</summary>
    Remove = 0,
    /// <summary>Set an explicit value (or restore original if a backup exists).</summary>
    SetValue = 1,
    /// <summary>Restore original from backup; if no backup exists, remove the value.</summary>
    RestoreOriginalOrRemove = 2,
    /// <summary>Restore original from backup; if no backup exists, set the provided default.</summary>
    RestoreOriginalOrSetDefault = 3
}

public enum TweakerKind
{
    Registry = 0,
    ServiceDisable = 1,
    PowerPlanHighPerformance = 2,
    HibernationDisable = 3,
    BcdTestSigning = 4,
    BcdNoIntegrityChecks = 5,
    DefenderRealtimeDisable = 6,
    WindowsUpdateBlock = 7,
    SystemRestoreDisable = 8
}

/// <summary>
/// A single registry value operation that is part of a tweak.
/// </summary>
public sealed class RegistryTweakEntry
{
    public string Path { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public TweakerRegistryValueKind Kind { get; init; } = TweakerRegistryValueKind.DWord;
    public object? OnValue { get; init; }
    /// <summary>For UInt32 DWord values that exceed Int32 (e.g. 0xFFFFFFFF).</summary>
    public uint? OnDWordUInt { get; init; }
    public TweakerOffAction OffAction { get; init; } = TweakerOffAction.SetValue;
    public object? OffValue { get; init; }
    public uint? OffDWordUInt { get; init; }
    public TweakerRegistryValueKind OffKind { get; init; } = TweakerRegistryValueKind.DWord;
}

public sealed class ServiceTweakEntry
{
    public string ServiceName { get; init; } = string.Empty;
    /// <summary>Startup type to restore when no backup exists (Manual or Automatic).</summary>
    public string DefaultStartupType { get; init; } = "Manual";
}

/// <summary>
/// Declarative definition of a tweak.
/// </summary>
public sealed class TweakerDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Hint { get; init; } = string.Empty;
    public string CategoryId { get; init; } = string.Empty;
    public TweakerProfileScope Scope { get; init; } = TweakerProfileScope.Common;
    public TweakerDangerLevel DangerLevel { get; init; } = TweakerDangerLevel.Normal;
    public bool BulkApply { get; init; } = true;
    public bool RequiresRestart { get; init; }
    public TweakerKind Kind { get; init; } = TweakerKind.Registry;
    public IReadOnlyList<RegistryTweakEntry> RegistryEntries { get; init; } = [];
    public IReadOnlyList<ServiceTweakEntry> ServiceEntries { get; init; } = [];
    /// <summary>For Windows 11-only tweaks; null means no OS restriction.</summary>
    public int? MinimumBuild { get; init; }
    /// <summary>Optional note shown in UI.</summary>
    public string? ApplyNote { get; init; }
}

public sealed class TweakerCategoryDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Hint { get; init; } = string.Empty;
    public bool IsDangerous { get; init; }
    public TweakerProfileScope DefaultScope { get; init; } = TweakerProfileScope.Common;
}

public sealed class TweakerBackupEntry
{
    public string Path { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Exists { get; set; }
    public string Kind { get; set; } = "String";
    /// <summary>Stored as string/number/bool/string[]; binary as base64 string.</summary>
    public object? Value { get; set; }
}

public sealed class TweakerBackupStore
{
    public int SchemaVersion { get; set; } = 1;
    public List<TweakerBackupEntry> Items { get; set; } = new();
    public Dictionary<string, object?> AdvancedState { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public enum TweakerApplyResultStatus
{
    Applied = 0,
    Restored = 1,
    AlreadyApplied = 2,
    AlreadyRestored = 3,
    Unavailable = 4,
    Error = 5,
    RequiresConfirmation = 6,
    NothingToRestore = 7
}

public sealed record TweakerApplyResult(
    TweakerApplyResultStatus Status,
    string Message,
    bool RequiresRestart = false);

public sealed class TweakerState
{
    public string TweakId { get; init; } = string.Empty;
    public bool? IsApplied { get; init; }
    public bool IsAvailable { get; init; } = true;
    public bool HasSnapshot { get; init; }
    public string StatusText { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }
}
