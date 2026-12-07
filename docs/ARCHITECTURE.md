# Архитектура HASBERD TOOLKIT — Portable Launcher

## 1. Выбор UI-фреймворка

Для реализации выбран **WPF (.NET 10, `net10.0-windows`)** без сторонних NuGet-пакетов:

| Критерий | WPF | Windows Forms |
|---|---|---|
| Современный тёмный интерфейс | Векторная графика, `WindowChrome`, градиенты, скругления, кастомные `ControlTemplate` | Требует ручной GDI+ перерисовки |
| Высокий DPI (100%–250%) | Нативное Per-Monitor V2 масштабирование без размытия | Требует сложной подгонки шрифтов |
| Производительность на слабых ПК | Аппаратное ускорение DirectX | Программный рендеринг |
| Разделение логики и UI | Чистый MVVM (`ObservableObject`, `RelayCommand`) | Смешение в code-behind |
| Внешние зависимости | **0 NuGet-пакетов** в исполняемом проекте | — |

Отказ от подключения `UseWindowsForms` дополнительно исключает конфликты имён типов в .NET 10 (`ContextMenu`, `Application`, `MessageBox`) и уменьшает размер итогового single-file `HASBERD.exe`.

---

## 2. Слоистая архитектура

Решение разделено на три проекта:

```text
HasberdToolkit.sln
├── src/HasberdLauncher.Core      (net10.0)         — переносимая бизнес-логика без WPF
├── src/HasberdLauncher           (net10.0-windows) — WPF-оболочка, MVVM, Win32 interop, ресурсы
└── tests/HasberdLauncher.Tests   (net10.0)         — модульные тесты xUnit для Core
```

### 2.1. `HasberdLauncher.Core`

- **Models/** — чистые DTO и записи:
  - `AppCategory`, `CategoryDefinition` — 9 элементов боковой панели (8 назначаемых категорий + `All`).
  - `AppEntry`, `AppsConfig` — строгая схема `apps.json` (`name`, `description`, `category`, `path`, `arguments`, `runAsAdmin`).
  - `LauncherSettings`, `CatalogViewMode` — схема `Data/Settings.json` с методом `Normalize()` для ограничения диапазонов.
  - `DriveStatusInfo`, `IsoImageInfo`, `UsbFolderStatus` — снимок состояния накопителя, ISO-образов Ventoy и дерева папок.
  - `LaunchResult` (`LaunchStatus`), `ConfigLoadResult`, `LogEntry` (`LogLevel`), `DiscoveredExecutable`.
- **Services/** — интерфейсы и реализации с внедрением зависимостей через конструктор:
  - `PortablePathService` — вычисление всех путей от `Path.GetDirectoryName(Environment.ProcessPath)` (fallback: `AppContext.BaseDirectory`). Корректно работает при `PublishSingleFile=true` и при любой букве диска Windows.
  - `AppsConfigService` — чтение/запись `apps.json` (`UnsafeRelaxedJsonEscaping` для читаемой кириллицы, поддержка комментариев и завершающих запятых при ручном редактировании). При повреждении JSON создаётся резервная копия `apps.json.corrupted-<timestamp>.bak`, приложение не падает.
  - `SettingsService` — чтение/запись `Data/Settings.json`. Реестр Windows и `%APPDATA%` не используются.
  - `FileLoggerService` — потокобезопасное (`System.Threading.Lock`) ведение ежедневных журналов `Data/Logs/launcher-YYYY-MM-DD.log` с буфером в памяти (на случай отключённой/защищённой от записи флешки), парсингом строк и автоочисткой по `logRetentionDays`.
  - `DriveMonitorService` — проверка доступности тома, свободного/занятого места, файловой системы (`exFAT`/`NTFS`/`FAT32`), поиск `*.iso` в корне флешки и создание недостающих подкаталогов `Programs/*` и `Drivers/*`.
  - `ProgramLauncherService` — безопасный запуск через `ProcessStartInfo` (`UseShellExecute = true`, `WorkingDirectory = каталог EXE`, `Verb = "runas"` только при `runAsAdmin == true` или явном выборе пункта меню). Обрабатывает коды Win32 (`1223` — отмена UAC, `2/3` — файл не найден, `5/740` — доступ/права, `193` — повреждённый EXE).
  - `ProgramScannerService` — **ручное** пассивное сканирование `../Programs/` для поиска ещё не добавленных `.exe` (пропускает `uninstall`/`updater`/`cache`). Ни один файл не запускается.
- **Utilities/** — `AtomicFileWriter` (запись в `.tmp` с `FileOptions.WriteThrough` + `Flush(true)` + `File.Move(..., overwrite: true)` для защиты от обрыва питания и особенностей `exFAT`), `ByteSizeFormatter`, `CategoryCatalog`.

### 2.2. `HasberdLauncher` (WPF + Win32)

- **Native/**:
  - `NativeMethods` — строго типизированные x64-совместимые P/Invoke-объявления (`shell32.dll`, `user32.dll`, `dwmapi.dll`).
  - `TrayIconManager` — системный трей через `Shell_NotifyIconW` + нативное контекстное меню `TrackPopupMenuEx(TPM_RETURNCMD)` + перерегистрация иконки при перезапуске `explorer.exe` (`TaskbarCreated`).
  - `WindowDwmHelper` — тёмная рамка (`DWMWA_USE_IMMERSIVE_DARK_MODE`), скруглённые углы Windows 11 (`DWMWA_WINDOW_CORNER_PREFERENCE`), безопасный отказ на Windows 10.
  - `SingleInstanceGuard` — именованный `Mutex` с SHA-256 хэшем пути `BaseDirectory`: повторный запуск `HASBERD.exe` с той же флешки разворачивает окно (в том числе из трея), но не мешает запуску с другой флешки.
- **Services/**:
  - `IconExtractorService` — асинхронное извлечение оригинальных иконок EXE (48×48 / 32×32) через `PrivateExtractIconsW` с fallback на `SHGetFileInfoW`, ограничением параллельного I/O (`SemaphoreSlim(4)`), кэшированием замороженных (`Freeze()`) `BitmapSource` и обязательным освобождением `DestroyIcon`.
  - `DialogService` — открытие кастомных тёмных WPF-диалогов (`AppEditorDialog`, `SettingsDialog`, `LogsDialog`, `UsbInfoDialog`, `ScanProgramsDialog`, `ConfirmDialog`, `MessageDialog`) и системного `Microsoft.Win32.OpenFileDialog`.
- **ViewModels/** — `MainViewModel`, `AppCardViewModel`, `CategoryItemViewModel`, `AppEditorViewModel`, `SettingsViewModel`, `LogsViewModel`, `UsbInfoViewModel`, `ScanProgramsViewModel`.
- **Themes/** — `Colors.xaml`, `Icons.xaml` (векторные `StreamGeometry` без зависимости от шрифтов Win11), `ScrollBar.xaml`, `Controls.xaml`.

---

## 3. Жизненный цикл и надёжность

1. **Определение базовой директории в Single-File**: используется `Environment.ProcessPath`, а `IncludeAllContentForSelfExtract` оставлен отключённым (`false`), поэтому `PortableLauncher/` всегда определяется на реальном USB-диске, а не во временной папке распаковки нативных библиотек WPF.
2. **Смена мониторов и разрешения**: при запуске сохранённые `WindowLeft`/`WindowTop` проверяются на попадание в `SystemParameters.VirtualScreen*`; при переносе флешки с двухмониторного ПК на ноутбук окно автоматически центрируется на экране.
3. **Горячее подключение/извлечение USB**: `MainWindow` перехватывает `WM_DEVICECHANGE` (`DBT_DEVICEARRIVAL`, `DBT_DEVICEREMOVECOMPLETE`, `DBT_DEVNODES_CHANGED`) с дебаунсом 550 мс и дополнительно опрашивает диск по таймеру (`usbRefreshIntervalSeconds`).
4. **Режим «только чтение»**: при защите флешки от записи сбои сохранения не приводят к падению — ошибка фиксируется в буфере журнала и показывается пользователю.
5. **Глобальный перехват исключений**: `DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` записывают детали в `Data/Logs/`.

---

## 4. Модель безопасности

- Манифест `app.manifest` задаёт `level="asInvoker"` — лаунчер запускается с обычными правами пользователя.
- Нет `autorun.inf`, планировщика задач, автозапуска, сетевых клиентов (`HttpClient` не используется).
- Повышение привилегий (`runAsAdmin`) всегда по умолчанию `false`.
- Удаление программы в интерфейсе удаляет только объект из `apps.json`; файлы на USB не модифицируются и не удаляются.
