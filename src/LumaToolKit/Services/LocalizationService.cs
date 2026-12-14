using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Data;

namespace LumaToolKit.Services;

/// <summary>
/// Runtime Russian/English UI localization for static WPF labels. Original Russian text is
/// retained per control, so switching language in Settings and back does not lose source text.
/// </summary>
public static class LocalizationService
{
    private sealed class OriginalValues
    {
        public Dictionary<DependencyProperty, string> Values { get; } = [];
    }

    private static readonly ConditionalWeakTable<DependencyObject, OriginalValues> OriginalText = new();
    private static readonly Dictionary<string, string> TranslationCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> English = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ОБЗОР"] = "OVERVIEW",
        ["Обзор и USB"] = "Overview & USB",
        ["ПРИЛОЖЕНИЯ"] = "APPLICATIONS",
        ["Каталог программ"] = "Applications",
        ["Браузеры и поиск"] = "Browsers & Search",
        ["Скрипты"] = "Scripts",
        ["Центр установки"] = "Install Center",
        ["Очередь установки"] = "Install Queue",
        ["История установок"] = "Install History",
        ["УПРАВЛЕНИЕ"] = "MANAGEMENT",
        ["Источники"] = "Sources",
        ["Управление каталогом"] = "Manage Catalog",
        ["Сканировать USB"] = "Scan USB",
        ["Как добавить программы"] = "How to Add Apps",
        ["СИСТЕМА"] = "SYSTEM",
        ["Проверить диски"] = "Check Drives",
        ["Логи"] = "Logs",
        ["Настройки"] = "Settings",
        ["Свернуть"] = "Minimize",
        ["Развернуть / Восстановить"] = "Maximize / Restore",
        ["Закрыть"] = "Close",
        ["Свернуть в системный трей"] = "Minimize to system tray",
        ["Очистить поиск (Esc)"] = "Clear search (Esc)",
        ["Обновить статусы и USB (F5)"] = "Refresh status and USB (F5)",
        ["Добавить новую программу (Ctrl+N)"] = "Add a new app (Ctrl+N)",
        ["Добавить"] = "Add",
        ["Скрыть"] = "Hide",
        ["Отмена"] = "Cancel",
        ["Сохранить"] = "Save",
        ["Понятно"] = "OK",
        ["Назад"] = "Back",
        ["Далее"] = "Next",
        ["Закрыть (Esc)"] = "Close (Esc)",
        ["Портативные настройки (Data/Settings.json)"] = "Portable settings (Data/Settings.json)",
        ["Внешний вид"] = "Appearance",
        ["Тема оформления"] = "Theme",
        ["Тема применяется после сохранения настроек."] = "The theme is applied after saving settings.",
        ["Профиль и каталог"] = "Profile and catalog",
        ["Фильтр профиля по умолчанию:"] = "Default profile filter:",
        ["Вид по умолчанию:"] = "Default view:",
        ["Все"] = "All",
        ["Карточки"] = "Cards",
        ["Список"] = "List",
        ["Показывать программы с отсутствующими файлами"] = "Show apps whose files are missing",
        ["Запрашивать подтверждение перед удалением карточки"] = "Confirm before removing an app card",
        ["Установка и источники"] = "Installation and sources",
        ["Предпочитать тихую установку (только для проверенных ключей)"] = "Prefer silent install (verified switches only)",
        ["Разрешить альтернативные источники (SoftPortal, по запросу)"] = "Allow alternative sources (SoftPortal, on request)",
        ["Системный трей и мониторинг USB"] = "System tray and USB monitoring",
        ["Сворачивать в трей при минимизации окна"] = "Minimize to tray when minimizing the window",
        ["Сворачивать в трей вместо закрытия"] = "Minimize to tray instead of closing",
        ["Сворачивать в трей после запуска программы"] = "Minimize to tray after launching an app",
        ["Показывать уведомление трея"] = "Show tray notifications",
        ["Интервал проверки USB (3–120 сек)"] = "USB check interval (3–120 sec)",
        ["Хранение логов (1–90 дней)"] = "Log retention (1–90 days)",
        ["Относительные папки на USB (от корня флешки)"] = "Relative USB folders (from drive root)",
        ["Папка программ"] = "Programs folder",
        ["Папка Runtimes"] = "Runtimes folder",
        ["Подпапка Visual C++ Runtimes"] = "Visual C++ Runtimes subfolder",
        ["Папка скриптов"] = "Scripts folder",
        ["Быстрый доступ к файлам конфигурации"] = "Configuration shortcuts",
        ["Папка лаунчера"] = "Launcher folder",
        ["Создать папки USB"] = "Create USB folders",
        ["Сбросить по умолчанию"] = "Reset to defaults",
        ["Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения."] = "Defaults restored. Click Save to apply.",
        ["Программы по текущему фильтру не найдены"] = "No apps match the current filters",
        ["Измените фильтр, поисковый запрос или профиль, либо добавьте программу."] = "Change the filters, search, or profile, or add an app.",
        ["+ Добавить программу"] = "+ Add app",
        ["Сканировать Programs/"] = "Scan Programs/",
        ["Все типы"] = "All types",
        ["Доступно"] = "Available",
        ["Отсутствуют"] = "Missing",
        ["Системная"] = "System",
        ["Установщик"] = "Installer",
        ["Портативная"] = "Portable",
        ["Браузеры"] = "Browsers",
        ["Сеть"] = "Network",
        ["Связь"] = "Communication",
        ["Удалённый доступ"] = "Remote Access",
        ["Передача файлов"] = "File Transfer",
        ["P2P / Торренты"] = "P2P / Torrents",
        ["Сетевая диагностика"] = "Network Diagnostics",
        ["Системные утилиты"] = "Utilities",
        ["Системные инструменты"] = "System Tools",
        ["Управление ПО"] = "Software Management",
        ["Загрузка / USB"] = "Boot / USB",
        ["Драйверы / DDU"] = "Drivers / DDU",
        ["Оборудование"] = "Hardware",
        ["Диагностика"] = "Diagnostics",
        ["Бенчмарки"] = "Benchmarks",
        ["Диски / накопители"] = "Drives / Storage",
        ["Восстановление"] = "Recovery",
        ["Безопасность"] = "Security",
        ["Восстановление паролей"] = "Password Recovery",
        ["Разработка"] = "Development",
        ["Android-инструменты"] = "Android Tools",
        ["Виртуализация"] = "Virtualization",
        ["Научное ПО"] = "Scientific Software",
        ["Мультимедиа"] = "Multimedia",
        ["Аудио-производство"] = "Audio Production",
        ["Кодеки"] = "Codecs",
        ["Офис / продуктивность"] = "Office / Productivity",
        ["Документы / PDF"] = "Documents / PDF",
        ["Архиваторы"] = "Archivers",
        ["Файлы / менеджеры"] = "File Managers",
        ["Образы дисков"] = "Disk Images",
        ["Игры"] = "Gaming",
        ["Эмуляторы"] = "Emulators",
        ["Персонализация"] = "Personalization",
        ["Автоматизация"] = "Automation",
        ["Контроллеры"] = "Controllers",
        ["Дизайн"] = "Design",
        ["ИИ"] = "AI",
        ["Другое"] = "Other",
        ["Имя"] = "Name",
        ["Название"] = "Name",
        ["Описание"] = "Description",
        ["Категория"] = "Category",
        ["Тип программы"] = "Program type",
        ["Обзор..."] = "Browse...",
        ["Поиск"] = "Search",
        ["Очистить"] = "Clear",
        ["Обновить"] = "Refresh",
        ["Открыть папку"] = "Open folder",
        ["Запустить"] = "Launch",
        ["Установить"] = "Install",
        ["Удалить"] = "Remove",
        ["Проверка и выбор диска с Programs/"] = "Find and select a drive with Programs/",
        ["Использовать"] = "Use this drive",
        ["Активно"] = "Active",
        ["Найдена Programs"] = "Programs found",
        ["Накопитель недоступен"] = "Drive unavailable",
        ["Выберите накопитель"] = "Select a drive",
        ["Папка найдена — укажите главный EXE или поместите файлы в Installer/Portable/Package"] = "Folder found — choose a primary EXE or place files in Installer/Portable/Package",
        ["Восстановить тему"] = "Restore theme",
        ["Все программы"] = "All apps",
        ["Накопитель и папка Programs"] = "Storage drive and Programs folder",
        ["Выберите диск, содержимое которого использовать в каталоге. Изменение применяется после сохранения."] = "Choose the drive whose contents should be used by the catalog. The change applies after saving.",
        ["Язык интерфейса"] = "Interface language",
        ["Русский (Russian)"] = "Русский (Russian)",
        ["Сохранённые параметры"] = "Saved settings",
        ["Загрузка каталога выбранного диска…"] = "Loading the selected drive catalog…",
        ["Программа продолжит отвечать; чтение файлов выполняется в фоне."] = "The app remains responsive while files are read in the background.",
        ["Настройки сохранены в Data/Settings.json."] = "Settings saved to Data/Settings.json.",
        ["Не удалось записать Data/Settings.json (возможно, диск только для чтения)."] = "Could not write Data/Settings.json (the drive may be read-only).",
        ["Portable-папки скопированы на рабочий стол"] = "Portable folder copied to the Desktop",
        ["Выбранные Portable-программы устанавливаются копированием всей папки Portable в папку с названием приложения на рабочем столе."] = "Selected Portable apps are installed by copying the entire Portable folder to an app-named folder on the Desktop.",
        ["Все настройки хранятся строго рядом с Luma-ToolKit.exe на USB. Реестр Windows и AppData не используются."] = "All settings are stored beside Luma-ToolKit.exe on the USB drive. The Windows registry and AppData are not used.",
        ["Luma Dark (фиолетовый)"] = "Luma Dark (purple)",
        ["Midnight (синий)"] = "Midnight (blue)",
        ["Ocean (бирюзовый)"] = "Ocean (teal)",
        ["Forest (зелёный)"] = "Forest (green)",
        ["Rose (розовый)"] = "Rose (pink)",
        ["macOS Liquid Glass (светлая)"] = "macOS Liquid Glass (Light)",
        ["macOS Liquid Glass (системная)"] = "macOS Liquid Glass (System)",
        ["macOS Liquid Glass (тёмная)"] = "macOS Liquid Glass (Dark)",
        ["Cherry (вишнёвая)"] = "Cherry",
        ["Браузеры и поисковые системы"] = "Browsers and search engines",
        ["Обзор и состояние USB"] = "Overview and USB status",
        ["Центр установки программ"] = "Application install center",
        ["Источники загрузки и проверка"] = "Download sources and verification",
        ["Управление каталогом apps.json"] = "Manage apps.json catalog",
        ["Обновлено"] = "Updated",
        ["Папка не найдена"] = "Folder not found",
        ["Настройки Luma-ToolKit"] = "Luma-ToolKit Settings",
        ["Портативный лаунчер и менеджер установки"] = "Portable launcher and installation manager",
        ["УСТАНОВКА"] = "INSTALLATION",
        ["Развернуть"] = "Expand",
        ["Advanced (включает Basic)"] = "Advanced (includes Basic)",
        ["Автоматическая проверка всех дисков и автосоздание файлов/подпапок Programs на USB отключены. Проверка, исправление и создание структуры доступны только по явному действию пользователя."] = "Automatic drive checks and creation of Programs files/subfolders on USB are disabled. Auditing, repair, and structure creation are available only when explicitly requested.",
        ["Профиль: {0}"] = "Profile: {0}",
        ["Каталог приложений"] = "Applications catalog",
        ["Выбрать все"] = "Select all",
        ["Снять выбор"] = "Clear selection",
        ["Отметить все"] = "Select all",
        ["Только с файлами"] = "Files available only",
        ["Рекомендуемые профиля"] = "Profile recommendations",
        ["Сформировать очередь"] = "Build queue",
        ["Докачать выбранные"] = "Download selected missing apps",
        ["Добавить выбранные браузеры ({0})"] = "Add selected browsers ({0})",
        ["Включить Visual C++ Runtimes (install_all.bat)"] = "Include Visual C++ Runtimes (install_all.bat)",
        ["Тихая установка (только с проверенными ключами)"] = "Silent install (verified switches only)",
        ["Докачивать отсутствующие с оф. сайтов (при ошибке — пропуск)"] = "Download missing apps from official sites (skip on error)",
        ["Открыть папку программы"] = "Open app folder",
        ["Папка"] = "Folder",
        ["Реком."] = "Recommended",
        ["Требует прав администратора"] = "Requires administrator privileges",
        ["Нажатие создаст очередь без немедленного запуска. Перед установкой потребуется отдельное подтверждение."] = "This builds the queue without starting it. A separate confirmation is required before installation.",
        ["Перейти к очереди ({0})"] = "Open queue ({0})",
        ["Докачать недостающие"] = "Download missing",
        ["История установок пока пуста"] = "Installation history is empty",
        ["Очередь установки пуста"] = "The installation queue is empty",
        ["Запустить очередь"] = "Start queue",
        ["Остановить после текущего"] = "Stop after current item",
        ["Очистить очередь"] = "Clear queue",
        ["Повторить ошибки"] = "Retry failed items",
        ["Удалить из очереди"] = "Remove from queue",
        ["Убрать завершённые"] = "Remove completed",
        ["Настройки профиля"] = "Profile settings",
        ["Профили"] = "Profiles",
        ["Вверх"] = "Move up",
        ["Вниз"] = "Move down",
        ["Профиль"] = "Profile",
        ["Сканирование папки Programs/"] = "Scan Programs/ folder",
        ["Сканировать снова"] = "Scan again",
        ["Новых незарегистрированных программ в Programs не обнаружено."] = "No new unregistered apps found in Programs.",
        ["Пассивное сканирование папки Programs/"] = "Passive scan of Programs/ folder",
        ["Все добавленные программы по умолчанию запускаются БЕЗ прав администратора."] = "Apps are launched without administrator privileges by default.",
        ["Открыть корень USB"] = "Open USB root",
        ["Папка Programs"] = "Programs folder",
        ["СТРУКТУРА КАТАЛОГОВ USB"] = "USB FOLDER STRUCTURE",
        ["ОБРАЗЫ ISO (КОРЕНЬ USB / VENTOY)"] = "ISO IMAGES (USB ROOT / VENTOY)",
        ["ИНСТРУМЕНТЫ USB / ISO (RUFUS / VENTOY)"] = "USB / ISO TOOLS (RUFUS / VENTOY)",
        ["Автоопределение относительно Luma-ToolKit.exe без привязки к букве диска"] = "Automatically resolved relative to Luma-ToolKit.exe, independent of drive letter",
        ["Свободно"] = "Free",
        ["Создать недостающие папки"] = "Create missing folders",
        ["Проверить SHA-256 и подпись"] = "Verify SHA-256 and signature",
        ["Проверить SHA-256 и цифровую подпись"] = "Verify SHA-256 and digital signature",
        ["Открыть официальный сайт разработчика"] = "Open developer's official website",
        ["Найти в сети"] = "Find online",
        ["Найти / Скачать"] = "Find / Download",
        ["Найти и скачать официальную версию из интернета"] = "Find and download the official version",
        ["Открыть в Проводнике"] = "Open in File Explorer",
        ["Редактировать"] = "Edit",
        ["Редактировать карточку"] = "Edit app card",
        ["Удалить карточку (файлы на USB сохраняются)"] = "Remove app card (USB files are kept)",
        ["Удалить из каталога (без удаления файлов)"] = "Remove from catalog (files are kept)",
        ["Сообщение"] = "Message",
        ["Подтверждение"] = "Confirmation",
        ["Подтвердить"] = "Confirm",
        ["Копировать"] = "Copy",
        ["Копировать инструкцию"] = "Copy instructions",
        ["Инструкция"] = "Instructions",
        ["Инструкция по папкам"] = "Folder guide",
        ["Открыть HOW_TO_ADD_APPS.txt"] = "Open HOW_TO_ADD_APPS.txt",
        ["Папка + автосканер"] = "Folder + auto-scan",
        ["Поиск и загрузка из сети"] = "Online search and download",
        ["Пошаговая инструкция"] = "Step-by-step guide",
        ["Полный текст (HOW_TO_ADD_APPS.txt)"] = "Full text (HOW_TO_ADD_APPS.txt)",
        ["Advanced (Продвинутый пользователь)"] = "Advanced (Power user)",
        ["Basic (Обычный пользователь)"] = "Basic (Everyday use)",
        ["Архитектура"] = "Architecture",
        ["Браузер"] = "Browser",
        ["Название программы *"] = "App name *",
        ["Главный исполняемый файл (относительный путь EXE / MSI / BAT)"] = "Primary executable (relative EXE / MSI / BAT path)",
        ["Корневая папка программы (path)"] = "App folder path",
        ["Краткое описание"] = "Short description",
        ["Запуск от имени администратора (UAC)"] = "Run as administrator (UAC)",
        ["Рабочая папка (пусто = папка EXE)"] = "Working folder (blank = EXE folder)",
        ["Поддерживает тихую установку"] = "Supports silent installation",
        ["Преобразовать пути в относительные"] = "Convert paths to relative paths",
        ["Эталонный SHA-256 (опционально)"] = "Expected SHA-256 (optional)",
        ["Название *"] = "Name *",
        ["Официальный сайт (HTTPS)"] = "Official website (HTTPS)",
        ["Прямая ссылка загрузки (только проверенная официальная, опционально)"] = "Direct download URL (verified official source only, optional)",
        ["Репозиторий GitHub (owner/repo)"] = "GitHub repository (owner/repo)",
        ["Примечания"] = "Notes",
        ["Установщику требуются права администратора"] = "Installer requires administrator privileges",
        ["Формат распространения"] = "Distribution format",
        ["Стабильный ID (slug)"] = "Stable ID (slug)",
        ["Единая папка:"] = "Shared folder:",
        ["Выбор ежедневного файла журнала"] = "Select daily log file",
        ["Журнал событий и ошибок"] = "Event and error log",
        ["Записи не найдены"] = "No entries found",
        ["Обновить журнал"] = "Refresh log",
        ["Очистить файл"] = "Clear file",
        ["События запуска программ и ошибки записываются в Data/Logs автоматически."] = "App launch events and errors are automatically logged to Data/Logs.",
        ["Не загружен"] = "Not downloaded",
        ["Установщик найден"] = "Installer found",
        ["Portable найден"] = "Portable found",
        ["Пакет найден"] = "Package found",
        ["Установлен"] = "Installed",
        ["Требуется обновление"] = "Update available",
        ["Файл не найден"] = "File not found",
        ["Открыть пакет"] = "Open package", ["Не найден"] = "Not found", ["Нет файла"] = "No file", ["Нет пакета"] = "No package",
        ["Встроен в Windows"] = "Built into Windows",
        ["Не найден в Windows"] = "Not found in Windows",
        ["Неизвестно"] = "Unknown",
        ["Интерактивная"] = "Interactive",
        ["Съёмный накопитель"] = "Removable drive",
        ["Диск лаунчера"] = "Launcher drive",
        ["Используется"] = "In use",
        ["Поиск и загрузка приложений из интернета"] = "Search and download apps from the internet",
        ["Активное хранилище"] = "Active storage",
        ["Резервная копия JSON"] = "JSON backup",
        ["Создать Programs/"] = "Create Programs/",
        ["Сканировать папку Programs"] = "Scan Programs folder",
        ["Найдено на USB"] = "Found on USB",
        ["Обнаружено на ПК"] = "Found on PC",
        ["Ожидает файлов"] = "Waiting for files",
        ["Готово к запуску"] = "Ready to launch",
        ["НЕ ЗАГРУЖЕНО"] = "NOT DOWNLOADED",
        ["USB-накопитель / Ventoy / ISO"] = "USB drive / Ventoy / ISO",
        ["USB-накопитель и Ventoy"] = "USB drive and Ventoy",
        ["Открыть папку браузера на USB"] = "Open browser folder on USB",
        ["Открыть папку на USB"] = "Open folder on USB",
        ["Открыть поиск официального сайта в Bing"] = "Search for the official website on Bing",
        ["Открыть поиск официального сайта в Google"] = "Search for the official website on Google",
        ["Профили — это логические фильтры/теги. Физическая папка Programs одна общая; переключение профиля не перемещает и не копирует файлы. Для пользовательских профилей назначайте тег профиля в карточке приложения."] = "Profiles are logical filters/tags. Programs uses one shared physical folder; switching profiles never moves or copies files. Assign profile tags on app cards for custom profiles.",
        ["1. Создайте папку, например Programs\\Development\\MyTool\\Portable\\\n2. Положите туда MyTool.exe (и DLL).\n3. Нажмите «Сканировать USB» в левом меню.\n4. Сканер определит категорию и тип. Отметьте и добавьте."] = "1. Create a folder, for example Programs\\Development\\MyTool\\Portable\\\n2. Place MyTool.exe (and its DLLs) there.\n3. Click Scan USB in the left menu.\n4. The scanner detects the category and type. Select the app and add it.",
        ["1. Нажмите «+ Добавить» вверху окна.\n2. Задайте название, профили и тип (Portable / Installer / Package).\n3. Выберите файл через «Обзор...» — путь автоматически станет относительным (../Programs/...).\n4. Папка создастся автоматически."] = "1. Click + Add at the top of the window.\n2. Set the name, profiles, and type (Portable / Installer / Package).\n3. Choose a file with Browse...; its path is made relative automatically (../Programs/...).\n4. The folder is created automatically.",
        ["1. Откройте «Источники (sources)».\n2. Введите название программы или Winget ID (например 7zip.7zip, Valve.Steam) либо owner/repo на GitHub.\n3. Нажмите «Найти релиз» → подтвердите загрузку (с проверкой SHA-256 и подписи)."] = "1. Open Sources.\n2. Enter an app name or Winget ID (for example 7zip.7zip or Valve.Steam), or a GitHub owner/repo.\n3. Click Find release and confirm the download after reviewing its SHA-256 and signature.",
        ["<ДИСК>:\\Programs\\<Категория>\\<ИмяПрограммы>\\<Тип>\\файл.exe"] = "<DRIVE>:\\Programs\\<Category>\\<AppName>\\<Type>\\file.exe",
        ["Отменить"] = "Cancel",
        ["Весь каталог"] = "Entire catalog",
        ["В каталоге"] = "In catalog",
        ["На USB / ПК"] = "On USB / PC",
        ["Добавить в очередь установки"] = "Add to installation queue",
        ["Запустить от имени администратора"] = "Run as administrator",
        ["Запуск от имени администратора"] = "Run as administrator",
        ["Исполняемый файл пакета:"] = "Package executable:",
        ["Копировать относительный путь"] = "Copy relative path",
        ["Назначить главным EXE в apps.json"] = "Set as primary EXE in apps.json",
        ["Найти / скачать в интернете"] = "Find / download online",
        ["Открыть каталог"] = "Open catalog",
        ["Переключить порядок сортировки"] = "Toggle sort order",
        ["Проверить SHA-256 и подпись Windows"] = "Verify SHA-256 and Windows signature",
        ["Редактировать источник"] = "Edit source",
        ["Профили..."] = "Profiles...",
        ["Бэкап конфигов"] = "Back up configuration",
        ["Только проверенные официальные источники: прямые ссылки, GitHub Releases API и Microsoft winget-pkgs (с SHA-256)."] = "Verified official sources only: direct links, GitHub Releases API, and Microsoft winget-pkgs (with SHA-256).",
        ["Разрешить альтернативные источники (SoftPortal) — только при явном выборе пользователя"] = "Allow alternative sources (SoftPortal) only when explicitly selected",
        ["Приоритет"] = "Priority",
        ["Сайт"] = "Website",
        ["Скачать / Релиз"] = "Download / Release",
        ["Альтернативная ссылка (SoftPortal, опционально)"] = "Alternative link (SoftPortal, optional)",
        ["Издатель:"] = "Publisher:",
        ["Остановить"] = "Stop",
        ["Очистить результаты"] = "Clear results",
        ["Найти актуальный официальный релиз (прямой URL / GitHub / winget-pkgs) и скачать с подтверждением"] = "Find the latest official release (direct URL / GitHub / winget-pkgs) and download after confirmation",
        ["Альтернативный источник (по запросу)"] = "Alternative source (on request)",
        ["ID источника (из sources.json)"] = "Source ID (from sources.json)",
        ["ID в Microsoft Winget"] = "Microsoft Winget ID",
        ["ID (совпадает с apps.json)"] = "ID (matches apps.json)",
        ["Добавить выбранные браузеры"] = "Add selected browsers",
        ["Выбор браузеров"] = "Browser selection",
        ["Доступные браузеры (множественный выбор)"] = "Available browsers (multi-select)",
        ["Отметьте один или несколько браузеров для текущего профиля. Автоматическая установка всех браузеров сразу отключена. Выбор сохраняется отдельно для Basic и Advanced."] = "Select one or more browsers for the current profile. Installing every browser automatically is disabled. The selection is saved separately for Basic and Advanced.",
        ["Выбор браузеров (Shared — один комплект на USB для обоих профилей)"] = "Browser selection (Shared — one copy on USB for both profiles)",
        ["Поисковые системы"] = "Search engines",
        ["Отдельный подраздел веб-поисковиков (не являются браузерами). Открываются в выбранном браузере:"] = "Search engines are separate from browsers and open in the selected browser:",
        ["Открывать в:"] = "Open in:",
        ["Системный браузер Windows (определяется автоматически)"] = "Windows default browser (detected automatically)",
        ["Портативная ✓"] = "Portable ✓",
        ["Установщик ✓"] = "Installer ✓",
        ["+ Добавить"] = "+ Add",
        ["+ В каталог"] = "+ Add to catalog",
        ["+ Добавить из Центра"] = "+ Add from Install Center",
        ["Найти и скачать отсутствующие на флешке программы активного профиля с официальных сайтов. При недоступности сервера приложение пропускается."] = "Find and download missing apps for the active profile from official sites. Apps are skipped if a server is unavailable.",
        ["Докачать недостающие (профиль)"] = "Download missing apps (profile)",
        ["Докачать все отсутствующие программы всего каталога (54 записи). Пользовательские файлы (StarDesk, Office, install_all.bat) пропускаются."] = "Download all missing apps in the catalog (54 entries). Custom files (StarDesk, Office, install_all.bat) are skipped.",
        ["Загрузки требуют предварительного просмотра размера/хоста и никогда не запускаются автоматически"] = "Downloads require reviewing the size and host and are never launched automatically",
        ["Если файла нет на флешке — докачать с официального сайта (при ошибке сервера перейти к следующему)"] = "If the file is missing from USB, download it from the official site (skip to the next app if the server fails)",
        ["При отсутствии файла на USB загружать с проверенного официального источника. Если сервер не отвечает — автоматически пропускать к следующему приложению."] = "If the USB file is missing, download it from a verified official source. Automatically skip to the next app if the server is unavailable.",
        ["Останавливает запуск следующих элементов. Текущий установщик завершит работу штатно и не будет убит принудительно."] = "Stops subsequent items. The current installer will finish normally and will not be force-terminated.",
        ["Ежедневные логи"] = "Daily logs",
        ["После запуска очереди установки или Visual C++ Runtimes записи сохранятся в Data/Logs/install-history.json."] = "After running the installation queue or Visual C++ Runtimes, records are saved to Data/Logs/install-history.json.",
        ["В папке Scripts пока нет файлов."] = "There are no files in the Scripts folder yet.",
        ["Файлы из папки ../Scripts/ на USB-флешке."] = "Files from the ../Scripts/ folder on the USB drive.",
        ["Файлы"] = "Files",
        ["Папка Scripts/"] = "Scripts folder",
        ["Запустить скрипт"] = "Run script",
        ["Открыть .cmd"] = "Open .cmd",
        ["Предпросмотр скрипта (только чтение)"] = "Script preview (read-only)",
        ["Предпросмотр install_all.bat (только чтение)"] = "install_all.bat preview (read-only)",
        ["Журнал выполнения install_all.bat"] = "install_all.bat execution log",
        ["Запустить install_all.bat"] = "Run install_all.bat",
        ["Проверьте содержимое скрипта перед подтверждением запуска. Лаунчер запускает его из собственной папки без слепой отправки Enter."] = "Review the script before confirming. The launcher runs it from its own folder without blindly sending Enter.",
        ["Предупреждения проверки пакета:"] = "Package inspection warnings:",
        ["Размер:"] = "Size:",
        ["Файлов внутри пакета"] = "Files in package",
        ["Каталог:"] = "Directory:",
        ["Открыть файл лога"] = "Open log file",
        ["Изменения сохраняются в profiles.json. Общий каталог Programs остаётся единым."] = "Changes are saved to profiles.json. The Programs catalog remains shared.",
        ["Список профилей"] = "Profile list",
        ["Сделать по умолчанию"] = "Set as default",
        ["— логические теги для общего каталога Programs"] = "— logical tags for the shared Programs catalog",
        ["Ключ (стабильный идентификатор)"] = "Key (stable identifier)",
        ["Категория (без Shared/Basic/Advanced)"] = "Category (not Shared/Basic/Advanced)",
        ["Пояснение по формату (напр. Steam)"] = "Distribution format notes (e.g. Steam)",
        ["Указывайте только проверенные официальные адреса. Прямая ссылка загрузки опциональна."] = "Use verified official URLs only. A direct download URL is optional.",
        ["Главный EXE/MSI для второго варианта (относительный путь)"] = "Primary EXE/MSI for the second variant (relative path)",
        ["Есть второй вариант (например, Portable + Installer)"] = "Has a second variant (for example, Portable + Installer)",
        ["Доп. профили (через запятую, для пользовательских профилей)"] = "Additional profiles (comma-separated; for custom profiles)",
        ["Принадлежность к профилям *"] = "Assigned profiles *",
        ["Проверенные ключи тихой установки"] = "Verified silent-install switches",
        ["Рекомендуемая"] = "Recommended",
        ["Тип варианта"] = "Variant type",
        ["Отн."] = "Relative",
        ["Включить брандмауэр"] = "Enable firewall",
        ["Быстрая диагностика"] = "Quick diagnostics",
        ["Глубокая проверка (DISM + SFC)"] = "Deep scan (DISM + SFC)",
        ["Контекстное меню"] = "Context menu",
        ["Конфиденциальность и телеметрия"] = "Privacy and telemetry",
        ["Быстрые настройки Windows"] = "Windows quick settings",
        ["Проводник и внешний вид"] = "File Explorer and appearance",
        ["Показать / скрыть системные настройки"] = "Show / hide system settings",
        ["Показать все программы →"] = "Show all apps →",
        ["Выбрать ежедневный файл журнала"] = "Select daily log file",
        ["Очистить историю"] = "Clear history",
        ["Буква диска"] = "Drive letter",
        ["МЕТКА ТОМа"] = "VOLUME LABEL",
        ["ФАЙЛОВАЯ СИСТЕМА"] = "FILE SYSTEM",
        ["ТИП"] = "TYPE",
        ["Автопроверка USB-дисков"] = "Automatic USB drive checks",
        ["Файлов"] = "Files",
        ["Безопасные настройки, которые можно применить массово. Перед изменениями сохраняется исходное значение."] = "Safe settings that can be applied in bulk. Original values are backed up before changes.",
        ["Нативные твики внутри Luma-ToolKit: безопасные изменения по подтверждению, резервная копия и откат."] = "Native Luma-ToolKit tweaks: safe changes with confirmation, backup, and rollback.",
        ["Проверки состояния системы (только чтение). Глубокая проверка запускает DISM /RestoreHealth и SFC /scannow и может занять много времени."] = "Read-only system checks. Deep scan runs DISM /RestoreHealth and SFC /scannow and may take a long time.",
        ["Проверки состояния системы (только чтение)"] = "Read-only system checks",
        ["Применить все безопасные"] = "Apply all safe tweaks",
        ["Применить рекомендуемые"] = "Apply recommended",
        ["Откатить всё"] = "Restore all",
        ["Откатить"] = "Restore",
        ["Создание или исправление папок и HOW_TO_ADD_APPS.txt выполняется только отдельными явными действиями пользователя; существующие файлы не перезаписываются."] = "Folders and HOW_TO_ADD_APPS.txt are created or repaired only after a separate explicit user action; existing files are never overwritten.",
        ["Рабочую папку программ можно выбрать вручную; пути в apps.json остаются относительными (../Programs/...)."] = "The app folder can be selected manually; paths in apps.json remain relative (../Programs/...).",
        ["+ Добавить источник"] = "+ Add source",
        ["EXE/MSI найдено"] = "EXE/MSI found",
        ["· Размер:"] = "· Size:", ["· ФС:"] = "· File system:", ["· Файлов:"] = "· Files:", ["· свободно"] = "· free",
        ["Автоматически скачать недостающие программы профиля с официальных сайтов. При ошибке сервера программа пропускается и загрузка идёт дальше."] = "Automatically download missing apps in the profile from official sites. If a server fails, the app is skipped and the queue continues.",
        ["Альт. площадка"] = "Alt. source", ["Аргументы обычного запуска"] = "Regular launch arguments",
        ["Быстрый запуск доступных программ или добавление в очередь установки"] = "Quickly launch available apps or add them to the installation queue",
        ["В WINDOWS"] = "ON WINDOWS", ["В ПРОФИЛЕ"] = "IN PROFILE", ["Вернуть диск USB"] = "Return to USB drive",
        ["Выбрано браузеров"] = "Browsers selected", ["Выше"] = "Move up", ["Досоздать папки"] = "Create missing folders",
        ["Закрыть (Alt+F4)"] = "Close (Alt+F4)", ["Издатель (Publisher)"] = "Publisher",
        ["Инструкция (пути)"] = "Path guide", ["Инструкция: как добавить свои приложения"] = "Guide: adding your own apps",
        ["Инструкция: структура папок и добавление своих приложений"] = "Guide: folder structure and adding your own apps",
        ["Инфо"] = "Info", ["Категория:"] = "Category:", ["Лицензия"] = "License", ["Метка (опционально)"] = "Label (optional)", ["Метка:"] = "Label:",
        ["Ниже"] = "Move down", ["Обновить состояния"] = "Refresh status", ["Открыть"] = "Open",
        ["Относительный путь (внутри набора):"] = "Relative path (within package):", ["Папка/путь второго варианта (опционально)"] = "Second variant folder/path (optional)",
        ["Повтор"] = "Retry", ["Подробно о USB / ISO"] = "USB / ISO details", ["Правило размещения файлов"] = "File placement rules",
        ["Применить"] = "Apply", ["Пример для приложений без Portable-версии (Steam)"] = "Example for apps without a Portable version (Steam)",
        ["Проверить"] = "Inspect", ["Путь к скрипту"] = "Script path", ["Резервный режим: Win10Tweaker.cmd"] = "Fallback mode: Win10Tweaker.cmd",
        ["СПОСОБ 1 · СКАНЕР"] = "METHOD 1 · SCANNER", ["СПОСОБ 2 · ВРУЧНУЮ"] = "METHOD 2 · MANUAL", ["СПОСОБ 3 · ИНТЕРНЕТ"] = "METHOD 3 · ONLINE",
        ["Сеть / адаптеры"] = "Network / adapters", ["Система и производительность"] = "System and performance", ["Системные настройки"] = "System settings",
        ["Скрыть системные настройки"] = "Hide system settings", ["Скрипт:"] = "Script:", ["Создать все папки v2.2"] = "Create all folders v2.2",
        ["Создать точку восстановления"] = "Create a restore point", ["Состояние модулей"] = "Component status", ["Таблица путей (53 папки)"] = "Path table (53 folders)",
        ["УСТАНОВЩИКИ"] = "INSTALLERS", ["Удалить из sources.json"] = "Remove from sources.json", ["Удалить старые"] = "Delete old items",
        ["Файл Programs\\HOW_TO_ADD_APPS.txt создаётся только по отдельному явному действию пользователя; существующий файл не перезаписывается."] = "Programs\\HOW_TO_ADD_APPS.txt is created only after a separate explicit user action; an existing file is never overwritten.",
        ["Эталонный SHA-256 (64 hex-символа, опционально)"] = "Expected SHA-256 (64 hex characters, optional)", ["по умолчанию"] = "by default", ["из"] = "of",
        ["установщик .exe / .msi. Например, Steam НЕ имеет официальной Portable-версии — кладите SteamSetup.exe в Other\\Steam\\Installer\\!"] = "an .exe / .msi installer. Steam has no official Portable version; put SteamSetup.exe in Other\\Steam\\Installer\\!",
        ["комплектная папка со множеством DLL/конфигов (Office Pro Plus, DDU, Total Commander, Revo Uninstaller Pro). Копируйте целиком!"] = "a complete folder containing DLLs/configuration files (Office Pro Plus, DDU, Total Commander, Revo Uninstaller Pro). Copy the entire folder!",
        ["портативная программа, запускается прямо с USB/диска со своим WorkingDirectory."] = "a portable app that runs directly from USB or disk using its own working directory.",
        ["все программы лежат в одной общей папке Programs (без отдельных физических папок профилей). Профили настраиваются внутри приложения и используют общий каталог."] = "all apps are stored in one shared Programs folder (there are no separate physical profile folders). Profiles are configured in the app and use the shared catalog.",
        ["• Автоматическая проверка дисков при запуске и автосоздание структуры Programs отключены.\n• Нажмите «Проверить диски», чтобы вручную и без записи проверить папки Programs на съёмных накопителях.\n• Создание или исправление папок и HOW_TO_ADD_APPS.txt выполняется только отдельными явными действиями пользователя; существующие файлы не перезаписываются.\n• Рабочую папку программ можно выбрать вручную; пути в apps.json остаются относительными (../Programs/...)."] = "• Automatic drive checks on startup and automatic Programs structure creation are disabled.\n• Click Check Drives to inspect Programs folders on removable drives manually without writing to them.\n• Folder creation/repair and HOW_TO_ADD_APPS.txt generation require separate explicit actions; existing files are never overwritten.\n• Choose the app storage folder manually; apps.json paths remain relative (../Programs/...).",
        ["⚠ Defender/UAC/SmartScreen/Windows Update/защита системы/BCD — это реальные изменения безопасности. Перед использованием создайте точку восстановления. Откат доступен, но при поломке системы может потребоваться ручное восстановление."] = "⚠ Defender/UAC/SmartScreen/Windows Update/system protection/BCD changes affect real security settings. Create a restore point first. Rollback is available, but manual recovery may be required if Windows is damaged.",
        ["Steam, Google Chrome, VS Code, WinRAR, qBittorrent и часть других программ не имеют официальной Portable-версии. В разделе «Источники (sources)» они отмечены бейджем «Только Installer (нет Portable)». Кнопка «Найти в сети» загрузит официальный SteamSetup.exe (с SHA-256 из Microsoft winget-pkgs или официального CDN Valve) прямо в Programs\\Other\\Steam\\Installer\\SteamSetup.exe."] = "Steam, Google Chrome, VS Code, WinRAR, qBittorrent, and some other apps have no official Portable version. They are marked Only Installer (no Portable) in Sources. Find Online downloads the official SteamSetup.exe (with SHA-256 from Microsoft winget-pkgs or Valve's official CDN) directly to Programs\\Other\\Steam\\Installer\\SteamSetup.exe.",
        ["Безопасность: твики применяются только по вашему действию. Перед массовыми изменениями создайте точку восстановления. Резервная копия исходных значений хранится в Data/Tweaker/backup.json (рядом с лаунчером). Для системных действий может потребоваться запуск Luma-ToolKit от имени администратора."] = "Security: tweaks run only when you request them. Create a restore point before applying changes in bulk. Original values are backed up to Data/Tweaker/backup.json beside the launcher. Some system actions may require running Luma-ToolKit as administrator.",
        ["Если файла нет на флешке, скачать его с официального сайта (GitHub / winget-pkgs / оф. URL). При недоступности сервера — пропустить и перейти к следующему приложению."] = "If the file is missing from USB, download it from the official site (GitHub / winget-pkgs / official URL). Skip to the next app if the server is unavailable.",
        ["Используются только задокументированные официальные ключи (Firefox /S, VS Code /VERYSILENT, WinRAR /S, qBittorrent /S). Остальные установщики запускаются интерактивно."] = "Only documented official switches are used (Firefox /S, VS Code /VERYSILENT, WinRAR /S, qBittorrent /S). Other installers run interactively.",
        ["Классическое меню Windows 11 и пункт «Завершить задачу». После применения может потребоваться перезапуск Проводника или выход из системы."] = "Classic Windows 11 context menu and End task option. Restart File Explorer or sign out for changes to take effect.",
        ["Кнопка «+ Добавить» (Ctrl+N)"] = "+ Add button (Ctrl+N)",
        ["Нажмите «Проверить диски»: накопители с Programs/ (в том числе USB, определённые как Fixed) можно выбрать кнопкой «Использовать». Выбор ничего не записывает на диск."] = "Click Check Drives to inspect drives with Programs/ (including USB drives detected as Fixed), then choose Use this drive. Selection does not write to the drive.",
        ["Настройки отображения Проводника и панели задач. Часть изменений видна после перезапуска Проводника."] = "File Explorer and taskbar appearance settings. Some changes take effect after restarting File Explorer.",
        ["Общие твики системы. Пункт питания переключает на схему «Высокая производительность»; гибернация отключает hiberfil.sys."] = "General system tweaks. The power option selects the High performance plan; hibernation disables hiberfil.sys.",
        ["Оригинальный скрипт оставлен как резервный вариант. Основные функции перенесены в нативный интерфейс выше."] = "The original script remains as a fallback. Its main features are now available in the native interface above.",
        ["Открывает встроенные страницы Windows (ms-settings / системные оснастки). Ничего не меняет автоматически."] = "Opens built-in Windows pages (ms-settings / system tools). Nothing is changed automatically.",
        ["Перейдите в «Центр установки» или «Браузеры», отметьте нужные программы и нажмите «Сформировать очередь»."] = "Go to Install Center or Browsers, select the apps you need, and click Build Queue.",
        ["Подсказка: положите Rufus/Ventoy на USB (Programs/BootTools/Rufus/Portable/ или Programs/BootTools/Ventoy/Portable/) — Luma-ToolKit обнаружит их автоматически."] = "Tip: place Rufus/Ventoy on USB (Programs/BootTools/Rufus/Portable/ or Programs/BootTools/Ventoy/Portable/); Luma-ToolKit will detect them automatically.",
        ["Проверить SHA-256 и подпись локального файла"] = "Verify local file SHA-256 and signature",
        ["Системные параметры Windows. Применяются по нажатию, резервная копия сохраняется автоматически."] = "Windows system settings. Changes are applied only when clicked, and a backup is saved automatically.",
        ["Скачать только отсутствующие на флешке из отмеченных приложений без немедленного запуска установки."] = "Download only the selected apps missing from USB without starting their installation.",
        ["Файлы внутри пакета"] = "Files in package",
        ["Пакет Microsoft Office Professional Plus (сохраняйте всю папку пакета с DLL и конфигурацией). Пользовательский файл (лицензионный пакет пользователя)."] = "Microsoft Office Professional Plus bundle (keep the entire folder with its DLLs and configuration). User-supplied licensed package.",
        ["Удалённый рабочий стол и дистанционный доступ StarDesk Remote. Пользовательский файл (добавляется на USB вручную)."] = "StarDesk Remote desktop and remote access. User-supplied files must be copied to USB manually.",
        ["Игровой клиент и библиотека Steam (Valve)."] = "Steam game client and library by Valve.",
        ["Свободный торрент-клиент с открытым исходным кодом без рекламы."] = "Free, open-source BitTorrent client with no ads.",
        ["Лёгкая утилита мониторинга и очистки системного кэша ОЗУ."] = "Lightweight utility for monitoring and clearing the system memory cache.",
        ["Быстрый мессенджер Telegram Desktop (портативная версия или установщик)."] = "Fast Telegram Desktop messenger (portable version or installer).",
        ["Яндекс Браузер на базе Chromium с защитой Protect."] = "Yandex Browser, based on Chromium and featuring Protect security.",
        ["Свободный браузер Mozilla Firefox с усиленной защитой приватности."] = "Free Mozilla Firefox browser with enhanced privacy protection.",
        ["Приватный браузер DuckDuckGo для Windows с блокировкой трекеров."] = "DuckDuckGo privacy browser for Windows with tracker blocking.",
        ["Браузер для анонимного доступа через сеть Tor."] = "Browser for anonymous access through the Tor network.",
        ["Быстрый Chromium-браузер со встроенной защитой Brave Shields."] = "Fast Chromium browser with built-in Brave Shields protection.",
        ["Браузер Google Chrome (автономный или онлайн-установщик)."] = "Google Chrome browser (offline or online installer).",
        ["Встроенный системный браузер Windows 10/11 (определяется автоматически)."] = "Built-in Windows 10/11 browser (detected automatically).",
        ["Обычный пользователь"] = "Everyday user", ["Продвинутый пользователь"] = "Advanced user",
        ["Базовый повседневный набор: общие программы, выбранные браузеры, WinRAR, Happ и Visual C++ Runtimes."] = "Everyday essentials: shared apps, selected browsers, WinRAR, Happ, and Visual C++ Runtimes.",
        ["Расширенный набор специалиста: диагностика ПК, бенчмарки, утилиты диска и GPU, разработка, сети и администрирование."] = "An expanded toolkit for professionals: PC diagnostics, benchmarks, disk and GPU utilities, development, networking, and administration.",
        ["Единый каталог: можно фильтровать по тегам Basic / Advanced."] = "Unified catalog: filter apps by Basic / Advanced tags.",
        ["Выбирайте нужные браузеры вручную — массовая автоустановка всех браузеров отключена"] = "Select browsers manually; automatic bulk installation of all browsers is disabled.",
        ["Последовательное выполнение без принудительного закрытия запущенных установщиков"] = "Installers run sequentially and are never force-closed.",
        ["Журнал всех запусков установщиков и Visual C++ Runtimes (Data/Logs/install-history.json)"] = "Log of installer and Visual C++ Runtimes runs (Data/Logs/install-history.json)",
        ["Приоритет: Официальный сайт → SoftPortal (только вручную) → Локальный файл USB"] = "Priority: official website → SoftPortal (manual only) → local USB file",
        ["Папка ../Scripts/ (0 файлов)"] = "../Scripts/ folder (0 files)",
        ["Очередь готова к настройке"] = "Queue ready to configure", ["Выберите программы в Центре установки или добавьте из раздела Браузеры."] = "Select apps in Install Center or add them from Browsers.",
        ["Добавьте программы из Центра установки или раздела Браузеры."] = "Add apps from Install Center or Browsers.", ["Очередь очищена"] = "Queue cleared",
        ["Не удалось сохранить profiles.json."] = "Could not save profiles.json.",
        ["Не удалось запустить программу"] = "Could not launch the app", ["Не удалось подготовить Portable-копию"] = "Could not prepare the Portable copy", ["Ошибка запуска файла пакета"] = "Package file launch error",
        ["Запуск заблокирован — ошибка проверки"] = "Launch blocked — verification error", ["Запуск заблокирован проверкой безопасности"] = "Launch blocked by security verification",
        ["Нет связанной карточки"] = "No linked app card", ["Альтернативные источники отключены"] = "Alternative sources are disabled",
        ["Прямая ссылка не указана"] = "No direct link provided", ["Проверка источника не удалась"] = "Source verification failed",
        ["install_all.bat не найден"] = "install_all.bat not found", ["Ошибка распаковки ZIP"] = "ZIP extraction error",
        ["Точка восстановления"] = "Restore point", ["Не удалось создать точку восстановления."] = "Could not create a restore point.",
        ["Ошибка при создании точки восстановления."] = "Error creating a restore point.", ["Брандмауэр"] = "Firewall",
        ["Не удалось включить брандмауэр."] = "Could not enable the firewall.", ["Ошибка при включении брандмауэра."] = "Error enabling the firewall.",
        ["Скрипт твикера не найден"] = "Tweaker script not found", ["Не удалось запустить твикер"] = "Could not launch the tweaker",
        ["Не удалось развернуть скрипт"] = "Could not deploy the script",
        ["Автоматический запуск при ошибке проверки запрещён."] = "Automatic launch is blocked when verification fails.",
        ["Архиватор WinRAR для форматов RAR, ZIP, 7Z и других архивов."] = "WinRAR archiver for RAR, ZIP, 7Z, and other archive formats.",
        ["Сетевой прокси-клиент Happ для повседневной работы."] = "Happ proxy client for everyday networking.",
        ["Комплект Microsoft Visual C++ Redistributable All-in-One (Jul 2025) — запуск install_all.bat из собственной папки после просмотра. Пользовательский скрипт install_all.bat (добавляется на USB вручную)."] = "Microsoft Visual C++ Redistributable All-in-One (July 2025). Review install_all.bat, then run it from its folder. The user-supplied script must be copied to USB manually.",
        ["Портативная утилита для форматирования и создания загрузочных USB-накопителей."] = "Portable utility for formatting USB drives and creating bootable media.",
        ["Минималистичная портативная утилита записи и повтора действий мыши и клавиатуры."] = "Minimal portable utility for recording and replaying mouse and keyboard actions.",
        ["Редактор исходного кода Visual Studio Code (Microsoft)."] = "Visual Studio Code source code editor by Microsoft.",
        ["Установщик Happ Desktop x64 для продвинутой сетевой настройки."] = "Happ Desktop x64 installer for advanced network configuration.",
        ["Менеджер приложений Android для Windows через ADB."] = "Android app manager for Windows using ADB.",
        ["Display Driver Uninstaller — чистое удаление драйверов видеокарт NVIDIA/AMD/Intel."] = "Display Driver Uninstaller cleanly removes NVIDIA, AMD, and Intel graphics drivers.",
        ["Мониторинг, управление вентиляторами и настройка видеокарты."] = "GPU monitoring, fan control, and graphics card tuning.",
        ["Мощный диспетчер задач, анализ процессов, служб, потоков и сетевой активности. Официально переименован в System Informer (systeminformer.com)."] = "Powerful task manager for analyzing processes, services, threads, and network activity. Renamed to System Informer (systeminformer.com).",
        ["Графический клиент SFTP, FTP, WebDAV, S3 и SCP для Windows."] = "Graphical Windows client for SFTP, FTP, WebDAV, S3, and SCP.",
        ["Просмотр и тонкая настройка профилей драйвера NVIDIA."] = "View and fine-tune NVIDIA driver profiles.",
        ["Диагностика состояния SMART, износа и температуры HDD/SSD/NVMe."] = "Check SMART health, wear, and temperature for HDDs, SSDs, and NVMe drives.",
        ["Удаление программ с поиском остаточных файлов и ключей (сохраняйте комплект целиком)."] = "Uninstalls programs and searches for leftover files and registry keys (keep the complete package).",
        ["Двухпанельный файловый менеджер (сохраняйте плагины, DLL и wincmd.ini)."] = "Dual-pane file manager (keep its plugins, DLLs, and wincmd.ini).",
        ["Сводная информация о комплектующих и датчиках ПК."] = "Summary of PC components and sensors.",
        ["Быстрая проверка USB-флешек на поддельный объём (GRC)."] = "Quickly test USB flash drives for counterfeit capacity (GRC).",
        ["Полная проверка реального объёма и битых блоков USB/SD-накопителей."] = "Verify the actual capacity of USB/SD drives and detect bad blocks.",
        ["Графический стресс-тест и бенчмарк Unigine Heaven."] = "Unigine Heaven graphics stress test and benchmark.",
        ["Подробная диагностика и сенсоры видеокарты (TechPowerUp)."] = "Detailed GPU diagnostics and sensors (TechPowerUp).",
        ["Диагностика процессора, материнской платы, таймингов ОЗУ и кэша (CPUID)."] = "Diagnose the CPU, motherboard, memory timings, and cache (CPUID).",
        ["Глубокий аппаратный анализ, логирование датчиков и мониторинг системы."] = "In-depth hardware analysis, sensor logging, and system monitoring.",
        ["Восстановление случайно удалённых файлов с дисков и USB-карт."] = "Recover accidentally deleted files from drives and USB cards.",
        ["Классический графический бенчмарк DirectX 11 (Futuremark / UL)."] = "Classic DirectX 11 graphics benchmark (Futuremark / UL).",
        ["Лечащая утилита Dr.Web CureIt! для разовой антивирусной проверки (требует свежей загрузки с сайта)."] = "Dr.Web CureIt! on-demand antivirus scanner (download the latest copy from the website before use).",
        ["База знаний и редактор локальных Markdown-заметок Obsidian."] = "Obsidian knowledge base and local Markdown note editor.",
        ["Свободный кроссплатформенный клиент FTP, FTPS и SFTP."] = "Free cross-platform FTP, FTPS, and SFTP client.",
        ["Платформа модов и тонкой настройки интерфейса и поведения Windows 10/11."] = "Modding platform for customizing the interface and behavior of Windows 10/11.",
        ["Гипервизор для запуска виртуальных машин Windows, Linux и тестовых образов."] = "Hypervisor for running Windows and Linux virtual machines and test images.",
        ["Диагностика, тестирование поверхности, S.M.A.R.T. и обслуживание HDD/SSD/NVMe накопителей."] = "Drive diagnostics, surface testing, S.M.A.R.T. monitoring, and maintenance for HDDs, SSDs, and NVMe drives.",
        ["Полная диагностика оборудования, датчиков, кэша/памяти и стресс-тест стабильности ПК (официальная пробная/лицензионная версия)."] = "Comprehensive hardware, sensor, cache, and memory diagnostics plus PC stability stress tests (official trial/licensed edition).",
        ["Комплексный стресс-тест CPU, GPU, VRAM, RAM и блока питания с мониторингом ошибок (OCCT Personal)."] = "Comprehensive CPU, GPU, VRAM, RAM, and power supply stress test with error monitoring (OCCT Personal).",
        ["Официальная утилита Passcovery для восстановления паролей PDF-документов с ускорением на GPU (коммерческое ПО)."] = "Official Passcovery utility for recovering PDF document passwords with GPU acceleration (commercial software).",
        ["Официальная утилита Passcovery для восстановления паролей ZIP-архивов с ускорением на CPU/GPU (коммерческое ПО)."] = "Official Passcovery utility for recovering ZIP archive passwords with CPU/GPU acceleration (commercial software).",
        ["Универсальный официальный пакет Passcovery для восстановления паролей Office, PDF, ZIP/RAR и резервных копий."] = "Official Passcovery suite for recovering passwords from Office, PDF, ZIP/RAR files, and backups.",
        ["Эмулятор Android для Windows от NetEase с аппаратным ускорением и высокой частотой кадров."] = "NetEase Android emulator for Windows with hardware acceleration and high frame rates.",
        ["Лёгкий портативный WebSocket-прокси для стабильного подключения Telegram Desktop (GitHub Flowseal/tg-ws-proxy)."] = "Lightweight portable WebSocket proxy for reliable Telegram Desktop connectivity (GitHub Flowseal/tg-ws-proxy).",
        ["Свободная программа для записи экрана, захвата видео и онлайн-трансляций."] = "Free software for screen recording, video capture, and live streaming.",
        ["Свободный видеоконвертер и транскодер с поддержкой NVENC, QSV, VCN, x264, x265 и AV1."] = "Free video converter and transcoder supporting NVENC, QSV, VCN, x264, x265, and AV1.",
        ["Кроссплатформенный бенчмарк производительности CPU (и GPU в 2024+) от Maxon."] = "Cross-platform CPU (and, since 2024, GPU) performance benchmark by Maxon.",
        ["Инструмент для создания мультизагрузочной USB-флешки с ISO/WIM/IMG/VHD(x)/EFI."] = "Tool for creating multiboot USB drives with ISO/WIM/IMG/VHD(x)/EFI files.",
        ["Ошибка"] = "Error", ["Ошибка сохранения"] = "Save error", ["Только Installer (нет Portable)"] = "Installer only (no Portable version)",
        ["Есть Portable-версия"] = "Portable version available", ["Добавить в каталог"] = "Add to catalog",
        ["Не удалось открыть ссылку."] = "Could not open the link.", ["Ошибка загрузки."] = "Download failed.",
        ["Проверка SHA-256 и цифровой подписи Windows..."] = "Verifying SHA-256 and Windows digital signature...",
        ["Заблокировано · {blockReason}"] = "Blocked · {blockReason}", ["Не удалось сохранить профили."] = "Could not save profiles.",
        ["Не удалось обновить apps.json: {err}"] = "Could not update apps.json: {err}", ["Не указано"] = "Not specified",
        ["Не найден на USB"] = "Not found on USB", ["Только интерактивный режим"] = "Interactive mode only",
        ["В очереди"] = "Queued", ["Ожидает в очереди"] = "Waiting in queue", ["Выполняется..."] = "Running...", ["Успешно"] = "Succeeded",
        ["Копирование Portable-папки на рабочий стол..."] = "Copying Portable folder to the Desktop...",
        ["Перезагрузка"] = "Reboot required", ["Запущено*"] = "Launched*", ["Пропущено"] = "Skipped",
        ["Отменено"] = "Cancelled", ["Остановлено"] = "Stopped", ["Заблокировано"] = "Blocked"
    };

    private static string _language = "ru-RU";
    public static event EventHandler? LanguageChanged;
    public static string Language => _language;
    public static bool IsEnglish => _language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string? language)
    {
        string normalized = string.Equals(language, "en-US", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : "ru-RU";
        if (string.Equals(_language, normalized, StringComparison.OrdinalIgnoreCase)) return;
        _language = normalized;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
        if (Application.Current is { } app)
        {
            // Applying translated content can synchronously close or create dialogs. Iterate
            // a stable snapshot instead of the live WindowCollection.
            Window[] windows = app.Windows.Cast<Window>().ToArray();
            foreach (Window window in windows)
            {
                if (ReferenceEquals(window.Dispatcher, app.Dispatcher) && !window.Dispatcher.HasShutdownStarted)
                    ApplyToWindow(window);
            }
        }
    }

    public static string Translate(string? russianText)
    {
        if (string.IsNullOrEmpty(russianText) || !IsEnglish) return russianText ?? string.Empty;
        if (russianText.Contains('\n'))
        {
            string newline = russianText.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            return string.Join(newline, russianText.Split('\n').Select(line => Translate(line.TrimEnd('\r'))));
        }
        lock (TranslationCache)
        {
            if (TranslationCache.TryGetValue(russianText, out string? cached)) return cached;
        }
        if (English.TryGetValue(russianText, out string? english)) return Cache(russianText, english);

        Match catalogCount = Regex.Match(russianText, @"^Показано (\d+) из (\d+) программ профиля (.+)$");
        if (catalogCount.Success)
            return $"Showing {catalogCount.Groups[1].Value} of {catalogCount.Groups[2].Value} apps in profile {catalogCount.Groups[3].Value}";
        Match scriptsCount = Regex.Match(russianText, @"^Папка \.\./Scripts/ \((\d+) файлов\)$");
        if (scriptsCount.Success) return $"../Scripts/ folder ({scriptsCount.Groups[1].Value} files)";
        Match manageCount = Regex.Match(russianText, @"^Полный каталог: (\d+) записей \(Shared, Basic, Advanced\) · относительные пути$");
        if (manageCount.Success) return $"Full catalog: {manageCount.Groups[1].Value} entries (Shared, Basic, Advanced) · relative paths";

        Match settingsMessage = Regex.Match(russianText, @"^Не удалось (обновить|сохранить) apps\.json: (.+)$");
        if (settingsMessage.Success)
            return $"Could not {(settingsMessage.Groups[1].Value == "обновить" ? "update" : "save")} apps.json: {settingsMessage.Groups[2].Value}";
        settingsMessage = Regex.Match(russianText, @"^Не удалось создать папку: (.+)$");
        if (settingsMessage.Success) return $"Could not create the folder: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Не удалось очистить историю: (.+)$");
        if (settingsMessage.Success) return $"Could not clear history: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Для «(.+)» нет локального файла на USB для проверки\.$");
        if (settingsMessage.Success) return $"No local file for “{settingsMessage.Groups[1].Value}” was found on the USB drive for verification.";
        settingsMessage = Regex.Match(russianText, @"^Не удалось выполнить проверку SHA-256 / цифровой подписи для «(.+)»\.$");
        if (settingsMessage.Success) return $"Could not verify the SHA-256 hash / digital signature for “{settingsMessage.Groups[1].Value}”.";
        settingsMessage = Regex.Match(russianText, @"^Путь: (.+)$");
        if (settingsMessage.Success) return $"Path: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Файл: (.+)$");
        if (settingsMessage.Success) return $"File: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Поместите файл на USB в папку (.+) или проверьте раздел «Источники»\.$");
        if (settingsMessage.Success) return $"Place the file on the USB drive in the {settingsMessage.Groups[1].Value} folder or check Sources.";
        settingsMessage = Regex.Match(russianText, @"^Не удалось перечислить диски: (.+)$");
        if (settingsMessage.Success) return $"Could not enumerate drives: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Ошибка: (.+)$");
        if (settingsMessage.Success) return $"Error: {settingsMessage.Groups[1].Value}";
        settingsMessage = Regex.Match(russianText, @"^Файл (.+) не найден рядом с Luma-ToolKit\.exe\.$");
        if (settingsMessage.Success) return $"File {settingsMessage.Groups[1].Value} was not found beside Luma-ToolKit.exe.";
        if (string.Equals(russianText, "Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения.", StringComparison.Ordinal))
            return "Defaults restored. Click Save to apply.";
        if (string.Equals(russianText, "Не удалось открыть папку.", StringComparison.Ordinal)) return "Could not open the folder.";
        if (string.Equals(russianText, "Все стандартные папки Programs/, Runtimes/ и Scripts/ уже существуют.", StringComparison.Ordinal))
            return "All standard Programs/, Runtimes/, and Scripts/ folders already exist.";
        settingsMessage = Regex.Match(russianText, @"^Создано недостающих папок структуры USB (.+): (\d+)\.$");
        if (settingsMessage.Success) return $"Created {settingsMessage.Groups[2].Value} missing USB folders for version {settingsMessage.Groups[1].Value}.";

        Match portableCopy = Regex.Match(russianText, @"^Скопировано на рабочий стол: (.+)$");
        if (portableCopy.Success) return $"Copied to the Desktop: {portableCopy.Groups[1].Value}";
        portableCopy = Regex.Match(russianText, @"^Не удалось скопировать Portable-папку: (.+)$");
        if (portableCopy.Success) return $"Could not copy the Portable folder: {portableCopy.Groups[1].Value}";

        Match cardTooltip = Regex.Match(russianText, @"^Файл не найден: (.+)$");
        if (cardTooltip.Success) return $"File not found: {cardTooltip.Groups[1].Value}";
        cardTooltip = Regex.Match(russianText, @"^Запустить встроенный в Windows «(.+)»$");
        if (cardTooltip.Success) return $"Launch built-in Windows app “{cardTooltip.Groups[1].Value}”";
        cardTooltip = Regex.Match(russianText, @"^Запустить «(.+)» от имени администратора$");
        if (cardTooltip.Success) return $"Run “{cardTooltip.Groups[1].Value}” as administrator";
        cardTooltip = Regex.Match(russianText, @"^Запустить «(.+)» \((.+)\)$");
        if (cardTooltip.Success) return $"Launch “{cardTooltip.Groups[1].Value}” ({cardTooltip.Groups[2].Value})";
        Match argsTooltip = Regex.Match(russianText, @"^Аргументы запуска: (.*)$");
        if (argsTooltip.Success) return $"Launch arguments: {argsTooltip.Groups[1].Value}";

        Match toast = Regex.Match(russianText, @"^Добавлено в очередь: (.+)$");
        if (toast.Success) return $"Added to queue: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^«(.+)» уже находится в очереди\.$");
        if (toast.Success) return $"{toast.Groups[1].Value} is already in the queue.";
        toast = Regex.Match(russianText, @"^Не удалось открыть папку (.+)\.$");
        if (toast.Success) return $"Could not open folder {toast.Groups[1].Value}.";
        toast = Regex.Match(russianText, @"^Активное хранилище: (.+)$");
        if (toast.Success) return $"Active storage: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка чтения выбранного диска: (.+)$");
        if (toast.Success) return $"Error reading the selected drive: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка онлайн-поиска: (.+)$");
        if (toast.Success) return $"Online search error: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Обновлено: (\d+) из (\d+) доступно \((.+)\)\.$");
        if (toast.Success) return $"Updated: {toast.Groups[1].Value} of {toast.Groups[2].Value} available ({toast.Groups[3].Value}).";
        toast = Regex.Match(russianText, @"^На дисках с Programs/ автоматически создано недостающих папок: (\d+)\.$");
        if (toast.Success) return $"Created {toast.Groups[1].Value} missing folders on drives with Programs/.";
        toast = Regex.Match(russianText, @"^Возвращено хранилище USB рядом с Luma-ToolKit\.exe: (.+)$");
        if (toast.Success) return $"Switched back to USB storage beside Luma-ToolKit.exe: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^«(.+)» уже есть в каталоге apps\.json\.$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” is already in apps.json.";
        toast = Regex.Match(russianText, @"^Добавлено в каталог и sources\.json: (.+)$");
        if (toast.Success) return $"Added to the catalog and sources.json: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^«(.+)» добавлено в каталог!$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” added to the catalog!";
        toast = Regex.Match(russianText, @"^Запуск «(.+)» уже выполняется\.\.\.$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” is already running...";
        toast = Regex.Match(russianText, @"^Запуск (.+)\.\.\.$");
        if (toast.Success) return $"Launching {toast.Groups[1].Value}...";
        toast = Regex.Match(russianText, @"^Скопировано: (.+)$");
        if (toast.Success) return $"Copied: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Добавлено: (.+)$");
        if (toast.Success) return $"Added: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Сохранено: (.+)$");
        if (toast.Success) return $"Saved: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Удалено из каталога: (.+) \(файлы сохранены\)$");
        if (toast.Success) return $"Removed from catalog: {toast.Groups[1].Value} (files kept)";
        toast = Regex.Match(russianText, @"^Добавлено программ: (\d+)$");
        if (toast.Success) return $"Apps added: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Очередь остановится после текущего установщика \(активный процесс не прерывается\)\.$");
        if (toast.Success) return "The queue will stop after the current installer (the active process will not be interrupted).";
        toast = Regex.Match(russianText, @"^«(.+)» возвращена в очередь для повтора\.$");
        if (toast.Success) return $"“{toast.Groups[1].Value}” has been returned to the queue for retry.";
        toast = Regex.Match(russianText, @"^Ошибка: (.+)$");
        if (toast.Success) return $"Error: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Применено: (.+)$");
        if (toast.Success) return $"Applied: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Восстановлено: (.+)$");
        if (toast.Success) return $"Restored: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка отката: (.+)$");
        if (toast.Success) return $"Rollback error: {toast.Groups[1].Value}";
        toast = Regex.Match(russianText, @"^Ошибка применения твика\.$");
        if (toast.Success) return "Failed to apply tweak.";
        toast = Regex.Match(russianText, @"^Точка восстановления создана\.$");
        if (toast.Success) return "Restore point created.";
        toast = Regex.Match(russianText, @"^Брандмауэр включён\.$");
        if (toast.Success) return "Firewall enabled.";
        toast = Regex.Match(russianText, @"^Настройки сохранены в (.+)\.$");
        if (toast.Success) return $"Settings saved to {toast.Groups[1].Value}.";
        toast = Regex.Match(russianText, @"^Профиль «(.+)»");
        if (toast.Success) return $"Profile “{toast.Groups[1].Value}”" + russianText[toast.Length..];

        Match queueStatus = Regex.Match(russianText, @"^Выполняется очередь \((\d+)\)\.\.\.$");
        if (queueStatus.Success) return $"Running installation queue ({queueStatus.Groups[1].Value})...";
        queueStatus = Regex.Match(russianText, @"^Остановка после «(.+)»\.\.\.$");
        if (queueStatus.Success) return $"Stopping after “{queueStatus.Groups[1].Value}”...";
        queueStatus = Regex.Match(russianText, @"^Выполнение: (\d+) / (\d+) — (.+)$");
        if (queueStatus.Success) return $"Running: {queueStatus.Groups[1].Value} / {queueStatus.Groups[2].Value} — {queueStatus.Groups[3].Value}";
        if (string.Equals(russianText, "Очередь остановлена после текущего установщика", StringComparison.Ordinal)) return "Queue stopped after the current installer";
        if (string.Equals(russianText, "Выполнение очереди завершено", StringComparison.Ordinal)) return "Queue execution completed";
        queueStatus = Regex.Match(russianText, @"^Успешно: (\d+) · Ошибок: (\d+) · Пропущено/остановлено: (\d+)$");
        if (queueStatus.Success) return $"Succeeded: {queueStatus.Groups[1].Value} · Failed: {queueStatus.Groups[2].Value} · Skipped/stopped: {queueStatus.Groups[3].Value}";
        if (string.Equals(russianText, "Остановка после завершения текущего установщика...", StringComparison.Ordinal))
            return "Stopping after the current installer finishes...";

        Match profileSummary = Regex.Match(russianText, @"^Профиль: (.+) · (.+)$");
        if (profileSummary.Success) return $"Profile: {profileSummary.Groups[1].Value} · {profileSummary.Groups[2].Value}";
        Match profileBadge = Regex.Match(russianText, @"^Профиль: (.+)$");
        if (profileBadge.Success) return $"Profile: {profileBadge.Groups[1].Value}";
        Match silentArgs = Regex.Match(russianText, @"^Тихая: (.+)$");
        if (silentArgs.Success) return $"Silent: {silentArgs.Groups[1].Value}";
        Match numericResult = Regex.Match(russianText, @"^(Отмечены рекомендуемые программы|Отмечены программы с найденными файлами) \((\d+)\)\.$");
        if (numericResult.Success)
        {
            string description = numericResult.Groups[1].Value.StartsWith("Отмечены рекомендуемые", StringComparison.Ordinal)
                ? "Recommended apps selected"
                : "Apps with available files selected";
            return $"{description} ({numericResult.Groups[2].Value}).";
        }

        Match storagePath = Regex.Match(russianText, @"^Активная папка Programs: (.+?) \(внешний диск; apps\.json остаётся относительным\)$");
        if (storagePath.Success) return $"Active Programs folder: {storagePath.Groups[1].Value} (external drive; apps.json paths stay relative)";
        Match launcherPath = Regex.Match(russianText, @"^Активная папка Programs: (.+?) \(рядом с Luma-ToolKit\.exe\)$");
        if (launcherPath.Success) return $"Active Programs folder: {launcherPath.Groups[1].Value} (next to Luma-ToolKit.exe)";

        if (russianText.StartsWith("Свободно ", StringComparison.OrdinalIgnoreCase) && russianText.Contains(" из ", StringComparison.Ordinal))
            return "Free " + russianText["Свободно ".Length..].Replace(" из ", " of ", StringComparison.Ordinal);
        return Cache(russianText, russianText);
    }

    private static string Cache(string source, string translated)
    {
        lock (TranslationCache)
        {
            if (TranslationCache.Count > 2048) TranslationCache.Clear();
            TranslationCache[source] = translated;
        }
        return translated;
    }

    public static void ApplyToWindow(Window window)
    {
        if (window is null) return;
        window.Language = System.Windows.Markup.XmlLanguage.GetLanguage(IsEnglish ? "en-US" : "ru-RU");
        TranslateProperty(window, Window.TitleProperty, window.Title);
        ApplyRecursive(window, new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance));
    }

    private static void ApplyRecursive(DependencyObject node, HashSet<DependencyObject> visited)
    {
        if (!visited.Add(node)) return;
        switch (node)
        {
            case TextBlock textBlock:
                TranslateProperty(textBlock, TextBlock.TextProperty, textBlock.Text);
                Inline[] inlineSnapshot = textBlock.Inlines.ToArray();
                foreach (Inline inline in inlineSnapshot)
                {
                    if (inline is Run run) TranslateProperty(run, Run.TextProperty, run.Text);
                }
                break;
            case AccessText accessText:
                TranslateProperty(accessText, AccessText.TextProperty, accessText.Text);
                break;
            case HeaderedContentControl headered:
                if (headered.Header is string header) TranslateProperty(headered, HeaderedContentControl.HeaderProperty, header);
                if (headered.Content is string content) TranslateProperty(headered, ContentControl.ContentProperty, content);
                break;
            case ContentControl contentControl when contentControl.Content is string controlContent:
                TranslateProperty(contentControl, ContentControl.ContentProperty, controlContent);
                break;
        }

        if (node is FrameworkElement frameworkElement)
        {
            if (frameworkElement.ToolTip is string toolTip)
            {
                TranslateProperty(frameworkElement, FrameworkElement.ToolTipProperty, toolTip);
            }
            if (frameworkElement.Tag is string tag)
            {
                TranslateProperty(frameworkElement, FrameworkElement.TagProperty, tag);
            }
        }

        object[] logicalChildren;
        try
        {
            logicalChildren = LogicalTreeHelper.GetChildren(node).Cast<object>().ToArray();
        }
        catch (InvalidOperationException)
        {
            // A binding/template update can rebuild the logical tree while localization runs.
            logicalChildren = [];
        }
        foreach (object child in logicalChildren)
        {
            if (child is DependencyObject dependencyObject) ApplyRecursive(dependencyObject, visited);
        }

        if (node is Visual or System.Windows.Media.Media3D.Visual3D)
        {
            int count;
            try { count = VisualTreeHelper.GetChildrenCount(node); }
            catch { count = 0; }
            for (int i = 0; i < count; i++)
            {
                DependencyObject child;
                try { child = VisualTreeHelper.GetChild(node, i); }
                catch { continue; }
                ApplyRecursive(child, visited);
            }
        }
    }

    private static void TranslateProperty(DependencyObject target, DependencyProperty property, string current)
    {
        // Bound values are translated by their view-model getters. Never replace a live binding with a localized local value.
        if (BindingOperations.IsDataBound(target, property)) return;
        OriginalValues saved = OriginalText.GetValue(target, _ => new OriginalValues());
        if (!saved.Values.TryGetValue(property, out string? original))
        {
            original = current;
            saved.Values[property] = original;
        }

        string translated = Translate(original);
        if (!string.Equals(current, translated, StringComparison.Ordinal))
        {
            target.SetCurrentValue(property, translated);
        }
    }
}
