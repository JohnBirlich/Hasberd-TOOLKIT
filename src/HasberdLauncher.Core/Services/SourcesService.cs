using System.Text.Encodings.Web;
using System.Text.Json;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Manages sources.json next to HASBERD.exe using exFAT-safe atomic writes.
/// Never auto-downloads files or populates unverified mirror links.
/// </summary>
public sealed class SourcesService : ISourcesService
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

    public SourcesService(IPathService paths, ILoggerService logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public SourcesConfig Load(out string? warningMessage)
    {
        string path = _paths.SourcesConfigPath;
        if (!File.Exists(path))
        {
            var empty = new SourcesConfig { SchemaVersion = SourcesConfig.CurrentSchemaVersion };
            if (Save(empty, out string? err))
            {
                _logger.Info("Sources", "Файл sources.json не найден — создан новый пустой список источников.");
                warningMessage = null;
            }
            else
            {
                warningMessage = $"Не удалось создать sources.json: {err}";
                _logger.Warn("Sources", warningMessage);
            }

            return empty;
        }

        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                warningMessage = null;
                return new SourcesConfig { SchemaVersion = SourcesConfig.CurrentSchemaVersion };
            }

            SourcesConfig? parsed = JsonSerializer.Deserialize<SourcesConfig>(json, ReadOptions);
            if (parsed?.Sources is null)
            {
                throw new JsonException("Корневой объект sources.json должен содержать массив \"sources\".");
            }

            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var clean = new List<SourceEntry>(parsed.Sources.Count);

            foreach (SourceEntry? raw in parsed.Sources)
            {
                if (raw is null || (string.IsNullOrWhiteSpace(raw.Id) && string.IsNullOrWhiteSpace(raw.Name)))
                {
                    continue;
                }

                string id = IdGenerator.EnsureUnique(raw.Id, raw.Name, usedIds);
                clean.Add(new SourceEntry
                {
                    Id = id,
                    Name = string.IsNullOrWhiteSpace(raw.Name) ? id : raw.Name.Trim(),
                    OfficialWebsite = SanitizeHttpUrl(raw.OfficialWebsite),
                    DirectDownloadUrl = SanitizeHttpUrl(raw.DirectDownloadUrl),
                    FallbackDownloadUrls = SanitizeUrlList(raw.FallbackDownloadUrls),
                    IsUserFile = raw.IsUserFile,
                    AlternativeSource = SanitizeHttpUrl(raw.AlternativeSource),
                    AlternativeSourceName = string.IsNullOrWhiteSpace(raw.AlternativeSourceName)
                        ? "SoftPortal"
                        : raw.AlternativeSourceName.Trim(),
                    Publisher = raw.Publisher?.Trim() ?? string.Empty,
                    LicenseType = string.IsNullOrWhiteSpace(raw.LicenseType) ? "Freeware" : raw.LicenseType.Trim(),
                    Architecture = string.IsNullOrWhiteSpace(raw.Architecture) ? "x64" : raw.Architecture.Trim(),
                    Sha256 = (raw.Sha256 ?? string.Empty).Trim().Replace(" ", string.Empty).ToUpperInvariant(),
                    RequiresAdmin = raw.RequiresAdmin,
                    GitHubRepo = SanitizeGitHubRepo(raw.GitHubRepo),
                    WingetId = raw.WingetId?.Trim() ?? string.Empty,
                    HasPortableVersion = raw.HasPortableVersion,
                    DistributionNote = raw.DistributionNote?.Trim() ?? string.Empty,
                    Notes = raw.Notes?.Trim() ?? string.Empty,
                    ExtensionData = raw.ExtensionData is not null
                        ? new Dictionary<string, System.Text.Json.JsonElement>(raw.ExtensionData)
                        : null
                });
            }

            warningMessage = null;
            _logger.Info("Sources", $"Загружено источников из sources.json: {clean.Count}.");
            return new SourcesConfig
            {
                SchemaVersion = SourcesConfig.CurrentSchemaVersion,
                Sources = clean,
                ExtensionData = parsed.ExtensionData is not null
                    ? new Dictionary<string, System.Text.Json.JsonElement>(parsed.ExtensionData)
                    : null
            };
        }
        catch (JsonException ex)
        {
            TryBackupCorrupted(path);
            warningMessage = $"Повреждён sources.json ({ex.Message}).";
            _logger.Error("Sources", warningMessage, ex);
            return new SourcesConfig { SchemaVersion = SourcesConfig.CurrentSchemaVersion };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warningMessage = $"Ошибка чтения sources.json: {ex.Message}";
            _logger.Error("Sources", warningMessage, ex);
            return new SourcesConfig { SchemaVersion = SourcesConfig.CurrentSchemaVersion };
        }
    }

    public bool Save(SourcesConfig config, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(config);

        try
        {
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var sanitized = new SourcesConfig
            {
                SchemaVersion = SourcesConfig.CurrentSchemaVersion,
                Sources = config.Sources
                    .Where(s => s is not null)
                    .Select(s =>
                    {
                        string id = IdGenerator.EnsureUnique(s.Id, s.Name, usedIds);
                        return new SourceEntry
                        {
                            Id = id,
                            Name = string.IsNullOrWhiteSpace(s.Name) ? id : s.Name.Trim(),
                            OfficialWebsite = SanitizeHttpUrl(s.OfficialWebsite),
                            DirectDownloadUrl = SanitizeHttpUrl(s.DirectDownloadUrl),
                            FallbackDownloadUrls = SanitizeUrlList(s.FallbackDownloadUrls),
                            IsUserFile = s.IsUserFile,
                            AlternativeSource = SanitizeHttpUrl(s.AlternativeSource),
                            AlternativeSourceName = string.IsNullOrWhiteSpace(s.AlternativeSourceName)
                                ? "SoftPortal"
                                : s.AlternativeSourceName.Trim(),
                            Publisher = s.Publisher?.Trim() ?? string.Empty,
                            LicenseType = string.IsNullOrWhiteSpace(s.LicenseType) ? "Freeware" : s.LicenseType.Trim(),
                            Architecture = string.IsNullOrWhiteSpace(s.Architecture) ? "x64" : s.Architecture.Trim(),
                            Sha256 = (s.Sha256 ?? string.Empty).Trim().Replace(" ", string.Empty).ToUpperInvariant(),
                            RequiresAdmin = s.RequiresAdmin,
                            GitHubRepo = SanitizeGitHubRepo(s.GitHubRepo),
                            WingetId = s.WingetId?.Trim() ?? string.Empty,
                            HasPortableVersion = s.HasPortableVersion,
                            DistributionNote = s.DistributionNote?.Trim() ?? string.Empty,
                            Notes = s.Notes?.Trim() ?? string.Empty,
                            ExtensionData = s.ExtensionData is not null
                                ? new Dictionary<string, System.Text.Json.JsonElement>(s.ExtensionData)
                                : null
                        };
                    })
                    .ToList(),
                ExtensionData = config.ExtensionData is not null
                    ? new Dictionary<string, System.Text.Json.JsonElement>(config.ExtensionData)
                    : null
            };

            string json = JsonSerializer.Serialize(sanitized, WriteOptions) + Environment.NewLine;
            AtomicFileWriter.WriteAllText(_paths.SourcesConfigPath, json);
            errorMessage = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.Error("Sources", "Не удалось сохранить sources.json.", ex);
            errorMessage = ex.Message;
            return false;
        }
    }

    public SourceEntry? FindById(SourcesConfig config, string? sourceId)
    {
        if (config?.Sources is null || string.IsNullOrWhiteSpace(sourceId))
        {
            return null;
        }

        return config.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, sourceId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Validates an optional HTTPS URL. Plain HTTP and non-HTTPS schemes are rejected
    /// to prevent unencrypted downloads and downgrade risks.
    /// </summary>
    public static string SanitizeHttpUrl(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string trimmed = raw.Trim();
        return DownloadService.TryValidateUrl(trimmed, out Uri? uri, out _) && uri is not null
            ? uri.AbsoluteUri
            : string.Empty;
    }

    public static List<string> SanitizeUrlList(IEnumerable<string>? urls)
    {
        var list = new List<string>();
        if (urls is null) return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in urls)
        {
            string clean = SanitizeHttpUrl(raw);
            if (!string.IsNullOrEmpty(clean) && seen.Add(clean))
            {
                list.Add(clean);
            }
        }
        return list;
    }

    public static string SanitizeGitHubRepo(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string trimmed = raw.Trim();
        if (trimmed.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["https://github.com/".Length..];
        }
        else if (trimmed.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed["http://github.com/".Length..];
        }

        trimmed = trimmed.Trim('/');
        string[] parts = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}/{parts[1]}" : string.Empty;
    }

    private void TryBackupCorrupted(string sourcePath)
    {
        try
        {
            Directory.CreateDirectory(_paths.BackupsDirectory);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string dest = Path.Combine(_paths.BackupsDirectory, $"sources.corrupted-{stamp}.bak");
            File.Copy(sourcePath, dest, overwrite: true);
        }
        catch
        {
            // Ignore backup errors if drive is read-only.
        }
    }
}
