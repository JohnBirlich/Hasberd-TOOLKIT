namespace HasberdLauncher.Core.Models;

/// <summary>
/// Canonical categories supported by HASBERD TOOLKIT.
/// </summary>
public enum AppCategory
{
    All = 0,
    Browsers = 1,
    Utilities = 2,
    Diagnostics = 3,
    Multimedia = 4,
    Development = 5,
    Network = 6,
    Archives = 7,
    Other = 8
}

/// <summary>
/// Display and filesystem metadata describing a category.
/// </summary>
public sealed record CategoryDefinition(
    AppCategory Category,
    string Key,
    string DisplayName,
    string FolderName,
    string AccentHex,
    string BadgeBackgroundHex,
    string IconKey,
    bool IsAssignable);
