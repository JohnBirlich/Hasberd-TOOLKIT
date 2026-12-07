<div align="center">

<img src="src/HasberdLauncher/Assets/hasberd-256.png" alt="HASBERD TOOLKIT Logo" width="112" height="112" />

# HASBERD TOOLKIT — Portable Launcher

**Современный портативный лаунчер программ для загрузочной USB-флешки Ventoy (Windows 10 / 11 x64)**

[![Build & Publish](https://github.com/JohnBirlich/Hasberd-TOOLKIT/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/JohnBirlich/Hasberd-TOOLKIT/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/JohnBirlich/Hasberd-TOOLKIT?color=7C3AED&label=Release)](https://github.com/JohnBirlich/Hasberd-TOOLKIT/releases/latest)
[![.NET 10](https://img.shields.io/badge/.NET-10%20WPF-3B82F6?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-06B6D4?logo=windows&logoColor=white)](#4-сборка-из-исходного-кода)
[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-10B981.svg)](LICENSE)

*Полностью автономный • Self-contained Single File (`HASBERD.exe`) • 0 внешних NuGet-зависимостей • Без реестра и `AppData` • Поддержка `exFAT`*

</div>

---

## Содержание

- [О проекте](#о-проекте)
- [Основные возможности](#основные-возможности)
- [Быстрый старт (готовый релиз)](#быстрый-старт-готовый-релиз)
- [1. Структура проекта](#1-структура-проекта)
- [2. Конфигурация `apps.json` и `Settings.json`](#2-конфигурация-appsjson-и-settingsjson)
- [3. Добавление новых программ](#3-добавление-новых-программ)
- [4. Сборка из исходного кода](#4-сборка-из-исходного-кода)
- [5. Публикация `HASBERD.exe` (Self-contained Single File)](#5-публикация-hasberdexe-self-contained-single-file)
- [6. Размещение на USB-флешке Ventoy (16 ГБ)](#6-размещение-на-usb-флешке-ventoy-16-гб)
- [7. Горячие клавиши](#7-горячие-клавиши)
- [8. Безопасность и ограничения](#8-безопасность-и-ограничения)
- [9. Решение частых проблем](#9-решение-частых-проблем)
- [Лицензия](#лицензия)

---

## О проекте

**HASBERD TOOLKIT — Portable Launcher** предназначен для использования на загрузочной USB-флешке **Ventoy** объёмом **16 ГБ** (файловая система **exFAT**), на которой хранятся образы `Windows10.iso`, `Windows11.iso`, портативные программы, системные утилиты и драйверы.

Приложение позволяет удобно искать, категоризировать и запускать Portable-программы **напрямую с USB-накопителя без установки в Windows**, не требует установленного .NET Runtime и корректно работает при любой букве диска (`D:`, `E:`, `F:`, `G:`…).

---

## Основные возможности

| Раздел | Реализация |
|---|---|
| **Интерфейс** | Современная тёмная WPF-оболочка (`WindowChrome`, Win11 скругления DWM, векторные `StreamGeometry`-иконки, кастомные скроллбары и тёмные диалоги) без стандартного вида Windows Forms |
| **Цветовая схема** | Графитовый фон (`#0A0C12` / `#0D1017`), тёмно-серые карточки (`#161B28`), фиолетовый акцент (`#7C3AED` / `#8B5CF6`), дополнительные акценты синий (`#3B82F6`) и бирюзовый (`#06B6D4`) |
| **Навигация** | 9 разделов с живыми счётчиками: *Все программы, Браузеры, Системные утилиты, Диагностика, Мультимедиа, Разработка, Сеть, Архиваторы, Другое* |
| **Управление каталогом** | Добавление через выбор EXE, редактирование названия/описания/категории/пути/аргументов/прав администратора, удаление из каталога **без удаления файла с USB** |
| **Поиск и режимы вида** | Мгновенный поиск (`Ctrl+F`), фильтрация по категориям и отсутствующим файлам, сортировка `А → Я` / `Я → А`, режимы **Карточки** и **Список** |
| **Иконки EXE** | Асинхронное извлечение оригинальных иконок встроенными средствами Windows (`PrivateExtractIconsW` / `SHGetFileInfoW`) с кэшированием и освобождением `HICON` |
| **Портативность** | Все пути относительные от реального `HASBERD.exe` (`Environment.ProcessPath`); реестр Windows и `%APPDATA%` не используются |
| **Мониторинг USB / Ventoy** | Статус диска, ФС (`exFAT`), индикатор свободного места (`< 15%` жёлтый, `< 5%` красный), реакция на `WM_DEVICECHANGE`, окно диагностики Ventoy (ISO-образы + дерево папок) |
| **Системный трей** | Нативный `Shell_NotifyIconW` (без WinForms), контекстное меню, опциональное сворачивание при минимизации / закрытии / запуске, восстановление при повторном запуске `HASBERD.exe` |
| **Надёжность и логи** | Атомарная запись JSON (`WriteThrough` + `File.Move`) для защиты от сбоев на `exFAT`, автобэкап повреждённого `apps.json`, встроенный просмотрщик логов `Data/Logs/launcher-YYYY-MM-DD.log` |

---

## Быстрый старт (готовый релиз)

1. Откройте страницу [**Releases**](https://github.com/JohnBirlich/Hasberd-TOOLKIT/releases/latest) и скачайте архив `HASBERD-TOOLKIT-v*-win-x64-portable.zip` (при желании проверьте контрольную сумму по `SHA256SUMS.txt`).
2. Распакуйте папку `PortableLauncher` в корень USB-флешки Ventoy.
3. Запустите `PortableLauncher\HASBERD.exe` (установка .NET Runtime **не требуется**).
4. Нажмите на индикатор USB в верхней панели → **«Создать недостающие папки»**, чтобы автоматически создать подкаталоги `Programs/` и `Drivers/`.
5. Скопируйте свои Portable-программы в `Programs/<Категория>/` и добавьте их в каталог через **«Добавить программу»** или **«Сканировать Programs»**.

---

## 1. Структура проекта

```text
Hasberd-TOOLKIT/
├── .github/workflows/build.yml        # CI-сборка, тесты, упаковка ZIP и публикация релизов (windows-latest)
├── HasberdToolkit.sln                 # Решение Visual Studio / dotnet CLI
├── LICENSE                            # GNU GPL v3.0
├── README.md                          # Документация проекта
├── docs/
│   └── ARCHITECTURE.md                # Подробная архитектура и технические решения
├── scripts/
│   ├── publish.ps1                    # Тесты + публикация single-file + сборка dist/PortableLauncher/
│   ├── publish.bat                    # Запуск publish.ps1 двойным кликом в Windows
│   └── init-usb-structure.ps1         # Безопасное создание папок на USB-флешке Ventoy
├── usb-template/                      # Эталонная структура USB-флешки
│   ├── PortableLauncher/
│   │   ├── apps.json                  # Пример конфигурации каталога (12 утилит)
│   │   ├── README.txt                 # Краткая памятка для размещения на флешке
│   │   └── Data/
│   │       ├── Settings.json          # Настройки интерфейса по умолчанию
│   │       └── Logs/
│   ├── Programs/                      # Browsers, Utilities, Diagnostics, Multimedia, Development, Network, Archives, Other
│   └── Drivers/                       # WiFi, Bluetooth, Chipset, Other
├── src/
│   ├── HasberdLauncher.Core/          # Переносимое ядро (net10.0)
│   │   ├── Models/                    # AppCategory, AppEntry, AppsConfig, LauncherSettings, DriveStatusInfo,
│   │   │                              # DiscoveredExecutable, LaunchResult, ConfigLoadResult, LogEntry
│   │   ├── Services/                  # PortablePathService, AppsConfigService, SettingsService, FileLoggerService,
│   │   │                              # DriveMonitorService, ProgramLauncherService, ProgramScannerService
│   │   └── Utilities/                 # AtomicFileWriter, ByteSizeFormatter, CategoryCatalog
│   └── HasberdLauncher/               # WPF-приложение (net10.0-windows, AssemblyName=HASBERD)
│       ├── app.manifest               # asInvoker, PerMonitorV2 DPI, совместимость Win10/11
│       ├── App.xaml / App.xaml.cs     # Точка входа, DI, SingleInstanceGuard, глобальный перехват ошибок
│       ├── Assets/
│       │   ├── hasberd.ico            # Многоразмерная иконка приложения (16–256 px)
│       │   └── hasberd-256.png        # Логотип интерфейса
│       ├── Defaults/                  # apps.json и README.txt, копируемые рядом с HASBERD.exe
│       ├── Native/                    # NativeMethods, TrayIconManager, WindowDwmHelper, SingleInstanceGuard
│       ├── Services/                  # IconExtractorService, DialogService
│       ├── Converters/                # WPF ValueConverters
│       ├── Themes/                    # Colors.xaml, Icons.xaml, ScrollBar.xaml, Controls.xaml
│       ├── ViewModels/                # MainViewModel, AppCardViewModel, диалоговые ViewModel
│       └── Views/
│           ├── MainWindow.xaml(.cs)   # Главное окно (Header, Sidebar, Catalog, Footer, Toast)
│           └── Dialogs/               # AppEditor, Settings, Logs, UsbInfo, ScanPrograms, Confirm, Message
└── tests/
    └── HasberdLauncher.Tests/         # Модульные тесты xUnit для HasberdLauncher.Core
```

Подробнее об архитектуре — в [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

---

## 2. Конфигурация `apps.json` и `Settings.json`

### `PortableLauncher/apps.json`

```json
{
  "applications": [
    {
      "name": "7-Zip",
      "description": "Архиватор с поддержкой 7z, ZIP, RAR, TAR и ISO",
      "category": "Archives",
      "path": "../Programs/Archives/7-Zip/7zFM.exe",
      "arguments": "",
      "runAsAdmin": false
    },
    {
      "name": "CPU-Z",
      "description": "Диагностика процессора, материнской платы и памяти",
      "category": "Diagnostics",
      "path": "../Programs/Diagnostics/CPU-Z/cpuz_x64.exe",
      "arguments": "",
      "runAsAdmin": false
    }
  ]
}
```

Полный шаблон на 12 популярных утилит: [`usb-template/PortableLauncher/apps.json`](usb-template/PortableLauncher/apps.json).

**Допустимые ключи `category`:**

| Ключ | Название в интерфейсе | Папка в `Programs/` |
|---|---|---|
| `Browsers` | Браузеры | `../Programs/Browsers/` |
| `Utilities` | Системные утилиты | `../Programs/Utilities/` |
| `Diagnostics` | Диагностика | `../Programs/Diagnostics/` |
| `Multimedia` | Мультимедиа | `../Programs/Multimedia/` |
| `Development` | Разработка | `../Programs/Development/` |
| `Network` | Сеть | `../Programs/Network/` |
| `Archives` | Архиваторы | `../Programs/Archives/` |
| `Other` | Другое | `../Programs/Other/` |

> Отсутствующие EXE-файлы не вызывают сбоя приложения — карточка аккуратно отмечается статусом **«Файл не найден»**.

### `PortableLauncher/Data/Settings.json`

| Параметр | По умолчанию | Описание |
|---|---|---|
| `selectedCategory` | `"All"` | Последняя выбранная категория |
| `sortAscending` | `true` | Порядок сортировки (`А → Я` / `Я → А`) |
| `viewMode` | `"Cards"` | Режим отображения: `"Cards"` или `"List"` |
| `showMissingApplications` | `true` | Показывать ли карточки с отсутствующими EXE |
| `minimizeToTrayOnMinimize` | `false` | Сворачивать в трей вместо панели задач |
| `minimizeToTrayOnClose` | `false` | Сворачивать в трей при закрытии окна |
| `minimizeToTrayOnLaunch` | `false` | Сворачивать в трей после запуска программы |
| `showTrayNotifications` | `true` | Подсказка Windows при первом сворачивании в трей |
| `confirmBeforeDelete` | `true` | Запрашивать подтверждение удаления из каталога |
| `usbRefreshIntervalSeconds` | `10` | Интервал опроса USB-диска (3–120 сек.) |
| `logRetentionDays` | `14` | Срок хранения ежедневных логов (1–90 дней) |
| `windowWidth` / `windowHeight` | `1240` / `780` | Размеры окна (проверяются по `VirtualScreen`) |
| `windowLeft` / `windowTop` | `null` | Позиция окна (при смене монитора автоцентрирование) |
| `windowMaximized` | `false` | Развёрнутое состояние окна |

---

## 3. Добавление новых программ

### Способ 1 — Через интерфейс (рекомендуемый)
1. Распакуйте портативную программу в подпапку на флешке, например `USB:\Programs\Archives\7-Zip\`.
2. Запустите `HASBERD.exe` и нажмите **«Добавить программу»** (`Ctrl + N`).
3. Нажмите **«Обзор...»** и выберите главный `.exe` файл.
4. Лаунчер автоматически преобразует путь в относительный (`../Programs/...`), определит категорию по папке, подставит название/описание из метаданных PE и покажет оригинальную иконку.
5. При необходимости укажите **аргументы командной строки** или включите **«Запускать от имени администратора»** (по умолчанию отключено).
6. Нажмите **«Добавить в каталог»** — `apps.json` сохранится автоматически.

### Способ 2 — Пассивное сканирование `Programs`
1. Скопируйте несколько портативных программ в `Programs/<Категория>/`.
2. В левой панели нажмите **«Сканировать Programs»**.
3. Лаунчер найдёт незарегистрированные `.exe` (**без запуска файлов**), пропустив деинсталляторы и временные папки (`uninstall`, `updater`, `cache`, `AppData`).
4. Отметьте нужные программы, при желании отредактируйте названия/категории и нажмите **«Добавить выбранные»**.

### Способ 3 — Вручную через `apps.json`
Откройте `PortableLauncher/apps.json` в текстовом редакторе (UTF-8), добавьте запись в массив `"applications"` с относительным путём от папки `PortableLauncher`, сохраните и нажмите `F5` в лаунчере.

> **Важно:** Portable-программы не включаются в сборку `HASBERD.exe`. При запуске в качестве `Working Directory` всегда используется собственная папка программы; файлы не копируются на системный диск и не изменяются.

---

## 4. Сборка из исходного кода

### Требования
- **Windows 10 / Windows 11 (x64)** (для компиляции WPF XAML требуется Windows Desktop SDK)
- **[.NET 10 SDK (x64)](https://dotnet.microsoft.com/download/dotnet/10.0)** — актуальный релиз ветки `10.0.x`
- Опционально: Visual Studio 2022/2026 (*«.NET desktop development»*) или JetBrains Rider

```powershell
# Проверка версии .NET SDK
dotnet --version

# Восстановление зависимостей
dotnet restore HasberdToolkit.sln

# Прогон модульных тестов ядра (HasberdLauncher.Tests)
dotnet test tests/HasberdLauncher.Tests/HasberdLauncher.Tests.csproj -c Release

# Сборка и запуск в режиме разработки
dotnet build HasberdToolkit.sln -c Release
dotnet run --project src/HasberdLauncher/HasberdLauncher.csproj
```

---

## 5. Публикация `HASBERD.exe` (Self-contained Single File)

**PowerShell:**
```powershell
dotnet publish src/HasberdLauncher/HasberdLauncher.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none `
  -p:DebugSymbols=false `
  -o dist/PortableLauncher
```

**CMD (одной строкой):**
```bat
dotnet publish src\HasberdLauncher\HasberdLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o dist\PortableLauncher
```

**Или готовым скриптом** (запускает тесты, публикует `HASBERD.exe` и собирает `dist\PortableLauncher\` с `apps.json`, `README.txt`, `Data\Settings.json` и `Data\Logs\`):
```powershell
.\scripts\publish.ps1
```

- `--self-contained true -r win-x64` — включает .NET 10 и WPF Runtime; установка .NET на ПК пользователя не требуется.
- `PublishSingleFile=true` + `IncludeNativeLibrariesForSelfExtract=true` — единый исполняемый файл `HASBERD.exe`.
- `EnableCompressionInSingleFile=true` — сжатие бандла (размер около **65–85 МБ**, менее 0,6% от флешки 16 ГБ).
- `PublishTrimmed` намеренно отключён (не поддерживается в WPF).
- `IncludeAllContentForSelfExtract` оставлен `false`, чтобы пути всегда определялись рядом с `HASBERD.exe` на флешке.

---

## 6. Размещение на USB-флешке Ventoy (16 ГБ)

1. Установите официальный **Ventoy** на USB-накопитель 16 ГБ и убедитесь, что раздел данных отформатирован в **exFAT**.
2. Скопируйте образы `Windows10.iso` и `Windows11.iso` в корень флешки.
3. Создайте структуру папок (замените `E` на букву вашей флешки; существующие файлы не перезаписываются):
   ```powershell
   .\scripts\init-usb-structure.ps1 -DriveLetter E -CopyCompiledLauncher
   ```
4. Итоговая структура USB:
   ```text
   E:\
   ├── Windows10.iso
   ├── Windows11.iso
   ├── PortableLauncher\
   │   ├── HASBERD.exe
   │   ├── apps.json
   │   ├── Data\
   │   │   ├── Settings.json
   │   │   └── Logs\
   │   └── README.txt
   ├── Programs\
   │   ├── Browsers\
   │   ├── Utilities\
   │   ├── Diagnostics\
   │   ├── Multimedia\
   │   ├── Development\
   │   ├── Network\
   │   ├── Archives\
   │   └── Other\
   └── Drivers\
       ├── WiFi\
       ├── Bluetooth\
       ├── Chipset\
       └── Other\
   ```
   > **Совет для Ventoy:** создайте пустой файл `.ventoyignore` внутри `Programs\` и `Drivers\`, чтобы Ventoy не сканировал тысячи файлов при загрузке в BIOS/UEFI и открывал меню мгновенно.
5. Запустите `PortableLauncher\HASBERD.exe` на любом ПК с Windows 10/11 x64.

---

## 7. Горячие клавиши

| Комбинация | Действие |
|---|---|
| `Ctrl + F` | Фокус на строку поиска |
| `F5` | Обновить список программ, иконки и статус USB |
| `Ctrl + N` | Добавить новую программу |
| `Ctrl + L` | Открыть журнал событий и ошибок |
| `Ctrl + ,` | Открыть настройки |
| `Esc` | Очистить поиск / закрыть диалоговое окно |
| Двойной клик по карточке | Запустить программу |
| ПКМ по карточке | Контекстное меню (вкл. запуск от администратора, открыть папку, копировать путь) |

---

## 8. Безопасность и ограничения

- Нет `autorun.inf` и автоматического запуска при подключении USB.
- Программы запускаются исключительно по явному действию пользователя.
- Приложение полностью автономно — сетевые запросы отсутствуют (`HttpClient` не используется).
- Манифест `app.manifest` задаёт `level="asInvoker"`, а `runAsAdmin` всегда по умолчанию `false`.
- Отключение Windows Defender или Secure Boot не требуется.
- Настройки и журналы хранятся только в `PortableLauncher/Data/` (без системного реестра и `AppData`).
- Удаление программы в интерфейсе удаляет **только** запись из `apps.json` — файлы на USB не затрагиваются.

---

## 9. Решение частых проблем

- **Карточка отмечена «Файл не найден»:** убедитесь, что программа распакована по указанному относительному пути (`../Programs/...`), и нажмите `F5`. В шаблоне `apps.json` приведены примеры популярных утилит — сами EXE не входят в дистрибутив.
- **Программа требует права администратора (код Win32 `740`):** используйте ПКМ → *«Запустить от имени администратора»* либо включите опцию в редакторе карточки.
- **Повреждён `apps.json` после ручного редактирования:** лаунчер автоматически сохранит копию `apps.json.corrupted-<дата>.bak`, запишет причину в `Data/Logs/` и продолжит работу.
- **Повторный запуск `HASBERD.exe` ничего не открывает:** если лаунчер был свёрнут в системный трей, повторный запуск автоматически разворачивает уже открытое окно.
- **Предупреждение Windows SmartScreen:** появляется для неподписанных самостоятельных сборок `.NET`; вы можете собрать `HASBERD.exe` из исходников командой выше и сверить `SHA256SUMS.txt`.

---

## Лицензия

Проект распространяется под лицензией **GNU General Public License v3.0**. Подробности см. в файле [`LICENSE`](LICENSE).
