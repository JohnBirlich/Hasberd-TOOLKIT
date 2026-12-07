using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Loads and persists profile definitions stored in profiles.json beside HASBERD.exe.
/// </summary>
public interface IProfilesService
{
    ProfilesConfig Load();
    bool Save(ProfilesConfig config, out string? errorMessage);
    ProfilesConfig CreateDefaultConfig();
}
