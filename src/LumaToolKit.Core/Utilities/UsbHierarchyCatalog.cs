using System.Text;
using LumaToolKit.Core.Models;

namespace LumaToolKit.Core.Utilities;

/// <summary>
/// Canonical description of one built-in program directory inside Programs/.
/// Physical layout is profile-agnostic: Programs/{Category}/{AppFolder}/{StorageSubfolder}/
/// </summary>
public sealed record ProgramFolderSpec(
    string AppId,
    string DisplayName,
    string CategoryFolder,
    string AppFolder,
    string StorageSubfolder,
    string ExampleExecutable)
{
    public string RelativeToPrograms => $"{CategoryFolder}/{AppFolder}/{StorageSubfolder}";
    public string ExampleWindowsPath => $@"{CategoryFolder}\{AppFolder}\{StorageSubfolder}\{ExampleExecutable}";
}

/// <summary>
/// Single source of truth for the Luma-ToolKit USB/drive folder hierarchy.
/// Physical storage is flat under Programs/ (no Shared/Basic/Advanced profile folders).
/// Profiles are logical (app-level tags) and do not affect on-disk layout.
/// Includes built-in program folders (Installer / Portable / Package), Runtimes, Scripts,
/// Drivers, plus dynamic custom-app folders derived from apps.json.
/// </summary>
public static class UsbHierarchyCatalog
{
    public const string HowToAddAppsFileName = "HOW_TO_ADD_APPS.txt";

    /// <summary>
    /// Default category subfolders created under Programs/.
    /// </summary>
    public static readonly IReadOnlyList<string> DefaultCategorySubfolders =
    [
        "AI",
        "AndroidTools",
        "Archives",
        "Automation",
        "AudioProduction",
        "Benchmarks",
        "BootTools",
        "Browsers",
        "Codecs",
        "Communication",
        "ControllerTools",
        "DesignTools",
        "Development",
        "Diagnostics",
        "DiskImages",
        "Documents",
        "DriverManagement",
        "Emulators",
        "FileManagement",
        "FileTransfer",
        "Gaming",
        "HardwareControl",
        "Multimedia",
        "Network",
        "NetworkDiagnostics",
        "P2P",
        "PasswordRecovery",
        "Personalization",
        "Productivity",
        "Recovery",
        "RemoteAccess",
        "ScientificSoftware",
        "Security",
        "SoftwareManagement",
        "Storage",
        "SystemTools",
        "Utilities",
        "Virtualization"
    ];

    // Legacy aliases kept for backward compatibility with older code paths.
    public static readonly IReadOnlyList<string> SharedCategorySubfolders = DefaultCategorySubfolders;
    public static readonly IReadOnlyList<string> BasicCategorySubfolders = DefaultCategorySubfolders;
    public static readonly IReadOnlyList<string> AdvancedCategorySubfolders = DefaultCategorySubfolders;

    /// <summary>
    /// Canonical built-in program directory specifications (flat layout).
    /// Apps with multiple storage types have multiple specs.
    /// </summary>
    public static readonly IReadOnlyList<ProgramFolderSpec> BuiltInProgramFolders =
    [
        // AI
        new("chatgpt", "ChatGPT", "AI", "ChatGPT", "Installer", "ChatGPT.exe"),
        new("claude", "Claude", "AI", "Claude", "Installer", "Claude.exe"),
        new("gemini", "Gemini", "AI", "Gemini", "Installer", "Gemini.exe"),
        new("grok", "Grok", "AI", "Grok", "Installer", "Grok.exe"),
        new("lm-studio", "LM Studio", "AI", "LM Studio", "Installer", "LMStudio.exe"),
        new("qwen", "Qwen", "AI", "Qwen", "Installer", "Qwen.exe"),

        // AndroidTools
        new("adb-appcontrol", "ADB AppControl", "AndroidTools", "ADB AppControl", "Installer", "ADBAppControl.exe"),
        new("adb-appcontrol-portable", "ADB AppControl", "AndroidTools", "ADB AppControl", "Portable", "ADBAppControl.exe"),

        // Archives
        new("7zip", "7-Zip", "Archives", "7-Zip", "Installer", "7z.exe"),
        new("7zip-portable", "7-Zip", "Archives", "7-Zip", "Portable", "7zFM.exe"),
        new("winrar", "WinRAR", "Archives", "WinRAR", "Installer", "winrar-x64.exe"),

        // Automation
        new("autohotkey", "AutoHotkey", "Automation", "AutoHotkey", "Installer", "AutoHotkey.exe"),
        new("autohotkey-portable", "AutoHotkey", "Automation", "AutoHotkey", "Portable", "AutoHotkey.exe"),
        new("gs-auto-clicker", "GS Auto Clicker", "Automation", "GS Auto Clicker", "Installer", "GSAutoClicker.exe"),
        new("natro-macro", "Natro Macro", "Automation", "Natro Macro", "Portable", "NatroMacro.exe"),
        new("op-auto-clicker", "OP Auto Clicker", "Automation", "OP Auto Clicker", "Installer", "OPAutoClicker.exe"),
        new("revolution-macro", "Revolution Macro", "Automation", "Revolution Macro", "Portable", "RevolutionMacro.exe"),
        new("tinytask", "TinyTask", "Automation", "TinyTask", "Portable", "TinyTask.exe"),

        // AudioProduction
        new("fl-studio", "FL Studio", "AudioProduction", "FL Studio", "Installer", "FL64.exe"),

        // Benchmarks
        new("3dmark-11", "3DMark 11", "Benchmarks", "3DMark11", "Installer", "3DMark11.exe"),
        new("cinebench", "Cinebench", "Benchmarks", "Cinebench", "Portable", "Cinebench.exe"),
        new("furmark", "FurMark", "Benchmarks", "FurMark", "Installer", "FurMark.exe"),
        new("furmark-portable", "FurMark", "Benchmarks", "FurMark", "Portable", "FurMark.exe"),
        new("heaven-benchmark", "Heaven Benchmark", "Benchmarks", "HeavenBenchmark", "Installer", "Heaven.exe"),
        new("occt", "OCCT", "Benchmarks", "OCCT", "Installer", "OCCT.exe"),
        new("occt-portable", "OCCT", "Benchmarks", "OCCT", "Portable", "OCCT.exe"),

        // BootTools
        new("easybcd", "EasyBCD", "BootTools", "EasyBCD", "Installer", "EasyBCD.exe"),
        new("rufus", "Rufus", "BootTools", "Rufus", "Portable", "rufus.exe"),
        new("ventoy", "Ventoy", "BootTools", "Ventoy", "Portable", "Ventoy2Disk.exe"),

        // Browsers
        new("browser-brave", "Brave", "Browsers", "Brave", "Installer", "BraveBrowserSetup.exe"),
        new("browser-chrome", "Google Chrome", "Browsers", "Chrome", "Installer", "ChromeSetup.exe"),
        new("browser-comet", "Comet", "Browsers", "Comet", "Installer", "CometSetup.exe"),
        new("browser-duckduckgo", "DuckDuckGo", "Browsers", "DuckDuckGo", "Installer", "DuckDuckGo.exe"),
        new("browser-edge", "Microsoft Edge", "Browsers", "Edge", "Installer", "MicrosoftEdgeSetup.exe"),
        new("browser-firefox", "Mozilla Firefox", "Browsers", "Firefox", "Installer", "FirefoxSetup.exe"),
        new("browser-opera", "Opera", "Browsers", "Opera", "Installer", "OperaSetup.exe"),
        new("browser-tor", "Tor Browser", "Browsers", "Tor", "Portable", "tor-browser-windows-x86_64.exe"),
        new("browser-yandex", "Yandex Browser", "Browsers", "Yandex", "Installer", "Yandex.exe"),

        // Codecs
        new("k-lite-full", "K-Lite Codec Pack Full", "Codecs", "K-Lite Codec Pack 2020 Full", "Installer", "K-Lite_Codec_Pack_Full.exe"),
        new("k-lite-standard", "K-Lite Codec Pack Standard", "Codecs", "K-Lite Codec Pack 2020 Standard", "Installer", "K-Lite_Codec_Pack_Standard.exe"),

        // Communication
        new("discord", "Discord", "Communication", "Discord", "Installer", "DiscordSetup.exe"),
        new("ayugram", "AyuGram", "Communication", "AyuGram", "Installer", "AyuGram.exe"),
        new("telegram", "Telegram", "Communication", "Telegram", "Installer", "TelegramSetup.exe"),
        new("telegram-portable", "Telegram", "Communication", "Telegram", "Portable", "Telegram.exe"),

        // ControllerTools
        new("joytokey", "JoyToKey", "ControllerTools", "JoyToKey", "Portable", "JoyToKey.exe"),

        // DesignTools
        new("color-mania", "Color Mania", "DesignTools", "Color Mania", "Installer", "ColorManiaSetup.exe"),
        new("color-mania-portable", "Color Mania", "DesignTools", "Color Mania", "Portable", "ColorMania.exe"),

        // Development
        new("git-for-windows", "Git for Windows", "Development", "Git For Windows", "Installer", "Git-Setup.exe"),
        new("java", "Java", "Development", "Java", "Installer", "JavaSetup.exe"),
        new("msys2", "MSYS2", "Development", "MSYS2", "Installer", "msys2-x86_64.exe"),
        new("notepadpp", "Notepad++", "Development", "Notepad++", "Installer", "npp.Installer.x64.exe"),
        new("powershell-7", "PowerShell 7", "Development", "PowerShell", "Installer", "PowerShell-7-win-x64.msi"),
        new("pycharm", "PyCharm", "Development", "PyCharm", "Installer", "pycharm.exe"),
        new("python", "Python", "Development", "Python", "Installer", "python-setup.exe"),
        new("vscode", "VS Code", "Development", "VSCode", "Installer", "VSCodeUserSetup-x64.exe"),

        // Diagnostics
        new("aida64-extreme", "AIDA64 Extreme", "Diagnostics", "AIDA64Extreme", "Installer", "aida64extreme.exe"),
        new("aida64-extreme-portable", "AIDA64 Extreme", "Diagnostics", "AIDA64Extreme", "Portable", "aida64.exe"),
        new("appcrashview", "AppCrashView", "Diagnostics", "App Crash View", "Portable", "AppCrashView.exe"),
        new("batteryinfoview", "BatteryInfoView", "Diagnostics", "Battery Info View", "Portable", "BatteryInfoView.exe"),
        new("bios-beep-codes", "BIOS Beep Codes", "Diagnostics", "BIOS Beep Codes", "Installer", "BIOSBeepCodes.exe"),
        new("bluescreenview", "BlueScreenView", "Diagnostics", "Blue Screen View", "Portable", "BlueScreenView.exe"),
        new("cpu-z", "CPU-Z", "Diagnostics", "CPU-Z", "Installer", "cpu-z.exe"),
        new("cpu-z-portable", "CPU-Z", "Diagnostics", "CPU-Z", "Portable", "cpuz_x64.exe"),
        new("gpu-z", "GPU-Z", "Diagnostics", "GPU-Z", "Installer", "GPU-Z.exe"),
        new("gpu-z-portable", "GPU-Z", "Diagnostics", "GPU-Z", "Portable", "GPU-Z.exe"),
        new("hwinfo", "HWiNFO", "Diagnostics", "HWiNFO", "Installer", "HWiNFO.exe"),
        new("hwinfo-portable", "HWiNFO", "Diagnostics", "HWiNFO", "Portable", "HWiNFO64.exe"),
        new("speccy", "Speccy", "Diagnostics", "Speccy", "Installer", "spsetup.exe"),
        new("speccy-portable", "Speccy", "Diagnostics", "Speccy", "Portable", "Speccy64.exe"),

        // DiskImages
        new("ultraiso", "UltraISO", "DiskImages", "UltraISO", "Installer", "UltraISO.exe"),

        // Documents
        new("adobe-acrobat-reader", "Adobe Acrobat Reader DC", "Documents", "Adobe Acrobat Reader DC", "Installer", "AcroRdrDC.exe"),
        new("coolreader", "CoolReader", "Documents", "CoolReader", "Installer", "cr3.exe"),
        new("coolreader-portable", "CoolReader", "Documents", "CoolReader", "Portable", "cr3.exe"),
        new("djvu-reader", "DjVu Reader", "Documents", "DjVu Reader", "Installer", "DjVuReader.exe"),
        new("sumatrapdf", "SumatraPDF", "Documents", "SumatraPDF", "Installer", "SumatraPDF-setup.exe"),
        new("sumatrapdf-portable", "SumatraPDF", "Documents", "SumatraPDF", "Portable", "SumatraPDF.exe"),
        new("winedt", "WinEdt", "Documents", "WinEdt", "Installer", "WinEdt.exe"),

        // DriverManagement
        new("ddu", "DDU", "DriverManagement", "DDU", "Portable", "Display Driver Uninstaller.exe"),

        // Emulators
        new("bluestacks", "BlueStacks", "Emulators", "BlueStacks", "Installer", "BlueStacksInstaller.exe"),
        new("ldplayer9", "LDPlayer 9", "Emulators", "LDPlayer9", "Installer", "LDPlayer9.exe"),
        new("ldplayer10", "LDPlayer 10", "Emulators", "LDPlayer10", "Installer", "LDPlayer10.exe"),
        new("ldplayer14", "LDPlayer 14", "Emulators", "LDPlayer14", "Installer", "LDPlayer14.exe"),
        new("mumu-player", "MuMu Player", "Emulators", "MuMuPlayer", "Installer", "MuMuPlayerSetup.exe"),

        // FileManagement
        new("everything", "Everything", "FileManagement", "Everything", "Installer", "Everything-Setup.exe"),
        new("everything-portable", "Everything", "FileManagement", "Everything", "Portable", "Everything.exe"),
        new("foldersizes", "FolderSizes", "FileManagement", "FolderSizes", "Installer", "FolderSizes.exe"),
        new("iobit-unlocker", "IObit Unlocker", "FileManagement", "IObit Unlocker", "Installer", "IObitUnlocker.exe"),
        new("iobit-unlocker-portable", "IObit Unlocker", "FileManagement", "IObit Unlocker", "Portable", "IObitUnlocker.exe"),
        new("minibin", "MiniBin", "FileManagement", "MiniBin", "Portable", "MiniBin.exe"),
        new("total-commander", "Total Commander", "FileManagement", "TotalCommander", "Installer", "tcmd.exe"),

        // FileTransfer
        new("filezilla", "FileZilla", "FileTransfer", "FileZilla", "Installer", "FileZilla_win64-setup.exe"),
        new("filezilla-portable", "FileZilla", "FileTransfer", "FileZilla", "Portable", "filezilla.exe"),
        new("winscp", "WinSCP", "FileTransfer", "WinSCP", "Installer", "WinSCP-Setup.exe"),
        new("winscp-portable", "WinSCP", "FileTransfer", "WinSCP", "Portable", "WinSCP.exe"),

        // Gaming
        new("faceit", "FACEIT", "Gaming", "FACEIT", "Installer", "FACEIT-setup.exe"),
        new("reshade", "ReShade", "Gaming", "ReShade", "Installer", "ReShade_Setup.exe"),
        new("roblox", "Roblox", "Gaming", "Roblox", "Installer", "RobloxPlayerInstaller.exe"),
        new("steam", "Steam", "Gaming", "Steam", "Installer", "SteamSetup.exe"),
        new("wand", "Wand", "Gaming", "Wand", "Installer", "Wand.exe"),

        // HardwareControl
        new("gigabyte-control-center", "GIGABYTE Control Center", "HardwareControl", "GIGABYTE Control Center", "Installer", "GCC.exe"),
        new("msi-afterburner", "MSI Afterburner", "HardwareControl", "MSI Afterburner", "Installer", "MSIAfterburnerSetup.exe"),
        new("nvidia-profile-inspector", "NVIDIA Profile Inspector", "HardwareControl", "NvidiaProfileInspector", "Installer", "nvidiaProfileInspector.exe"),
        new("nvidia-profile-inspector-portable", "NVIDIA Profile Inspector", "HardwareControl", "NvidiaProfileInspector", "Portable", "nvidiaProfileInspector.exe"),
        new("openrgb", "OpenRGB", "HardwareControl", "OpenRGB", "Portable", "OpenRGB.exe"),
        new("thunder-master", "Thunder Master", "HardwareControl", "Thunder Master", "Installer", "ThunderMaster.exe"),

        // Multimedia
        new("aimp", "AIMP", "Multimedia", "AIMP", "Installer", "aimp.exe"),
        new("aimp-portable", "AIMP", "Multimedia", "AIMP", "Portable", "AIMP.exe"),
        new("audacity", "Audacity", "Multimedia", "Audacity", "Installer", "audacity-win.exe"),
        new("audacity-portable", "Audacity", "Multimedia", "Audacity", "Portable", "Audacity.exe"),
        new("handbrake", "HandBrake", "Multimedia", "HandBrake", "Installer", "HandBrake-x86_64-Win_GUI.exe"),
        new("handbrake-portable", "HandBrake", "Multimedia", "HandBrake", "Portable", "HandBrake.exe"),
        new("itunes", "iTunes", "Multimedia", "iTunes", "Installer", "iTunes64Setup.exe"),
        new("mpc-hc", "MPC-HC", "Multimedia", "MPC-HC", "Installer", "MPC-HC.exe"),
        new("mpc-hc-portable", "MPC-HC", "Multimedia", "MPC-HC", "Portable", "mpc-hc64.exe"),
        new("obs-studio", "OBS Studio", "Multimedia", "OBS Studio", "Installer", "OBS-Studio-Windows-x64-Installer.exe"),
        new("obs-studio-portable", "OBS Studio", "Multimedia", "OBS Studio", "Portable", "obs64.exe"),
        new("spotify", "Spotify", "Multimedia", "Spotify", "Installer", "SpotifySetup.exe"),
        new("vlc", "VLC", "Multimedia", "VLC", "Installer", "vlc-win64.exe"),
        new("vlc-portable", "VLC", "Multimedia", "VLC", "Portable", "vlc.exe"),

        // Network
        new("cloudflare-warp", "Cloudflare WARP", "Network", "Cloudflare WARP", "Installer", "Cloudflare_WARP.exe"),
        new("dns-jumper", "DNS Jumper", "Network", "DNS Jumper", "Portable", "DnsJumper.exe"),
        new("hamachi", "Hamachi", "Network", "Hamachi", "Installer", "hamachi.msi"),
        new("happ", "Happ", "Utilities", "Happ", "Installer", "setup-Happ.x64.exe"),
        new("tg-ws-proxy", "TgWsProxy", "Network", "TgWsProxy", "Portable", "TgWsProxy_windows.exe"),

        // NetworkDiagnostics
        new("nmap", "Nmap", "NetworkDiagnostics", "Nmap", "Installer", "nmap-setup.exe"),
        new("nmap-portable", "Nmap", "NetworkDiagnostics", "Nmap", "Portable", "nmap.exe"),
        new("wireshark", "Wireshark", "NetworkDiagnostics", "Wireshark", "Installer", "Wireshark-setup.exe"),
        new("wireshark-portable", "Wireshark", "NetworkDiagnostics", "Wireshark", "Portable", "Wireshark.exe"),
        new("winmtr", "WinMTR", "NetworkDiagnostics", "WinMTR", "Portable", "WinMTR.exe"),

        // P2P
        new("qbittorrent", "qBittorrent", "P2P", "qBittorrent", "Installer", "qbittorrent_x64_setup.exe"),
        new("zona", "Zona", "P2P", "Zona", "Installer", "ZonaSetup.exe"),

        // PasswordRecovery
        new("accent-epr", "AccentEPR", "PasswordRecovery", "AccentEPR", "Installer", "AccentEPR.exe"),
        new("accent-opr", "AccentOPR", "PasswordRecovery", "AccentOPR", "Installer", "AccentOPR.exe"),
        new("accent-pdf-password-recovery", "Accent PDF Password Recovery", "PasswordRecovery", "AccentPDFPasswordRecovery", "Installer", "AccentPDFPasswordRecovery.exe"),
        new("accent-ppr", "AccentPPR", "PasswordRecovery", "AccentPPR", "Installer", "AccentPPR.exe"),
        new("accent-rpr", "AccentRPR", "PasswordRecovery", "AccentRPR", "Installer", "AccentRPR.exe"),
        new("accent-wrp", "AccentWRP", "PasswordRecovery", "AccentWRP", "Installer", "AccentWRP.exe"),
        new("accent-zpr", "AccentZPR", "PasswordRecovery", "AccentZPR", "Installer", "AccentZPR.exe"),
        new("passcovery-suite", "Passcovery Suite", "PasswordRecovery", "PasscoverySuite", "Installer", "PasscoverySuite.exe"),

        // Personalization
        new("seelen-ui", "Seelen UI", "Personalization", "SeelenUI", "Installer", "SeelenUI.exe"),
        new("stardock-fences", "Stardock Fences", "Personalization", "StardockFences", "Installer", "Fences.exe"),
        new("windhawk", "Windhawk", "Personalization", "Windhawk", "Installer", "windhawk_setup.exe"),
        new("windhawk-portable", "Windhawk", "Personalization", "Windhawk", "Portable", "windhawk.exe"),

        // Productivity
        new("obsidian", "Obsidian", "Productivity", "Obsidian", "Installer", "ObsidianSetup.exe"),
        new("office-pro-plus-2007", "Office Pro Plus 2007", "Productivity", "Office Pro Plus 2007", "Installer", "setup.exe"),
        new("office-pro-plus-2016", "Office Pro Plus 2016", "Productivity", "Office Pro Plus 2016", "Installer", "setup.exe"),
        new("office-pro-plus-2024", "Office Pro Plus 2024", "Productivity", "Office Pro Plus 2024", "Installer", "setup.exe"),

        // Recovery
        new("dm-disk-editor", "DM Disk Editor", "Recovery", "DM Disk Editor", "Installer", "DMDiskEditor.exe"),
        new("dm-disk-editor-portable", "DM Disk Editor", "Recovery", "DM Disk Editor", "Portable", "DMDiskEditor.exe"),
        new("hetman-partition-recovery", "Hetman Partition Recovery", "Recovery", "Hetman Partition Recovery", "Installer", "HetmanPartitionRecovery.exe"),
        new("recuva", "Recuva", "Recovery", "Recuva", "Installer", "rcsetup.exe"),
        new("recuva-portable", "Recuva", "Recovery", "Recuva", "Portable", "recuva64.exe"),
        new("testdisk-photorec", "TestDisk PhotoRec", "Recovery", "Test Disk Photo Rec", "Portable", "testdisk_win.exe"),

        // RemoteAccess
        new("putty", "PuTTY", "RemoteAccess", "PuTTY", "Installer", "putty-64bit-installer.msi"),
        new("rustdesk", "RustDesk", "RemoteAccess", "RustDesk", "Installer", "rustdesk.exe"),
        new("stardesk", "StarDesk", "RemoteAccess", "StarDesk", "Installer", "StarDeskSetup.exe"),
        new("ultraviewer", "UltraViewer", "RemoteAccess", "UltraViewer", "Installer", "UltraViewer_setup.exe"),

        // ScientificSoftware
        new("maple2021", "Maple 2021", "ScientificSoftware", "Maple2021", "Installer", "Maple2021Setup.exe"),

        // Security
        new("malwarebytes", "Malwarebytes", "Security", "Malwarebytes", "Installer", "MBSetup.exe"),
        new("drweb-online", "Dr.Web", "Security", "DrWeb", "Portable", "cureit.exe"),

        // SoftwareManagement
        new("revo-uninstaller-pro", "Revo Uninstaller Pro", "SoftwareManagement", "Revo Uninstaller Pro", "Installer", "RevoUninProSetup.exe"),

        // Storage
        new("crystaldiskinfo", "CrystalDiskInfo", "Storage", "CrystalDiskInfo", "Portable", "DiskInfo64.exe"),
        new("crystaldiskmark", "CrystalDiskMark", "Storage", "CrystalDiskMark", "Portable", "DiskMark64.exe"),
        new("h2testw", "H2testw", "Storage", "H2testw", "Portable", "h2testw.exe"),
        new("minitool-partition-wizard", "MiniTool Partition Wizard", "Storage", "MiniTool Partition Wizard", "Installer", "pw.exe"),
        new("validrive", "ValiDrive", "Storage", "ValiDrive", "Portable", "ValiDrive.exe"),
        new("victoria", "Victoria", "Storage", "Victoria", "Portable", "Victoria.exe"),

        // SystemTools
        new("dismplusplus", "DISM++", "SystemTools", "DISM++", "Portable", "Dism++x64.exe"),
        new("mem-reduct", "Mem Reduct", "SystemTools", "MemReduct", "Portable", "memreduct.exe"),
        new("sysinternals-suite", "Sysinternals Suite", "SystemTools", "SysinternalsSuite", "Portable", "procexp64.exe"),
        new("system-informer", "System Informer", "SystemTools", "SystemInformer", "Portable", "SystemInformer.exe"),

        // Virtualization
        new("virtualbox", "Oracle VirtualBox", "Virtualization", "Oracle VirtualBox", "Installer", "VirtualBox-win.exe")
    ];

    /// <summary>
    /// Returns the complete ordered list of relative directories under a drive root (e.g. E:\),
    /// including base folders, program leaf folders (flat layout), Drivers, Runtimes, Scripts,
    /// and any extra folders referenced by custom applications in apps.json.
    /// </summary>
    public static IReadOnlyList<string> GetExpectedRelativeFolders(
        FolderPathOverrides? overrides = null,
        IEnumerable<AppEntry>? customApps = null,
        bool includeProgramLeafFolders = true,
        bool includeCompanionTopFolders = true)
    {
        var cfg = (overrides ?? new FolderPathOverrides()).Clone();
        cfg.Normalize();

        string p = cfg.Programs;
        string d = cfg.Drivers;
        string r = cfg.Runtimes;
        string s = cfg.Scripts;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<string>(256);

        void Add(string rel)
        {
            string clean = rel.Replace('\\', '/').Trim('/');
            if (clean.Length > 0 && seen.Add(clean))
            {
                folders.Add(clean);
            }
        }

        Add(p);
        foreach (string sub in DefaultCategorySubfolders) Add($"{p}/{sub}");

        if (includeProgramLeafFolders)
        {
            foreach (ProgramFolderSpec spec in BuiltInProgramFolders)
            {
                Add($"{p}/{spec.CategoryFolder}/{spec.AppFolder}");
                Add($"{p}/{spec.CategoryFolder}/{spec.AppFolder}/{spec.StorageSubfolder}");
            }
        }

        if (customApps is not null)
        {
            foreach (AppEntry app in customApps)
            {
                if (app is null || app.ParsedProgramType == ProgramType.System)
                {
                    continue;
                }

                string? extracted = TryExtractRootRelativeFolder(app, cfg);
                if (!string.IsNullOrWhiteSpace(extracted))
                {
                    Add(extracted);
                }
            }
        }

        if (includeCompanionTopFolders)
        {
            Add(d);
            Add($"{d}/AMD");
            Add($"{d}/AMD/Laptop");
            Add($"{d}/AMD/Desktop");
            Add($"{d}/NVIDIA");
            Add($"{d}/NVIDIA/Laptop");
            Add($"{d}/NVIDIA/Desktop");

            Add(r);
            Add($"{r}/{cfg.VcRuntimesSubfolder}");

            Add(s);
        }

        return folders;
    }

    /// <summary>
    /// Extracts the drive-root-relative target folder (e.g. "Programs/Utilities/MyTool/Portable")
    /// from an AppEntry's relative path or mainExecutable. Returns null for absolute or escaping paths.
    /// </summary>
    public static string? TryExtractRootRelativeFolder(AppEntry app, FolderPathOverrides? overrides = null)
    {
        var cfg = (overrides ?? new FolderPathOverrides()).Clone();
        cfg.Normalize();

        string raw = !string.IsNullOrWhiteSpace(app.MainExecutable) ? app.MainExecutable : app.Path;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string norm = raw.Trim().Replace('\\', '/');
        if (norm.Contains(':') || norm.Contains('%'))
        {
            return null;
        }

        if (norm.StartsWith("../", StringComparison.Ordinal))
        {
            norm = norm[3..];
        }
        else if (norm.StartsWith("./", StringComparison.Ordinal))
        {
            return null;
        }

        if (norm.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        bool underKnownRoot =
            norm.StartsWith(cfg.Programs + "/", StringComparison.OrdinalIgnoreCase) ||
            norm.StartsWith(cfg.Drivers + "/", StringComparison.OrdinalIgnoreCase) ||
            norm.StartsWith(cfg.Runtimes + "/", StringComparison.OrdinalIgnoreCase) ||
            norm.StartsWith(cfg.Scripts + "/", StringComparison.OrdinalIgnoreCase);

        if (!underKnownRoot)
        {
            return null;
        }

        string ext = Path.GetExtension(norm);
        string folder = norm;
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".msi", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            int slash = norm.LastIndexOf('/');
            if (slash <= 0) return null;
            folder = norm[..slash].Trim('/');
        }
        else
        {
            folder = norm.Trim('/');
        }

        // Do not create physical profile folders (Shared/Basic/Advanced). Map legacy
        // Programs/<Profile>/<...> to flat Programs/<...> for folder creation.
        string[] parts = folder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 &&
            string.Equals(parts[0], cfg.Programs, StringComparison.OrdinalIgnoreCase) &&
            CategoryCatalog.IsProfileSegment(parts[1]))
        {
            folder = string.Join('/', parts.Where((_, i) => i != 1));
        }

        // Never rename/move existing folders. Only return the canonical target path.
        return folder;
    }

    /// <summary>
    /// Builds the suggested storage subfolder name for a given ProgramType.
    /// </summary>
    public static string GetStorageSubfolder(ProgramType type) => type switch
    {
        ProgramType.Installer => "Installer",
        ProgramType.Package => "Package",
        _ => "Portable"
    };

    /// <summary>
    /// Builds a sanitized folder name from an arbitrary user-entered application title.
    /// </summary>
    public static string SanitizeFolderSegment(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "CustomApp";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char ch in name.Trim())
        {
            if (invalid.Contains(ch) || ch is '/' or '\\' or ':')
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                sb.Append(' ');
                continue;
            }

            sb.Append(ch);
        }

        string result = sb.ToString().Trim('.', ' ');
        return result.Length == 0 ? "CustomApp" : result;
    }

    /// <summary>
    /// Generates the readable UTF-8 instruction file saved to Programs\HOW_TO_ADD_APPS.txt (when absent)
    /// and displayed inside the built-in "Инструкция: как добавить свои приложения" dialog.
    /// </summary>
    public static string BuildCustomAppsGuideText()
    {
        var sb = new StringBuilder(6144);
        sb.AppendLine("========================================================================");
        sb.AppendLine($"  Luma-ToolKit {AppVersionInfo.DisplayVersion} — Инструкция по структуре папок, добавлению");
        sb.AppendLine("  собственных приложений и онлайн-докачке с официальных сайтов");
        sb.AppendLine("========================================================================");
        sb.AppendLine();
        sb.AppendLine($"0. АВТОМАТИЧЕСКАЯ ДОКАЧКА ОТСУТСТВУЮЩИХ ФАЙЛОВ ({AppVersionInfo.DisplayVersion})");
        sb.AppendLine("   Если на флешке нет нужного установщика или утилиты, нажмите");
        sb.AppendLine("   «Докачать недостающие» (Обзор / Источники / Центр установки) или");
        sb.AppendLine("   включите опцию докачки перед запуском очереди установки.");
        sb.AppendLine("   • Источники (ТОЛЬКО HTTPS): GitHub Releases API -> Microsoft winget-pkgs -> оф. URL.");
        sb.AppendLine("   • HTTP и редиректы HTTPS->HTTP блокируются; проверяются SHA-256 и подпись Windows.");
        sb.AppendLine("   • Файлы с несовпадающим SHA-256/подписью удаляются; неподписанные требуют подтверждения.");
        sb.AppendLine("   • При недоступности сервера одного приложения оно пропускается, очередь продолжается.");
        sb.AppendLine();
        sb.AppendLine("1. СТРОГАЯ ИЕРАРХИЯ (единая физическая структура)");
        sb.AppendLine("   <ДИСК>:\\Programs\\<Категория>\\<ИмяПрограммы>\\<Тип>\\");
        sb.AppendLine();
        sb.AppendLine("   • Профили (Basic/Advanced/пользовательские) настраиваются в приложении и");
        sb.AppendLine("     НЕ создают физических папок Shared/Basic/Advanced.");
        sb.AppendLine("   • <Тип>: Portable\\ | Installer\\ | Package\\");
        sb.AppendLine("   • Имена папок с уже существующими файлами не переименовываются автоматически.");
        sb.AppendLine();
        sb.AppendLine("2. КОРНЕВЫЕ ПАПКИ");
        sb.AppendLine("   PortableLauncher\\  — Luma-ToolKit.exe, apps.json, profiles.json, sources.json, README.txt, Data\\");
        sb.AppendLine("   Drivers\\AMD\\Laptop|Desktop");
        sb.AppendLine("   Drivers\\NVIDIA\\Laptop|Desktop");
        sb.AppendLine("   Programs\\<Категория>\\<Приложение>\\<Portable|Installer|Package>");
        sb.AppendLine("   Runtimes\\Visual-C-Runtimes-All-in-One-Jul-2025\\install_all.bat");
        sb.AppendLine("   Scripts\\ (ваши .bat/.cmd/.ps1)");
        sb.AppendLine();
        sb.AppendLine("3. КАТЕГОРИИ PROGRAMS");
        sb.AppendLine("   " + string.Join(" | ", DefaultCategorySubfolders));
        sb.AppendLine();
        sb.AppendLine("4. КАК ДОБАВИТЬ СВОЁ ПРИЛОЖЕНИЕ");
        sb.AppendLine("   Способ А — вручную: создайте папку Programs\\<Категория>\\<Имя>\\<Тип>\\ и нажмите «Сканировать». ");
        sb.AppendLine("   Способ Б — в приложении: «+ Добавить» (Ctrl+N).");
        sb.AppendLine("   Способ В — «Источники» / онлайн-поиск.");
        sb.AppendLine();
        sb.AppendLine("5. СОВМЕСТИМОСТЬ");
        sb.AppendLine("   Старые пути Programs\\Shared|Basic|Advanced\\... продолжают распознаваться приложением,");
        sb.AppendLine("   но новые папки создаются только в плоской структуре.");
        sb.AppendLine();
        sb.AppendLine("6. БЕЗОПАСНОСТЬ");
        sb.AppendLine("   • Удаление карточки в лаунчере НЕ удаляет файлы программы с диска.");
        sb.AppendLine("   • Не используйте абсолютные пути (G:\\...). Используйте относительные ../Programs/...");
        sb.AppendLine("========================================================================");
        return sb.ToString();
    }
}
