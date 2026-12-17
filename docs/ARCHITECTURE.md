# Архитектура Luma-ToolKit v3.5.5

**Luma-ToolKit v3.5.5** — полностью портативный **Launcher & Install Manager** для USB-накопителя **Ventoy** (Windows 10/11 x64, `exFAT`), написанный на **C# / .NET 10 / WPF** с нулевыми сторонними NuGet-зависимостями в `LumaToolKit.Core` и публикацией в единый self-contained файл `Luma-ToolKit.exe` (в релизе: `Luma-ToolKit-<version>.exe` + portable ZIP). Единый источник версии — корневой файл `Directory.Build.props` (`<ToolkitVersion>`).

---

## 1. Структура решения (`LumaToolKit.sln`)

```text
Luma-ToolKit/
├── src/
│   ├── LumaToolKit.Core/        # net10.0 — кроссплатформенная бизнес-логика и сервисы (0 NuGet)
│   │   ├── Models/                  # AppEntry, AppsConfig, UserProfileType, ProgramType, SourceEntry,
│   │   │                            # InstallationModels, BrowserModels, LauncherSettings, DriveStatusInfo,
│   │   │                            # DriveProgramsModels, OnlineSearchModels, DiscoveredExecutable,
│   │   │                            # ConfigLoadResult, CategoryDefinition, LaunchResult
│   │   ├── Services/                # PortablePathService, AppsConfigService, ProfilesService, SourcesService,
│   │   │                            # ProgramsStructureService (+ IDriveEnumerator), OnlineAppSearchService,
│   │   │                            # AppAvailabilityService, ProgramLauncherService, ProgramScannerService,
│   │   │                            # SystemProcessRunner, InstallationQueueService, VcRuntimesService,
│   │   │                            # FileVerificationService, DownloadService (+ ExtractZipSafely),
│   │   │                            # DriverCatalogService, DriveMonitorService, SettingsService, FileLoggerService
│   │   └── Utilities/               # UsbHierarchyCatalog (52 папки программ + HOW_TO_ADD_APPS.txt), AppVersionInfo,
│   │                                # AtomicFileWriter, ByteSizeFormatter, CategoryCatalog, IdGenerator
│   └── LumaToolKit/             # net10.0-windows — чистое WPF-приложение (AssemblyName=Luma-ToolKit)
│       ├── Assets/                  # luma.ico (7 размеров), luma-256.png
│       ├── Converters/              # ValueConverters (+ EqualsToBool / EqualsToVisibility)
│       ├── Defaults/                # apps.json (54 записи), profiles.json, sources.json (54 источника HTTPS), README.txt
│       ├── Native/                  # WindowDwmHelper, TrayIconManager, DeviceChangeListener (WM_DEVICECHANGE)
│       ├── Services/                # IDialogService, DialogService, IIconExtractorService, IconExtractorService
│       ├── Themes/                  # Colors.xaml, Icons.xaml, Controls.xaml, ScrollBar.xaml
│       ├── ViewModels/              # MainViewModel (+ partial MainViewModel.DrivesAndOnline.cs), AppSection,
│       │                            # AppCardViewModel, InstallQueueItemViewModel, SourceItemViewModel,
│       │                            # SourceEditorViewModel, AppEditorViewModel, ScanProgramsViewModel,
│       │                            # SettingsViewModel, UsbInfoViewModel, LogsViewModel
│       └── Views/
│           ├── MainWindow.xaml(.cs) # Тёмная оболочка, сайдбар (6 групп), живой переключатель профилей
│           ├── Pages/               # модульных UserControl-страниц (каталог, скрипты, WindowsTweaker, онлайн-поиск и др.)
│           └── Dialogs/             # AddAppsGuide, AppEditor, SourceEditor, ScanPrograms, Settings,
│                                    # UsbInfo, Logs, Confirm, Message
├── tests/LumaToolKit.Tests/     # net10.0 xUnit (безопасность, HTTPS/редиректы, ZIP, конфиги, очередь, USB)
├── docs/                            # ARCHITECTURE.md, ADD_CUSTOM_APPS.md
├── usb-template/                    # Эталонная структура USB (52 папки программ + HOW_TO_ADD_APPS.txt + Defaults/)
├── scripts/                         # publish.ps1, publish.bat, init-usb-structure.ps1
└── .github/workflows/build.yml      # windows-latest CI/CD (тесты, single-file publish, ZIP + SHA256SUMS.txt)
```

---

## 2. Ключевые архитектурные решения

### 2.1 Портативность, относительные пути и внешнее хранилище (`PortablePathService`)
- Корень приложения определяется через `Environment.ProcessPath` (корректно работает в `.NET 10` single-file self-contained).
- Все пути в `apps.json` хранятся **относительно `Luma-ToolKit.exe`** (например, `../Programs/Communication/Telegram/Portable/Telegram.exe`) с прямыми слэшами `/`.
- Поддерживается сессионное переключение корня хранилища (`SetExternalStorageRoot(string?)` / `ActiveStorageRoot`): если пользователь подключает найденную `C:\Programs`, пути `../Programs`, `../Runtimes`, `../Drivers`, `../Scripts` прозрачно проецируются на `C:\`, тогда как конфиги и `Data/` остаются рядом с `Luma-ToolKit.exe`, а `ToPortablePath(...)` по-прежнему сохраняет 100% относительные пути.
- Поддерживаются настраиваемые относительные переопределения папок в `Data/Settings.json` (`folderPaths: programs, runtimes, vcRuntimesSubfolder, drivers, scripts`) с защитой от path traversal (`..` и абсолютных путей).
- При смене буквы диска USB, временном отключении (`WM_DEVICECHANGE`) или переносе на другой ПК ничего не ломается; запись ведётся через `AtomicFileWriter` (совместим с `exFAT`).

### 2.2 Автопроверка дисков и онлайн-поиск (`ProgramsStructureService` & `OnlineAppSearchService`)
- `UsbHierarchyCatalog` хранит 34 физические категории и 127 папок приложений в каноническом `Programs/<Category>/<App>/<Installer|Portable|Package>/` (103 Installer, 30 Portable, 0 Package; OCCT остаётся напрямую в своей папке приложения). Папки `Programs/Utilities`, `Programs/Network/Telegram` и `Programs/Browsers/Tor/Portable` не создаются. Справка `HOW_TO_ADD_APPS.txt` генерируется этой же службой.
- `SecurityGatePolicy` + `UnsignedFileApprovalStore` обеспечивают единую обязательную проверку SHA-256 и Windows Authenticode (`WinVerifyTrust`) на всех путях: загрузка (`DownloadService` — строго HTTPS, ручная валидация каждого редиректа без понижения `HTTPS → HTTP`), пакетная докачка (`MissingAppsDownloadService`), очередь установки (`InstallationQueueService` с `Interlocked.CompareExchange`) и асинхронный прямой запуск из UI (`MainViewModel`). Если для источника задан издатель, подписант сверяется по полным нормализованным CN/O/OU-составляющим сертификата; несовпадение или невозможность сверки блокирует запуск/установку. Статус отзыва проверяется по всей цепочке с использованием кэша и сетевых CRL/OCSP; неизвестный статус, в том числе при отсутствии сети и подходящего кэша, не считается доверенным и блокирует запуск. Неподписанные файлы без заданного издателя подтверждаются **строго по одному файлу** на сессию с привязкой к `(путь, SHA-256)`.
- `ProgramsStructureService` (с внедряемым `IDriveEnumerator`) умеет проверять готовые логические диски и создавать недостающую структуру только при явном вызове write-операций. В приложении аудит при запуске отключён, кнопка «Проверить диски» работает без записи; ремонт существующей `Programs` и создание структуры/`HOW_TO_ADD_APPS.txt` выполняются только отдельными командами пользователя. Существующие файлы не перезаписываются. Это не меняет `DriveMonitorService`, обработку `WM_DEVICECHANGE`, периодический опрос статуса и уведомления о подключении/отключении накопителя.
- `OnlineAppSearchService` без сторонних библиотек обращается только к проверенным официальным источникам: прямым URL из `sources.json`, GitHub Releases API (извлекая `digest: sha256:...`), и манифестам `microsoft/winget-pkgs` (фильтрация strictly numeric версионных каталогов + натуральная сортировка версий + чистый C# YAML-парсер `ParseWingetInstallerYaml`).
- `DownloadService` поддерживает перенос файлов между разными томами (`File.Copy` + `File.Delete` fallback при `IOException`) и безопасную распаковку ZIP (`ExtractZipSafely`) с защитой от **ZipSlip** и автоматическим снятием единственной корневой папки-обёртки.
- Реестр Windows и `%AppData%` **не используются**.

### 2.2 Схема `apps.json` v2 и безопасная миграция (`AppsConfigService`)
- `schemaVersion: 2`, стабильный `id` (slug), `profiles` (`["Basic","Advanced"]`, `["Basic"]`, `["Advanced"]`), `programType` (`Portable`, `Installer`, `Package`, `System`), `path`, `mainExecutable`, `additionalExecutables`, `arguments`, `silentArguments`, `supportsSilentInstall`, `workingDirectory`, `runAsAdmin`, `sourceId`, `architecture`, `sha256`, `state`, `isBrowser`, `isRuntime`, `isRecommended`, `installedDetectPaths`.
- При обнаружении `apps.json` формата **v1.0.0** (без `schemaVersion` или `< 2`):
  1. Создаётся неизменяемая копия `Data/Backups/apps.v1-backup-YYYYMMDD-HHmmss.json`.
  2. Все пользовательские записи сохраняются без потерь; записи без `profiles` получают `["Basic", "Advanced"]`.
  3. Генерируются стабильные уникальные `id`, `path` и `mainExecutable` нормализуются.
  4. Повреждённый JSON также копируется в `Data/Backups/apps.corrupted-*.bak` без падения приложения.

### 2.3 Профили (`Basic` / `Advanced`) и единый `Shared`
- Физически программы хранятся в **одном общем каталоге** `Programs/<Category>/<App>/<Type>/` (без папок профилей). Профили — логические теги в `apps.json` (`profiles`: `["Basic"]`, `["Advanced"]`, оба, или пользовательские). Старые пути с `Shared/Basic/Advanced` поддерживаются для совместимости.
- `LauncherSettings.ProfileStates` хранит **раздельное состояние** для `Basic` и `Advanced`: выбранную категорию, режим отображения (`Cards`/`List`), сортировку, отмеченные браузеры, выбранные программы для установки, флаг Visual C++ Runtimes и браузер для поисковых систем.

### 2.4 Четыре типа программ и статусы (`AppAvailabilityService`)
- **`Portable`**: запуск с USB с собственным `WorkingDirectory` (без копирования на системный диск).
- **`Installer`**: установка на ПК через очередь или одиночно с фиксацией кода возврата и истории.
- **`Package`**: папка с комплектом DLL/конфигов сохраняется целиком; поддерживается ручной выбор главного EXE из нескольких кандидатов.
- **`System`**: пассивное обнаружение встроенного ПО Windows (например, `Microsoft Edge`).
- Статус **`UpdateAvailable`** («Требуется обновление») выставляется **только** если и локальный установщик на USB, и установленный EXE в Windows имеют корректно читаемую PE-версию `FileVersionInfo` и версия установщика строго выше.

### 2.5 Очередь установки и коды возврата (`InstallationQueueService`)
- Абстракция `IProcessRunner` (`SystemProcessRunner` в runtime, mock в xUnit).
- Используются **только проверенные документированные** тихие ключи:
  - Firefox: `/S`
  - Visual Studio Code: `/VERYSILENT /NORESTART /MERGETASKS=!runcode`
  - WinRAR: `/S`
  - qBittorrent: `/S`
  - `.msi`: через `msiexec.exe /i`
  - Остальные: `silentArguments: ""`, `supportsSilentInstall: false` (интерактивный режим).
- Контракт кодов возврата (никогда не подменяем факт запуска успешной установкой):
  - `0` → `Succeeded`
  - `3010` / `1641` → `SucceededRebootRequired`
  - `1602` / `1223` → `CancelledByUser`
  - `null` (делегированный процесс) → `LaunchedUnverified`
  - иной ненулевой код → `Failed`
- `RequestStopAfterCurrent()` останавливает запуск **последующих** элементов очереди и **никогда не завершает принудительно** уже работающий установщик.
- История сохраняется в `Data/Logs/install-history.json`.

### 2.6 Visual C++ Runtimes (`VcRuntimesService`)
- Показывает `install_all.bat` только для чтения. Для запуска используется только полный исходный комплект **Jul 2025** из [архива TechPowerUp](https://www.techpowerup.com/download/visual-c-redistributable-runtime-package-all-in-one/). Он распаковывается в `Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025`. Изменённые, отсутствующие или посторонние файлы блокируют запуск.
- Контрольные суммы BAT и каждого из 12 установщиков зашиты в лаунчер и получены из архива, сверенного с SHA-256 издателя (`5156B13E06D2CF7E5C43B2C50C36F7334E0FD3A217519725D12DB130A9D8A6AE`). Ни просмотр BAT, ни файл контрольных сумм на USB не заменяют эту проверку.
- Из страницы Runtimes и из очереди запускает только заново проверенную временную локальную копию, используя её каталог как рабочий. Поддерживает опциональный UAC, потоковый вывод stdout/stderr и отдельный лог + запись в `install-history.json`.

### 2.7 Проверка файлов и источники (`FileVerificationService`, `DownloadService`)
- `sources.json` содержит только проверенные официальные HTTPS-сайты (`directDownloadUrl` пуст, если нет стабильной прямой ссылки). Альтернативные источники (SoftPortal) выключены по умолчанию (`allowAlternativeSources: false`).
- Перед загрузкой выполняется `HEAD`-зонд (хост, имя файла, размер), требуется явное подтверждение пользователя. Загруженные EXE никогда не запускаются автоматически.
- Проверка цифровой подписи на Windows выполняется через `wintrust.dll` (`WinVerifyTrust`) с проверкой отзыва сертификатов по всей цепочке. Windows может использовать кэш или обращаться к CRL/OCSP; если статус отзыва определить нельзя, он сохраняется как `RevocationStatusUnknown` и автоматически запуск не разрешается. Эталонный издатель сравнивается с полными значениями CN/O/OU, а не поиском подстроки.

### 2.8 Пассивный сканер (`ProgramScannerService`)
- Рекурсивно обходит только канонические `Programs/<Category>/<App>/<Installer|Portable|Package>/...`, группируя вложенные EXE по каталогу приложения; старые профильные уровни не сканируются.
- Никогда не принимает `Shared`/`Basic`/`Advanced` за категорию — извлекает категорию из следующего сегмента пути.
- Группирует несколько EXE внутри одной папки `Package/` в одного кандидата с выбором главного EXE.
- Исключает дубликаты, деинсталляторы (`unins*.exe`, `uninstall*.exe`), crash-репортеры, `cache`/`temp`/update-утилиты.
