# Инструкция: структура папок и добавление своих приложений (Luma-ToolKit v2.3.1)

Эта инструкция также доступна:
- **Прямо в приложении** `Luma-ToolKit.exe` → левое меню **«Как добавить свои apps»** (3 вкладки: пошаговая инструкция, таблица 52 путей с поиском и кнопкой *«Копировать»*, полный текст `HOW_TO_ADD_APPS.txt`).
- **На диске** в файле `<ДИСК>:\Programs\HOW_TO_ADD_APPS.txt` (создаётся только после явного ручного действия по созданию/исправлению структуры; существующий файл не перезаписывается).

---

## 1. Ручная проверка дисков (`C:\Programs`, `G:\Programs` и др.)

Автоматическая проверка дисков при запуске и автоматическое заполнение папки `Programs` отключены. Старые ключи `autoCheckDrivesForPrograms` и `autoCreateMissingSubfolders` сохраняются для совместимости с `Data/Settings.json`, но при загрузке настроек принудительно выключаются.

1. Проверка всех подключённых дисков запускается только после явного нажатия **«Проверить диски»** на странице *«Обзор и USB»* или в левом меню.
2. Эта проверка работает в режиме только чтения: показывает найденные `Programs` и отсутствующие папки, но не создаёт папки или `HOW_TO_ADD_APPS.txt`.
3. Создать или исправить структуру можно только отдельными явными командами пользователя. Существующая команда полного создания структуры запрашивает подтверждение; уже существующие файлы не перезаписываются.
4. На странице **«Обзор и USB»** можно вручную переключить активный диск (например, нажать **«Использовать»** рядом с `C:\Programs`). Пути в `PortableLauncher\apps.json` остаются относительными (`../Programs/...`) — привязки к букве диска нет.

Создать или дополнить структуру можно и из PowerShell:
```powershell
# Проверить все диски с уже существующей папкой Programs и досоздать недостающие подпапки:
.\scripts\init-usb-structure.ps1 -ScanAllDrives

# Или создать полную структуру на выбранном диске / флешке:
.\scripts\init-usb-structure.ps1 -TargetRoot "G:\" -CopyDefaultConfigs
```

---

## 2. Формат размещения программ

```text
<ДИСК>:\Programs\<Профиль>\<Категория>\<ИмяПрограммы>\<Тип>\файл.exe
```

| Сегмент | Допустимые значения | Назначение |
|---|---|---|
| `<Профиль>` | `Shared`, `Basic`, `Advanced` | `Shared` — одна физическая копия, отображается в обоих профилях; `Basic` — обычный; `Advanced` — продвинутый |
| `<Категория>` | `Browsers`, `Utilities`, `Network`, `Development`, `Diagnostics`, `Archives`, `Multimedia`, `Other` | Группировка в каталоге и автосканере |
| `<Тип>` | `Portable`, `Installer`, `Package` | См. таблицу ниже |

### Как выбрать подпапку (`Portable` vs `Installer` vs `Package`)

- **`Portable\`** — автономная портативная программа (один `.exe` или `.exe` + пара файлов). Запускается прямо с диска/флешки со своей папкой в качестве `WorkingDirectory`, не копируется на `C:`.
- **`Installer\`** — официальный установщик `.exe` или `.msi`. Запускается только по вашему действию (или через подтверждённую очередь установки).
- **`Package\`** — комплектная папка со множеством DLL, плагинов, INI-файлов или несколькими `.exe` (например *Office Pro Plus*, *DDU*, *Total Commander*, *Revo Uninstaller Pro*). **Копируйте папку целиком** — в карточке можно выбирать главный или вспомогательный `.exe`.

> **Важно про приложения без Portable-версии (например, Steam):**
> **Steam**, **Google Chrome**, **Mozilla Firefox**, **WinRAR**, **qBittorrent**, **MSI Afterburner**, **Obsidian**, **FileZilla** и др. **не имеют официальной Portable-версии**. В разделе *«Источники (sources)»* они отмечены бейджем **`Только Installer (нет Portable)`**. Размещайте их установщики в подпапке `Installer\` — например:
> `Programs\Shared\Other\Steam\Installer\SteamSetup.exe`.

---

## 3. Три способа добавить своё приложение

### Способ 1 — Скопировать в папку и нажать «Сканировать USB» (рекомендуется)
1. Создайте папку по шаблону, например:
   `G:\Programs\Advanced\Utilities\SysinternalsAutoruns\Portable\`
2. Скопируйте туда `Autoruns64.exe` (и сопутствующие файлы).
3. В `Luma-ToolKit.exe` нажмите **«Сканировать USB»** в левой панели.
4. Пассивный сканер (он **не** запускает найденные файлы) сам определит профиль (`Advanced`), категорию (`Utilities`) и тип (`Portable`).
5. Отметьте галочкой нужные приложения и нажмите **«Добавить выбранные»**.

### Способ 2 — Добавить вручную через «+ Добавить» (`Ctrl+N`)
1. Нажмите **«+ Добавить»** в верхней панели (или в *«Управление каталогом»*).
2. Введите название, описание, выберите профили (`Basic`, `Advanced` или оба), категорию и тип (`Portable` / `Installer` / `Package`).
3. Нажмите **«Обзор...»** и укажите `.exe` / `.msi`. Лаунчер автоматически сохранит относительный путь (`../Programs/...`).
4. При сохранении отсутствующая подпапка создастся автоматически.

### Способ 3 — Найти и скачать из интернета (раздел «Источники (sources)»)
1. Откройте **«Источники (sources)»** в левой панели.
2. В панели **«Поиск и загрузка приложений из интернета»** введите:
   - название программы (например `Steam`, `Rufus`, `Telegram`, `7zip`), **или**
   - точный Microsoft Winget ID (например `Valve.Steam`, `7zip.7zip`, `Notepad++.Notepad++`), **или**
   - репозиторий GitHub в формате `owner/repo` (например `pbatard/rufus`, `henrypp/memreduct`).
3. Нажмите **«Найти в сети»** (или `Enter`). Запросы идут **только** к проверенным официальным API (`api.github.com` Releases / Search и официальному репозиторию `microsoft/winget-pkgs`).
4. Нажмите **«Скачать / Релиз»**. Перед началом загрузки лаунчер выполнит `HTTP HEAD`, покажет хост, URL, версию, размер, ожидаемый SHA-256 и точный путь сохранения, и запросит явное подтверждение.
5. После загрузки автоматически проверяются **SHA-256** и **цифровая подпись Windows (Authenticode)**. Для `.zip` предлагается безопасная распаковка (с защитой от **ZipSlip**). **Скачанные файлы никогда не запускаются автоматически.**
6. Новую программу можно сразу добавить в `apps.json` и `sources.json` одной кнопкой.

---

## 4. Полная каноническая структура папок (52 программы)

> **В v2.2.0** добавлено 13 новых программ (`Windhawk`, `Oracle VirtualBox`, `Victoria`, `AIDA64 Extreme`, `OCCT`, `Accent PDF Password Recovery`, `Accent ZIP Password Recovery`, `Passcovery Suite`, `MuMu Player`, `TgWsProxy`, `OBS Studio`, `HandBrake`, `Cinebench`), итого **54 записи каталога** (**52 папки в `Programs\`** + системный `Microsoft Edge` + `Visual C++ Runtimes` в `Runtimes\`). Отсутствующие файлы (**44 автозагружаемых приложения**) можно докачать строго по **HTTPS** кнопкой **«Докачать недостающие»**. Пользовательские файлы **`StarDeskSetup.exe`** (алиас `StarDesk.exe`), **`OfficeProPlus\Package\setup.exe`** (алиас `OfficeProPlus.exe`) и **`install_all.bat`** всегда пропускаются и копируются вручную. `Process Hacker` официально переименован в **System Informer** (`https://systeminformer.com/downloads`).

```text
<ДИСК>:\
├── PortableLauncher\
│   ├── Luma-ToolKit.exe
│   ├── apps.json
│   ├── profiles.json
│   ├── sources.json
│   ├── README.txt
│   └── Data\
│       ├── Settings.json
│       ├── Logs\
│       ├── Backups\
│       └── Cache\
├── Programs\
│   ├── HOW_TO_ADD_APPS.txt
│   ├── Shared\
│   │   ├── Browsers\
│   │   │   ├── YandexBrowser\Installer\Yandex.exe
│   │   │   ├── Firefox\Installer\FirefoxSetup.exe
│   │   │   ├── DuckDuckGo\Installer\DuckDuckGo.exe
│   │   │   ├── TorBrowser\Installer\tor-browser-windows-x86_64.exe  (алиас: torbrowser-install-win64.exe)
│   │   │   ├── Brave\Installer\BraveBrowserSetup.exe
│   │   │   └── Chrome\Installer\ChromeSetup.exe
│   │   ├── Utilities\
│   │   │   └── MemReduct\Portable\memreduct.exe
│   │   ├── Network\
│   │   │   ├── StarDesk\Installer\StarDeskSetup.exe  (алиас: StarDesk.exe)
│   │   │   ├── qBittorrent\Installer\qbittorrent_x64_setup.exe
│   │   │   └── Telegram\Portable\Telegram.exe
│   │   └── Other\
│   │       ├── OfficeProPlus\Package\setup.exe  (алиас: OfficeProPlus.exe)
│   │       └── Steam\Installer\SteamSetup.exe
│   ├── Basic\
│   │   ├── Utilities\Happ\Installer\setup-Happ.x64.exe
│   │   └── Archives\WinRAR\Installer\winrar-x64.exe
│   └── Advanced\
│       ├── Utilities\
│       │   ├── Rufus\Portable\rufus.exe
│       │   ├── TinyTask\Portable\tinytask.exe
│       │   ├── ADBAppControl\Portable\ADBAppControl.exe
│       │   ├── DDU\Package\Display Driver Uninstaller.exe
│       │   ├── MSIAfterburner\Installer\MSIAfterburnerSetup.exe
│       │   ├── ProcessHacker\Portable\ProcessHacker.exe
│       │   ├── NvidiaProfileInspector\Portable\nvidiaProfileInspector.exe
│       │   ├── RevoUninstallerPro\Package\RevoUninPro.exe
│       │   ├── TotalCommander\Package\TOTALCMD64.EXE
│       │   ├── Recuva\Portable\recuva64.exe
│       │   └── DrWeb\Portable\cureit.exe
│       ├── Network\
│       │   ├── Happ\Installer\setup-Happ.x64.exe
│       │   ├── WinSCP\Portable\WinSCP.exe
│       │   └── FileZilla\Installer\FileZilla_win64-setup.exe
│       ├── Development\
│       │   └── VSCode\Installer\VSCodeUserSetup-x64.exe
│       ├── Diagnostics\
│       │   ├── CrystalDiskInfo\Portable\DiskInfo64.exe
│       │   ├── Speccy\Portable\Speccy64.exe
│       │   ├── ValiDrive\Portable\ValiDrive.exe
│       │   ├── H2testw\Portable\h2testw.exe
│       │   ├── HeavenBenchmark\Installer\Unigine_Heaven-4.0.exe
│       │   ├── GPU-Z\Portable\GPU-Z.exe
│       │   ├── CPU-Z\Portable\cpuz_x64.exe
│       │   ├── HWiNFO\Portable\HWiNFO64.exe
│       │   └── 3DMark11\Installer\3DMark11-setup.exe
│       └── Other\
│           └── Obsidian\Installer\ObsidianSetup.exe
├── Runtimes\
│   └── Visual-C-Runtimes-All-in-One-Jul-2025\
├── Drivers\
│   ├── WiFi\
│   ├── Bluetooth\
│   ├── Chipset\
│   ├── Audio\
│   ├── GPU\
│   └── Other\
└── Scripts\
```

*(Всего в каталоге `apps.json` v2.3.1 — **54 записи**: **52 папки программ** в `Programs\`, системный **Microsoft Edge** (`System`) без папки и пакет **Visual C++ Runtimes All-in-One (Jul 2025)** в `Runtimes\`. Полный актуальный список всех 52 папок доступен в `Programs\HOW_TO_ADD_APPS.txt` и во встроенном окне **«Инструкция (52 пути)»**.)*
