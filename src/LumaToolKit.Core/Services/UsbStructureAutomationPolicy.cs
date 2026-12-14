using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Central policy for automatic Programs structure operations. Legacy settings are retained for
/// JSON compatibility but must not re-enable startup scans or writes during an audit.
/// </summary>
public static class UsbStructureAutomationPolicy
{
    public static bool ShouldAuditDrivesAtStartup(LauncherSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return false;
    }

    public static bool ShouldCreateMissingFoldersDuringAudit(LauncherSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return false;
    }
}
