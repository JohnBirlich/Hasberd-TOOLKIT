using System.Text.Encodings.Web;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Reads and atomically writes apps.json beside Luma-ToolKit.exe.
/// Preserves clean UTF-8 Cyrillic characters, gracefully recovers from missing or malformed JSON,
/// and automatically backs up + migrates legacy v1.0.0 apps.json to v2.0.0 without losing any entry.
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

    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msi", ".msix", ".bat", ".cmd", ".ps1", ".com"
    };

    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private bool _requiresMigrationBackup;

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
            var emptyConfig = new AppsConfig { SchemaVersion = AppsConfig.CurrentSchemaVersion };
            bool created = Save(emptyConfig, out string? saveError);

            if (created)
            {
                _logger.Info("Config", "Файл apps.json не найден — создан новый пустой каталог (v2).");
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
                    new AppsConfig { SchemaVersion = AppsConfig.CurrentSchemaVersion },
                    Success: true,
                    WasCreated: false,
                    WasCorrupted: false,
                    BackupPath: null,
                    WarningMessage: "Файл apps.json пуст.",
                    SkippedInvalidEntries: 0);
            }

            bool hasSchemaVersionProperty = false;
            int rawSchemaVersion = 1;
            using (JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            }))
            {
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new JsonException("Корневой элемент apps.json должен быть JSON-объектом.");
                }

                if (doc.RootElement.TryGetProperty("schemaVersion", out JsonElement verElem) &&
                    verElem.ValueKind == JsonValueKind.Number &&
                    verElem.TryGetInt32(out int parsedVer))
                {
                    hasSchemaVersionProperty = true;
                    rawSchemaVersion = parsedVer;
                }
            }

            AppsConfig? parsed = JsonSerializer.Deserialize<AppsConfig>(json, ReadOptions);
            if (parsed?.Applications is null)
            {
                throw new JsonException("Корневой объект должен содержать массив \"applications\".");
            }

            bool isLegacyV1 = !hasSchemaVersionProperty || rawSchemaVersion < AppsConfig.CurrentSchemaVersion;
            bool hadEntryMissingIdOrProfiles = false;

            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cleanEntries = new List<AppEntry>(parsed.Applications.Count);
            int skipped = 0;

            foreach (AppEntry? raw in parsed.Applications)
            {
                if (raw is null)
                {
                    skipped++;
                    continue;
                }

                bool isSystem = string.Equals(raw.ProgramType?.Trim(), nameof(ProgramType.System), StringComparison.OrdinalIgnoreCase);
                bool hasPath = !string.IsNullOrWhiteSpace(raw.Path) || !string.IsNullOrWhiteSpace(raw.MainExecutable);

                if (!hasPath && !isSystem)
                {
                    skipped++;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(raw.Id) || raw.Profiles is null || raw.Profiles.Count == 0)
                {
                    hadEntryMissingIdOrProfiles = true;
                }

                cleanEntries.Add(SanitizeEntry(raw, usedIds, isLegacyV1));
            }

            var migratedConfig = new AppsConfig
            {
                SchemaVersion = AppsConfig.CurrentSchemaVersion,
                Applications = cleanEntries,
                ExtensionData = parsed.ExtensionData is not null
                    ? new Dictionary<string, System.Text.Json.JsonElement>(parsed.ExtensionData)
                    : null
            };

            string? migrationBackupPath = null;
            bool wasMigrated = false;

            string? migrationWarning = null;
            if (isLegacyV1 || hadEntryMissingIdOrProfiles)
            {
                migrationBackupPath = TryCreateBackup(configPath, $"apps.v{rawSchemaVersion}-backup");
                _requiresMigrationBackup = migrationBackupPath is null;
                if (_requiresMigrationBackup)
                {
                    migrationWarning = "Не удалось создать резервную копию apps.json. Исходный файл не изменён; " +
                        "каталог доступен только для чтения до успешного сохранения резервной копии и обновления.";
                    _logger.Warn("Config", migrationWarning);
                }
                else if (Save(migratedConfig, out string? migrationSaveError))
                {
                    wasMigrated = true;
                    _logger.Info(
                        "Config",
                        $"Выполнена безопасная миграция apps.json (v{rawSchemaVersion} → v{AppsConfig.CurrentSchemaVersion}). " +
                        $"Записей: {cleanEntries.Count}. Резервная копия: {migrationBackupPath}.");
                }
                else
                {
                    migrationWarning = $"Не удалось сохранить обновлённый apps.json: {migrationSaveError}";
                    _logger.Warn("Config", migrationWarning);
                }
            }
            else
            {
                _requiresMigrationBackup = false;
            }

            var warnings = new List<string>();
            if (migrationWarning is not null)
            {
                warnings.Add(migrationWarning);
            }
            if (wasMigrated)
            {
                string bakName = migrationBackupPath is not null ? Path.GetFileName(migrationBackupPath) : "—";
                warnings.Add($"Конфигурация apps.json обновлена до формата v2.0 (резервная копия: {bakName}).");
            }

            if (skipped > 0)
            {
                warnings.Add($"Пропущено некорректных записей в apps.json: {skipped}.");
                _logger.Warn("Config", $"Пропущено некорректных записей в apps.json: {skipped}.");
            }
            else if (!wasMigrated)
            {
                _logger.Info("Config", $"Загружено программ из apps.json: {cleanEntries.Count} (schema v{AppsConfig.CurrentSchemaVersion}).");
            }

            return new ConfigLoadResult(
                migratedConfig,
                Success: true,
                WasCreated: false,
                WasCorrupted: false,
                BackupPath: migrationBackupPath,
                WarningMessage: warnings.Count > 0 ? string.Join(" ", warnings) : null,
                SkippedInvalidEntries: skipped,
                WasMigrated: wasMigrated,
                MigratedFromVersion: wasMigrated ? rawSchemaVersion : 0);
        }
        catch (JsonException ex)
        {
            string? backupPath = TryCreateBackup(configPath, "apps.corrupted", ".bak");
            _logger.Error("Config", "Ошибка разбора apps.json. Создана резервная копия (если возможно).", ex);

            string warning = backupPath is not null
                ? $"Повреждён apps.json ({ex.Message}). Резервная копия: {Path.GetFileName(backupPath)}."
                : $"Повреждён apps.json ({ex.Message}).";

            return new ConfigLoadResult(
                new AppsConfig { SchemaVersion = AppsConfig.CurrentSchemaVersion },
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
                new AppsConfig { SchemaVersion = AppsConfig.CurrentSchemaVersion },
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

        if (_requiresMigrationBackup)
        {
            errorMessage = "Сначала создайте резервную копию исходного apps.json через обновление каталога.";
            return false;
        }

        try
        {
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sanitized = new AppsConfig
            {
                SchemaVersion = AppsConfig.CurrentSchemaVersion,
                Applications = config.Applications
                    .Where(e => e is not null)
                    .Select(entry => SanitizeEntry(entry, usedIds, isLegacyMigration: false))
                    .ToList(),
                ExtensionData = config.ExtensionData is not null
                    ? new Dictionary<string, System.Text.Json.JsonElement>(config.ExtensionData)
                    : null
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

    private static AppEntry SanitizeEntry(AppEntry raw, ISet<string> usedIds, bool isLegacyMigration)
    {
        string normalizedPath = NormalizeRelativeSlashes(raw.Path);
        string normalizedMainExe = NormalizeRelativeSlashes(raw.MainExecutable);

        // Preserve v1 entry behavior cleanly: when path points directly to an EXE/BAT and mainExecutable is empty,
        // keep path intact for full compatibility and mirror mainExecutable.
        if (string.IsNullOrWhiteSpace(normalizedMainExe) && LooksLikeExecutablePath(normalizedPath))
        {
            normalizedMainExe = normalizedPath;
        }
        else if (string.IsNullOrWhiteSpace(normalizedPath) && !string.IsNullOrWhiteSpace(normalizedMainExe))
        {
            normalizedPath = normalizedMainExe;
        }

        string fallbackSeed = !string.IsNullOrWhiteSpace(raw.Name)
            ? raw.Name
            : Path.GetFileNameWithoutExtension(string.IsNullOrWhiteSpace(normalizedMainExe) ? normalizedPath : normalizedMainExe);

        string cleanName = string.IsNullOrWhiteSpace(raw.Name)
            ? (string.IsNullOrWhiteSpace(fallbackSeed) ? "Без названия" : fallbackSeed)
            : raw.Name.Trim();

        string id = IdGenerator.EnsureUnique(raw.Id, fallbackSeed, usedIds);
        string category = CategoryCatalog.NormalizeAssignableKey(raw.Category);

        List<string> profiles = raw.Profiles is null || raw.Profiles.Count == 0
            ? [ProfileKeys.Basic, ProfileKeys.Advanced]
            : ProfileKeys.NormalizeProfileList(raw.Profiles);

        string programType = string.IsNullOrWhiteSpace(raw.ProgramType)
            ? ProgramTypeHelper.ToKey(
                isLegacyMigration
                    ? CategoryCatalog.DetectProgramTypeFromPath(normalizedMainExe)
                    : ProgramType.Portable)
            : ProgramTypeHelper.ToKey(ProgramTypeHelper.Parse(raw.ProgramType));

        string cleanSilent = raw.SilentArguments?.Trim() ?? string.Empty;
        bool supportsSilent = raw.SupportsSilentInstall && !string.IsNullOrWhiteSpace(cleanSilent);

        return new AppEntry
        {
            Id = id,
            Name = cleanName,
            Description = raw.Description?.Trim() ?? string.Empty,
            Category = category,
            Profiles = profiles,
            ProgramType = programType,
            Path = normalizedPath,
            MainExecutable = normalizedMainExe,
            AdditionalExecutables = (raw.AdditionalExecutables ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(NormalizeRelativeSlashes)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Arguments = raw.Arguments?.Trim() ?? string.Empty,
            SilentArguments = cleanSilent,
            SupportsSilentInstall = supportsSilent,
            WorkingDirectory = NormalizeRelativeSlashes(raw.WorkingDirectory),
            RunAsAdmin = raw.RunAsAdmin,
            SourceId = string.IsNullOrWhiteSpace(raw.SourceId) ? id : raw.SourceId.Trim(),
            Architecture = string.IsNullOrWhiteSpace(raw.Architecture) ? "x64" : raw.Architecture.Trim(),
            Sha256 = (raw.Sha256 ?? string.Empty).Trim().Replace(" ", string.Empty).ToUpperInvariant(),
            State = string.IsNullOrWhiteSpace(raw.State) ? nameof(ProgramState.Unknown) : raw.State.Trim(),
            IsBrowser = raw.IsBrowser || string.Equals(category, "Browsers", StringComparison.OrdinalIgnoreCase),
            IsRuntime = raw.IsRuntime,
            IsRecommended = raw.IsRecommended,
            InstalledDetectPaths = (raw.InstalledDetectPaths ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            ExtensionData = raw.ExtensionData is not null
                ? new Dictionary<string, System.Text.Json.JsonElement>(raw.ExtensionData)
                : null
        };
    }

    private static bool LooksLikeExecutablePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string ext = Path.GetExtension(path);
        return !string.IsNullOrEmpty(ext) && ExecutableExtensions.Contains(ext);
    }

    private static string NormalizeRelativeSlashes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        return raw.Trim().Replace('\\', '/');
    }

    private string? TryCreateBackup(string configPath, string prefix, string extension = ".json")
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        string fileName = $"{prefix}-{stamp}-{Guid.NewGuid():N}{extension}";

        try
        {
            Directory.CreateDirectory(_paths.BackupsDirectory);
            string backupPath = Path.Combine(_paths.BackupsDirectory, fileName);
            File.Copy(configPath, backupPath, overwrite: false);
            return backupPath;
        }
        catch
        {
            try
            {
                string fallbackPath = Path.Combine(_paths.BaseDirectory, fileName);
                File.Copy(configPath, fallbackPath, overwrite: false);
                return fallbackPath;
            }
            catch
            {
                return null;
            }
        }
    }
}
