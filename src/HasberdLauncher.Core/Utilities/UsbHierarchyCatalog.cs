using System.Text;
using HasberdLauncher.Core.Models;

namespace HasberdLauncher.Core.Utilities;

/// <summary>
/// Canonical description of one built-in program directory inside Programs/.
/// </summary>
public sealed record ProgramFolderSpec(
    string AppId,
    string DisplayName,
    string ProfileFolder,
    string CategoryFolder,
    string AppFolder,
    string StorageSubfolder,
    string ExampleExecutable)
{
    public string RelativeToPrograms => $"{ProfileFolder}/{CategoryFolder}/{AppFolder}/{StorageSubfolder}";
    public string ExampleWindowsPath => $@"{ProfileFolder}\{CategoryFolder}\{AppFolder}\{StorageSubfolder}\{ExampleExecutable}";
}

/// <summary>
/// Single source of truth for the exact HASBERD TOOLKIT USB/drive folder hierarchy,
/// including all 52 built-in program folders (Installer / Portable / Package), Runtimes, Drivers, Scripts,
/// plus dynamic custom-app folders derived from apps.json and the built-in Russian guide text.
/// </summary>
public static class UsbHierarchyCatalog
{
    public const string HowToAddAppsFileName = "HOW_TO_ADD_APPS.txt";

    public static readonly IReadOnlyList<string> DriverSubfolders =
    [
        "WiFi",
        "Bluetooth",
        "Chipset",
        "Audio",
        "GPU",
        "Other"
    ];

    public static readonly IReadOnlyList<string> SharedCategorySubfolders =
    [
        "Browsers",
        "Utilities",
        "Network",
        "Other"
    ];

    public static readonly IReadOnlyList<string> BasicCategorySubfolders =
    [
        "Utilities",
        "Archives"
    ];

    public static readonly IReadOnlyList<string> AdvancedCategorySubfolders =
    [
        "Utilities",
        "Network",
        "Development",
        "Diagnostics",
        "Multimedia",
        "Other"
    ];

    /// <summary>
    /// Exact 52 program directory specifications under Programs/ matching the canonical Ventoy hierarchy (v2.2.0).
    /// (The remaining 2 of the 54 apps.json entries are Visual C++ Runtimes under Runtimes/ and Microsoft Edge as System.)
    /// </summary>
    public static readonly IReadOnlyList<ProgramFolderSpec> BuiltInProgramFolders =
    [
        // Shared -> Browsers (6)
        new("browser-yandex", "Yandex Browser", "Shared", "Browsers", "YandexBrowser", "Installer", "Yandex.exe"),
        new("browser-firefox", "Mozilla Firefox", "Shared", "Browsers", "Firefox", "Installer", "FirefoxSetup.exe"),
        new("browser-duckduckgo", "DuckDuckGo Browser", "Shared", "Browsers", "DuckDuckGo", "Installer", "DuckDuckGo.exe"),
        new("browser-tor", "Tor Browser", "Shared", "Browsers", "TorBrowser", "Installer", "tor-browser-windows-x86_64.exe"),
        new("browser-brave", "Brave", "Shared", "Browsers", "Brave", "Installer", "BraveBrowserSetup.exe"),
        new("browser-chrome", "Google Chrome", "Shared", "Browsers", "Chrome", "Installer", "ChromeSetup.exe"),

        // Shared -> Utilities (1)
        new("mem-reduct", "Mem Reduct", "Shared", "Utilities", "MemReduct", "Portable", "memreduct.exe"),

        // Shared -> Network (3)
        new("stardesk", "StarDesk", "Shared", "Network", "StarDesk", "Installer", "StarDeskSetup.exe"),
        new("qbittorrent", "qBittorrent", "Shared", "Network", "qBittorrent", "Installer", "qbittorrent_x64_setup.exe"),
        new("telegram", "Telegram", "Shared", "Network", "Telegram", "Portable", "Telegram.exe"),

        // Shared -> Other (2)
        new("office-pro-plus", "Office Pro Plus", "Shared", "Other", "OfficeProPlus", "Package", "setup.exe"),
        new("steam", "Steam", "Shared", "Other", "Steam", "Installer", "SteamSetup.exe"),

        // Basic -> Utilities / Archives (2)
        new("happ", "Happ (Basic)", "Basic", "Utilities", "Happ", "Installer", "setup-Happ.x64.exe"),
        new("winrar", "WinRAR", "Basic", "Archives", "WinRAR", "Installer", "winrar-x64.exe"),

        // Advanced -> Utilities (11)
        new("rufus", "Rufus", "Advanced", "Utilities", "Rufus", "Portable", "rufus.exe"),
        new("tinytask", "TinyTask", "Advanced", "Utilities", "TinyTask", "Portable", "tinytask.exe"),
        new("adb-appcontrol", "ADB AppControl", "Advanced", "Utilities", "ADBAppControl", "Portable", "ADBAppControl.exe"),
        new("ddu", "DDU", "Advanced", "Utilities", "DDU", "Package", "Display Driver Uninstaller.exe"),
        new("msi-afterburner", "MSI Afterburner", "Advanced", "Utilities", "MSIAfterburner", "Installer", "MSIAfterburnerSetup.exe"),
        new("process-hacker", "Process Hacker", "Advanced", "Utilities", "ProcessHacker", "Portable", "ProcessHacker.exe"),
        new("nvidia-profile-inspector", "NVIDIA Profile Inspector", "Advanced", "Utilities", "NvidiaProfileInspector", "Portable", "nvidiaProfileInspector.exe"),
        new("revo-uninstaller-pro", "Revo Uninstaller Pro", "Advanced", "Utilities", "RevoUninstallerPro", "Package", "RevoUninPro.exe"),
        new("total-commander", "Total Commander", "Advanced", "Utilities", "TotalCommander", "Package", "TOTALCMD64.EXE"),
        new("recuva", "Recuva", "Advanced", "Utilities", "Recuva", "Portable", "recuva64.exe"),
        new("drweb-online", "Dr.Web", "Advanced", "Utilities", "DrWeb", "Portable", "cureit.exe"),

        // Advanced -> Network (3)
        new("happ-setup", "Happ (Advanced)", "Advanced", "Network", "Happ", "Installer", "setup-Happ.x64.exe"),
        new("winscp", "WinSCP", "Advanced", "Network", "WinSCP", "Portable", "WinSCP.exe"),
        new("filezilla", "FileZilla", "Advanced", "Network", "FileZilla", "Installer", "FileZilla_win64-setup.exe"),

        // Advanced -> Development (1)
        new("vscode", "VS Code", "Advanced", "Development", "VSCode", "Installer", "VSCodeUserSetup-x64.exe"),

        // Advanced -> Diagnostics (9)
        new("crystaldiskinfo", "CrystalDiskInfo", "Advanced", "Diagnostics", "CrystalDiskInfo", "Portable", "DiskInfo64.exe"),
        new("speccy", "Speccy", "Advanced", "Diagnostics", "Speccy", "Portable", "Speccy64.exe"),
        new("validrive", "ValiDrive", "Advanced", "Diagnostics", "ValiDrive", "Portable", "ValiDrive.exe"),
        new("h2testw", "H2testw", "Advanced", "Diagnostics", "H2testw", "Portable", "h2testw.exe"),
        new("heaven-benchmark", "Heaven Benchmark", "Advanced", "Diagnostics", "HeavenBenchmark", "Installer", "Unigine_Heaven-4.0.exe"),
        new("gpu-z", "GPU-Z", "Advanced", "Diagnostics", "GPU-Z", "Portable", "GPU-Z.exe"),
        new("cpu-z", "CPU-Z", "Advanced", "Diagnostics", "CPU-Z", "Portable", "cpuz_x64.exe"),
        new("hwinfo", "HWiNFO", "Advanced", "Diagnostics", "HWiNFO", "Portable", "HWiNFO64.exe"),
        new("3dmark-11", "3DMark 11", "Advanced", "Diagnostics", "3DMark11", "Installer", "3DMark11-setup.exe"),

        // Advanced -> Other (2)
        new("obsidian", "Obsidian", "Advanced", "Other", "Obsidian", "Installer", "ObsidianSetup.exe"),
        new("mumu-player", "MuMu Player", "Advanced", "Other", "MuMuPlayer", "Installer", "MuMuPlayerSetup.exe"),

        // Advanced -> Additional Utilities (v2.2.0) (5)
        new("windhawk", "Windhawk", "Advanced", "Utilities", "Windhawk", "Installer", "windhawk_setup.exe"),
        new("virtualbox", "Oracle VirtualBox", "Advanced", "Utilities", "OracleVirtualBox", "Installer", "VirtualBox-win.exe"),
        new("accent-ppr", "Accent PDF Password Recovery", "Advanced", "Utilities", "AccentPDFPasswordRecovery", "Installer", "AccentPDFPasswordRecovery.exe"),
        new("accent-zpr", "Accent ZIP Password Recovery", "Advanced", "Utilities", "AccentZPR", "Installer", "AccentZPR.exe"),
        new("passcovery-suite", "Passcovery Suite", "Advanced", "Utilities", "PasscoverySuite", "Installer", "PasscoverySuite.exe"),

        // Advanced -> Additional Network (v2.2.0) (1)
        new("tg-ws-proxy", "TgWsProxy", "Advanced", "Network", "TgWsProxy", "Portable", "TgWsProxy_windows.exe"),

        // Advanced -> Additional Diagnostics (v2.2.0) (4)
        new("victoria", "Victoria", "Advanced", "Diagnostics", "Victoria", "Portable", "Victoria.exe"),
        new("aida64-extreme", "AIDA64 Extreme", "Advanced", "Diagnostics", "AIDA64Extreme", "Installer", "aida64extreme.exe"),
        new("occt", "OCCT", "Advanced", "Diagnostics", "OCCT", "Portable", "OCCT.exe"),
        new("cinebench", "Cinebench", "Advanced", "Diagnostics", "Cinebench", "Package", "Cinebench.exe"),

        // Advanced -> Multimedia (v2.2.0) (2)
        new("obs-studio", "OBS Studio", "Advanced", "Multimedia", "OBSStudio", "Installer", "OBS-Studio-Windows-x64-Installer.exe"),
        new("handbrake", "HandBrake", "Advanced", "Multimedia", "HandBrake", "Installer", "HandBrake-x86_64-Win_GUI.exe")
    ];

    /// <summary>
    /// Returns the complete ordered list of relative directories under a drive root (e.g. G:\ or C:\),
    /// including base folders, all 52 built-in program leaf folders (Installer/Portable/Package), Runtimes,
    /// Scripts, and any extra folders referenced by custom applications in apps.json.
    /// Drivers are intentionally excluded from auto-creation (manual only).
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
        string r = cfg.Runtimes;
        string d = cfg.Drivers;
        string s = cfg.Scripts;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new List<string>(128);

        void Add(string rel)
        {
            string clean = rel.Replace('\\', '/').Trim('/');
            if (clean.Length > 0 && seen.Add(clean))
            {
                folders.Add(clean);
            }
        }

        Add(p);
        Add($"{p}/Shared");
        foreach (string sub in SharedCategorySubfolders) Add($"{p}/Shared/{sub}");

        Add($"{p}/Basic");
        foreach (string sub in BasicCategorySubfolders) Add($"{p}/Basic/{sub}");

        Add($"{p}/Advanced");
        foreach (string sub in AdvancedCategorySubfolders) Add($"{p}/Advanced/{sub}");

        if (includeProgramLeafFolders)
        {
            foreach (ProgramFolderSpec spec in BuiltInProgramFolders)
            {
                Add($"{p}/{spec.ProfileFolder}/{spec.CategoryFolder}/{spec.AppFolder}");
                Add($"{p}/{spec.ProfileFolder}/{spec.CategoryFolder}/{spec.AppFolder}/{spec.StorageSubfolder}");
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
            Add(r);
            Add($"{r}/{cfg.VcRuntimesSubfolder}");

            // Drivers are NOT auto-created (user requested manual-only).
            // The Drivers page still browses/opens them if the user creates them manually.

            Add(s);
        }

        return folders;
    }

    /// <summary>
    /// Extracts the drive-root-relative target folder (e.g. "Programs/Advanced/Utilities/MyTool/Portable")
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
            norm.StartsWith(cfg.Runtimes + "/", StringComparison.OrdinalIgnoreCase) ||
            norm.StartsWith(cfg.Drivers + "/", StringComparison.OrdinalIgnoreCase) ||
            norm.StartsWith(cfg.Scripts + "/", StringComparison.OrdinalIgnoreCase);

        if (!underKnownRoot)
        {
            return null;
        }

        string ext = Path.GetExtension(norm);
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".msi", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            int slash = norm.LastIndexOf('/');
            return slash > 0 ? norm[..slash].Trim('/') : null;
        }

        return norm.Trim('/');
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
        sb.AppendLine($"  HASBERD TOOLKIT {AppVersionInfo.DisplayVersion} — Инструкция по структуре папок, добавлению");
        sb.AppendLine("  собственных приложений и онлайн-докачке с официальных сайтов");
        sb.AppendLine("========================================================================");
        sb.AppendLine();
        sb.AppendLine($"0. АВТОМАТИЧЕСКАЯ ДОКАЧКА ОТСУТСТВУЮЩИХ ФАЙЛОВ ({AppVersionInfo.DisplayVersion})");
        sb.AppendLine("   Если на флешке нет нужного установщика или утилиты, нажмите");
        sb.AppendLine("   «Докачать недостающие» (Обзор / Источники / Центр установки) или");
        sb.AppendLine("   включите опцию докачки перед запуском очереди установки.");
        sb.AppendLine("   • Источники (ТОЛЬКО HTTPS): GitHub Releases API -> Microsoft winget-pkgs -> оф. URL.");
        sb.AppendLine("   • HTTP и редиректы HTTPS->HTTP блокируются; проверяются SHA-256 и подпись Windows.");
        sb.AppendLine("   • Файлы с несовпадающим SHA-256, отозванной или недействительной подписью удаляются.");
        sb.AppendLine("   • Неподписанные файлы не считаются вредоносными, но требуют подтверждения на каждый файл.");
        sb.AppendLine("   • При недоступности сервера одного приложения оно автоматически");
        sb.AppendLine("     пропускается, и загрузка/установка переходит к следующему.");
        sb.AppendLine("   • Пользовательские файлы (StarDeskSetup.exe / StarDesk.exe,");
        sb.AppendLine("     OfficeProPlus\\Package\\setup.exe / OfficeProPlus.exe, install_all.bat)");
        sb.AppendLine("     всегда пропускаются — поместите их на флешку вручную.");
        sb.AppendLine("   • Process Hacker официально переименован в System Informer");
        sb.AppendLine("     (https://systeminformer.com/downloads).");
        sb.AppendLine();
        sb.AppendLine("1. КАК ВЫБИРАТЬ ПОДПАПКУ ДЛЯ ПРОГРАММЫ");
        sb.AppendLine("   <ДИСК>:\\Programs\\<Профиль>\\<Категория>\\<ИмяПрограммы>\\<Тип>\\");
        sb.AppendLine();
        sb.AppendLine("   • <Профиль>:");
        sb.AppendLine("     - Shared   — общие программы (видны в Basic и Advanced, 1 копия на диске)");
        sb.AppendLine("     - Basic    — только профиль «Обычный пользователь»");
        sb.AppendLine("     - Advanced — только профиль «Продвинутый пользователь»");
        sb.AppendLine();
        sb.AppendLine("   • <Категория>:");
        sb.AppendLine("     Browsers | Utilities | Network | Development | Diagnostics | Archives | Multimedia | Other");
        sb.AppendLine("     (Важно: названия Shared / Basic / Advanced НЕ являются категориями.)");
        sb.AppendLine();
        sb.AppendLine("   • <Тип> (внутренняя подпапка программы):");
        sb.AppendLine("     - Portable\\  — портативная программа, запускается напрямую с диска/USB.");
        sb.AppendLine("     - Installer\\ — установщик .exe / .msi (например, Steam НЕ имеет официальной");
        sb.AppendLine("                    Portable-версии — положите SteamSetup.exe в Installer\\!).");
        sb.AppendLine("     - Package\\   — комплект из нескольких файлов/DLL/конфигов (Office Pro Plus,");
        sb.AppendLine("                    DDU, Total Commander, Revo Uninstaller Pro). Копируйте ВСЮ папку целиком!");
        sb.AppendLine();
        sb.AppendLine("2. ТРИ СПОСОБА ДОБАВИТЬ СВОЁ ПРИЛОЖЕНИЕ");
        sb.AppendLine();
        sb.AppendLine("   Способ А — Вручную через папку + автосканер (самый быстрый):");
        sb.AppendLine("     1) Создайте папку, например:");
        sb.AppendLine("        Programs\\Advanced\\Utilities\\MyTool\\Portable\\");
        sb.AppendLine("     2) Скопируйте туда MyTool.exe (и все нужные .dll / .ini файлы).");
        sb.AppendLine("     3) В HASBERD TOOLKIT нажмите «Сканировать USB» в левом меню.");
        sb.AppendLine("     4) Сканер сам определит профиль, категорию, тип и сгруппирует все EXE.");
        sb.AppendLine("        Отметьте нужные программы (для Package выберите главный EXE) и нажмите «Добавить».");
        sb.AppendLine();
        sb.AppendLine("   Способ Б — Через кнопку «+ Добавить» (Ctrl+N):");
        sb.AppendLine("     1) Нажмите «Добавить» в правом верхнем углу окна.");
        sb.AppendLine("     2) Введите название, категорию, профиль (Basic / Advanced / оба) и тип.");
        sb.AppendLine("     3) Укажите файл через «Обзор...» (путь автоматически станет относительным,");
        sb.AppendLine("        например ../Programs/Shared/Utilities/MyTool/Portable/MyTool.exe).");
        sb.AppendLine("     4) Если папка ещё не создана — лаунчер создаст её автоматически при сохранении.");
        sb.AppendLine();
        sb.AppendLine("   Способ В — Найти и скачать приложение из интернета:");
        sb.AppendLine("     1) Откройте раздел «Источники (sources)» в левом меню.");
        sb.AppendLine("     2) Для программ из каталога (например Steam, Rufus, Firefox, VS Code, Telegram)");
        sb.AppendLine("        нажмите «Найти в сети» — лаунчер запросит официальный релиз (GitHub Releases,");
        sb.AppendLine("        Microsoft winget-pkgs или проверенный URL), покажет версию, размер, SHA-256 и");
        sb.AppendLine("        после вашего подтверждения сохранит файл прямо в нужную папку Installer\\/Portable\\.");
        sb.AppendLine("        ZIP-архивы можно безопасно распаковать одной кнопкой.");
        sb.AppendLine("     3) Для ЛЮБОЙ новой программы введите её название (или Winget ID, например 7zip.7zip)");
        sb.AppendLine("        в строку онлайн-поиска — выберите найденный репозиторий/пакет и нажмите");
        sb.AppendLine("        «Добавить в каталог» или откройте официальный поиск в браузере.");
        sb.AppendLine();
        sb.AppendLine("3. ПРОВЕРКА ДИСКОВ (НАПРИМЕР C:\\Programs И G:\\Programs)");
        sb.AppendLine("   • При запуске (и по кнопке «Проверить диски» в разделе «Обзор и USB»)");
        sb.AppendLine("     HASBERD TOOLKIT проверяет все подключённые диски на наличие папки Programs.");
        sb.AppendLine("   • Если на диске уже есть X:\\Programs (например C:\\Programs), лаунчер проверяет");
        sb.AppendLine("     все папки и подпапки и автоматически создаёт недостающие — БЕЗ удаления");
        sb.AppendLine("     и перезаписи ваших файлов.");
        sb.AppendLine("   • На дисках, где папки Programs нет, ничего самовольно не создаётся");
        sb.AppendLine("     (создание доступно только по вашей отдельной кнопке).");
        sb.AppendLine("   • В разделе «Обзор и USB» можно переключить активное хранилище на C:\\Programs");
        sb.AppendLine("     (или любой другой найденный диск) без изменения относительных путей в apps.json.");
        sb.AppendLine();
        sb.AppendLine("4. ПРИМЕРЫ ПУТЕЙ ШТАТНОГО КАТАЛОГА (относительно папки Programs\\)");
        sb.AppendLine("------------------------------------------------------------------------");
        foreach (ProgramFolderSpec spec in BuiltInProgramFolders)
        {
            sb.AppendLine($"   {spec.DisplayName,-26} -> {spec.ExampleWindowsPath}");
        }
        sb.AppendLine("------------------------------------------------------------------------");
        sb.AppendLine("   Visual C++ Runtimes        -> ..\\Runtimes\\Visual-C-Runtimes-All-in-One-Jul-2025\\install_all.bat");
        sb.AppendLine("   Microsoft Edge             -> Определяется автоматически в Windows (тип System)");
        sb.AppendLine("   Драйверы                   -> ..\\Drivers\\{WiFi|Bluetooth|Chipset|Audio|GPU|Other}\\");
        sb.AppendLine("   Скрипты                    -> ..\\Scripts\\");
        sb.AppendLine();
        sb.AppendLine("5. БЕЗОПАСНОСТЬ");
        sb.AppendLine("   • Удаление карточки в лаунчере НЕ удаляет файлы программы с диска.");
        sb.AppendLine("   • Скачанные установщики НИКОГДА не запускаются автоматически без вашего согласия.");
        sb.AppendLine("   • Все программы по умолчанию запускаются без прав администратора (runAsAdmin: false).");
        sb.AppendLine("   • Не указывайте абсолютные пути вроде G:\\Programs\\... — используйте ../Programs/...");
        sb.AppendLine("========================================================================");
        return sb.ToString();
    }
}
