using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Passively enumerates driver packages stored inside ../Drivers/{WiFi,Bluetooth,Chipset,Audio,GPU,Other}
/// and helper scripts inside ../Scripts/. Never executes any file automatically.
/// </summary>
public interface IDriverCatalogService
{
    IReadOnlyList<DriverFileInfo> ListDrivers(string? categoryFilter = null);
    IReadOnlyList<DriverFileInfo> ListScripts();
    IReadOnlyDictionary<string, int> GetCategoryCounts();
}
