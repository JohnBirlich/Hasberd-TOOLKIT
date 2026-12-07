using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Loads and persists portable UI settings from Data/Settings.json.
/// </summary>
public interface ISettingsService
{
    LauncherSettings Load();
    bool Save(LauncherSettings settings, out string? errorMessage);
}
