using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class UsbStructureAutomationPolicyTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void LegacyFlagsNeverEnableStartupAuditOrWritesDuringAudit(bool autoCheck, bool autoCreate)
    {
        var settings = new LauncherSettings
        {
            AutoCheckDrivesForPrograms = autoCheck,
            AutoCreateMissingSubfolders = autoCreate
        };

        Assert.False(UsbStructureAutomationPolicy.ShouldAuditDrivesAtStartup(settings));
        Assert.False(UsbStructureAutomationPolicy.ShouldCreateMissingFoldersDuringAudit(settings));
    }
}
