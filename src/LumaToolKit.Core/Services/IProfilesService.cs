using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Loads and persists profile definitions stored in profiles.json beside Luma-ToolKit.exe.
/// </summary>
public interface IProfilesService
{
    ProfilesConfig Load();
    bool Save(ProfilesConfig config, out string? errorMessage);
    ProfilesConfig CreateDefaultConfig();
}
