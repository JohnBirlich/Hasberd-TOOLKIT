===============================================================================
  HASBERD TOOLKIT v2.1.0 — Portable Launcher & Install Manager (Ventoy USB)
===============================================================================

Windows 10 / 11 x64 | exFAT / NTFS / FAT32 | Без установки .NET Runtime
Полностью портативный: настройки, бэкапы, кэш и логи хранятся рядом с HASBERD.exe.
Никаких записей в реестр Windows, AppData или autorun.inf.

-------------------------------------------------------------------------------
1. НОВОЕ В ВЕРСИИ v2.1.0
-------------------------------------------------------------------------------
• Автопроверка всех подключённых дисков на наличие папки Programs
  (например C:\Programs, D:\Programs, G:\Programs). Если папка Programs уже
  существует — лаунчер проверяет все папки и подпапки (39 встроенных программ
  + Runtimes + Drivers + Scripts + ваши добавленные приложения) и АВТОМАТИЧЕСКИ
  создаёт недостающие без удаления или перезаписи существующих файлов.
• На дисках, где папки Programs нет, ничего самовольно не создаётся.
• Переключение активного хранилища (например с USB на C:\Programs) прямо на
  странице «Обзор и USB» — пути в apps.json при этом остаются относительными
  (../Programs/...).
• Встроенная интерактивная инструкция «Как добавить свои apps» + файл
  Programs\HOW_TO_ADD_APPS.txt (создаётся автоматически).
• Поиск и загрузка приложений из интернета (раздел «Источники (sources)»):
  - Проверенные официальные прямые ссылки (Steam, Firefox, VS Code)
  - Живой поиск релизов GitHub Releases API (с SHA-256 digest)
  - Живой поиск манифестов Microsoft winget-pkgs (официальные URL + SHA-256)
  - Явные бейджи формата: «Есть Portable» / «Только Installer (нет Portable)»
    (например, Steam не имеет официальной Portable-версии — загружается
    официальный SteamSetup.exe в Shared\Other\Steam\Installer\).
  - Безопасная распаковка скачанных ZIP-архивов (защита от ZipSlip).
  - Никаких скрытых загрузок и никакого автозапуска скачанных EXE!

-------------------------------------------------------------------------------
2. СТРУКТУРА ПАПОК НА ФЛЕШКЕ (ИЛИ ДИСКЕ С Programs\)
-------------------------------------------------------------------------------
<ДИСК>:\
├── PortableLauncher\
│   ├── HASBERD.exe              <- Главный исполняемый файл
│   ├── apps.json                <- Каталог программ (только относительные пути)
│   ├── profiles.json            <- Профили Basic / Advanced
│   ├── sources.json             <- Официальные источники, GitHub и winget ID
│   ├── README.txt               <- Этот файл
│   └── Data\
│       ├── Settings.json        <- Настройки (вкл. автопроверку дисков)
│       ├── Logs\                <- Ежедневные логи и install-history.json
│       ├── Backups\             <- Резервные копии перед изменениями JSON
│       └── Cache\               <- Временные файлы загрузок
├── Programs\
│   ├── HOW_TO_ADD_APPS.txt      <- Подробная инструкция со всеми 39 путями
│   ├── Shared\                  <- Общие программы (1 копия для Basic и Advanced)
│   │   ├── Browsers\{YandexBrowser,Firefox,DuckDuckGo,TorBrowser,Brave,Chrome}\Installer\
│   │   ├── Utilities\MemReduct\Portable\
│   │   ├── Network\{StarDesk\Installer, qBittorrent\Installer, Telegram\Portable}\
│   │   └── Other\{OfficeProPlus\Package, Steam\Installer}\
│   ├── Basic\
│   │   ├── Utilities\Happ\Installer\
│   │   └── Archives\WinRAR\Installer\
│   └── Advanced\
│       ├── Utilities\{Rufus,TinyTask,ADBAppControl,ProcessHacker,NvidiaProfileInspector,Recuva,DrWeb}\Portable\
│       ├── Utilities\{DDU,RevoUninstallerPro,TotalCommander}\Package\
│       ├── Utilities\MSIAfterburner\Installer\
│       ├── Network\{Happ\Installer, WinSCP\Portable, FileZilla\Installer}\
│       ├── Development\VSCode\Installer\
│       ├── Diagnostics\{CrystalDiskInfo,Speccy,ValiDrive,H2testw,GPU-Z,CPU-Z,HWiNFO}\Portable\
│       ├── Diagnostics\{HeavenBenchmark,3DMark11}\Installer\
│       └── Other\Obsidian\Installer\
├── Runtimes\
│   └── Visual-C-Runtimes-All-in-One-Jul-2025\
├── Drivers\
│   └── {WiFi, Bluetooth, Chipset, Audio, GPU, Other}\
└── Scripts\

-------------------------------------------------------------------------------
3. КАК ДОБАВИТЬ СВОИ ПРИЛОЖЕНИЯ
-------------------------------------------------------------------------------
Подробно см. файл Programs\HOW_TO_ADD_APPS.txt или кнопку «Как добавить свои apps»
в левой панели HASBERD.exe. Кратко — 3 способа:
  1) Положите файлы в Programs\<Профиль>\<Категория>\<Имя>\<Тип>\ и нажмите
     «Сканировать USB» в левом меню.
  2) Нажмите «+ Добавить» (Ctrl+N) и выберите .exe/.msi (путь станет относительным,
     а папка создастся автоматически).
  3) Найдите приложение онлайн в разделе «Источники (sources)» по названию,
     Winget ID (например 7zip.7zip) или GitHub owner/repo.

-------------------------------------------------------------------------------
4. БЕЗОПАСНОСТЬ
-------------------------------------------------------------------------------
• Программы запускаются без прав администратора по умолчанию (runAsAdmin: false).
• Portable-программы запускаются со своей папкой в качестве WorkingDirectory.
• Удаление карточки из каталога НЕ удаляет файлы программы на диске.
• Очередь установки, BAT-скрипты и загрузки всегда требуют явного подтверждения.
• Проект не содержит сторонних коммерческих/портативных бинарников и средств
  обхода лицензий или активации.
===============================================================================
