using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Inspects and safely executes Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/install_all.bat
/// from its own directory after explicit user preview and confirmation.
/// Never sends blind Enter keypresses and never modifies source package files.
/// </summary>
public interface IVcRuntimesService
{
    RuntimePackageStatus InspectPackage();

    Task<RuntimeRunResult> RunInstallAllAsync(
        bool runAsAdmin,
        string activeProfileKey,
        Action<string>? onOutputLine = null);
}
