using System.Text.Encodings.Web;
using System.Text.Json;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.Core.Services;

/// <summary>
/// Manages profiles.json (Basic and Advanced profile metadata) next to Luma-ToolKit.exe.
/// </summary>
public sealed class ProfilesService : IProfilesService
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

    public ProfilesService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public ProfilesConfig Load()
    {
        string path = _paths.ProfilesConfigPath;
        if (!File.Exists(path))
        {
            var defaults = CreateDefaultConfig();
            if (Save(defaults, out string? err))
            {
                _logger.Info("Profiles", "Файл profiles.json не найден — создана конфигурация профилей по умолчанию.");
            }
            else
            {
                _logger.Warn("Profiles", $"Не удалось создать profiles.json: {err}");
            }

            return defaults;
        }

        try
        {
            string json = File.ReadAllText(path);
            ProfilesConfig? parsed = JsonSerializer.Deserialize<ProfilesConfig>(json, ReadOptions);
            if (parsed?.Profiles is null || parsed.Profiles.Count == 0)
            {
                throw new JsonException("Массив \"profiles\" отсутствует или пуст.");
            }

            var normalized = NormalizeConfig(parsed);
            _logger.Info("Profiles", $"Загружено профилей из profiles.json: {normalized.Profiles.Count}.");
            return normalized;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _logger.Warn("Profiles", $"Ошибка чтения profiles.json ({ex.Message}) — используются профили по умолчанию.");
            return CreateDefaultConfig();
        }
    }

    public bool Save(ProfilesConfig config, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(config);

        try
        {
            var normalized = NormalizeConfig(config);
            string json = JsonSerializer.Serialize(normalized, WriteOptions) + Environment.NewLine;
            AtomicFileWriter.WriteAllText(_paths.ProfilesConfigPath, json);
            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Profiles", "Не удалось сохранить profiles.json.", ex);
            errorMessage = ex.Message;
            return false;
        }
    }

    public ProfilesConfig CreateDefaultConfig() => new()
    {
        SchemaVersion = ProfilesConfig.CurrentSchemaVersion,
        DefaultProfile = ProfileKeys.Basic,
        Profiles =
        [
            new UserProfileDefinition
            {
                Key = ProfileKeys.Basic,
                DisplayName = "Обычный пользователь",
                ShortLabel = "Basic",
                Description = "Базовый повседневный набор: общие программы, выбранные браузеры, WinRAR, Happ и Visual C++ Runtimes.",
                AccentHex = "#8B5CF6",
                RecommendedAppIds =
                [
                    "office-pro-plus",
                    "telegram",
                    "qbittorrent",
                    "mem-reduct",
                    "winrar",
                    "happ",
                    "vc-runtimes"
                ],
                EnabledCategories =
                [
                    "Browsers",
                    "Utilities",
                    "Network",
                    "Archives",
                    "Other"
                ],
                IncludeVisualCppRuntimes = true
            },
            new UserProfileDefinition
            {
                Key = ProfileKeys.Advanced,
                DisplayName = "Продвинутый пользователь",
                ShortLabel = "Advanced",
                Description = "Расширенный набор специалиста: диагностика ПК, бенчмарки, утилиты диска и GPU, разработка, сети и администрирование.",
                AccentHex = "#06B6D4",
                RecommendedAppIds =
                [
                    "vscode",
                    "rufus",
                    "crystaldiskinfo",
                    "hwinfo",
                    "process-hacker",
                    "total-commander",
                    "revo-uninstaller-pro",
                    "ddu",
                    "winscp",
                    "filezilla",
                    "obsidian"
                ],
                EnabledCategories =
                [
                    "Browsers",
                    "Utilities",
                    "Diagnostics",
                    "Development",
                    "Network",
                    "Other"
                ],
                IncludeVisualCppRuntimes = false
            }
        ]
    };

    private ProfilesConfig NormalizeConfig(ProfilesConfig raw)
    {
        var defaults = CreateDefaultConfig();
        var result = new List<UserProfileDefinition>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in raw.Profiles ?? [])
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Key))
            {
                continue;
            }

            string key = ProfileKeys.Normalize(item.Key);
            if (string.Equals(key, ProfileKeys.All, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase))
            {
                continue; // reserved
            }

            if (!seen.Add(key))
            {
                continue;
            }

            result.Add(new UserProfileDefinition
            {
                Key = key,
                DisplayName = string.IsNullOrWhiteSpace(item.DisplayName) ? key : item.DisplayName.Trim(),
                ShortLabel = string.IsNullOrWhiteSpace(item.ShortLabel) ? key : item.ShortLabel.Trim(),
                Description = item.Description?.Trim() ?? string.Empty,
                AccentHex = string.IsNullOrWhiteSpace(item.AccentHex) ? "#8B5CF6" : item.AccentHex.Trim(),
                RecommendedAppIds = (item.RecommendedAppIds ?? [])
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                EnabledCategories = (item.EnabledCategories ?? [])
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                IncludeVisualCppRuntimes = item.IncludeVisualCppRuntimes
            });
        }

        // If no valid profiles, restore defaults (Basic + Advanced).
        if (result.Count == 0)
        {
            result.AddRange(defaults.Profiles);
        }

        // Ensure default profile points to an existing profile.
        string defaultProfile = ProfileKeys.Normalize(raw.DefaultProfile);
        if (string.Equals(defaultProfile, ProfileKeys.All, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(defaultProfile, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase) ||
            !result.Any(p => string.Equals(p.Key, defaultProfile, StringComparison.OrdinalIgnoreCase)))
        {
            defaultProfile = result[0].Key;
        }

        return new ProfilesConfig
        {
            SchemaVersion = ProfilesConfig.CurrentSchemaVersion,
            DefaultProfile = defaultProfile,
            Profiles = result
        };
    }
}
