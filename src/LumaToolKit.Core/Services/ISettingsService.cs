using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Loads and persists portable UI settings from Data/Settings.json.
/// </summary>
public interface ISettingsService
{
    LauncherSettings Load();
    bool Save(LauncherSettings settings, out string? errorMessage);
}
