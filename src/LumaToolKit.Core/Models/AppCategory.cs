namespace LumaToolKit.Core.Models;

/// <summary>
/// Canonical categories supported by Luma-ToolKit.
/// </summary>
public enum AppCategory
{
    All = 0,
    Browsers = 1,
    Utilities = 2,
    Diagnostics = 3,
    Multimedia = 4,
    Development = 5,
    Network = 6,
    Archives = 7,
    Other = 8,
    AI = 9,
    AndroidTools = 10,
    Automation = 11,
    AudioProduction = 12,
    Benchmarks = 13,
    BootTools = 14,
    Codecs = 15,
    Communication = 16,
    ControllerTools = 17,
    DesignTools = 18,
    DiskImages = 19,
    Documents = 20,
    DriverManagement = 21,
    Emulators = 22,
    FileManagement = 23,
    FileTransfer = 24,
    Gaming = 25,
    HardwareControl = 26,
    NetworkDiagnostics = 27,
    P2P = 28,
    PasswordRecovery = 29,
    Personalization = 30,
    Productivity = 31,
    Recovery = 32,
    RemoteAccess = 33,
    ScientificSoftware = 34,
    Security = 35,
    SoftwareManagement = 36,
    Storage = 37,
    SystemTools = 38,
    Virtualization = 39
}

/// <summary>
/// Display and filesystem metadata describing a category.
/// </summary>
public sealed record CategoryDefinition(
    AppCategory Category,
    string Key,
    string DisplayName,
    string FolderName,
    string AccentHex,
    string BadgeBackgroundHex,
    string IconKey,
    bool IsAssignable);
