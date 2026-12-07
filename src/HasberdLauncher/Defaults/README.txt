====================================================================
  HASBERD TOOLKIT v2.0.0 — Portable Launcher & Install Manager
  Для USB-накопителя Ventoy (Windows 10 / Windows 11 x64, exFAT)
====================================================================

1. СТРУКТУРА USB-НАКОПИТЕЛЯ
   <USB>:\
   ├── Windows10.iso / Windows11.iso        (образы Ventoy в корне)
   ├── PortableLauncher\
   │   ├── HASBERD.exe                      (единый self-contained файл)
   │   ├── apps.json                        (каталог программ v2.0, 41 запись)
   │   ├── profiles.json                    (профили Basic и Advanced)
   │   ├── sources.json                     (официальные источники загрузки)
   │   ├── README.txt                       (эта инструкция)
   │   └── Data\
   │       ├── Settings.json                (портативные настройки и состояние профилей)
   │       ├── Logs\                        (ежедневные логи и install-history.json)
   │       ├── Backups\                     (автобэкапы при миграции/ошибках JSON)
   │       └── Cache\                       (временные файлы подтверждённых загрузок)
   ├── Programs\
   │   ├── Shared\                          (один экземпляр для Basic и Advanced)
   │   │   ├── Browsers\                    (Yandex, Firefox, DuckDuckGo, Tor, Brave, Chrome)
   │   │   ├── Utilities\                   (Mem Reduct)
   │   │   ├── Network\                     (StarDesk, qBittorrent, Telegram)
   │   │   └── Other\                       (Office Pro Plus, Steam)
   │   ├── Basic\
   │   │   ├── Utilities\                   (Happ)
   │   │   └── Archives\                    (WinRAR)
   │   └── Advanced\
   │       ├── Utilities\                   (Rufus, TinyTask, ADB AppControl, DDU, ...)
   │       ├── Network\                     (Happ Setup, WinSCP, FileZilla)
   │       ├── Development\                 (Visual Studio Code)
   │       ├── Diagnostics\                 (CrystalDiskInfo, HWiNFO, GPU-Z, CPU-Z, ...)
   │       └── Other\                       (Obsidian)
   ├── Runtimes\
   │   └── Visual-C-Runtimes-All-in-One-Jul-2025\
   │       ├── install_all.bat
   │       └── vcredist*.exe / сопутствующие файлы
   ├── Drivers\
   │   └── WiFi\ Bluetooth\ Chipset\ Audio\ GPU\ Other\
   └── Scripts\

   Внутри папки каждой программы используйте подпапки:
   - Installer\  — для установщиков EXE / MSI
   - Portable\   — для портативных программ
   - Package\    — для комплектов из множества DLL/конфигов (сохраняйте целиком!)

2. ОБНОВЛЕНИЕ С v1.0.0
   Просто замените HASBERD.exe. При первом запуске старый apps.json
   будет АВТОМАТИЧЕСКИ скопирован в Data\Backups\apps.v1-backup-*.json
   и безопасно перенесён в формат v2.0 с сохранением всех записей.

3. БЕЗОПАСНОСТЬ И ПРИНЦИПЫ РАБОТЫ
   • Все пути относительные (от HASBERD.exe) — буква диска USB может быть любой.
   • Реестр Windows и AppData не используются.
   • Нет autorun.inf и автозапуска EXE при подключении флешки.
   • Браузеры выбираются вручную — автоустановка всех браузеров отключена.
   • Запуск очереди установки, install_all.bat и загрузок требует явного подтверждения.
   • При удалении карточки из apps.json файлы программы на USB НЕ удаляются.
   • Остановка очереди не прерывает принудительно уже запущенный установщик.
   • Горячие клавиши: Ctrl+F (поиск), Ctrl+N (добавить), F5 (обновить),
     Ctrl+L (логи), Ctrl+, (настройки), Esc (сброс поиска).
====================================================================
