using System.Text.Encodings.Web;
using System.Text.Json;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Reads and atomically writes apps.json beside HASBERD.exe.
/// Preserves clean UTF-8 Cyrillic characters and gracefully recovers from missing or malformed JSON.
/// </summary>
public sealed class AppsConfigService : IAppsConfigService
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

    public AppsConfigService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public ConfigLoadResult Load()
    {
        string configPath = _paths.AppsConfigPath;

        if (!File.Exists(configPath))
        {
            var emptyConfig = new AppsConfig();
            bool created = Save(emptyConfig, out string? saveError);

            if (created)
            {
                _logger.Info("Config", "Файл apps.json не найден — создан новый пустой каталог.");
                return new ConfigLoadResult(
                    emptyConfig,
                    Success: true,
                    WasCreated: true,
                    WasCorrupted: false,
                    BackupPath: null,
                    WarningMessage: "Создан новый файл конфигурации apps.json.",
                    SkippedInvalidEntries: 0);
            }

            _logger.Warn("Config", $"Файл apps.json отсутствует и не удалось создать новый: {saveError}");
            return new ConfigLoadResult(
                emptyConfig,
                Success: false,
                WasCreated: false,
                WasCorrupted: false,
                BackupPath: null,
                WarningMessage: $"Не удалось создать apps.json: {saveError}",
                SkippedInvalidEntries: 0);
        }

        try
        {
            string json = File.ReadAllText(configPath);
            if (string.IsNullOrWhiteSpace(json))
            {
                _logger.Warn("Config", "Файл apps.json пуст — загружен пустой список программ.");
                return new ConfigLoadResult(
                    new AppsConfig(),
                    Success: true,
                    WasCreated: false,
                    WasCorrupted: false,
                    BackupPath: null,
                    WarningMessage: "Файл apps.json пуст.",
                    SkippedInvalidEntries: 0);
            }

            AppsConfig? parsed = JsonSerializer.Deserialize<AppsConfig>(json, ReadOptions);
            if (parsed?.Applications is null)
            {
                throw new JsonException("Корневой объект должен содержать массив \"applications\".");
            }

            var cleanEntries = new List<AppEntry>(parsed.Applications.Count);
            int skipped = 0;

            foreach (AppEntry? raw in parsed.Applications)
            {
                if (raw is null || string.IsNullOrWhiteSpace(raw.Path))
                {
                    skipped++;
                    continue;
                }

                string normalizedPath = raw.Path.Trim().Replace('\\', '/');
                string fallbackName = Path.GetFileNameWithoutExtension(normalizedPath);
                string cleanName = string.IsNullOrWhiteSpace(raw.Name)
                    ? (string.IsNullOrWhiteSpace(fallbackName) ? "Без названия" : fallbackName)
                    : raw.Name.Trim();

                cleanEntries.Add(new AppEntry
                {
                    Name = cleanName,
                    Description = raw.Description?.Trim() ?? string.Empty,
                    Category = CategoryCatalog.NormalizeAssignableKey(raw.Category),
                    Path = normalizedPath,
                    Arguments = raw.Arguments?.Trim() ?? string.Empty,
                    RunAsAdmin = raw.RunAsAdmin
                });
            }

            string? warning = skipped > 0
                ? $"Пропущено некорректных записей в apps.json: {skipped}."
                : null;

            if (warning is not null)
            {
                _logger.Warn("Config", warning);
            }
            else
            {
                _logger.Info("Config", $"Загружено программ из apps.json: {cleanEntries.Count}.");
            }

            return new ConfigLoadResult(
                new AppsConfig { Applications = cleanEntries },
                Success: true,
                WasCreated: false,
                WasCorrupted: false,
                BackupPath: null,
                WarningMessage: warning,
                SkippedInvalidEntries: skipped);
        }
        catch (JsonException ex)
        {
            string? backupPath = TryCreateCorruptedBackup(configPath);
            _logger.Error("Config", "Ошибка разбора apps.json. Создана резервная копия (если возможно).", ex);

            string warning = backupPath is not null
                ? $"Повреждён apps.json ({ex.Message}). Резервная копия: {Path.GetFileName(backupPath)}."
                : $"Повреждён apps.json ({ex.Message}).";

            return new ConfigLoadResult(
                new AppsConfig(),
                Success: false,
                WasCreated: false,
                WasCorrupted: true,
                BackupPath: backupPath,
                WarningMessage: warning,
                SkippedInvalidEntries: 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.Error("Config", "Не удалось прочитать apps.json.", ex);
            return new ConfigLoadResult(
                new AppsConfig(),
                Success: false,
                WasCreated: false,
                WasCorrupted: false,
                BackupPath: null,
                WarningMessage: $"Ошибка чтения apps.json: {ex.Message}",
                SkippedInvalidEntries: 0);
        }
    }

    public bool Save(AppsConfig config, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(config);

        try
        {
            var sanitized = new AppsConfig
            {
                Applications = config.Applications.Select(entry => new AppEntry
                {
                    Name = entry.Name?.Trim() ?? string.Empty,
                    Description = entry.Description?.Trim() ?? string.Empty,
                    Category = CategoryCatalog.NormalizeAssignableKey(entry.Category),
                    Path = entry.Path?.Trim().Replace('\\', '/') ?? string.Empty,
                    Arguments = entry.Arguments?.Trim() ?? string.Empty,
                    RunAsAdmin = entry.RunAsAdmin
                }).ToList()
            };

            string json = JsonSerializer.Serialize(sanitized, WriteOptions) + Environment.NewLine;
            AtomicFileWriter.WriteAllText(_paths.AppsConfigPath, json);
            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Config", "Не удалось сохранить apps.json.", ex);
            errorMessage = ex.Message;
            return false;
        }
    }

    private string? TryCreateCorruptedBackup(string configPath)
    {
        try
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string backupPath = $"{configPath}.corrupted-{stamp}.bak";
            File.Copy(configPath, backupPath, overwrite: true);
            return backupPath;
        }
        catch
        {
            return null;
        }
    }
}
