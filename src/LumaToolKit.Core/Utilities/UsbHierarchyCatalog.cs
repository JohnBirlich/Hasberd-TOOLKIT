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
        "AudioProduction",
        "Automation",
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
        "PasswordRecovery",
        "Personalization",
        "Productivity",
        "Recovery",
        "RemoteAccess",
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
        new("grok", "Grok", "AI", "Grok", "Installer", "Grok.exe"),
        new("lm-studio", "LM Studio", "AI", "LM Studio", "Installer", "LMStudio.exe"),
        new("qwen", "Qwen", "AI", "Qwen", "Installer", "Qwen.exe"),

        // AndroidTools
        new("adb-appcontrol", "ADB AppControl", "AndroidTools", "ADB AppControl", "Installer", "ADBAppControl.exe"),
        new("adb-appcontrol-portable", "ADB AppControl", "AndroidTools", "ADB AppControl", "Portable", "ADBAppControl.exe"),

        // Archives
        new("7zip", "7-Zip", "Archives", "7-Zip", "Installer", "7z.exe"),
        new("winrar", "WinRAR", "Archives", "WinRAR", "Installer", "winrar-x64.exe"),

        // AudioProduction
        new("fl-studio", "FL Studio", "AudioProduction", "FL Studio", "Installer", "FL64.exe"),

        // Automation
        new("autohotkey", "AutoHotkey", "Automation", "AutoHotkey", "Installer", "AutoHotkey.exe"),
        new("gs-auto-clicker", "GS Auto Clicker", "Automation", "GS Auto Clicker", "Portable", "GSAutoClicker.exe"),
        new("natro-macro", "Natro Macro", "Automation", "Natro Macro", "Portable", "NatroMacro.exe"),
        new("op-auto-clicker", "OP Auto Clicker", "Automation", "OP Auto Clicker", "Portable", "OPAutoClicker.exe"),
        new("revolution-macro", "Revolution Macro", "Automation", "Revolution Macro", "Portable", "RevolutionMacro.exe"),
        new("tinytask", "TinyTask", "Automation", "TinyTask", "Portable", "TinyTask.exe"),

        // Benchmarks
        new("furmark", "FurMark", "Benchmarks", "FurMark", "Installer", "FurMark.exe"),
        new("heaven-benchmark", "Heaven Benchmark", "Benchmarks", "HeavenBenchmark", "Installer", "Unigine_Heaven-4.0.exe"),
        new("occt", "OCCT", "Benchmarks", "OCCT", "Installer", "OCCT.exe"),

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
        new("k-lite-codec-pack-full", "K-Lite Codec Pack 2020 Full", "Codecs", "K-Lite Codec Pack 2020 Full", "Installer", "K-Lite_Codec_Pack.exe"),
        new("k-lite-codec-pack-standard", "K-Lite Codec Pack 2020 Standard", "Codecs", "K-Lite Codec Pack 2020 Standard", "Installer", "K-Lite_Codec_Pack.exe"),

        // Communication
        new("ayugram", "AyuGram", "Communication", "AyuGram", "Portable", "AyuGram.exe"),
        new("discord", "Discord", "Communication", "Discord", "Installer", "DiscordSetup.exe"),
        new("telegram", "Telegram", "Communication", "Telegram", "Installer", "TelegramSetup.exe"),
        new("telegram-portable", "Telegram", "Communication", "Telegram", "Portable", "Telegram.exe"),

        // ControllerTools
        new("joytokey", "JoyToKey", "ControllerTools", "JoyToKey", "Installer", "JoyToKeySetup.exe"),

        // DesignTools
        new("color-mania", "Color Mania", "DesignTools", "Color Mania", "Installer", "ColorManiaSetup.exe"),

        // Development
        new("git-for-windows", "Git For Windows", "Development", "Git For Windows", "Installer", "Git-Setup.exe"),
        new("git-for-windows-portable", "Git For Windows", "Development", "Git For Windows", "Portable", "PortableGit.exe"),
        new("java", "Java", "Development", "Java", "Installer", "JavaSetup.exe"),
        new("msys2", "MSYS2", "Development", "MSYS2", "Installer", "msys2-setup.exe"),
        new("notepadpp", "Notepad++", "Development", "Notepad++", "Installer", "npp.Installer.exe"),
        new("pycharm", "PyCharm", "Development", "PyCharm", "Installer", "pycharm-setup.exe"),
        new("python", "Python", "Development", "Python", "Installer", "python-setup.exe"),
        new("vscode", "VSCode", "Development", "VSCode", "Installer", "VSCodeUserSetup-x64.exe"),

        // Diagnostics
        new("aida64-extreme", "AIDA64Extreme", "Diagnostics", "AIDA64Extreme", "Installer", "aida64extreme.exe"),
        new("app-crash-view", "App Crash View", "Diagnostics", "App Crash View", "Portable", "AppCrashView.exe"),
        new("battery-info-view", "Battery Info View", "Diagnostics", "Battery Info View", "Portable", "BatteryInfoView.exe"),
        new("bios-beep-codes", "BIOS Beep Codes", "Diagnostics", "BIOS Beep Codes", "Portable", "BIOSBeepCodes.exe"),
        new("blue-screen-view", "Blue Screen View", "Diagnostics", "Blue Screen View", "Portable", "BlueScreenView.exe"),
        new("cpu-z", "CPU-Z", "Diagnostics", "CPU-Z", "Installer", "cpu-z.exe"),
        new("crystaldiskinfo", "CrystalDiskInfo", "Diagnostics", "CrystalDiskInfo", "Installer", "DiskInfo64.exe"),
        new("crystaldiskmark", "CrystalDiskMark", "Diagnostics", "CrystalDiskMark", "Installer", "DiskMark64.exe"),
        new("gpu-z", "GPU-Z", "Diagnostics", "GPU-Z", "Installer", "GPU-Z.exe"),
        new("gpu-z-portable", "GPU-Z", "Diagnostics", "GPU-Z", "Portable", "GPU-Z.exe"),
        new("h2testw", "H2testw", "Diagnostics", "H2testw", "Portable", "h2testw.exe"),
        new("hwinfo", "HWiNFO", "Diagnostics", "HWiNFO", "Installer", "HWiNFO.exe"),
        new("speccy", "Speccy", "Diagnostics", "Speccy", "Installer", "spsetup.exe"),
        new("validrive", "ValiDrive", "Diagnostics", "ValiDrive", "Portable", "ValiDrive.exe"),
        new("victoria", "Victoria", "Diagnostics", "Victoria", "Portable", "Victoria.exe"),

        // DiskImages
        new("ultraiso", "UltraISO", "DiskImages", "UltraISO", "Installer", "UltraISO.exe"),

        // Documents
        new("coolreader", "CoolReader", "Documents", "CoolReader", "Portable", "cr3.exe"),
        new("djvu-reader", "DjVu Reader", "Documents", "DjVu Reader", "Portable", "DjVuReader.exe"),
        new("sumatrapdf", "SumatraPDF", "Documents", "SumatraPDF", "Installer", "SumatraPDF-setup.exe"),
        new("sumatrapdf-portable", "SumatraPDF", "Documents", "SumatraPDF", "Portable", "SumatraPDF.exe"),
        new("winedt", "WinEdt", "Documents", "WinEdt", "Installer", "WinEdtSetup.exe"),

        // DriverManagement
        new("ddu", "DDU", "DriverManagement", "DDU", "Installer", "Display Driver Uninstaller.exe"),

        // Emulators
        new("bluestacks", "BlueStacks", "Emulators", "BlueStacks", "Installer", "BlueStacksInstaller.exe"),
        new("ldplayer14", "LDPlayer14", "Emulators", "LDPlayer14", "Installer", "LDPlayerSetup.exe"),
        new("ldplayer9", "LDPlayer9", "Emulators", "LDPlayer9", "Installer", "LDPlayer9Setup.exe"),
        new("mumu-player", "MuMuPlayer", "Emulators", "MuMuPlayer", "Installer", "MuMuPlayerSetup.exe"),

        // FileManagement
        new("everything", "Everything", "FileManagement", "Everything", "Installer", "Everything-Setup.exe"),
        new("foldersizes", "FolderSizes", "FileManagement", "FolderSizes", "Installer", "FolderSizesSetup.exe"),
        new("iobit-unlocker", "IObit Unlocker", "FileManagement", "IObit Unlocker", "Installer", "IObitUnlockerSetup.exe"),
        new("minibin", "MiniBin", "FileManagement", "MiniBin", "Installer", "MiniBinSetup.exe"),
        new("total-commander", "TotalCommander", "FileManagement", "TotalCommander", "Installer", "TOTALCMD64.EXE"),

        // FileTransfer
        new("filezilla", "FileZilla", "FileTransfer", "FileZilla", "Installer", "FileZilla_win64-setup.exe"),
        new("winscp", "WinSCP", "FileTransfer", "WinSCP", "Installer", "WinSCP-Setup.exe"),

        // Gaming
        new("faceit", "FACEIT", "Gaming", "FACEIT", "Installer", "FACEIT-setup.exe"),
        new("reshade", "ReShade", "Gaming", "ReShade", "Installer", "ReShade_Setup.exe"),
        new("roblox", "Roblox", "Gaming", "Roblox", "Installer", "RobloxPlayerInstaller.exe"),
        new("steam", "Steam", "Gaming", "Steam", "Installer", "SteamSetup.exe"),
        new("wand", "Wand", "Gaming", "Wand", "Installer", "WandSetup.exe"),

        // HardwareControl
        new("msi-afterburner", "MSI Afterburner", "HardwareControl", "MSI Afterburner", "Installer", "MSIAfterburnerSetup.exe"),
        new("nvidia-profile-inspector", "NvidiaProfileInspector", "HardwareControl", "NvidiaProfileInspector", "Portable", "nvidiaProfileInspector.exe"),
        new("openrgb", "OpenRGB", "HardwareControl", "OpenRGB", "Installer", "OpenRGBSetup.exe"),
        new("thunder-master", "Thunder Master", "HardwareControl", "Thunder Master", "Installer", "ThunderMaster.exe"),

        // Multimedia
        new("aimp", "AIMP", "Multimedia", "AIMP", "Installer", "aimp.exe"),
        new("audacity", "Audacity", "Multimedia", "Audacity", "Installer", "audacity-win-setup.exe"),
        new("handbrake", "HandBrake", "Multimedia", "HandBrake", "Installer", "HandBrake-x86_64-Win_GUI.exe"),
        new("mpc-hc", "MPC-HC", "Multimedia", "MPC-HC", "Installer", "MPC-HC.exe"),
        new("obs-studio", "OBS Studio", "Multimedia", "OBS Studio", "Installer", "OBS-Studio-Windows-x64-Installer.exe"),
        new("spotify", "Spotify", "Multimedia", "Spotify", "Installer", "SpotifySetup.exe"),
        new("vlc", "VLC", "Multimedia", "VLC", "Installer", "vlc-win64.exe"),

        // Network
        new("cloudflare-warp", "Cloudflare WARP", "Network", "Cloudflare WARP", "Installer", "Cloudflare_WARP_Release-x64.msi"),
        new("dns-jumper", "DNS Jumper", "Network", "DNS Jumper", "Portable", "DnsJumper.exe"),
        new("hamachi", "Hamachi", "Network", "Hamachi", "Installer", "hamachi.msi"),
        new("happ", "Happ", "Network", "Happ", "Installer", "setup-Happ.x64.exe"),
        new("happ-setup", "Happ (Setup)", "Network", "Happ-Setup", "Installer", "setup-Happ.x64.exe"),
        new("qbittorrent", "qBittorrent", "Network", "qBittorrent", "Installer", "qbittorrent_x64_setup.exe"),
        new("tg-ws-proxy", "TgWsProxy", "Network", "TgWsProxy", "Portable", "TgWsProxy_windows.exe"),
        new("wireguard", "WireGuard", "Network", "WireGuard", "Installer", "wireguard-installer.exe"),

        // NetworkDiagnostics
        new("nmap", "Nmap", "NetworkDiagnostics", "Nmap", "Installer", "nmap-setup.exe"),
        new("winmtr", "WinMTR", "NetworkDiagnostics", "WinMTR", "Portable", "WinMTR.exe"),
        new("wireshark", "Wireshark", "NetworkDiagnostics", "Wireshark", "Installer", "Wireshark-Installer.exe"),
        new("wireshark-portable", "Wireshark", "NetworkDiagnostics", "Wireshark", "Portable", "WiresharkPortable.exe"),

        // PasswordRecovery
        new("accent-epr", "AccentEPR", "PasswordRecovery", "AccentEPR", "Installer", "AccentEPR.exe"),
        new("accent-opr", "AccentOPR", "PasswordRecovery", "AccentOPR", "Installer", "AccentOPR.exe"),
        new("accent-ppr", "AccentPPR", "PasswordRecovery", "AccentPPR", "Installer", "AccentPPR.exe"),
        new("accent-rpr", "AccentRPR", "PasswordRecovery", "AccentRPR", "Installer", "AccentRPR.exe"),
        new("accent-wrp", "AccentWRP", "PasswordRecovery", "AccentWRP", "Installer", "AccentWRP.exe"),
        new("accent-zpr", "AccentZPR", "PasswordRecovery", "AccentZPR", "Installer", "AccentZPR.exe"),
        new("passcovery-suite", "PasscoverySuite", "PasswordRecovery", "PasscoverySuite", "Installer", "PasscoverySuite.exe"),

        // Personalization
        new("seelenui", "SeelenUI", "Personalization", "SeelenUI", "Installer", "SeelenUI.exe"),
        new("stardock-fences", "StardockFences", "Personalization", "StardockFences", "Installer", "Fences.exe"),
        new("windhawk", "Windhawk", "Personalization", "Windhawk", "Installer", "windhawk_setup.exe"),

        // Productivity
        new("obsidian", "Obsidian", "Productivity", "Obsidian", "Installer", "ObsidianSetup.exe"),
        new("office-pro-plus-2007", "Office Pro Plus 2007", "Productivity", "Office Pro Plus 2007", "Installer", "setup.exe"),
        new("office-pro-plus-2016", "Office Pro Plus 2016", "Productivity", "Office Pro Plus 2016", "Installer", "setup.exe"),
        new("office-pro-plus-2024", "Office Pro Plus 2024", "Productivity", "Office Pro Plus 2024", "Installer", "setup.exe"),

        // Recovery
        new("dm-disk-editor", "DM Disk Editor", "Recovery", "DM Disk Editor", "Installer", "DMDiskEditorSetup.exe"),
        new("dm-disk-editor-portable", "DM Disk Editor", "Recovery", "DM Disk Editor", "Portable", "DMDiskEditor.exe"),
        new("hetman-partition-recovery", "Hetman Partition Recovery", "Recovery", "Hetman Partition Recovery", "Portable", "HetmanPartitionRecovery.exe"),
        new("recuva", "Recuva", "Recovery", "Recuva", "Installer", "rcsetup.exe"),

        // RemoteAccess
        new("putty", "PuTTY", "RemoteAccess", "PuTTY", "Installer", "putty-64bit-installer.msi"),
        new("rustdesk", "RustDesk", "RemoteAccess", "RustDesk", "Installer", "rustdesk-setup.exe"),
        new("stardesk", "StarDesk", "RemoteAccess", "StarDesk", "Installer", "StarDeskSetup.exe"),
        new("ultraviewer", "UltraViewer", "RemoteAccess", "UltraViewer", "Installer", "UltraViewer_setup.exe"),

        // Security
        new("drweb", "DrWeb", "Security", "DrWeb", "Portable", "cureit.exe"),
        new("malwarebytes", "Malwarebytes", "Security", "Malwarebytes", "Installer", "MBSetup.exe"),

        // SoftwareManagement
        new("revo-uninstaller-pro", "Revo Uninstaller Pro", "SoftwareManagement", "Revo Uninstaller Pro", "Installer", "RevoUninProSetup.exe"),

        // Storage
        new("minitool-partition-wizard", "MiniTool Partition Wizard", "Storage", "MiniTool Partition Wizard", "Installer", "pw.exe"),

        // SystemTools
        new("dismplusplus", "DISM++", "SystemTools", "DISM++", "Portable", "Dism++x64.exe"),
        new("mem-reduct", "MemReduct", "SystemTools", "MemReduct", "Installer", "memreduct-setup.exe"),
        new("system-informer", "SystemInformer", "SystemTools", "SystemInformer", "Installer", "systeminformer-setup.exe"),
        new("system-informer-portable", "SystemInformer", "SystemTools", "SystemInformer", "Portable", "SystemInformer.exe"),

        // Utilities
        new("process-hacker", "ProcessHacker", "Utilities", "ProcessHacker", "Installer", "processhacker-setup.exe"),

        // Virtualization
        new("virtualbox", "OracleVirtualBox", "Virtualization", "OracleVirtualBox", "Installer", "VirtualBox-win.exe")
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
