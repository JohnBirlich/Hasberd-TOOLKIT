using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Read-only runtime inspector that determines whether each application or browser has:
/// - a local Portable EXE on USB,
/// - a local Installer EXE/MSI on USB,
/// - a local Package folder + selectable executables on USB,
/// - an existing Windows installation (with reliable PE FileVersion comparison for update status).
/// Never executes any file during inspection.
/// </summary>
public interface IAppAvailabilityService
{
    AppAvailabilitySnapshot Inspect(AppEntry entry);
    Version? TryReadFileVersion(string filePath);
}
