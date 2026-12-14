using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Loads and persists the portable application catalog (apps.json).
/// </summary>
public interface IAppsConfigService
{
    ConfigLoadResult Load();
    bool Save(AppsConfig config, out string? errorMessage);
}
