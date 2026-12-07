using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.Core.Services;

/// <summary>
/// Zero-dependency online resolver & search service supporting:
/// 1. Verified direct vendor URLs stored in sources.json (e.g. Steam, Firefox, VS Code).
/// 2. Live GitHub Releases API (owner/repo -> latest tag -> Windows x64 .exe/.msi/.zip assets + sizes).
/// 3. Live Microsoft winget-pkgs manifest lookup (extracts official InstallerUrl + InstallerSha256 + Version).
/// 4. Live GitHub public repository search for adding arbitrary user apps.
/// All calls are explicit, read-only, async, and cancellation-aware.
/// </summary>
public sealed partial class OnlineAppSearchService : IOnlineAppSearchService
{
    private const string GitHubApiBase = "https://api.github.com";

    private readonly HttpClient _http;
    private readonly bool _ownsClient;
    private readonly ILoggerService _logger;

    public OnlineAppSearchService(ILoggerService logger, HttpClient? httpClient = null)
    {
        _logger = logger;
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsClient = false;
        }
        else
        {
            _http = CreateDefaultClient();
            _ownsClient = true;
        }
    }

    public async Task<OnlineResolveResult> ResolveAppOnlineAsync(
        AppEntry app,
        SourceEntry? source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);

        var candidates = new List<OnlineDownloadCandidate>();
        var diagnostics = new List<string>();
        bool preferPortable = app.ParsedProgramType == ProgramType.Portable;

        string officialSite = source?.OfficialWebsite ?? string.Empty;
        bool? hasPortable = source?.HasPortableVersion;
        string distNote = source?.DistributionNote ?? string.Empty;

        if (source?.IsUserFile == true)
        {
            return new OnlineResolveResult(
                Success: false,
                AppId: app.Id,
                AppName: app.Name,
                HasPortableVersion: hasPortable,
                DistributionNote: string.IsNullOrWhiteSpace(distNote)
                    ? "Пользовательский файл — официальная автоматическая загрузка не предусмотрена. Поместите файл на флешку вручную."
                    : distNote,
                OfficialWebsite: officialSite,
                Candidates: [],
                DiagnosticMessages: ["Помечено как пользовательский файл (isUserFile = true)."],
                Summary: $"«{app.Name}» — пользовательский файл, пропущен для онлайн-загрузки.");
        }

        if (string.IsNullOrWhiteSpace(distNote) && hasPortable == false)
        {
            distNote = $"{app.Name} не имеет официальной Portable-версии — загружается установщик (Installer).";
        }

        // 1. Live GitHub Releases (when official githubRepo is configured)
        if (!string.IsNullOrWhiteSpace(source?.GitHubRepo))
        {
            try
            {
                var ghAssets = await ResolveGitHubReleaseAsync(source.GitHubRepo, preferPortable, cancellationToken)
                    .ConfigureAwait(false);
                candidates.AddRange(ghAssets);
                if (ghAssets.Count == 0)
                {
                    diagnostics.Add($"GitHub ({source.GitHubRepo}): подходящих Windows x64 файлов не найдено.");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                diagnostics.Add($"GitHub ({source.GitHubRepo}): {ex.Message}");
                _logger.Warn("OnlineSearch", $"GitHub lookup failed for {source.GitHubRepo}: {ex.Message}");
            }
        }

        // 2. Live Microsoft winget-pkgs manifest (official vendor InstallerUrl + official SHA-256!)
        if (!string.IsNullOrWhiteSpace(source?.WingetId))
        {
            try
            {
                var wgAssets = await ResolveWingetPackageAsync(source.WingetId, cancellationToken)
                    .ConfigureAwait(false);
                foreach (var item in wgAssets)
                {
                    if (!candidates.Any(c => string.Equals(c.DownloadUrl, item.DownloadUrl, StringComparison.OrdinalIgnoreCase)))
                    {
                        candidates.Add(item);
                    }
                }
                if (wgAssets.Count == 0)
                {
                    diagnostics.Add($"winget-pkgs ({source.WingetId}): манифест Windows-установщика не найден.");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                diagnostics.Add($"winget-pkgs ({source.WingetId}): {ex.Message}");
                _logger.Warn("OnlineSearch", $"winget-pkgs lookup failed for {source.WingetId}: {ex.Message}");
            }
        }

        // 3. Verified permanent vendor direct URL + optional fallback official URLs
        var configuredDirectUrls = new List<(string Url, string Label)>();
        if (!string.IsNullOrWhiteSpace(source?.DirectDownloadUrl))
        {
            configuredDirectUrls.Add((source.DirectDownloadUrl, "Официальный URL"));
        }
        if (source?.FallbackDownloadUrls is { Count: > 0 })
        {
            foreach (string fb in source.FallbackDownloadUrls)
            {
                if (!string.IsNullOrWhiteSpace(fb))
                {
                    configuredDirectUrls.Add((fb, "Официальный URL (резерв)"));
                }
            }
        }

        foreach ((string rawUrl, string label) in configuredDirectUrls)
        {
            if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri? directUri) ||
                !directUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool alreadyPresent = candidates.Any(c =>
                string.Equals(c.DownloadUrl, directUri.AbsoluteUri, StringComparison.OrdinalIgnoreCase));
            if (alreadyPresent)
            {
                continue;
            }

            string urlFile = Uri.UnescapeDataString(Path.GetFileName(directUri.AbsolutePath));
            bool urlIsArchive = urlFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                urlFile.EndsWith(".7z", StringComparison.OrdinalIgnoreCase);
            string fallbackFile = urlIsArchive
                ? urlFile
                : Path.GetFileName(app.EffectiveExecutablePath);
            if (string.IsNullOrWhiteSpace(fallbackFile))
            {
                fallbackFile = urlFile;
            }
            if (string.IsNullOrWhiteSpace(fallbackFile) || !fallbackFile.Contains('.'))
            {
                fallbackFile = $"{app.Id}-setup.exe";
            }

            bool isArchive = fallbackFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                             fallbackFile.EndsWith(".7z", StringComparison.OrdinalIgnoreCase);
            candidates.Add(new OnlineDownloadCandidate(
                DisplayName: $"{app.Name} ({label.ToLowerInvariant()})",
                OriginLabel: label,
                Version: "latest",
                Architecture: source?.Architecture ?? "x64",
                FileName: fallbackFile,
                DownloadUrl: directUri.AbsoluteUri,
                Host: directUri.Host,
                Sha256: string.IsNullOrWhiteSpace(source?.Sha256) ? null : source.Sha256,
                SizeBytes: null,
                IsPortable: preferPortable && hasPortable == true,
                IsArchive: isArchive,
                InstallerType: isArchive ? Path.GetExtension(fallbackFile).TrimStart('.').ToLowerInvariant() : (preferPortable && hasPortable == true ? "portable" : "installer"),
                ReleasePageUrl: officialSite,
                Notes: distNote));
        }

        // Order best candidates first (prefer matching Portable/Installer preference, x64, with SHA-256)
        var ordered = candidates
            .OrderByDescending(c => preferPortable ? c.IsPortable : !c.IsPortable)
            .ThenByDescending(c => c.Architecture.Contains("64", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => !string.IsNullOrWhiteSpace(c.Sha256))
            .ThenBy(c => c.IsArchive)
            .ToArray();

        string summary = ordered.Length > 0
            ? $"Найдено официальных вариантов для «{app.Name}»: {ordered.Length} (рекомендуемый: {ordered[0].FileName}, {ordered[0].OriginLabel})."
            : $"Прямых ссылок для «{app.Name}» не найдено — откройте официальный сайт для ручной загрузки.";

        _logger.Info("OnlineSearch", summary);

        return new OnlineResolveResult(
            Success: ordered.Length > 0,
            AppId: app.Id,
            AppName: app.Name,
            HasPortableVersion: hasPortable,
            DistributionNote: distNote,
            OfficialWebsite: officialSite,
            Candidates: ordered,
            DiagnosticMessages: diagnostics,
            Summary: summary);
    }

    public async Task<IReadOnlyList<OnlineSearchResultItem>> SearchOnlineAsync(
        string query,
        IReadOnlyList<SourceEntry> localSources,
        IReadOnlyList<AppEntry> localApps,
        CancellationToken cancellationToken = default)
    {
        string trimmed = query?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return [];
        }

        var results = new List<OnlineSearchResultItem>();
        var appsBySource = localApps
            .GroupBy(a => a.EffectiveSourceId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 1. Instant local matches in verified sources.json catalog (works offline too!)
        foreach (SourceEntry src in localSources)
        {
            appsBySource.TryGetValue(src.Id, out AppEntry? linkedApp);
            bool matches =
                src.Name.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                src.Id.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                src.Publisher.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                src.WingetId.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                src.GitHubRepo.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                src.Notes.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                (linkedApp is not null && linkedApp.Description.Contains(trimmed, StringComparison.OrdinalIgnoreCase));

            if (!matches) continue;

            ProgramType pType = linkedApp?.ParsedProgramType
                ?? (src.HasPortableVersion == true ? ProgramType.Portable : ProgramType.Installer);

            string note = !string.IsNullOrWhiteSpace(src.DistributionNote)
                ? src.DistributionNote
                : src.HasPortableVersion == false
                    ? "Нет официальной Portable-версии — только установщик (Installer)."
                    : src.Notes;

            results.Add(new OnlineSearchResultItem(
                Title: src.Name,
                Publisher: src.Publisher,
                Description: linkedApp?.Description ?? src.Notes,
                SourceKind: "Каталог",
                Version: "sources.json",
                License: src.LicenseType,
                WebsiteUrl: src.OfficialWebsite,
                DirectDownloadUrl: string.IsNullOrWhiteSpace(src.DirectDownloadUrl) ? null : src.DirectDownloadUrl,
                GitHubRepo: string.IsNullOrWhiteSpace(src.GitHubRepo) ? null : src.GitHubRepo,
                WingetId: string.IsNullOrWhiteSpace(src.WingetId) ? null : src.WingetId,
                Sha256: string.IsNullOrWhiteSpace(src.Sha256) ? null : src.Sha256,
                SuggestedFileName: linkedApp is not null ? Path.GetFileName(linkedApp.EffectiveExecutablePath) : null,
                SizeBytes: null,
                HasPortableVersion: src.HasPortableVersion,
                DistributionNote: note,
                ExistingAppId: linkedApp?.Id,
                SuggestedCategory: linkedApp?.Category ?? "Other",
                SuggestedProgramType: pType));
        }

        // 2. If query looks like a Winget PackageIdentifier (e.g. "Valve.Steam", "7zip.7zip", "VideoLAN.VLC"),
        // query Microsoft winget-pkgs live!
        if (WingetIdRegex().IsMatch(trimmed))
        {
            try
            {
                var wg = await ResolveWingetPackageAsync(trimmed, cancellationToken).ConfigureAwait(false);
                if (wg.Count > 0)
                {
                    var top = wg[0];
                    string publisher = trimmed.Split('.')[0];
                    string title = trimmed.Split('.').Last();
                    results.Add(new OnlineSearchResultItem(
                        Title: $"{title} ({trimmed})",
                        Publisher: publisher,
                        Description: $"Официальный манифест Microsoft winget-pkgs • {top.InstallerType} • {top.Architecture} • {top.FileName}",
                        SourceKind: "winget-pkgs",
                        Version: top.Version,
                        License: "Official Vendor",
                        WebsiteUrl: top.ReleasePageUrl,
                        DirectDownloadUrl: top.DownloadUrl,
                        GitHubRepo: null,
                        WingetId: trimmed,
                        Sha256: top.Sha256,
                        SuggestedFileName: top.FileName,
                        SizeBytes: top.SizeBytes,
                        HasPortableVersion: top.IsPortable,
                        DistributionNote: top.IsPortable
                            ? "Портативный выпуск (Microsoft winget-pkgs)."
                            : "Официальный установщик (Installer) с SHA-256 из Microsoft winget-pkgs.",
                        ExistingAppId: null,
                        SuggestedCategory: "Utilities",
                        SuggestedProgramType: top.IsPortable ? ProgramType.Portable : ProgramType.Installer));
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.Warn("OnlineSearch", $"Direct winget-pkgs check failed for '{trimmed}': {ex.Message}");
            }
        }

        // 3. If query looks like "owner/repo", inspect that exact GitHub repo release!
        if (GitHubRepoRegex().IsMatch(trimmed))
        {
            try
            {
                var assets = await ResolveGitHubReleaseAsync(trimmed, preferPortable: true, cancellationToken)
                    .ConfigureAwait(false);
                if (assets.Count > 0)
                {
                    var top = assets[0];
                    string[] parts = trimmed.Split('/');
                    results.Add(new OnlineSearchResultItem(
                        Title: parts[1],
                        Publisher: parts[0],
                        Description: $"Последний релиз GitHub: {top.FileName} ({top.FormattedSize})",
                        SourceKind: "GitHub",
                        Version: top.Version,
                        License: "GitHub Release",
                        WebsiteUrl: top.ReleasePageUrl,
                        DirectDownloadUrl: top.DownloadUrl,
                        GitHubRepo: trimmed,
                        WingetId: null,
                        Sha256: top.Sha256,
                        SuggestedFileName: top.FileName,
                        SizeBytes: top.SizeBytes,
                        HasPortableVersion: top.IsPortable,
                        DistributionNote: top.Notes,
                        ExistingAppId: null,
                        SuggestedCategory: "Utilities",
                        SuggestedProgramType: top.IsPortable ? ProgramType.Portable : ProgramType.Installer));
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.Warn("OnlineSearch", $"Direct GitHub repo check failed for '{trimmed}': {ex.Message}");
            }
        }

        // 4. Live GitHub public repositories search (unauthenticated, returns real Windows projects)
        try
        {
            string encoded = Uri.EscapeDataString($"{trimmed} windows");
            string url = $"{GitHubApiBase}/search/repositories?q={encoded}&sort=stars&order=desc&per_page=8";
            using var req = CreateGitHubRequest(url);
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);

            if (resp.IsSuccessStatusCode)
            {
                await using Stream stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                if (doc.RootElement.TryGetProperty("items", out JsonElement items) &&
                    items.ValueKind == JsonValueKind.Array)
                {
                    var seenRepos = new HashSet<string>(
                        results.Where(r => !string.IsNullOrWhiteSpace(r.GitHubRepo)).Select(r => r.GitHubRepo!),
                        StringComparer.OrdinalIgnoreCase);

                    foreach (JsonElement item in items.EnumerateArray())
                    {
                        string fullName = GetJsonString(item, "full_name");
                        if (string.IsNullOrWhiteSpace(fullName) || !seenRepos.Add(fullName))
                        {
                            continue;
                        }

                        bool archived = item.TryGetProperty("archived", out var archEl) && archEl.ValueKind == JsonValueKind.True;
                        if (archived) continue;

                        string repoName = GetJsonString(item, "name");
                        string owner = item.TryGetProperty("owner", out var ownerEl) ? GetJsonString(ownerEl, "login") : string.Empty;
                        string desc = GetJsonString(item, "description");
                        string htmlUrl = GetJsonString(item, "html_url");
                        string homepage = GetJsonString(item, "homepage");
                        int stars = item.TryGetProperty("stargazers_count", out var stEl) && stEl.TryGetInt32(out int s) ? s : 0;
                        string license = item.TryGetProperty("license", out var licEl) && licEl.ValueKind == JsonValueKind.Object
                            ? GetJsonString(licEl, "spdx_id")
                            : "Open Source";
                        if (string.IsNullOrWhiteSpace(license) || license == "NOASSERTION") license = "GitHub";

                        bool mentionsPortable = desc.Contains("portable", StringComparison.OrdinalIgnoreCase) ||
                                                repoName.Contains("portable", StringComparison.OrdinalIgnoreCase);

                        string site = homepage.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                            ? homepage
                            : htmlUrl;

                        results.Add(new OnlineSearchResultItem(
                            Title: repoName,
                            Publisher: owner,
                            Description: string.IsNullOrWhiteSpace(desc) ? $"★ {stars:N0} на GitHub" : $"{desc} (★ {stars:N0})",
                            SourceKind: "GitHub",
                            Version: "релиз по запросу",
                            License: license,
                            WebsiteUrl: site,
                            DirectDownloadUrl: null,
                            GitHubRepo: fullName,
                            WingetId: null,
                            Sha256: null,
                            SuggestedFileName: null,
                            SizeBytes: null,
                            HasPortableVersion: mentionsPortable ? true : null,
                            DistributionNote: "Нажмите «Найти релиз» для проверки официальных Windows-файлов (.exe/.msi/.zip).",
                            ExistingAppId: null,
                            SuggestedCategory: "Utilities",
                            SuggestedProgramType: mentionsPortable ? ProgramType.Portable : ProgramType.Installer));
                    }
                }
            }
            else
            {
                _logger.Warn("OnlineSearch", $"GitHub search HTTP {(int)resp.StatusCode} для запроса «{trimmed}».");
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.Warn("OnlineSearch", $"Ошибка онлайн-поиска GitHub для «{trimmed}»: {ex.Message}");
        }

        return results;
    }

    public async Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveGitHubReleaseAsync(
        string ownerRepo,
        bool preferPortable,
        CancellationToken cancellationToken = default)
    {
        string clean = ownerRepo.Trim().Trim('/');
        if (!GitHubRepoRegex().IsMatch(clean))
        {
            return [];
        }

        string url = $"{GitHubApiBase}/repos/{clean}/releases/latest";
        using var req = CreateGitHubRequest(url);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);

        if (!resp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)resp.StatusCode} ({resp.ReasonPhrase})");
        }

        await using Stream stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        JsonElement root = doc.RootElement;
        string tag = GetJsonString(root, "tag_name");
        string htmlUrl = GetJsonString(root, "html_url");

        var list = new List<OnlineDownloadCandidate>();
        if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string name = GetJsonString(asset, "name");
            string dlUrl = GetJsonString(asset, "browser_download_url");
            long? size = asset.TryGetProperty("size", out var szEl) && szEl.TryGetInt64(out long sz) ? sz : null;

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dlUrl))
            {
                continue;
            }

            if (!IsWindowsBinaryAsset(name))
            {
                continue;
            }

            if (!Uri.TryCreate(dlUrl, UriKind.Absolute, out Uri? uri) ||
                !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string lower = name.ToLowerInvariant();
            bool isArchive = lower.EndsWith(".zip", StringComparison.Ordinal);
            bool isMsi = lower.EndsWith(".msi", StringComparison.Ordinal);
            bool isSetup = lower.Contains("setup", StringComparison.Ordinal) ||
                           lower.Contains("install", StringComparison.Ordinal) ||
                           isMsi;
            bool isPortable = !isSetup && (
                lower.Contains("portable", StringComparison.Ordinal) ||
                lower.EndsWith("p.exe", StringComparison.Ordinal) ||
                lower.Contains("-bin.zip", StringComparison.Ordinal) ||
                isArchive);

            string arch = lower.Contains("x86", StringComparison.Ordinal) && !lower.Contains("x86_64", StringComparison.Ordinal)
                ? "x86"
                : lower.Contains("win32", StringComparison.Ordinal)
                    ? "x86"
                    : "x64";

            // GitHub REST API v2025+ optionally exposes asset "digest": "sha256:<hex>"
            string? sha256 = null;
            string digest = GetJsonString(asset, "digest");
            if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) && digest.Length == 71)
            {
                sha256 = digest[7..].ToUpperInvariant();
            }

            list.Add(new OnlineDownloadCandidate(
                DisplayName: $"{clean} {tag} — {name}",
                OriginLabel: "GitHub Releases",
                Version: tag,
                Architecture: arch,
                FileName: name,
                DownloadUrl: uri.AbsoluteUri,
                Host: uri.Host,
                Sha256: sha256,
                SizeBytes: size,
                IsPortable: isPortable,
                IsArchive: isArchive,
                InstallerType: isPortable ? (isArchive ? "portable-zip" : "portable") : (isMsi ? "msi" : "exe"),
                ReleasePageUrl: htmlUrl,
                Notes: isArchive
                    ? "ZIP-архив из официального GitHub Release (доступна безопасная распаковка)."
                    : isPortable
                        ? "Портативный исполняемый файл из официального GitHub Release."
                        : "Официальный установщик Windows из GitHub Release."));
        }

        return list
            .OrderByDescending(c => preferPortable ? c.IsPortable : !c.IsPortable)
            .ThenByDescending(c => c.Architecture == "x64")
            .ThenBy(c => c.FileName.Contains("windows_7", StringComparison.OrdinalIgnoreCase) ||
                         c.FileName.Contains("win7", StringComparison.OrdinalIgnoreCase) ||
                         c.FileName.Contains("32bit", StringComparison.OrdinalIgnoreCase))
            .ThenBy(c => c.FileName.Contains("beta", StringComparison.OrdinalIgnoreCase) ||
                         c.FileName.Contains("nightly", StringComparison.OrdinalIgnoreCase) ||
                         c.FileName.Contains("debug", StringComparison.OrdinalIgnoreCase))
            .ThenBy(c => c.IsArchive)
            .Take(6)
            .ToArray();
    }

    public async Task<IReadOnlyList<OnlineDownloadCandidate>> ResolveWingetPackageAsync(
        string wingetId,
        CancellationToken cancellationToken = default)
    {
        string cleanId = wingetId.Trim();
        if (!WingetIdRegex().IsMatch(cleanId))
        {
            return [];
        }

        string firstLetter = char.ToLowerInvariant(cleanId[0]).ToString();
        string pathSegments = cleanId.Replace('.', '/');
        string versionsUrl = $"{GitHubApiBase}/repos/microsoft/winget-pkgs/contents/manifests/{firstLetter}/{pathSegments}";

        using var verReq = CreateGitHubRequest(versionsUrl);
        using var verResp = await _http.SendAsync(verReq, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);

        if (!verResp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)verResp.StatusCode} ({verResp.ReasonPhrase})");
        }

        var versionDirs = new List<string>();
        await using (Stream vs = await verResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        using (JsonDocument vdoc = await JsonDocument.ParseAsync(vs, cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            if (vdoc.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            foreach (JsonElement item in vdoc.RootElement.EnumerateArray())
            {
                if (!string.Equals(GetJsonString(item, "type"), "dir", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string name = GetJsonString(item, "name");
                // Skip sub-package directories like "Beta", "Nightly", "Insiders", "lt2", "RC", "ShizukuEdition"
                if (name.Length > 0 && char.IsDigit(name[0]))
                {
                    versionDirs.Add(name);
                }
            }
        }

        if (versionDirs.Count == 0)
        {
            return [];
        }

        versionDirs.Sort(CompareVersionStrings);
        string latestVersion = versionDirs[^1];

        string installerYamlPath = $"manifests/{firstLetter}/{pathSegments}/{latestVersion}/{cleanId}.installer.yaml";
        string yamlApiUrl = $"{GitHubApiBase}/repos/microsoft/winget-pkgs/contents/{installerYamlPath}";
        string releasePage = $"https://github.com/microsoft/winget-pkgs/tree/master/manifests/{firstLetter}/{pathSegments}/{latestVersion}";

        using var yReq = CreateGitHubRequest(yamlApiUrl);
        using var yResp = await _http.SendAsync(yReq, HttpCompletionOption.ResponseContentRead, cancellationToken)
            .ConfigureAwait(false);

        if (!yResp.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"HTTP {(int)yResp.StatusCode} при чтении {cleanId}.installer.yaml");
        }

        string yamlText;
        await using (Stream ys = await yResp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        using (JsonDocument ydoc = await JsonDocument.ParseAsync(ys, cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            string b64 = GetJsonString(ydoc.RootElement, "content").Replace("\n", string.Empty).Replace("\r", string.Empty);
            if (string.IsNullOrWhiteSpace(b64))
            {
                return [];
            }
            yamlText = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
        }

        return ParseWingetInstallerYaml(yamlText, cleanId, latestVersion, releasePage);
    }

    public string BuildWebSearchUrl(string query, string engineKey = "google")
    {
        string q = (query ?? string.Empty).Trim();
        string fullQuery = q.Length == 0
            ? "official download windows x64"
            : $"{q} official download windows x64";

        string encoded = Uri.EscapeDataString(fullQuery);
        string rawEncoded = Uri.EscapeDataString(q);

        return engineKey.Trim().ToLowerInvariant() switch
        {
            "bing" => $"https://www.bing.com/search?q={encoded}",
            "duckduckgo" => $"https://duckduckgo.com/?q={encoded}",
            "softportal" => $"https://www.softportal.com/search.php?q={rawEncoded}",
            "winget" => $"https://winget.run/search?query={rawEncoded}",
            _ => $"https://www.google.com/search?q={encoded}"
        };
    }

    /// <summary>
    /// Pure-C# parser for Microsoft winget-pkgs *.installer.yaml manifests (zero external YAML packages).
    /// Extracts verified HTTPS InstallerUrl, InstallerSha256, Architecture, InstallerLocale, and InstallerType.
    /// </summary>
    public static IReadOnlyList<OnlineDownloadCandidate> ParseWingetInstallerYaml(
        string yaml,
        string packageId,
        string fallbackVersion,
        string releasePageUrl)
    {
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return [];
        }

        string pkgVersion = fallbackVersion;
        string rootInstallerType = "exe";
        string rootNestedType = string.Empty;

        var rawEntries = new List<Dictionary<string, string>>();
        Dictionary<string, string>? current = null;
        bool inInstallers = false;

        foreach (string rawLine in yaml.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            if (!char.IsWhiteSpace(line[0]) && !trimmed.StartsWith('-'))
            {
                if (trimmed.Equals("Installers:", StringComparison.OrdinalIgnoreCase))
                {
                    inInstallers = true;
                    continue;
                }

                inInstallers = false;
                if (TrySplitYamlKeyValue(trimmed, out string rk, out string rv))
                {
                    if (rk.Equals("PackageVersion", StringComparison.OrdinalIgnoreCase) && rv.Length > 0)
                        pkgVersion = rv;
                    else if (rk.Equals("InstallerType", StringComparison.OrdinalIgnoreCase) && rv.Length > 0)
                        rootInstallerType = rv;
                    else if (rk.Equals("NestedInstallerType", StringComparison.OrdinalIgnoreCase) && rv.Length > 0)
                        rootNestedType = rv;
                }
                continue;
            }

            if (!inInstallers)
            {
                continue;
            }

            // Start of a new list element inside Installers: (e.g. "- Architecture: x64" or "  - InstallerUrl: ...")
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) &&
                (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("  - ", StringComparison.Ordinal)))
            {
                string afterDash = trimmed[2..].Trim();
                if (TrySplitYamlKeyValue(afterDash, out string ik, out string iv) &&
                    IsInstallerItemKey(ik))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        [ik] = iv
                    };
                    rawEntries.Add(current);
                }
                continue;
            }

            if (current is not null && TrySplitYamlKeyValue(trimmed, out string k, out string v))
            {
                if (IsInstallerItemKey(k) && !string.IsNullOrEmpty(v))
                {
                    current[k] = v;
                }
            }
        }

        var candidates = new List<OnlineDownloadCandidate>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dict in rawEntries)
        {
            if (!dict.TryGetValue("InstallerUrl", out string? dlUrl) || string.IsNullOrWhiteSpace(dlUrl))
            {
                continue;
            }

            if (!Uri.TryCreate(dlUrl, UriKind.Absolute, out Uri? uri) ||
                !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string arch = dict.TryGetValue("Architecture", out string? a) ? a.ToLowerInvariant() : "x64";
            if (arch is "arm64" or "arm")
            {
                continue; // Target platform is Windows 10/11 x64
            }

            if (!seenUrls.Add(uri.AbsoluteUri))
            {
                continue;
            }

            string instType = dict.TryGetValue("InstallerType", out string? t) ? t.ToLowerInvariant() : rootInstallerType.ToLowerInvariant();
            string nestedType = dict.TryGetValue("NestedInstallerType", out string? nt) ? nt.ToLowerInvariant() : rootNestedType.ToLowerInvariant();
            string locale = dict.TryGetValue("InstallerLocale", out string? loc) ? loc : string.Empty;
            string? sha256 = dict.TryGetValue("InstallerSha256", out string? h) && h.Length == 64
                ? h.ToUpperInvariant()
                : null;

            string fileName = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath));
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.Contains('.'))
            {
                string ext = instType == "zip" ? ".zip" : instType == "msi" ? ".msi" : ".exe";
                fileName = $"{packageId.Split('.').Last()}-{pkgVersion}{ext}";
            }

            bool isArchive = instType == "zip" || fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
            bool isPortable = instType == "portable" || nestedType == "portable" ||
                              fileName.Contains("portable", StringComparison.OrdinalIgnoreCase);

            string localeSuffix = string.IsNullOrWhiteSpace(locale) ? string.Empty : $" [{locale}]";
            candidates.Add(new OnlineDownloadCandidate(
                DisplayName: $"{packageId} v{pkgVersion} ({arch}){localeSuffix}",
                OriginLabel: "Microsoft winget-pkgs",
                Version: pkgVersion,
                Architecture: arch,
                FileName: fileName,
                DownloadUrl: uri.AbsoluteUri,
                Host: uri.Host,
                Sha256: sha256,
                SizeBytes: null,
                IsPortable: isPortable,
                IsArchive: isArchive,
                InstallerType: string.IsNullOrEmpty(nestedType) ? instType : $"{instType}/{nestedType}",
                ReleasePageUrl: releasePageUrl,
                Notes: sha256 is not null
                    ? "Официальная ссылка и эталонный SHA-256 из репозитория Microsoft winget-pkgs."
                    : "Официальная ссылка из репозитория Microsoft winget-pkgs."));
        }

        // Prefer x64, then ru-RU / en-US / locale-neutral, then EXE over ZIP
        return candidates
            .OrderByDescending(c => c.Architecture == "x64")
            .ThenByDescending(c => c.DisplayName.Contains("[ru", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => !c.DisplayName.Contains('['))
            .ThenByDescending(c => c.DisplayName.Contains("[en", StringComparison.OrdinalIgnoreCase))
            .ThenBy(c => c.IsArchive)
            .Take(5)
            .ToArray();
    }

    /// <summary>
    /// Natural numeric version comparator (e.g. "4.16" > "4.9", "11.58" > "11.9").
    /// </summary>
    public static int CompareVersionStrings(string? a, string? b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return 0;
        if (string.IsNullOrEmpty(a)) return -1;
        if (string.IsNullOrEmpty(b)) return 1;

        string[] pa = VersionTokenSplitRegex().Split(a.TrimStart('v', 'V'));
        string[] pb = VersionTokenSplitRegex().Split(b.TrimStart('v', 'V'));
        int max = Math.Max(pa.Length, pb.Length);

        for (int i = 0; i < max; i++)
        {
            string sa = i < pa.Length ? pa[i] : "0";
            string sb = i < pb.Length ? pb[i] : "0";

            bool na = long.TryParse(sa, out long va);
            bool nb = long.TryParse(sb, out long vb);

            int cmp = (na, nb) switch
            {
                (true, true) => va.CompareTo(vb),
                (true, false) => 1,
                (false, true) => -1,
                _ => string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase)
            };

            if (cmp != 0) return cmp;
        }

        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsWindowsBinaryAsset(string fileName)
    {
        string lower = fileName.ToLowerInvariant();
        if (!(lower.EndsWith(".exe", StringComparison.Ordinal) ||
              lower.EndsWith(".msi", StringComparison.Ordinal) ||
              lower.EndsWith(".zip", StringComparison.Ordinal)))
        {
            return false;
        }

        // Exclude non-Windows, ARM, debug symbols, checksums, and source archives
        string[] excluded =
        [
            "linux", "darwin", "macos", "osx", ".dmg", ".appimage", ".deb", ".rpm",
            "android", ".apk", "freebsd", "arm64", "aarch64", "-arm-", "_arm",
            "symbols", ".pdb", "-pdb", "_pdb", "pdbs", "source", "blockmap", "sha256", "sig"
        ];
        foreach (string bad in excluded)
        {
            if (lower.Contains(bad, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsInstallerItemKey(string key) =>
        key.Equals("Architecture", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("InstallerLocale", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("InstallerType", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("NestedInstallerType", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("Scope", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("InstallerUrl", StringComparison.OrdinalIgnoreCase) ||
        key.Equals("InstallerSha256", StringComparison.OrdinalIgnoreCase);

    private static bool TrySplitYamlKeyValue(string trimmed, out string key, out string value)
    {
        int idx = trimmed.IndexOf(':');
        if (idx <= 0)
        {
            key = string.Empty;
            value = string.Empty;
            return false;
        }

        key = trimmed[..idx].Trim();
        value = trimmed[(idx + 1)..].Trim().Trim('\'', '"');
        return key.Length > 0;
    }

    private static HttpRequestMessage CreateGitHubRequest(string url)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        req.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        return req;
    }

    private static string GetJsonString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out JsonElement val) && val.ValueKind == JsonValueKind.String
            ? val.GetString() ?? string.Empty
            : string.Empty;

    private static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(AppVersionInfo.UserAgent);
        return client;
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _http.Dispose();
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9\-_+]*(\.[A-Za-z0-9][A-Za-z0-9\-_+]*)+$")]
    private static partial Regex WingetIdRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex GitHubRepoRegex();

    [GeneratedRegex(@"[\.\-_+]")]
    private static partial Regex VersionTokenSplitRegex();
}
