using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows.Input;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;
using HasberdLauncher.Services;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// Partial MainViewModel extension for v2.2.0:
/// Resilient batch online fallback downloader for applications absent from the USB/storage drive.
/// - Downloads exclusively from verified official sources (GitHub Releases -> winget-pkgs -> direct/fallback URLs).
/// - Rejects HTML pages and SHA-256 hash mismatches.
/// - Safely skips user-supplied files (StarDesk, Office Pro Plus, install_all.bat).
/// - If any server is unreachable or errors out, logs it, marks it skipped/failed, and IMMEDIATELY continues to the next app.
/// - Always asks explicit user confirmation before starting network transfers.
/// - Never executes downloaded executables outside an explicitly confirmed install queue.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly IMissingAppsDownloadService _missingDownloader;
    private CancellationTokenSource? _batchDownloadCts;

    private bool _downloadMissingBeforeInstall = true;
    private bool _isBatchDownloading;
    private double _batchProgressPercent;
    private string _batchHeadline = string.Empty;
    private string _batchCurrentDetail = string.Empty;
    private string _batchSummaryText = string.Empty;
    private int _batchFailedCount;
    private int _batchManualWebsitesCount;

    public ObservableCollection<BatchDownloadItemResult> BatchResults { get; } = [];

    public bool DownloadMissingBeforeInstall
    {
        get => _downloadMissingBeforeInstall;
        set
        {
            if (SetProperty(ref _downloadMissingBeforeInstall, value))
            {
                _settings.DownloadMissingFromOfficialSources = value;
                if (!_suppressSelectionPersist)
                {
                    PersistSettingsSafely();
                }
                OnPropertyChanged(nameof(InstallPreviewSummary));
            }
        }
    }

    public bool IsBatchDownloading
    {
        get => _isBatchDownloading;
        private set
        {
            if (SetProperty(ref _isBatchDownloading, value))
            {
                OnPropertyChanged(nameof(HasBatchPanelVisible));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool HasBatchResults => BatchResults.Count > 0;
    public bool HasBatchPanelVisible => IsBatchDownloading || BatchResults.Count > 0;
    public bool HasBatchFailedItems => _batchFailedCount > 0 && !IsBatchDownloading;
    public bool HasBatchManualWebsites => _batchManualWebsitesCount > 0;

    public double BatchProgressPercent
    {
        get => _batchProgressPercent;
        private set => SetProperty(ref _batchProgressPercent, value);
    }

    public string BatchHeadline
    {
        get => _batchHeadline;
        private set => SetProperty(ref _batchHeadline, value);
    }

    public string BatchCurrentDetail
    {
        get => _batchCurrentDetail;
        private set => SetProperty(ref _batchCurrentDetail, value);
    }

    public string BatchSummaryText
    {
        get => _batchSummaryText;
        private set => SetProperty(ref _batchSummaryText, value);
    }

    public int BatchFailedCount
    {
        get => _batchFailedCount;
        private set
        {
            if (SetProperty(ref _batchFailedCount, value))
            {
                OnPropertyChanged(nameof(HasBatchFailedItems));
            }
        }
    }

    public int BatchManualWebsitesCount
    {
        get => _batchManualWebsitesCount;
        private set
        {
            if (SetProperty(ref _batchManualWebsitesCount, value))
            {
                OnPropertyChanged(nameof(HasBatchManualWebsites));
            }
        }
    }

    public ICommand DownloadAllMissingInProfileCommand { get; private set; } = null!;
    public ICommand DownloadSelectedMissingCommand { get; private set; } = null!;
    public ICommand DownloadAllMissingCatalogCommand { get; private set; } = null!;
    public ICommand RetryFailedBatchDownloadsCommand { get; private set; } = null!;
    public ICommand CancelBatchDownloadCommand { get; private set; } = null!;
    public ICommand OpenManualBatchWebsitesCommand { get; private set; } = null!;
    public ICommand OpenBatchItemWebsiteCommand { get; private set; } = null!;
    public ICommand DismissBatchResultsCommand { get; private set; } = null!;

    private void InitBatchDownloadCommands()
    {
        _downloadMissingBeforeInstall = _settings.DownloadMissingFromOfficialSources;

        DownloadAllMissingInProfileCommand = new AsyncRelayCommand(
            DownloadAllMissingInProfileAsync,
            () => !IsBatchDownloading);
        DownloadSelectedMissingCommand = new AsyncRelayCommand(
            DownloadSelectedMissingAsync,
            () => !IsBatchDownloading);
        DownloadAllMissingCatalogCommand = new AsyncRelayCommand(
            DownloadAllMissingCatalogAsync,
            () => !IsBatchDownloading);
        RetryFailedBatchDownloadsCommand = new AsyncRelayCommand(
            RetryFailedBatchDownloadsAsync,
            () => !IsBatchDownloading && BatchResults.Any(r => r.Status == BatchDownloadItemStatus.Failed));
        CancelBatchDownloadCommand = new RelayCommand(
            () => _batchDownloadCts?.Cancel(),
            () => IsBatchDownloading && _batchDownloadCts is not null);
        OpenManualBatchWebsitesCommand = new RelayCommand(
            OpenManualBatchWebsites,
            () => BatchResults.Any(r =>
                r.Status is BatchDownloadItemStatus.ManualWebsiteRequired or BatchDownloadItemStatus.Failed &&
                r.HasOfficialWebsite));
        OpenBatchItemWebsiteCommand = new RelayCommand<BatchDownloadItemResult>(OpenBatchItemWebsite);
        DismissBatchResultsCommand = new RelayCommand(() =>
        {
            if (IsBatchDownloading) return;
            BatchResults.Clear();
            BatchSummaryText = string.Empty;
            BatchHeadline = string.Empty;
            BatchCurrentDetail = string.Empty;
            BatchFailedCount = 0;
            BatchManualWebsitesCount = 0;
            OnPropertyChanged(nameof(HasBatchResults));
            OnPropertyChanged(nameof(HasBatchPanelVisible));
        });
    }

    internal SourceEntry? FindSourceById(string sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId)) return null;
        return _sourcesConfig.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, sourceId, StringComparison.OrdinalIgnoreCase));
    }

    private Dictionary<string, SourceEntry> BuildSourcesLookup()
    {
        var dict = new Dictionary<string, SourceEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (SourceEntry s in _sourcesConfig.Sources)
        {
            if (!string.IsNullOrWhiteSpace(s.Id))
            {
                dict[s.Id] = s;
            }
        }
        return dict;
    }

    private bool IsMissingOnStorageRoot(AppEntry entry)
    {
        if (entry.ParsedProgramType == ProgramType.System) return false;
        var inspected = _availability.Inspect(entry);
        string? exe = inspected.ResolvedPrimaryExecutable;
        if (string.IsNullOrWhiteSpace(exe)) return true;
        bool onRoot = exe.StartsWith(_paths.ActiveStorageRoot, StringComparison.OrdinalIgnoreCase);
        return !onRoot || !File.Exists(exe);
    }

    private Task DownloadAllMissingInProfileAsync()
    {
        var missing = _allCards
            .Where(c => c.Entry.BelongsToProfile(ActiveProfileKey))
            .Select(c => c.Entry)
            .Where(IsMissingOnStorageRoot)
            .ToArray();

        return RunConfirmedBatchDownloadAsync(
            missing,
            $"Отсутствующие программы профиля «{ActiveProfileDisplayName}»");
    }

    private Task DownloadSelectedMissingAsync()
    {
        var selected = new List<AppEntry>();
        foreach (var c in InstallableApps.Where(a => a.IsInstallSelected))
        {
            if (IsMissingOnStorageRoot(c.Entry)) selected.Add(c.Entry);
        }
        if (IncludeSelectedBrowsersInInstall)
        {
            foreach (var b in SelectableBrowsers.Where(x => x.IsBrowserSelected))
            {
                if (IsMissingOnStorageRoot(b.Entry)) selected.Add(b.Entry);
            }
        }

        if (selected.Count == 0)
        {
            ShowToast("Все выбранные программы и браузеры уже присутствуют на носителе.", "#10B981");
            return Task.CompletedTask;
        }

        return RunConfirmedBatchDownloadAsync(selected, "Выбранные отсутствующие установщики");
    }

    private Task DownloadAllMissingCatalogAsync()
    {
        var missing = _allCards
            .Select(c => c.Entry)
            .Where(IsMissingOnStorageRoot)
            .ToArray();

        return RunConfirmedBatchDownloadAsync(missing, "Весь каталог HASBERD TOOLKIT");
    }

    private Task RetryFailedBatchDownloadsAsync()
    {
        var failedIds = BatchResults
            .Where(r => r.Status == BatchDownloadItemStatus.Failed)
            .Select(r => r.AppId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var retryEntries = _allCards
            .Select(c => c.Entry)
            .Where(e => failedIds.Contains(e.Id))
            .ToArray();

        if (retryEntries.Length == 0)
        {
            return Task.CompletedTask;
        }

        return RunConfirmedBatchDownloadAsync(retryEntries, "Повтор недоступных серверов");
    }

    private async Task RunConfirmedBatchDownloadAsync(IReadOnlyList<AppEntry> targets, string scopeTitle)
    {
        if (IsBatchDownloading)
        {
            ShowToast("Пакетная загрузка уже выполняется.", "#F59E0B");
            return;
        }

        if (targets.Count == 0)
        {
            ShowToast("Отсутствующих файлов не найдено — все приложения уже на диске!", "#10B981");
            return;
        }

        var sourcesById = BuildSourcesLookup();
        int autoCount = 0;
        int manualCount = 0;
        int userCount = 0;

        foreach (AppEntry app in targets)
        {
            sourcesById.TryGetValue(app.EffectiveSourceId, out SourceEntry? s);
            if (s?.IsUserFile == true || app.IsRuntime)
            {
                userCount++;
            }
            else if (s is not null &&
                     (!string.IsNullOrWhiteSpace(s.GitHubRepo) ||
                      !string.IsNullOrWhiteSpace(s.WingetId) ||
                      !string.IsNullOrWhiteSpace(s.DirectDownloadUrl) ||
                      s.FallbackDownloadUrls.Count > 0))
            {
                autoCount++;
            }
            else
            {
                manualCount++;
            }
        }

        var body = new StringBuilder();
        body.AppendLine($"Область: {scopeTitle}");
        body.AppendLine($"Папка назначения: {_paths.ActiveStorageRoot}");
        long? freeBytes = DownloadService.TryGetAvailableFreeSpaceBytes(_paths.ActiveStorageRoot);
        if (freeBytes.HasValue)
        {
            body.AppendLine($"Свободно на накопителе: {ByteSizeFormatter.Format(freeBytes.Value)}");
            // Heuristic warning for Ventoy drives storing Windows 10/11 ISOs (~100 MB rough average per app)
            long recommendedBytes = Math.Max(512L * 1024 * 1024, autoCount * 100L * 1024 * 1024);
            if (autoCount > 0 && freeBytes.Value < recommendedBytes)
            {
                body.AppendLine($"⚠ ВНИМАНИЕ: мало свободного места! Для {autoCount} приложений рекомендуется от ~{ByteSizeFormatter.Format(recommendedBytes)} (учитывайте место под ISO-образы Windows 10/11 на Ventoy). Существующие файлы НЕ будут удаляться автоматически — при нехватке места загрузка остановится с предупреждением, или выберите выборочную докачку.");
            }
        }
        body.AppendLine();
        body.AppendLine($"• Автоматически с официальных HTTPS-источников: {autoCount}");
        body.AppendLine($"• Только вручную (сайты с HTML/защитой): {manualCount}");
        body.AppendLine($"• Пользовательские файлы (будут пропущены): {userCount}");
        body.AppendLine();
        body.AppendLine("Приоритет источников: GitHub Releases API → Microsoft winget-pkgs → официальный HTTPS URL (+ резерв).");
        body.AppendLine("• Поддерживается только HTTPS (HTTP и понижение HTTPS→HTTP блокируются).");
        body.AppendLine("• HTML-страницы ошибок отклоняются; проверяются SHA-256 и цифровая подпись Authenticode.");
        body.AppendLine("• Файлы с несовпадающим SHA-256, отозванной или недействительной подписью автоматически удаляются.");
        body.AppendLine("• ZIP-архивы безопасно распаковываются (защита от ZipSlip) с проверкой извлечённого EXE/MSI.");
        body.AppendLine("• Если сервер одного приложения не отвечает — оно пропускается, и загрузка переходит к следующему.");
        body.Append("• Скачанные файлы НЕ запускаются автоматически (существующие файлы на USB не удаляются).");

        bool confirmed = _dialogs.ShowConfirm(
            "Подтвердите загрузку недостающих приложений",
            $"Докачать {autoCount} из {targets.Count} отсутствующих программ с официальных сайтов?",
            body.ToString(),
            "Начать загрузку",
            "Отмена");

        if (!confirmed) return;

        // Navigate user to Sources page if invoked from Overview so they can see the full live log
        BatchResults.Clear();
        BatchFailedCount = 0;
        BatchManualWebsitesCount = 0;
        BatchProgressPercent = 0;
        BatchSummaryText = string.Empty;
        BatchHeadline = $"Докачка с официальных сайтов: 0 / {targets.Count} ({scopeTitle})";
        BatchCurrentDetail = "Подготовка списка источников...";
        IsBatchDownloading = true;
        OnPropertyChanged(nameof(HasBatchResults));
        OnPropertyChanged(nameof(HasBatchPanelVisible));

        if (ActiveSection == AppSection.Overview)
        {
            ActiveSection = AppSection.Sources;
        }

        _batchDownloadCts?.Dispose();
        _batchDownloadCts = new CancellationTokenSource();
        CancellationToken ct = _batchDownloadCts.Token;

        var progress = new Progress<BatchDownloadProgress>(p =>
        {
            double overall = p.TotalCount > 0
                ? (((p.CurrentIndex - 1) + ((p.FilePercent ?? 0) / 100.0)) / p.TotalCount) * 100.0
                : 0;
            BatchProgressPercent = Math.Clamp(overall, 0, 100);
            BatchHeadline = $"Докачка: {p.CurrentIndex} / {p.TotalCount} — {p.AppName}";
            BatchCurrentDetail = p.StageText;

            if (p.CompletedItem is not null)
            {
                BatchResults.Add(p.CompletedItem);
                BatchFailedCount = BatchResults.Count(r => r.Status == BatchDownloadItemStatus.Failed);
                BatchManualWebsitesCount = BatchResults.Count(r =>
                    r.Status is BatchDownloadItemStatus.ManualWebsiteRequired or BatchDownloadItemStatus.Failed &&
                    r.HasOfficialWebsite);
                OnPropertyChanged(nameof(HasBatchResults));
            }
        });

        try
        {
            BatchDownloadSummary summary = await _missingDownloader.DownloadBatchAsync(
                targets,
                sourcesById,
                new BatchDownloadOptions(
                    AutoExtractPortableZips: true,
                    OverwriteExisting: false,
                    PerServerTimeoutSeconds: 25,
                    VerifyHashAndSignature: true),
                progress,
                ct);

            BatchProgressPercent = summary.WasCancelled ? BatchProgressPercent : 100;
            BatchHeadline = summary.WasCancelled
                ? "Пакетная докачка остановлена пользователем"
                : $"Пакетная докачка завершена (загружено: {summary.DownloadedCount})";
            BatchCurrentDetail = summary.SummaryText;
            BatchSummaryText = summary.SummaryText;
            BatchFailedCount = summary.FailedCount + summary.BlockedSecurityCount;
            BatchManualWebsitesCount = summary.Items.Count(r =>
                r.Status is BatchDownloadItemStatus.ManualWebsiteRequired or BatchDownloadItemStatus.Failed &&
                r.HasOfficialWebsite);

            // Immediately refresh card statuses so newly downloaded apps turn green!
            RefreshAll(showToast: false, reloadIcons: true);
            ShowToast(summary.SummaryText, summary.DownloadedCount > 0 ? "#10B981" : "#F59E0B");
        }
        catch (Exception ex)
        {
            _logger.Error("BatchDownload", "Непредвиденная ошибка пакетной загрузки.", ex);
            BatchHeadline = "Ошибка пакетной загрузки";
            BatchCurrentDetail = ex.Message;
            ShowToast($"Ошибка пакетной загрузки: {ex.Message}", "#EF4444");
        }
        finally
        {
            _batchDownloadCts?.Dispose();
            _batchDownloadCts = null;
            IsBatchDownloading = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void OpenBatchItemWebsite(BatchDownloadItemResult? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.OfficialWebsite)) return;
        if (!_launcher.OpenUrl(item.OfficialWebsite, null, out string? err))
        {
            ShowToast(err ?? "Не удалось открыть ссылку.", "#EF4444");
        }
    }

    private void OpenManualBatchWebsites()
    {
        var urls = BatchResults
            .Where(r => r.Status is BatchDownloadItemStatus.ManualWebsiteRequired or BatchDownloadItemStatus.Failed &&
                        !string.IsNullOrWhiteSpace(r.OfficialWebsite))
            .Select(r => (r.AppName, Url: r.OfficialWebsite!))
            .DistinctBy(x => x.Url, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (urls.Length == 0) return;

        if (urls.Length > 3)
        {
            string list = string.Join(Environment.NewLine, urls.Select(x => $"• {x.AppName}: {x.Url}"));
            bool ok = _dialogs.ShowConfirm(
                "Открыть официальные сайты в браузере?",
                $"Будет открыто вкладок: {urls.Length}. Продолжить?",
                list,
                "Открыть все",
                "Отмена");
            if (!ok) return;
        }

        foreach ((_, string url) in urls)
        {
            _launcher.OpenUrl(url, null, out _);
        }
        ShowToast($"Открыто официальных страниц загрузки: {urls.Length}.", "#06B6D4");
    }
}
