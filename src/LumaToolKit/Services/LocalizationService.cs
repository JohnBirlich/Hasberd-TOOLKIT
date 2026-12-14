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
        ["ОБЗОР"] = "OVERVIEW", ["Обзор и USB"] = "Overview & USB",
        ["ПРИЛОЖЕНИЯ"] = "APPLICATIONS", ["Каталог программ"] = "Applications",
        ["Браузеры и поиск"] = "Browsers & Search", ["Скрипты"] = "Scripts",
        ["Центр установки"] = "Install Center", ["Очередь установки"] = "Install Queue",
        ["История установок"] = "Install History", ["УПРАВЛЕНИЕ"] = "MANAGEMENT",
        ["Источники"] = "Sources", ["Управление каталогом"] = "Manage Catalog",
        ["Сканировать USB"] = "Scan USB", ["Как добавить программы"] = "How to Add Apps",
        ["СИСТЕМА"] = "SYSTEM", ["Проверить диски"] = "Check Drives", ["Логи"] = "Logs",
        ["Настройки"] = "Settings", ["Свернуть"] = "Minimize", ["Развернуть / Восстановить"] = "Maximize / Restore",
        ["Закрыть"] = "Close", ["Свернуть в системный трей"] = "Minimize to system tray",
        ["Очистить поиск (Esc)"] = "Clear search (Esc)", ["Обновить статусы и USB (F5)"] = "Refresh status and USB (F5)",
        ["Добавить новую программу (Ctrl+N)"] = "Add a new app (Ctrl+N)", ["Добавить"] = "Add",
        ["Скрыть"] = "Hide", ["Отмена"] = "Cancel", ["Сохранить"] = "Save", ["Понятно"] = "OK",
        ["Назад"] = "Back", ["Далее"] = "Next", ["Закрыть (Esc)"] = "Close (Esc)",
        ["Портативные настройки (Data/Settings.json)"] = "Portable settings (Data/Settings.json)",
        ["Внешний вид"] = "Appearance", ["Тема оформления"] = "Theme",
        ["Тема применяется после сохранения настроек."] = "The theme is applied after saving settings.",
        ["Профиль и каталог"] = "Profile and catalog", ["Фильтр профиля по умолчанию:"] = "Default profile filter:",
        ["Вид по умолчанию:"] = "Default view:", ["Все"] = "All", ["Карточки"] = "Cards", ["Список"] = "List",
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
        ["Папка программ"] = "Programs folder", ["Папка Runtimes"] = "Runtimes folder",
        ["Подпапка Visual C++ Runtimes"] = "Visual C++ Runtimes subfolder", ["Папка скриптов"] = "Scripts folder",
        ["Быстрый доступ к файлам конфигурации"] = "Configuration shortcuts", ["Папка лаунчера"] = "Launcher folder",
        ["Создать папки USB"] = "Create USB folders", ["Сбросить по умолчанию"] = "Reset to defaults",
        ["Восстановлены параметры по умолчанию. Нажмите «Сохранить» для применения."] = "Defaults restored. Click Save to apply.",
        ["Программы по текущему фильтру не найдены"] = "No apps match the current filters",
        ["Измените фильтр, поисковый запрос или профиль, либо добавьте программу."] = "Change the filters, search, or profile, or add an app.",
        ["+ Добавить программу"] = "+ Add app", ["Сканировать Programs/"] = "Scan Programs/",
        ["Все типы"] = "All types", ["Доступно"] = "Available", ["Отсутствуют"] = "Missing",
        ["Системная"] = "System", ["Установщик"] = "Installer", ["Портативная"] = "Portable",
        ["Браузеры"] = "Browsers", ["Сеть"] = "Network", ["Связь"] = "Communication",
        ["Удалённый доступ"] = "Remote Access", ["Передача файлов"] = "File Transfer", ["P2P / Торренты"] = "P2P / Torrents",
        ["Сетевая диагностика"] = "Network Diagnostics", ["Системные утилиты"] = "Utilities",
        ["Системные инструменты"] = "System Tools", ["Управление ПО"] = "Software Management",
        ["Загрузка / USB"] = "Boot / USB", ["Драйверы / DDU"] = "Drivers / DDU", ["Оборудование"] = "Hardware",
        ["Диагностика"] = "Diagnostics", ["Бенчмарки"] = "Benchmarks", ["Диски / накопители"] = "Drives / Storage",
        ["Восстановление"] = "Recovery", ["Безопасность"] = "Security", ["Восстановление паролей"] = "Password Recovery",
        ["Разработка"] = "Development", ["Android-инструменты"] = "Android Tools", ["Виртуализация"] = "Virtualization",
        ["Научное ПО"] = "Scientific Software", ["Мультимедиа"] = "Multimedia", ["Аудио-производство"] = "Audio Production",
        ["Кодеки"] = "Codecs", ["Офис / продуктивность"] = "Office / Productivity", ["Документы / PDF"] = "Documents / PDF",
        ["Архиваторы"] = "Archivers", ["Файлы / менеджеры"] = "File Managers", ["Образы дисков"] = "Disk Images",
        ["Игры"] = "Gaming", ["Эмуляторы"] = "Emulators", ["Персонализация"] = "Personalization",
        ["Автоматизация"] = "Automation", ["Контроллеры"] = "Controllers", ["Дизайн"] = "Design", ["ИИ"] = "AI",
        ["Другое"] = "Other", ["Имя"] = "Name", ["Название"] = "Name", ["Описание"] = "Description",
        ["Категория"] = "Category", ["Тип программы"] = "Program type", ["Обзор..."] = "Browse...",
        ["Поиск"] = "Search", ["Очистить"] = "Clear", ["Обновить"] = "Refresh", ["Открыть папку"] = "Open folder",
        ["Запустить"] = "Launch", ["Установить"] = "Install", ["Удалить"] = "Remove",
        ["Проверка и выбор диска с Programs/"] = "Find and select a drive with Programs/",
        ["Использовать"] = "Use this drive", ["Активно"] = "Active", ["Найдена Programs"] = "Programs found",
        ["Накопитель недоступен"] = "Drive unavailable", ["Выберите накопитель"] = "Select a drive",
        ["Папка найдена — укажите главный EXE или поместите файлы в Installer/Portable/Package"] = "Folder found — choose a primary EXE or place files in Installer/Portable/Package",
        ["Восстановить тему"] = "Restore theme", ["Все программы"] = "All apps",
        ["Накопитель и папка Programs"] = "Storage drive and Programs folder",
        ["Выберите диск, содержимое которого использовать в каталоге. Изменение применяется после сохранения."] = "Choose the drive whose contents should be used by the catalog. The change applies after saving.",
        ["Язык интерфейса"] = "Interface language", ["Русский (Russian)"] = "Русский (Russian)",
        ["Сохранённые параметры"] = "Saved settings", ["Загрузка каталога выбранного диска…"] = "Loading the selected drive catalog…",
        ["Программа продолжит отвечать; чтение файлов выполняется в фоне."] = "The app remains responsive while files are read in the background.",
        ["Настройки сохранены в Data/Settings.json."] = "Settings saved to Data/Settings.json.",
        ["Не удалось записать Data/Settings.json (возможно, диск только для чтения)."] = "Could not write Data/Settings.json (the drive may be read-only).",
        ["Portable-папки скопированы на рабочий стол"] = "Portable folder copied to the Desktop",
        ["Выбранные Portable-программы устанавливаются копированием всей папки Portable в папку с названием приложения на рабочем столе."] = "Selected Portable apps are installed by copying the entire Portable folder to an app-named folder on the Desktop.",
        ["Все настройки хранятся строго рядом с Luma-ToolKit.exe на USB. Реестр Windows и AppData не используются."] = "All settings are stored beside Luma-ToolKit.exe on the USB drive. The Windows registry and AppData are not used.",
        ["Luma Dark (фиолетовый)"] = "Luma Dark (purple)", ["Midnight (синий)"] = "Midnight (blue)",
        ["Ocean (бирюзовый)"] = "Ocean (teal)", ["Forest (зелёный)"] = "Forest (green)",
        ["Rose (розовый)"] = "Rose (pink)", ["macOS Liquid Glass (светлая)"] = "macOS Liquid Glass (Light)",
        ["macOS Liquid Glass (системная)"] = "macOS Liquid Glass (System)", ["macOS Liquid Glass (тёмная)"] = "macOS Liquid Glass (Dark)",
        ["Cherry (вишнёвая)"] = "Cherry",
        ["Браузеры и поисковые системы"] = "Browsers and search engines",
        ["Обзор и состояние USB"] = "Overview and USB status",
        ["Центр установки программ"] = "Application install center",
        ["Источники загрузки и проверка"] = "Download sources and verification",
        ["Управление каталогом apps.json"] = "Manage apps.json catalog",
        ["Обновлено"] = "Updated", ["Папка не найдена"] = "Folder not found"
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
            foreach (Window window in app.Windows)
            {
                ApplyToWindow(window);
            }
        }
    }

    public static string Translate(string? russianText)
    {
        if (string.IsNullOrEmpty(russianText) || !IsEnglish) return russianText ?? string.Empty;
        lock (TranslationCache)
        {
            if (TranslationCache.TryGetValue(russianText, out string? cached)) return cached;
        }
        if (English.TryGetValue(russianText, out string? english)) return Cache(russianText, english);

        Match catalogCount = Regex.Match(russianText, @"^Показано (\d+) из (\d+) программ профиля (.+)$");
        if (catalogCount.Success)
            return $"Showing {catalogCount.Groups[1].Value} of {catalogCount.Groups[2].Value} apps in profile {catalogCount.Groups[3].Value}";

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
                foreach (Inline inline in textBlock.Inlines)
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
            case ContentControl contentControl when contentControl.Content is string content:
                TranslateProperty(contentControl, ContentControl.ContentProperty, content);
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

        foreach (object child in LogicalTreeHelper.GetChildren(node))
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

        string translated = IsEnglish && English.TryGetValue(original, out string? english) ? english : original;
        if (!string.Equals(current, translated, StringComparison.Ordinal))
        {
            target.SetCurrentValue(property, translated);
        }
    }
}
