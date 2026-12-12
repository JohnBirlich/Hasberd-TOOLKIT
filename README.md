# HASBERD TOOLKIT v2.3.1 — Portable Launcher & Install Manager

Портативный лаунчер и менеджер установки программ для USB-накопителя **Ventoy** (Windows 10 / Windows 11 x64, `exFAT`).  
Построен на **.NET 10 / WPF / C#**, собирается в **один автономный файл `HASBERD.exe`** (не требует установки `.NET Runtime` на целевом ПК), хранит все настройки, бэкапы, кэш и логи строго рядом с собой на USB и **не трогает реестр Windows / AppData**.

> **Важно:** В релизные архивы и репозиторий включён **только** сам лаунчер (`HASBERD.exe`), JSON-конфигурации и документация. Коммерческие, триальные и сторонние портативные программы **не** распространяются вместе с проектом — пользователь наполняет папку `Programs/` самостоятельно или докачивает недостающие файлы с официальных сайтов (с явным подтверждением) прямо из лаунчера.

---

## Что нового в v2.3.1 (Tweaker Section)

- **Новый раздел «Твикер Windows 10/11» в лаунчере**:
  - Отдельная страница в сайдбаре: статус скрипта, предпросмотр (read-only), запуск по явному подтверждению, открытие в редакторе, показ в проводнике.
  - Кнопка «Развернуть в Scripts/» копирует встроенный `Win10Tweaker.cmd` в `../Scripts/` на USB (встроенный ресурс с fallback на `Defaults/Win10Tweaker.cmd` рядом с лаунчером).
  - Скрипт ищется в `../Scripts/Win10Tweaker.cmd` (fallback: `Win10Tweaker.bat`).
- **`Win10Tweaker.cmd` добавлен в поставку**:
  - `usb-template/Scripts/Win10Tweaker.cmd` (шаблон USB) и `src/HasberdLauncher/Defaults/Win10Tweaker.cmd` (встроенный дефолт для развёртывания).
  - Скрипт сам запрашивает UAC, хранит резервную копию/состояние в `%LOCALAPPDATA%\Win10Tweaker` и поддерживает откат обычных твиков (`[R]` внутри твикера).
  - Опасные пункты (Defender/SmartScreen/UAC/Windows Update/подписи драйверов/BCD) вынесены в отдельный раздел и не входят в массовое применение.
- **UI/навигация**: добавлен `AppSection.Tweaker`, иконка `IconTweaker`, всего 11 модульных страниц.

---

## Что нового в v2.2.1 (Reliability & Security Hardening)

- **Строго HTTPS-загрузка и ручная проверка редиректов (`DownloadService`, `SourcesService`, `ProgramLauncherService`)**:
  - Обычный `http://`, схемы `ftp://` / `file://` / `javascript:`, URL со встроенными учётными данными (`user:pass@host`) и невалидные ссылки отклоняются до отправки сетевого запроса.
  - Отключён авто-редирект (`AllowAutoRedirect = false`); каждый переход (до 8) проверяется вручную — блокируются понижение `HTTPS → HTTP`, не-HTTPS схемы, циклические редиректы и превышение лимита переходов.
- **Обязательный шлюз безопасности SHA-256 + Windows Authenticode (`SecurityGatePolicy`, `UnsignedFileApprovalStore`)**:
  - Расширена классификация `WinVerifyTrust` (offline-safe с кэшированными данными доверия для изолированных ПК): отдельные статусы `ValidTrusted`, `Unsigned`, `Revoked`, `UntrustedPublisher`, `UntrustedOrInvalid`, `Error`.
  - Неподписанные файлы (`Unsigned`) не считаются вредоносными, но требуют **отдельного явного подтверждения для каждого конкретного файла** (сессионная привязка строго к `(путь, SHA-256)` — без глобального разрешения; изменение файла сбрасывает подтверждение).
  - Несовпадение или некорректный формат эталонного SHA-256, отозванная / недействительная / недоверенная подпись и ошибки проверки **жёстко блокируются**; скачанные небезопасные файлы и извлечённые из ZIP бинарники немедленно удаляются.
  - Для `.zip`-архивов сначала проверяется SHA-256 архива, затем выполняется безопасная распаковка (`ZipSlip`, защита от абсолютных путей и префиксов дисков, режимы конфликтов `Overwrite` / `Skip` / `Rename`), после чего проверяется подпись Authenticode извлечённого `.exe`/`.msi`.
  - Исправлен приоритет выбора файла в `InstallationQueueService.ResolveExecutable`: теперь строго предпочтителен явный `mainExecutable` и объявленные алиасы `additionalExecutables` (исключён перехват запуска сторонним `.exe` с более ранним именем в папке `Installer\`).
  - Добавлена атомарная защита от повторного запуска при двойном клике (`Interlocked.CompareExchange` в очереди и реестр активных запусков в UI).
- **Контроль свободного места на USB (Ventoy)**: проверка `DriveInfo.AvailableFreeSpace` перед загрузкой и предупреждение при нехватке места (с учётом ISO Windows 10/11) без автоматического удаления существующих файлов.
- **Единый источник версии (`Directory.Build.props` + `AppVersionInfo`)**: версия считывается автоматически во всех сборках `.csproj`, `User-Agent`, UI, скриптах `publish.ps1` / `init-usb-structure.ps1` и GitHub Actions.
- **Совместимость конфигов и имён файлов**:
  - Добавлены явные legacy-алиасы `additionalExecutables` для `StarDesk` (`StarDesk.exe`), `Office Pro Plus` (`OfficeProPlus.exe`) и `Tor Browser` (`torbrowser-install-win64.exe`).
  - Добавлен `[JsonExtensionData]` в `AppsConfig`, `AppEntry`, `SourcesConfig`, `SourceEntry` и `LauncherSettings` для сохранения неизвестных пользовательских JSON-полей при миграции и сохранении.
- **Качество кода, документация и тесты**: **0 предупреждений компилятора** (исправлены `CS8604` и nullable-предупреждения в тестах), синхронизированы все счётчики (`54` приложения / `52` папки), добавлен чек-лист ручной проверки USB [`docs/MANUAL_TEST_CHECKLIST.md`](docs/MANUAL_TEST_CHECKLIST.md), CI парсит точное число выполненных xUnit-кейсов из `TRX` (**159 тестов** из 93 `[Fact]`/`[Theory]`).

---

## Возможности v2.2.0 (сохранены и усилены)

- **Устойчивая онлайн-докачка недостающих приложений с официальных сайтов**:
  - Кнопки **«Докачать недостающие»** на страницах *«Обзор и USB»*, *«Источники»* (профиль или весь каталог) и *«Центр установки»* (выбранные).
  - Многоуровневый fallback только по проверенным официальным **HTTPS**-источникам: **GitHub Releases API (13 репозиториев)** → **Microsoft `winget-pkgs` (41 пакет с SHA-256)** → **прямые официальные HTTPS URL (18)** → **резервные официальные зеркала (6)**.
  - Строгая политика безопасности (**только HTTPS**, блокировка понижения `HTTPS → HTTP` и циклических редиректов, отклонение HTML-страниц, проверка **SHA-256** и **Windows Authenticode** до сохранения и повторно перед запуском в очереди/лаунчере).
  - **Автопропуск при недоступности сервера**: если хост одного приложения не отвечает (таймаут, DNS/TLS, HTTP-ошибка, HTML-страница/Cloudflare), лаунчер фиксирует ошибку в отчёте и **сразу переходит к следующему приложению** без остановки всей пакетной загрузки или очереди.
  - **Интеграция с очередью установки**: переключатель *«Если файла нет на флешке — докачать с официального сайта (при ошибке сервера перейти к следующему)»* на страницах *«Центр установки»* и *«Очередь установки»* (`Data/Settings.json` → `downloadMissingFromOfficialSources`).
  - **Защита и проверка**: отклонение HTML-ответов при сохранении `.exe`/`.msi`/`.zip`/`.7z`, проверка **SHA-256** (с автоматическим удалением повреждённого файла и переходом к резервной ссылке) и **Authenticode**, безопасная распаковка ZIP (**ZipSlip-защита**), обязательное подтверждение до загрузки, никакого автозапуска скачанных EXE.
  - Живая панель прогресса с кнопками **«Остановить»**, **«Повторить ошибки»** и **«Открыть оф. сайты»** (для 7 программ, у которых сайт выдаёт только HTML-страницу).
- **Явная маркировка пользовательских файлов (`isUserFile: true`)**:
  - Пользовательские файлы **`StarDeskSetup.exe`** (также поддерживается `StarDesk.exe`), **`OfficeProPlus\Package\setup.exe`** (также поддерживается `OfficeProPlus.exe`) и **`install_all.bat`** (Visual C++ Runtimes) автоматически пропускаются при онлайн-докачке и помещаются пользователем на USB вручную.
  - Для **`Tor Browser`** каноническое имя файла — `tor-browser-windows-x86_64.exe` (также явно поддерживается legacy-алиас `torbrowser-install-win64.exe` для совместимости с существующими флешками).
- **Обновление Process Hacker → System Informer**:
  - Отмечено официальное переименование в **System Informer** (`https://systeminformer.com/downloads`, GitHub `winsiderss/systeminformer`).
- **Расширенный каталог: 41 → 54 приложения (52 канонические папки в `Programs/`)**:
  - Добавлено **13 новых программ**: `Windhawk`, `Oracle VirtualBox`, `Victoria`, `AIDA64 Extreme`, `OCCT`, `Accent PDF Password Recovery`, `Accent ZIP Password Recovery`, `Passcovery Suite`, `MuMu Player`, `TgWsProxy`, `OBS Studio`, `HandBrake`, `Cinebench` (+ папка категории `Programs/Advanced/Multimedia/`).
  - Охват онлайн-докачки: **44 / 54** автоматически, **3** пользовательских файла, **7** официальных сайтов вручную (`TinyTask`, `3DMark 11`, `Dr.Web`, `FileZilla`, `Accent PDF PR`, `Accent ZIP PR`, `MuMu Player`).
  - Фильтр GitHub Releases исключает архивы отладочных символов (`-PDBs.zip`, как у OBS Studio) и отдаёт приоритет современным x64-сборкам (например `TgWsProxy_windows.exe` вместо `windows_7_32bit.exe`).

---

## Возможности v2.1.0 (сохранены и расширены)

- **Автопроверка всех подключённых дисков на наличие папки `Programs` (`C:\Programs`, `D:\Programs`, `G:\Programs`)**:
  - Если на диске уже существует папка `Programs`, лаунчер проверяет наличие всех **52 канонических папок программ** (`Shared` / `Basic` / `Advanced` с подпапками `Installer\`, `Portable\`, `Package\`), `Runtimes\Visual-C-Runtimes-All-in-One-Jul-2025\`, `Drivers\`, `Scripts\` и ваших пользовательских приложений из `apps.json` — и **автоматически досоздаёт недостающие папки** без удаления или перезаписи существующих файлов.
  - На дисках, где папки `Programs` нет, ничего самовольно не создаётся (только по явному подтверждению кнопки *«Создать Programs/»*).
  - Переключатель активного хранилища на странице **«Обзор и USB»** (при подключении `C:\Programs` все пути в `apps.json` остаются **100% относительными**: `../Programs/...`).
  - Настраиваемые флаги в `Data/Settings.json`: `autoCheckDrivesForPrograms` и `autoCreateMissingSubfolders`.
- **Полная инструкция по добавлению своих приложений**:
  - Интерактивное окно **«Как добавить свои apps»** прямо в `HASBERD.exe` (пошаговое руководство, таблица всех 52 канонических путей в `Programs\` с поиском и копированием, предпросмотр текста).
  - Автоматически создаваемый файл `Programs\HOW_TO_ADD_APPS.txt` + документация [`docs/ADD_CUSTOM_APPS.md`](docs/ADD_CUSTOM_APPS.md).
  - Обновлённый скрипт `scripts/init-usb-structure.ps1` (поддерживает `-TargetRoot "G:\"` и `-ScanAllDrives`).
- **Поиск и загрузка приложений из интернета** (раздел **«Источники (sources)»** и быстрая кнопка на отсутствующих карточках):
  - Поддержка **3 проверенных прямых официальных URL** (`Steam`, `Firefox`, `VS Code`), **GitHub Releases API** (с `digest: sha256`), и **Microsoft `winget-pkgs`** (32 официальных идентификатора с `InstallerUrl` + `InstallerSha256`).
  - Живой поиск произвольных программ по названию, Winget ID (`Valve.Steam`, `7zip.7zip`) или GitHub `owner/repo`.
  - Явные бейджи формата: **`Есть Portable`** / **`Только Installer (нет Portable)`** — например, для **Steam** явно указывается отсутствие Portable-версии и загружается официальный `SteamSetup.exe` в `Shared\Other\Steam\Installer\`.
  - Обязательный `HTTP HEAD` и явное подтверждение до скачивания, проверка **SHA-256** и **Authenticode**, безопасная распаковка ZIP (**защита от ZipSlip**), **никакого автозапуска** скачанных EXE.

---

## Возможности v2.0.0 (сохранены и расширены)

- **Профили `Basic` и `Advanced` + единая папка `Shared`**: мгновенное переключение профиля в шапке и сайдбаре с раздельным сохранением фильтров, режима вида, выбранных браузеров и списка установки. Общие программы хранятся на USB **в одном экземпляре**.
- **11 модульных разделов** в современном тёмном интерфейсе (`#0A0C12`, `#161B28`, `#7C3AED`, `#8B5CF6`, `#3B82F6`, `#06B6D4`):
  - **Обзор и USB** (дашборд профиля, статистика, состояние USB/FS/Ventoy/ISO)
  - **Каталог программ** (карточки / список, поиск `Ctrl+F`, двойной клик, выбор EXE для `Package`)
  - **Браузеры и поиск** (мультивыбор 6 браузеров, системный `Microsoft Edge` и отдельный блок **«Поисковые системы»** — `Google`, `Bing`)
  - **Visual C++ Runtimes** (инспекция, предпросмотр `install_all.bat` read-only, запуск с собственным `WorkingDirectory`, живой вывод и лог)
  - **Драйверы и скрипты** (`Drivers/{WiFi,Bluetooth,Chipset,Audio,GPU,Other}` + пассивный список `Scripts/`)
  - **Твикер Windows 10/11** (раздел для `Win10Tweaker.cmd`: статус скрипта, предпросмотр, безопасный запуск по подтверждению, развёртывание встроенного скрипта в `../Scripts/`)
  - **Центр установки** (чек-лист программ и браузеров активного профиля)
  - **Очередь установки** (последовательный запуск, прогресс, повтор, мягкая остановка без force-kill)
  - **История установок** (`Data/Logs/install-history.json`)
  - **Источники (`sources.json`)** (официальные сайты, опциональный SoftPortal, `HEAD`-проверка размера, подтверждённая загрузка, проверка SHA-256 и Authenticode)
  - **Управление каталогом** (добавление, редактирование, удаление карточки без удаления файлов на USB, бэкап конфигов)
- **4 типа программ**: `Portable`, `Installer`, `Package` (сохранение всех DLL/конфигов и выбор главного EXE), `System` (встроенные приложения Windows).
- **Безопасная авто-миграция `apps.json` с v1.0.0 на v2.0.0** с обязательной резервной копией в `Data/Backups/`.
- **Обновлённый пассивный сканер `Programs/`** с поддержкой `Shared` / `Basic` / `Advanced`, группировкой нескольких EXE и обратной совместимостью с v1-папками.
- **Настраиваемые относительные папки** (`folderPaths` в `Data/Settings.json`).

---

## Структура USB-накопителя Ventoy

```text
<USB>:\
├── Windows10.iso / Windows11.iso        # Образы Ventoy в корне (не затрагиваются)
├── PortableLauncher\
│   ├── HASBERD.exe                      # Единый self-contained исполняемый файл
│   ├── apps.json                        # Каталог программ (schema v2, 54 записи)
│   ├── profiles.json                    # Описание профилей Basic и Advanced
│   ├── sources.json                     # Проверенные официальные источники
│   ├── README.txt                       # Краткая памятка на флешке
│   └── Data\
│       ├── Settings.json                # Настройки и раздельное состояние профилей
│       ├── Logs\                        # Ежедневные логи + install-history.json
│       ├── Backups\                     # Автобэкапы при миграции и ошибках JSON
│       └── Cache\                       # Временные файлы подтверждённых загрузок
├── Programs\
│   ├── Shared\                          # Общие (1 экземпляр для Basic и Advanced)
│   │   ├── Browsers\
│   │   ├── Utilities\
│   │   ├── Network\
│   │   └── Other\
│   ├── Basic\                           # Только профиль Basic
│   │   ├── Utilities\
│   │   └── Archives\
│   └── Advanced\                        # Только профиль Advanced
│       ├── Utilities\
│       ├── Network\
│       ├── Development\
│       ├── Diagnostics\
│       └── Other\
├── Runtimes\
│   └── Visual-C-Runtimes-All-in-One-Jul-2025\
│       ├── install_all.bat
│       └── vcredist*.exe
├── Drivers\
│   ├── WiFi\
│   ├── Bluetooth\
│   ├── Chipset\
│   ├── Audio\
│   ├── GPU\
│   └── Other\
└── Scripts\
    └── Win10Tweaker.cmd                 # Интерактивный твикер Windows 10/11 (раздел «Твикер Windows»)
```

Внутри папки каждой программы используйте стандартные подпапки:
- `Installer\` — установщики `.exe` / `.msi`
- `Portable\` — портативные сборки
- `Package\` — комплектные папки с DLL/конфигами (не удаляйте сопутствующие файлы!)

---

## Политика безопасности загрузки и запуска

1. **Только HTTPS** — `DownloadService` и `SourcesService` разрешают удалённые загрузки исключительно по `https://`. Обычный `http://`, схемы `file://`/`ftp://`, URL с встроенными паролями, понижение `HTTPS → HTTP` при редиректах, циклические редиректы и превышение лимита перенаправлений (8) блокируются.
2. **Проверка SHA-256** — при наличии эталонного SHA-256 (в `winget-pkgs`, `sources.json` или `apps.json`) контрольная сумма проверяется сразу после загрузки и повторно перед запуском. При несовпадении или некорректном формате эталона скачанный файл **немедленно удаляется**, а запуск блокируется. Если эталонный хеш не предоставлен источником, интерфейс честно сообщает об этом (без подделки статуса проверки).
3. **Проверка Windows Authenticode (`WinVerifyTrust`, offline-safe)** — выполняется с кэшированными данными доверия (работает без интернета на изолированных ПК):
   - **`ValidTrusted`** — доверенная подпись: запуск разрешён, подписант записывается в журнал.
   - **`Unsigned`** — подпись отсутствует: файл **не** считается вредоносным, но для его запуска требуется **отдельное явное подтверждение пользователя именно для этого файла** (привязано к полному пути и текущему SHA-256 только на время текущей сессии — подтверждение одного файла никогда не разрешает другие неподписанные файлы).
   - **`Revoked` / `UntrustedOrInvalid` / `UntrustedPublisher`** — отозванный, повреждённый или недоверенный сертификат: **жёсткая блокировка** (скачанный файл удаляется, запуск из очереди и карточек запрещён, обычным «Подтвердить» не обходится).
   - **`Error` / `UnsupportedOnPlatform`** — ошибка проверки: **не считается успехом**, автоматический запуск заблокирован, ошибка пишется в журнал.
4. **ZIP-архивы** — сначала проверяется SHA-256 самого архива, затем выполняется безопасная распаковка (защита от `ZipSlip`, абсолютных путей, префиксов дисков; поддерживаются режимы конфликтов `Overwrite` / `Skip` / `Rename`), после чего проверяется Authenticode-подпись извлечённого `.exe`/`.msi`.
5. **Очередь и защита от повторных запусков** — скачанные файлы **никогда** не запускаются автоматически; перед каждым `Process.Start` работает единый `SecurityGatePolicy`, а двойной клик блокируется атомарной защитой (`Interlocked.CompareExchange` / реестр активных запусков).
6. **Свободное место на USB (Ventoy)** — перед загрузкой проверяется `DriveInfo.AvailableFreeSpace` с предупреждением о нехватке места (с учётом ISO-образов Windows 10/11); существующие пользовательские файлы **никогда** не удаляются автоматически.
7. **Совместимость и сохранность конфигов** — миграция и восстановление `apps.json` выполняются только после создания резервной копии в `Data/Backups/`. Неизвестные пользовательские JSON-поля в `apps.json`, `sources.json` и `Settings.json` сохраняются через `[JsonExtensionData]`.

> Ручной чек-лист проверки на реальной USB-флешке (Windows 10 & Windows 11): [`docs/MANUAL_TEST_CHECKLIST.md`](docs/MANUAL_TEST_CHECKLIST.md).

## Полный каталог по умолчанию (54 записи, 52 папки в `Programs/`)

- **Всего записей в `apps.json` / `sources.json`:** **54** (`Basic`: 16, `Advanced`: 51, общих `Shared`: 13, только `Basic`: 3, только `Advanced`: 38).
- **Папок программ в `Programs/`:** **52** (плюс встроенный `Microsoft Edge` типа `System` без папки и `Visual C++ Runtimes All-in-One` в `Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/`).
- **Источники загрузки:** **44** с автодокачкой по HTTPS, **3** пользовательских файла (`StarDesk`, `Office Pro Plus`, `Visual C++ Runtimes`), **7** с ручной загрузкой с официального сайта (`TinyTask`, `3DMark 11`, `Dr.Web CureIt!`, `FileZilla`, `Accent PDF Password Recovery`, `Accent ZIP Password Recovery`, `MuMu Player`).

### Общие программы — `Shared` (6 шт.)
`Office Pro Plus` (`Package`, UAC), `StarDesk` (`Installer`), `Steam` (`Installer`), `qBittorrent` (`Installer`, `/S`), `Mem Reduct` (`Portable`), `Telegram` (`Portable`).

### Браузеры — `Shared/Browsers` (6 выбираемых + 1 системный)
`Yandex Browser`, `Mozilla Firefox` (`/S`), `DuckDuckGo Browser`, `Tor Browser`, `Brave`, `Google Chrome`, `Microsoft Edge` (`System`, автоопределение в Windows).  
*Поисковые системы `Google` и `Bing` вынесены в отдельный подраздел «Поисковые системы» и не являются браузерами. Автоустановка всех браузеров отключена.*

### Профиль `Basic` — дополнительно (3 шт.)
`WinRAR` (`/S`), `Happ`, `Visual C++ Runtimes` (`Runtimes/Visual-C-Runtimes-All-in-One-Jul-2025/install_all.bat`).

### Профиль `Advanced` — дополнительно (25 шт.)
`Rufus`, `TinyTask`, `Visual Studio Code` (`/VERYSILENT /NORESTART /MERGETASKS=!runcode`), `Happ (setup-Happ.x64.exe)`, `ADB AppControl`, `DDU`, `MSI Afterburner`, `Process Hacker`, `WinSCP`, `NVIDIA Profile Inspector`, `CrystalDiskInfo`, `Revo Uninstaller Pro`, `Total Commander`, `Speccy`, `ValiDrive`, `H2testw`, `Heaven Benchmark`, `GPU-Z`, `CPU-Z`, `HWiNFO`, `Recuva`, `3DMark 11`, `Dr.Web (онлайн-сканер)`, `Obsidian`, `FileZilla`.

---

## Политика тихой установки

Ключи тихой установки заданы **только** для программ с официально документированными флагами:

| Программа | Тихий ключ |
| --- | --- |
| Mozilla Firefox (полный установщик) | `/S` |
| Visual Studio Code (Inno Setup) | `/VERYSILENT /NORESTART /MERGETASKS=!runcode` |
| WinRAR | `/S` |
| qBittorrent (NSIS) | `/S` |
| Установщики `.msi` | `msiexec.exe /i "<файл>"` |

Все остальные установщики запускаются **интерактивно** — лаунчер не выдумывает недокументированные ключи, не убивает работающие установщики и не подменяет факт запуска успешной установкой.

---

## Руководство по обновлению и миграции Ventoy USB (в т.ч. с v1.0.0)

1. **Создайте ручную копию** папки `<USB>:\PortableLauncher\` (лаунчер также автоматически создаёт бэкап в `Data\Backups\` перед миграцией).
2. **Не удаляйте** существующие ISO-образы Ventoy и папку `<USB>:\Programs\`.
3. **Обновите исполняемый файл**: замените `<USB>:\PortableLauncher\HASBERD.exe` на актуальную сборку (версия считывается из `Directory.Build.props`).
4. **Создайте недостающие папки** (существующие файлы и пользовательские программы не затрагиваются):
   - через PowerShell: `.\scripts\init-usb-structure.ps1 -DriveLetter E`
   - **или** прямо из интерфейса: *Настройки → «Создать папки USB»*.
5. **Запустите `HASBERD.exe`**:
   - При первом запуске старый `apps.json` (v1) будет **автоматически** сохранён в `PortableLauncher\Data\Backups\apps.v1-backup-YYYYMMDD-HHmmss.json`.
   - Все пользовательские записи, настройки и неизвестные JSON-поля сохраняются (`[JsonExtensionData]`).
   - Отсутствующие `profiles.json` и `sources.json` создадутся автоматически рядом с `HASBERD.exe`.
6. *(По желанию)* Постепенно перенесите файлы из старых папок `Programs\<Категория>\` в `Programs\{Shared,Basic,Advanced}\<Категория>\<Программа>\{Installer|Portable|Package}\`, обновите пути в редакторе карточек или запустите **«Сканировать USB»**.
7. *(Для чистого старта с полным каталогом из 54 записей)* Переименуйте старый `apps.json` и скопируйте шаблоны `usb-template\PortableLauncher\apps.json` и `sources.json`.

---

## Сборка и публикация (Windows 10/11 x64, .NET 10 SDK)

### Автоматическая публикация скриптом
```powershell
.\scripts\publish.ps1
# Или прямо на USB-флешку без перезаписи ваших JSON-конфигов:
.\scripts\publish.ps1 -OutputDir "E:\PortableLauncher" -PreserveExistingConfig
```

### Ручная команда `dotnet publish`
```powershell
dotnet test tests/HasberdLauncher.Tests/HasberdLauncher.Tests.csproj -c Release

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

### Инициализация пустой флешки Ventoy
```powershell
.\scripts\init-usb-structure.ps1 -DriveLetter E -CopyCompiledLauncher
```

---

## Безопасность

- Нет `autorun.inf` и автозапуска при подключении USB.
- Защитник Windows и Secure Boot не изменяются.
- По умолчанию программы запускаются **без** прав администратора (`runAsAdmin: false`); UAC запрашивается только для помеченных пользователем/каталогом задач.
- Удаление карточки из каталога **не удаляет** файлы программы на USB.
- Неизвестные `.bat`-файлы не запускаются без предварительного просмотра и подтверждения.
- Автоматические загрузки из ненадёжных источников отсутствуют; скачанные EXE никогда не запускаются автоматически.
- Пароли, лицензии и ключи активации не хранятся; никаких механизмов обхода лицензий нет.

## Горячие клавиши

- `Ctrl+F` — фокус на поиск
- `Esc` — сбросить поиск / закрыть диалог
- `Ctrl+N` — добавить программу
- `F5` — обновить статусы и USB
- `Ctrl+L` — открыть логи (`Data/Logs`)
- `Ctrl+,` — открыть настройки

## Лицензия

Проект распространяется под лицензией **GNU GPLv3** (см. [LICENSE](LICENSE)). Подробная архитектура описана в [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).
