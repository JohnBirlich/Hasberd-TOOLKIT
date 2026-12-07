using System.Text.Encodings.Web;
using System.Text.Json;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Stores launcher settings exclusively in Data/Settings.json next to HASBERD.exe.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPathService _paths;
    private readonly ILoggerService _logger;

    public SettingsService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public LauncherSettings Load()
    {
        string path = _paths.SettingsPath;
        if (!File.Exists(path))
        {
            var defaults = new LauncherSettings();
            defaults.Normalize();
            Save(defaults, out _);
            return defaults;
        }

        try
        {
            string json = File.ReadAllText(path);
            LauncherSettings settings = string.IsNullOrWhiteSpace(json)
                ? new LauncherSettings()
                : JsonSerializer.Deserialize<LauncherSettings>(json, ReadOptions) ?? new LauncherSettings();

            settings.SelectedCategory = CategoryCatalog.NormalizeFilterKey(settings.SelectedCategory);
            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.Warn("Settings", $"Не удалось прочитать Data/Settings.json ({ex.Message}). Применены настройки по умолчанию.");
            var defaults = new LauncherSettings();
            defaults.Normalize();
            return defaults;
        }
    }

    public bool Save(LauncherSettings settings, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            settings.SelectedCategory = CategoryCatalog.NormalizeFilterKey(settings.SelectedCategory);
            settings.Normalize();

            string json = JsonSerializer.Serialize(settings, WriteOptions) + Environment.NewLine;
            AtomicFileWriter.WriteAllText(_paths.SettingsPath, json);
            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Settings", "Не удалось сохранить Data/Settings.json.", ex);
            errorMessage = ex.Message;
            return false;
        }
    }
}
