using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Loads and persists application source metadata stored in sources.json beside HASBERD.exe.
/// </summary>
public interface ISourcesService
{
    SourcesConfig Load(out string? warningMessage);
    bool Save(SourcesConfig config, out string? errorMessage);
    SourceEntry? FindById(SourcesConfig config, string? sourceId);
}
