using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

/// <summary>
/// Partial MainViewModel extension for v2.1.0:
/// - Multi-drive detection of existing Programs/ folders (e.g. C:\Programs, G:\Programs)
///   and automatic safe creation of missing canonical + custom subfolders (without touching existing files)
/// - Session-scoped external storage root switching while keeping apps.json 100% relative
/// - Interactive custom-apps instruction dialog & HOW_TO_ADD_APPS.txt generator
/// - Live online search & release resolution via official direct URLs, GitHub Releases API,
///   and Microsoft winget-pkgs manifests (including explicit Portable vs Installer-only handling, e.g. Steam)
/// - Confirmed download + optional safe ZipSlip-protected ZIP extraction + SHA-256 / Authenticode verification
/// </summary>
public sealed partial class MainViewModel
{
    private readonly IProgramsStructureService _programsStructure;
    private readonly IOnlineAppSearchService _onlineSearch;
    private CancellationTokenSource? _onlineSearchCts;

    // Multi-drive Programs audit state
    private string _driveAuditSummaryText = "Проверка дисков ещё не выполнялась.";
    private string _driveAuditAccentHex = "#94A3B8";
    private bool _hasExternalStorageActive;
    private string _activeStorageRootLabel = string.Empty;
    private int _detectedProgramsDrivesCount;
    private int _lastAuditCreatedFoldersCount;

    // Live online search state
    private string _onlineSearchQuery = string.Empty;
    private bool _isOnlineSearching;
    private string _onlineSearchStatus = "Введите название (например Steam, Telegram, Rufus, 7zip), Winget ID (Valve.Steam) или GitHub repo (owner/repo).";

    public ObservableCollection<DriveProgramsAuditResult> AuditedDrives { get; } = [];
    public ObservableCollection<OnlineSearchResultItem> OnlineSearchResults { get; } = [];

    public string DriveAuditSummaryText
    {
        get => _driveAuditSummaryText;
        private set => SetProperty(ref _driveAuditSummaryText, value);
    }

    public string DriveAuditAccentHex
    {
        get => _driveAuditAccentHex;
        private set => SetProperty(ref _driveAuditAccentHex, value);
    }

    public bool HasExternalStorageActive
    {
        get => _hasExternalStorageActive;
        private set => SetProperty(ref _hasExternalStorageActive, value);
    }

    public string ActiveStorageRootLabel
    {
        get => _activeStorageRootLabel;
        private set => SetProperty(ref _activeStorageRootLabel, value);
    }

    public int DetectedProgramsDrivesCount
    {
        get => _detectedProgramsDrivesCount;
        private set => SetProperty(ref _detectedProgramsDrivesCount, value);
    }

    public int LastAuditCreatedFoldersCount
    {
        get => _lastAuditCreatedFoldersCount;
        private set => SetProperty(ref _lastAuditCreatedFoldersCount, value);
    }

    public string OnlineSearchQuery
    {
        get => _onlineSearchQuery;
        set
        {
            if (SetProperty(ref _onlineSearchQuery, value))
            {
                OnPropertyChanged(nameof(HasOnlineSearchQuery));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasOnlineSearchQuery => !string.IsNullOrWhiteSpace(OnlineSearchQuery);

    public bool IsOnlineSearching
    {
        get => _isOnlineSearching;
        private set
        {
            if (SetProperty(ref _isOnlineSearching, value))
            {
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string OnlineSearchStatus
    {
        get => _onlineSearchStatus;
        private set => SetProperty(ref _onlineSearchStatus, value);
    }

    public bool HasOnlineSearchResults => OnlineSearchResults.Count > 0;

    // v2.1.0 Commands
    public ICommand AuditAllDrivesCommand { get; private set; } = null!;
    public ICommand RepairDriveStructureCommand { get; private set; } = null!;
    public ICommand InitializeDriveStructureCommand { get; private set; } = null!;
    public ICommand ActivateDriveStorageCommand { get; private set; } = null!;
    public ICommand ResetToLauncherStorageCommand { get; private set; } = null!;
    public ICommand OpenAuditedDriveProgramsCommand { get; private set; } = null!;
    public ICommand OpenAddAppsGuideCommand { get; private set; } = null!;
    public ICommand SearchOnlineCommand { get; private set; } = null!;
    public ICommand ClearOnlineSearchCommand { get; private set; } = null!;
    public ICommand OpenOnlineWebSearchCommand { get; private set; } = null!;
    public ICommand OpenOnlineResultWebsiteCommand { get; private set; } = null!;
    public ICommand ResolveAndDownloadOnlineResultCommand { get; private set; } = null!;
    public ICommand AddOnlineResultToCatalogCommand { get; private set; } = null!;
    public ICommand ResolveSourceOnlineCommand { get; private set; } = null!;
    public ICommand FindCardOnlineCommand { get; private set; } = null!;

    private void InitDrivesAndOnlineCommands()
    {
        AuditAllDrivesCommand = new RelayCommand(() =>
            RunMultiDriveProgramsAudit(
                autoCreate: UsbStructureAutomationPolicy.ShouldCreateMissingFoldersDuringAudit(_settings),
                showToast: true));

        RepairDriveStructureCommand = new RelayCommand<DriveProgramsAuditResult>(RepairDriveStructure);
        InitializeDriveStructureCommand = new RelayCommand<DriveProgramsAuditResult>(InitializeDriveStructure);
        ActivateDriveStorageCommand = new RelayCommand<DriveProgramsAuditResult>(ActivateDriveStorage);
        ResetToLauncherStorageCommand = new RelayCommand(ResetToLauncherStorage, () => _paths.IsUsingExternalStorageRoot);
        OpenAuditedDriveProgramsCommand = new RelayCommand<DriveProgramsAuditResult>(OpenAuditedDrivePrograms);
        OpenAddAppsGuideCommand = new RelayCommand(() => _dialogs.ShowAddAppsGuide());

        SearchOnlineCommand = new AsyncRelayCommand(SearchOnlineAsync, () => !IsOnlineSearching && HasOnlineSearchQuery);
        ClearOnlineSearchCommand = new RelayCommand(ClearOnlineSearch);
        OpenOnlineWebSearchCommand = new RelayCommand<string>(OpenOnlineWebSearch);
        OpenOnlineResultWebsiteCommand = new RelayCommand<OnlineSearchResultItem>(OpenOnlineResultWebsite);
        ResolveAndDownloadOnlineResultCommand = new AsyncRelayCommand<OnlineSearchResultItem>(ResolveAndDownloadOnlineResultAsync);
        AddOnlineResultToCatalogCommand = new RelayCommand<OnlineSearchResultItem>(AddOnlineResultToCatalog);
        ResolveSourceOnlineCommand = new AsyncRelayCommand<SourceItemViewModel>(ResolveSourceOnlineAsync);
        FindCardOnlineCommand = new AsyncRelayCommand<AppCardViewModel>(FindCardOnlineAsync);

        UpdateActiveStorageIndicators();
    }

    private void UpdateActiveStorageIndicators()
    {
        HasExternalStorageActive = _paths.IsUsingExternalStorageRoot;
        ActiveStorageRootLabel = _paths.IsUsingExternalStorageRoot
            ? $"Активная папка Programs: {_paths.ProgramsDirectory} (внешний диск; apps.json остаётся относительным)"
            : $"Активная папка Programs: {_paths.ProgramsDirectory} (рядом с Luma-ToolKit.exe)";
        OnPropertyChanged(nameof(ProgramsDirectory));
        OnPropertyChanged(nameof(ScriptsDirectory));
        RelayCommand.RaiseCanExecuteChanged();
    }

    /// <summary>
    /// Scans all ready logical drives for existing Programs/ folders (e.g. C:\Programs, G:\Programs).
    /// When autoCreate is true, automatically creates any missing subfolders inside drives that ALREADY have Programs/.
    /// Never creates Programs/ on drives where it doesn't exist without explicit user click.
    /// </summary>
    private void RunMultiDriveProgramsAudit(bool autoCreate, bool showToast, bool autoActivateIfLauncherMissing = false)
    {
        try
        {
            var entries = _allCards.Select(c => c.Entry).ToArray();
            AllDrivesAuditSummary summary = _programsStructure.AuditAllDrives(
                apps: entries,
                autoCreateMissingOnExistingPrograms: autoCreate,
                includeLauncherRootEvenIfMissing: false,
                createGuideFile: false);

            AuditedDrives.Clear();
            foreach (var d in summary.Drives)
            {
                AuditedDrives.Add(d);
            }

            DetectedProgramsDrivesCount = summary.DrivesWithProgramsCount;
            LastAuditCreatedFoldersCount = summary.TotalCreatedFolders;
            DriveAuditSummaryText = summary.Summary;
            DriveAuditAccentHex = summary.TotalFailedFolders > 0
                ? "#FBBF24"
                : summary.DrivesWithProgramsCount > 0
                    ? "#34D399"
                    : "#94A3B8";

            // On startup: if the launcher's own USB root doesn't have Programs/ yet,
            // offer automatic transparent activation if exactly one external drive (e.g. C:\Programs) exists.
            if (autoActivateIfLauncherMissing && !_paths.IsUsingExternalStorageRoot)
            {
                bool launcherHasPrograms = summary.Drives.Any(d => d.IsLauncherDrive && d.HasProgramsFolder);
                if (!launcherHasPrograms)
                {
                    var externalCandidate = summary.Drives.FirstOrDefault(d => !d.IsLauncherDrive && d.HasProgramsFolder);
                    if (externalCandidate is not null)
                    {
                        _paths.SetExternalStorageRoot(externalCandidate.DriveRoot);
                        _logger.Info("Structure", $"Автоматически подключено найденное хранилище: {externalCandidate.ProgramsPath}");
                        UpdateActiveStorageIndicators();

                        // Refresh badges and card availability for the activated root
                        AllDrivesAuditSummary refreshed = _programsStructure.AuditAllDrives(
                            apps: entries,
                            autoCreateMissingOnExistingPrograms: false,
                            createGuideFile: false);
                        AuditedDrives.Clear();
                        foreach (var d in refreshed.Drives) AuditedDrives.Add(d);

                        ReinspectAllCards(reloadIcons: true);
                        SyncSourcesLinkedCards();
                        RefreshVcRuntimes();
                        RefreshScripts();

                        DriveAuditSummaryText = summary.TotalCreatedFolders > 0
                            ? $"Подключена папка {externalCandidate.ProgramsPath}. Автоматически создано недостающих подпапок: {summary.TotalCreatedFolders}."
                            : $"Подключена существующая папка {externalCandidate.ProgramsPath} — структура полная.";
                        ShowToast(DriveAuditSummaryText, "#10B981");
                        return;
                    }
                }
            }

            UpdateActiveStorageIndicators();

            if (summary.TotalCreatedFolders > 0)
            {
                RefreshDriveStatus(checkAvailabilityOnReconnect: false);
                RefreshVcRuntimes();
                RefreshScripts();
                ShowToast($"На дисках с Programs/ автоматически создано недостающих папок: {summary.TotalCreatedFolders}.", "#10B981");
            }
            else if (showToast)
            {
                ShowToast(summary.Summary, summary.DrivesWithProgramsCount > 0 ? "#22D3EE" : "#94A3B8");
            }
        }
        catch (Exception ex)
        {
            _logger.Warn("Structure", $"Ошибка проверки дисков на наличие Programs: {ex.Message}");
            DriveAuditSummaryText = $"Не удалось завершить проверку дисков: {ex.Message}";
            DriveAuditAccentHex = "#FBBF24";
        }
    }

    private void RepairDriveStructure(DriveProgramsAuditResult? drive)
    {
        if (drive is null) return;
        var result = _programsStructure.EnsureHierarchyAtRoot(
            drive.DriveRoot,
            _allCards.Select(c => c.Entry),
            createProgramsIfMissing: false,
            autoCreateMissing: true,
            createGuideFile: true);

        RunMultiDriveProgramsAudit(autoCreate: false, showToast: false);
        ShowToast(result.Summary, result.FailedCount > 0 ? "#F59E0B" : "#10B981");
    }

    private void InitializeDriveStructure(DriveProgramsAuditResult? drive)
    {
        if (drive is null) return;
        bool confirmed = _dialogs.ShowConfirm(
            "Создать структуру папок на диске?",
            $"Создать полную иерархию папок Luma-ToolKit в «{drive.DriveRoot}»?",
            $"Будет создана точная структура Programs\\ (35 категорий, 128 программ; только заданные Installer/Portable-папки), Runtimes\\Visual-C-Runtimes-All-in-One-Jul-2025, Scripts\\ и файл HOW_TO_ADD_APPS.txt. Папка Drivers не создаётся.\nСуществующие файлы не затрагиваются.",
            "Создать структуру",
            "Отмена");

        if (!confirmed) return;

        var result = _programsStructure.EnsureHierarchyAtRoot(
            drive.DriveRoot,
            _allCards.Select(c => c.Entry),
            createProgramsIfMissing: true,
            autoCreateMissing: true,
            createGuideFile: true);

        RunMultiDriveProgramsAudit(autoCreate: false, showToast: false);
        RefreshVcRuntimes();
        RefreshScripts();
        ShowToast(result.Summary, result.FailedCount > 0 ? "#F59E0B" : "#10B981");
    }

    private void ActivateDriveStorage(DriveProgramsAuditResult? drive)
    {
        if (drive is null || !drive.HasProgramsFolder) return;

        if (drive.IsLauncherDrive)
        {
            _paths.SetExternalStorageRoot(null);
        }
        else
        {
            _paths.SetExternalStorageRoot(drive.DriveRoot);
        }

        _logger.Info("Structure", $"Переключён активный корень хранилища: {_paths.ActiveStorageRoot}");
        UpdateActiveStorageIndicators();
        RunMultiDriveProgramsAudit(
            autoCreate: UsbStructureAutomationPolicy.ShouldCreateMissingFoldersDuringAudit(_settings),
            showToast: false);
        ReinspectAllCards(reloadIcons: true);
        SyncSourcesLinkedCards();
        RefreshVcRuntimes();
        RefreshScripts();
        ShowToast($"Активное хранилище: {_paths.ProgramsDirectory}", "#22D3EE");
    }

    private void ResetToLauncherStorage()
    {
        if (!_paths.IsUsingExternalStorageRoot) return;
        _paths.SetExternalStorageRoot(null);
        UpdateActiveStorageIndicators();
        RunMultiDriveProgramsAudit(autoCreate: false, showToast: false);
        ReinspectAllCards(reloadIcons: true);
        SyncSourcesLinkedCards();
        RefreshVcRuntimes();
        RefreshScripts();
        ShowToast($"Возвращено хранилище USB рядом с Luma-ToolKit.exe: {_paths.ProgramsDirectory}", "#22D3EE");
    }

    private void OpenAuditedDrivePrograms(DriveProgramsAuditResult? drive)
    {
        if (drive is null) return;
        string path = Directory.Exists(drive.ProgramsPath) ? drive.ProgramsPath : drive.DriveRoot;
        _launcher.OpenFolderInExplorer(path, null, out _);
    }

    // --- Live Online Search & Download Resolution ---

    private async Task SearchOnlineAsync()
    {
        string q = OnlineSearchQuery.Trim();
        if (q.Length < 2)
        {
            OnlineSearchStatus = "Введите минимум 2 символа для поиска.";
            return;
        }

        _onlineSearchCts?.Cancel();
        _onlineSearchCts?.Dispose();
        _onlineSearchCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

        IsOnlineSearching = true;
        OnlineSearchStatus = $"Поиск «{q}» в каталоге, Microsoft winget-pkgs и GitHub Releases...";
        OnlineSearchResults.Clear();
        OnPropertyChanged(nameof(HasOnlineSearchResults));

        try
        {
            var results = await _onlineSearch.SearchOnlineAsync(
                q,
                _sourcesConfig.Sources,
                _allCards.Select(c => c.Entry).ToArray(),
                _onlineSearchCts.Token);

            foreach (var r in results)
            {
                OnlineSearchResults.Add(r);
            }

            OnPropertyChanged(nameof(HasOnlineSearchResults));
            OnlineSearchStatus = results.Count > 0
                ? $"Найдено результатов: {results.Count}. Нажмите «Найти релиз / Скачать» для проверки официального файла."
                : $"Ничего не найдено по запросу «{q}». Попробуйте точный Winget ID (например Valve.Steam, 7zip.7zip), GitHub owner/repo или поиск в браузере.";
        }
        catch (OperationCanceledException)
        {
            OnlineSearchStatus = "Поиск отменён.";
        }
        catch (Exception ex)
        {
            _logger.Warn("OnlineSearch", $"Ошибка онлайн-поиска: {ex.Message}");
            OnlineSearchStatus = $"Ошибка сети (проверьте интернет или лимит GitHub API): {ex.Message}";
        }
        finally
        {
            IsOnlineSearching = false;
        }
    }

    private void ClearOnlineSearch()
    {
        _onlineSearchCts?.Cancel();
        OnlineSearchQuery = string.Empty;
        OnlineSearchResults.Clear();
        OnPropertyChanged(nameof(HasOnlineSearchResults));
        OnlineSearchStatus = "Введите название (например Steam, Telegram, Rufus, 7zip), Winget ID (Valve.Steam) или GitHub repo (owner/repo).";
    }

    private void OpenOnlineWebSearch(string? engineKey)
    {
        string q = OnlineSearchQuery.Trim();
        if (string.IsNullOrWhiteSpace(q))
        {
            ShowToast("Сначала введите название программы в поле поиска.", "#F59E0B");
            return;
        }

        string url = _onlineSearch.BuildWebSearchUrl(q, string.IsNullOrWhiteSpace(engineKey) ? "google" : engineKey);
        _launcher.OpenUrl(url, null, out _);
    }

    private void OpenOnlineResultWebsite(OnlineSearchResultItem? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.WebsiteUrl)) return;
        _launcher.OpenUrl(item.WebsiteUrl, null, out _);
    }

    private async Task FindCardOnlineAsync(AppCardViewModel? card)
    {
        if (card is null) return;
        SourceItemViewModel? sourceVm = Sources.FirstOrDefault(s =>
            string.Equals(s.Id, card.Entry.EffectiveSourceId, StringComparison.OrdinalIgnoreCase));

        if (sourceVm is not null)
        {
            await ResolveSourceOnlineAsync(sourceVm);
            return;
        }

        // Open Sources page pre-filled with the app name for live online search
        OnlineSearchQuery = card.Name;
        NavigateToSectionKey("Sources");
        await SearchOnlineAsync();
    }

    private async Task ResolveSourceOnlineAsync(SourceItemViewModel? item)
    {
        if (item is null) return;

        AppCardViewModel? linked = _allCards.FirstOrDefault(c =>
            string.Equals(c.Entry.EffectiveSourceId, item.Id, StringComparison.OrdinalIgnoreCase));

        var syntheticApp = linked?.Entry ?? new AppEntry
        {
            Id = item.Id,
            Name = item.Name,
            ProgramType = item.HasPortableVersion == true
                ? nameof(ProgramType.Portable)
                : nameof(ProgramType.Installer),
            Category = "Other",
            Profiles = [ProfileKeys.Shared],
            SourceId = item.Id
        };

        item.IsBusy = true;
        item.DownloadPercent = 0;
        item.StatusMessage = "Поиск актуального официального релиза (прямой URL / GitHub / winget-pkgs)...";

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(35));
            OnlineResolveResult resolved = await _onlineSearch.ResolveAppOnlineAsync(syntheticApp, item.Entry, cts.Token);

            if (!resolved.Success || resolved.Candidates.Count == 0)
            {
                item.StatusMessage = resolved.Summary;
                string diag = resolved.DiagnosticMessages.Count > 0
                    ? string.Join("\n", resolved.DiagnosticMessages)
                    : string.Empty;

                if (item.HasOfficialWebsite)
                {
                    bool openSite = _dialogs.ShowConfirm(
                        $"Автоматическая ссылка для «{item.Name}» не найдена",
                        resolved.Summary,
                        $"{(string.IsNullOrWhiteSpace(resolved.DistributionNote) ? "" : resolved.DistributionNote + "\n\n")}{(string.IsNullOrWhiteSpace(diag) ? "" : "Детали:\n" + diag + "\n\n")}Открыть официальный сайт разработчика для ручной загрузки?",
                        "Открыть официальный сайт",
                        "Закрыть");
                    if (openSite)
                    {
                        _launcher.OpenUrl(item.OfficialWebsite, null, out _);
                    }
                }
                else
                {
                    _dialogs.ShowMessage($"Релиз для «{item.Name}» не найден", resolved.Summary, diag, DialogTone.Info);
                }

                return;
            }

            OnlineDownloadCandidate best = resolved.Candidates[0];
            await ConfirmAndDownloadCandidateAsync(
                appName: item.Name,
                publisher: item.Publisher,
                candidate: best,
                linkedCard: linked,
                sourceVm: item,
                hasPortableVersion: resolved.HasPortableVersion,
                distributionNote: resolved.DistributionNote,
                extraAlternativesCount: resolved.Candidates.Count - 1);
        }
        catch (Exception ex)
        {
            item.StatusMessage = $"Ошибка онлайн-поиска: {ex.Message}";
            _logger.Warn("OnlineSearch", $"ResolveSourceOnlineAsync({item.Id}): {ex.Message}");
        }
        finally
        {
            item.IsBusy = false;
        }
    }

    private async Task ResolveAndDownloadOnlineResultAsync(OnlineSearchResultItem? result)
    {
        if (result is null) return;

        // If already matched to a catalog source, reuse its rich resolver
        if (result.IsInCatalog)
        {
            SourceItemViewModel? existingSrc = Sources.FirstOrDefault(s =>
                string.Equals(s.Id, result.ExistingAppId, StringComparison.OrdinalIgnoreCase));
            if (existingSrc is not null)
            {
                await ResolveSourceOnlineAsync(existingSrc);
                return;
            }
        }

        OnlineSearchStatus = $"Получение официальных файлов для «{result.Title}»...";
        IsOnlineSearching = true;
        OnlineDownloadCandidate? chosen = null;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

            if (!string.IsNullOrWhiteSpace(result.DirectDownloadUrl) &&
                Uri.TryCreate(result.DirectDownloadUrl, UriKind.Absolute, out Uri? directUri))
            {
                string fileName = !string.IsNullOrWhiteSpace(result.SuggestedFileName)
                    ? result.SuggestedFileName
                    : Path.GetFileName(directUri.AbsolutePath);
                if (string.IsNullOrWhiteSpace(fileName)) fileName = $"{IdGenerator.Slugify(result.Title)}.exe";

                bool isZip = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
                chosen = new OnlineDownloadCandidate(
                    result.Title,
                    result.SourceKind,
                    result.Version,
                    "x64",
                    fileName,
                    result.DirectDownloadUrl,
                    directUri.Host,
                    result.Sha256,
                    result.SizeBytes,
                    result.HasPortableVersion == true,
                    isZip,
                    isZip ? "zip" : "exe",
                    result.WebsiteUrl,
                    result.DistributionNote);
            }
            else if (!string.IsNullOrWhiteSpace(result.WingetId))
            {
                var list = await _onlineSearch.ResolveWingetPackageAsync(result.WingetId, cts.Token);
                chosen = list.FirstOrDefault();
            }
            else if (!string.IsNullOrWhiteSpace(result.GitHubRepo))
            {
                var list = await _onlineSearch.ResolveGitHubReleaseAsync(
                    result.GitHubRepo,
                    preferPortable: result.SuggestedProgramType == ProgramType.Portable,
                    cts.Token);
                chosen = list.FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            OnlineSearchStatus = $"Ошибка получения релиза: {ex.Message}";
            _dialogs.ShowMessage("Ошибка онлайн-поиска", ex.Message, result.WebsiteUrl, DialogTone.Warning);
            return;
        }
        finally
        {
            IsOnlineSearching = false;
        }

        if (chosen is null)
        {
            OnlineSearchStatus = $"У «{result.Title}» не найдено прямых Windows-файлов (.exe / .msi / .zip).";
            if (!string.IsNullOrWhiteSpace(result.WebsiteUrl) &&
                _dialogs.ShowConfirm(
                    "Прямой Windows-файл не найден",
                    $"В последнем релизе «{result.Title}» не обнаружен готовый .exe / .msi / .zip.",
                    $"Открыть страницу проекта в браузере?\n{result.WebsiteUrl}",
                    "Открыть страницу",
                    "Отмена"))
            {
                _launcher.OpenUrl(result.WebsiteUrl, null, out _);
            }
            return;
        }

        string savedPath = await ConfirmAndDownloadCandidateAsync(
            appName: result.Title,
            publisher: result.Publisher,
            candidate: chosen,
            linkedCard: null,
            sourceVm: null,
            hasPortableVersion: result.HasPortableVersion,
            distributionNote: result.DistributionNote,
            extraAlternativesCount: 0,
            suggestedCategory: result.SuggestedCategory);

        if (!string.IsNullOrWhiteSpace(savedPath))
        {
            AddOrUpdateCustomEntryFromOnline(result, chosen, savedPath);
        }
    }

    private async Task<string> ConfirmAndDownloadCandidateAsync(
        string appName,
        string publisher,
        OnlineDownloadCandidate candidate,
        AppCardViewModel? linkedCard,
        SourceItemViewModel? sourceVm,
        bool? hasPortableVersion,
        string distributionNote,
        int extraAlternativesCount,
        string suggestedCategory = "Other")
    {
        if (sourceVm is not null)
        {
            sourceVm.StatusMessage = $"Проверка файла (HTTP HEAD): {candidate.FileName}...";
        }

        using var probeCts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        RemoteFileProbeResult probe = await _downloader.ProbeAsync(candidate.DownloadUrl, probeCts.Token);

        string effectiveUrl = probe.Success ? probe.Url : candidate.DownloadUrl;
        string effectiveHost = probe.Success ? probe.Host : candidate.Host;
        long? effectiveSize = probe.Success && probe.ContentLengthBytes.HasValue
            ? probe.ContentLengthBytes
            : candidate.SizeBytes;

        // Preserve canonical target folder & subfolder (e.g. Steam -> Shared\Other\Steam\Installer\SteamSetup.exe)
        string subfolder = UsbHierarchyCatalog.GetStorageSubfolder(
            linkedCard?.ProgramType ?? (candidate.IsPortable ? ProgramType.Portable : ProgramType.Installer));
        if (hasPortableVersion == false)
        {
            subfolder = "Installer";
        }

        string targetFolder;
        string targetFileName = !string.IsNullOrWhiteSpace(candidate.FileName)
            ? candidate.FileName
            : (probe.Success ? probe.SuggestedFileName : $"{IdGenerator.Slugify(appName)}.exe");

        if (linkedCard is not null && !string.IsNullOrWhiteSpace(linkedCard.ResolvedProgramFolder))
        {
            targetFolder = Path.Combine(linkedCard.ResolvedProgramFolder, subfolder);
            // If linkedCard expects a specific filename (e.g. SteamSetup.exe) and extension matches, keep it consistent
            string expectedExe = Path.GetFileName(linkedCard.Entry.EffectiveExecutablePath);
            if (!candidate.IsArchive &&
                !string.IsNullOrWhiteSpace(expectedExe) &&
                string.Equals(Path.GetExtension(expectedExe), Path.GetExtension(targetFileName), StringComparison.OrdinalIgnoreCase))
            {
                targetFileName = expectedExe;
            }
        }
        else
        {
            string safeFolder = UsbHierarchyCatalog.SanitizeFolderSegment(appName);
            string requestedCategory = string.IsNullOrWhiteSpace(suggestedCategory) ? "Utilities" : suggestedCategory;
            string safeCat = UsbHierarchyCatalog.DefaultCategorySubfolders.FirstOrDefault(category =>
                string.Equals(category, requestedCategory, StringComparison.OrdinalIgnoreCase)) ?? "Utilities";
            targetFolder = Path.Combine(_paths.ProgramsDirectory, safeCat, safeFolder, subfolder);
        }

        string destPath = Path.Combine(targetFolder, targetFileName);
        string sizeText = effectiveSize.HasValue && effectiveSize.Value > 0
            ? ByteSizeFormatter.Format(effectiveSize.Value)
            : "неизвестен (сервер не передал Content-Length)";

        string portableNotice = hasPortableVersion == false
            ? "⚠ У этого приложения НЕТ официальной Portable-версии — будет загружен официальный Installer.\n"
            : string.Empty;
        string noteLine = !string.IsNullOrWhiteSpace(distributionNote)
            ? $"Примечание: {distributionNote}\n"
            : string.Empty;
        string shaLine = !string.IsNullOrWhiteSpace(candidate.Sha256)
            ? $"Ожидаемый SHA-256 ({candidate.OriginLabel}): {candidate.Sha256}\n"
            : "SHA-256: будет вычислен после загрузки (+ проверка цифровой подписи Windows).\n";
        string altLine = extraAlternativesCount > 0
            ? $"Доступно ещё вариантов в релизе: {extraAlternativesCount} (выбран наиболее подходящий для x64).\n"
            : string.Empty;

        bool confirmed = _dialogs.ShowConfirm(
            $"Скачать «{appName}» из официального источника?",
            $"Найден официальный файл: {candidate.FileName} ({candidate.FormatBadge})",
            $"{portableNotice}{noteLine}Источник: {candidate.OriginLabel}\nВерсия: {candidate.Version} · Архитектура: {candidate.Architecture}\nХост: {effectiveHost}\nURL: {effectiveUrl}\nРазмер: {sizeText}\nИздатель: {publisher}\n{shaLine}{altLine}Сохранить в: {destPath}\n\nФайл НЕ будет запущен автоматически после загрузки.",
            "Скачать файл",
            "Отмена");

        if (!confirmed)
        {
            if (sourceVm is not null) sourceVm.StatusMessage = "Загрузка отменена пользователем.";
            OnlineSearchStatus = $"Загрузка «{appName}» отменена.";
            return string.Empty;
        }

        Directory.CreateDirectory(targetFolder);
        _downloadCts = new CancellationTokenSource();
        RelayCommand.RaiseCanExecuteChanged();

        var progress = new Progress<DownloadProgressInfo>(p =>
        {
            string msg = p.TotalBytes.HasValue
                ? $"Загрузка «{appName}»: {ByteSizeFormatter.Format(p.BytesReceived)} / {ByteSizeFormatter.Format(p.TotalBytes.Value)} ({p.Percent:0.#}%)"
                : $"Загрузка «{appName}»: {ByteSizeFormatter.Format(p.BytesReceived)}...";
            if (sourceVm is not null)
            {
                sourceVm.DownloadPercent = p.Percent ?? 0;
                sourceVm.StatusMessage = msg;
            }
            OnlineSearchStatus = msg;
        });

        try
        {
            DownloadResult dl = await _downloader.DownloadFileAsync(effectiveUrl, destPath, progress, _downloadCts.Token);
            if (!dl.Success || string.IsNullOrEmpty(dl.SavedFilePath))
            {
                string err = dl.ErrorMessage ?? "Ошибка загрузки.";
                if (sourceVm is not null) sourceVm.StatusMessage = err;
                OnlineSearchStatus = err;
                ShowToast(err, dl.Cancelled ? "#F59E0B" : "#EF4444");
                return string.Empty;
            }

            string? expectedSha = !string.IsNullOrWhiteSpace(candidate.Sha256)
                ? candidate.Sha256
                : (sourceVm is { HasExpectedSha256: true } ? sourceVm.Sha256 : linkedCard?.Entry.Sha256);

            if (sourceVm is not null) sourceVm.StatusMessage = "Проверка SHA-256 и цифровой подписи Windows...";
            FileVerificationResult verify = await _verification.VerifyFileAsync(dl.SavedFilePath, expectedSha, publisher);

            bool isArchive = FileVerificationService.IsArchiveContainer(dl.SavedFilePath);
            bool badHash = verify.ExpectedHashMalformed || verify.HashMatches == false;
            FileSecurityAssessment? directAssessment = isArchive ? null : SecurityGatePolicy.Evaluate(verify);

            if (badHash || directAssessment?.IsHardBlocked == true)
            {
                try { if (File.Exists(dl.SavedFilePath)) File.Delete(dl.SavedFilePath); } catch { /* ignore */ }
                string blockReason = badHash
                    ? (verify.ExpectedHashMalformed
                        ? "Некорректный формат эталонного SHA-256 в конфигурации — загруженный файл удалён."
                        : "Контрольная сумма SHA-256 НЕ совпадает — повреждённый/подменённый файл немедленно удалён.")
                    : $"{directAssessment!.UserReason} Загруженный файл удалён.";

                if (sourceVm is not null) sourceVm.StatusMessage = $"Заблокировано · {blockReason}";
                OnlineSearchStatus = $"«{appName}»: {blockReason}";
                _logger.Error("Download", $"«{appName}»: {blockReason} | {verify.Summary}");
                ReinspectAllCards(reloadIcons: false);
                SyncSourcesLinkedCards();

                _dialogs.ShowMessage(
                    $"Загрузка «{appName}» заблокирована",
                    blockReason,
                    directAssessment?.Detail ?? $"Ожидаемый SHA-256: {verify.ExpectedSha256}\nФактический SHA-256: {verify.ActualSha256}\nФайл удалён и НЕ запускался.",
                    DialogTone.Error);
                return string.Empty;
            }

            string finalExecutablePath = dl.SavedFilePath;
            string extractInfo = string.Empty;
            FileVerificationResult effectiveVerify = verify;

            // Optional safe ZIP extraction for portable archives (e.g. Telegram Portable, MemReduct, NvidiaProfileInspector)
            if (dl.SavedFilePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (_dialogs.ShowConfirm(
                    "Распаковать скачанный ZIP-архив?",
                    $"Архив «{Path.GetFileName(dl.SavedFilePath)}» успешно загружен и проверен.",
                    $"Распаковать содержимое в папку:\n{targetFolder}\n\nЗащита от ZipSlip включена. Файлы не запускаются автоматически. После распаковки будет проверена цифровая подпись извлечённого EXE/MSI.",
                    "Распаковать сейчас",
                    "Оставить ZIP"))
                {
                    ZipExtractResult exRes = _downloader.ExtractZipSafely(dl.SavedFilePath, targetFolder, deleteArchiveAfterExtract: false);
                    if (exRes.Success)
                    {
                        extractInfo = $"\nРаспаковано файлов: {exRes.ExtractedFileCount}.";
                        if (exRes.DiscoveredExecutables.Count > 0)
                        {
                            finalExecutablePath = exRes.DiscoveredExecutables[0];
                            extractInfo += $"\nНайден EXE: {Path.GetFileName(finalExecutablePath)}";

                            FileVerificationResult innerVerify = await _verification.VerifyFileAsync(
                                finalExecutablePath,
                                expectedSha256: null,
                                publisher);
                            FileSecurityAssessment innerAssessment = SecurityGatePolicy.Evaluate(innerVerify);
                            if (innerAssessment.IsHardBlocked)
                            {
                                foreach (string badExe in exRes.DiscoveredExecutables)
                                {
                                    try { if (File.Exists(badExe)) File.Delete(badExe); } catch { /* ignore */ }
                                }
                                try { if (File.Exists(dl.SavedFilePath)) File.Delete(dl.SavedFilePath); } catch { /* ignore */ }

                                string innerBlock = $"Внутри архива обнаружен небезопасный файл «{Path.GetFileName(finalExecutablePath)}»: {innerAssessment.UserReason} Файлы удалены.";
                                if (sourceVm is not null) sourceVm.StatusMessage = $"Заблокировано · {innerBlock}";
                                OnlineSearchStatus = $"«{appName}»: {innerBlock}";
                                _logger.Error("Download", $"«{appName}»: {innerBlock}");
                                ReinspectAllCards(reloadIcons: false);
                                SyncSourcesLinkedCards();

                                _dialogs.ShowMessage(
                                    $"Архив «{appName}» заблокирован",
                                    innerBlock,
                                    innerAssessment.Detail,
                                    DialogTone.Error);
                                return string.Empty;
                            }

                            effectiveVerify = innerVerify;
                        }
                    }
                    else
                    {
                        try { if (File.Exists(dl.SavedFilePath)) File.Delete(dl.SavedFilePath); } catch { /* ignore */ }
                        string zipErr = $"Повреждённый или небезопасный ZIP-архив ({exRes.ErrorMessage}). Архив удалён.";
                        if (sourceVm is not null) sourceVm.StatusMessage = zipErr;
                        OnlineSearchStatus = $"«{appName}»: {zipErr}";
                        _dialogs.ShowMessage("Ошибка распаковки ZIP", zipErr, dl.SavedFilePath, DialogTone.Error);
                        return string.Empty;
                    }
                }
            }

            verify = effectiveVerify;
            string summary = verify.SignatureStatus == SignatureStatus.Unsigned && !FileVerificationService.IsArchiveContainer(finalExecutablePath)
                ? $"Загружено (без подписи) · {verify.Summary}"
                : $"Загружено · {verify.Summary}";
            if (sourceVm is not null) sourceVm.StatusMessage = summary;
            OnlineSearchStatus = $"«{appName}»: {summary}";

            ReinspectAllCards(reloadIcons: true);
            SyncSourcesLinkedCards();

            _dialogs.ShowMessage(
                $"Файл для «{appName}» загружен",
                verify.Summary,
                $"Путь: {dl.SavedFilePath}\nSHA-256: {verify.ActualSha256}{extractInfo}\n\nФайл НЕ запускался автоматически.",
                verify.HashMatches == false || verify.SignatureStatus == SignatureStatus.UntrustedOrInvalid
                    ? DialogTone.Warning
                    : DialogTone.Success);

            return finalExecutablePath;
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            RelayCommand.RaiseCanExecuteChanged();
        }
    }

    private void AddOnlineResultToCatalog(OnlineSearchResultItem? result)
    {
        if (result is null) return;
        if (result.IsInCatalog)
        {
            ShowToast($"«{result.Title}» уже есть в каталоге apps.json.", "#22D3EE");
            return;
        }

        string safeFolder = UsbHierarchyCatalog.SanitizeFolderSegment(result.Title);
        string requestedCategory = string.IsNullOrWhiteSpace(result.SuggestedCategory) ? "Utilities" : result.SuggestedCategory;
        string safeCat = UsbHierarchyCatalog.DefaultCategorySubfolders.FirstOrDefault(category =>
            string.Equals(category, requestedCategory, StringComparison.OrdinalIgnoreCase)) ?? "Utilities";
        ProgramType pType = result.HasPortableVersion == false ? ProgramType.Installer : result.SuggestedProgramType;
        string sub = UsbHierarchyCatalog.GetStorageSubfolder(pType);
        string defaultFile = !string.IsNullOrWhiteSpace(result.SuggestedFileName)
            ? result.SuggestedFileName
            : $"{safeFolder}.exe";
        string relPath = $"../Programs/{safeCat}/{safeFolder}/{sub}/{defaultFile}";

        var draft = new AppEntry
        {
            Id = IdGenerator.Slugify(result.Title),
            Name = result.Title,
            Description = result.Description,
            Category = safeCat,
            Profiles = [ProfileKeys.Shared],
            ProgramType = pType.ToString(),
            Path = relPath,
            MainExecutable = relPath,
            Architecture = "x64",
            Sha256 = result.Sha256 ?? string.Empty
        };

        AppEntry? created = _dialogs.ShowAppEditor(draft, safeCat, ProfileKeys.Shared);
        if (created is null) return;

        var usedIds = new HashSet<string>(_allCards.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
        created.Id = IdGenerator.EnsureUnique(created.Id, created.Name, usedIds);
        created.SourceId = created.Id;

        _programsStructure.EnsureAppFolder(created, out _, out _);

        var card = CreateCard(created);
        _allCards.Add(card);
        SaveAppsConfig(out _);

        if (!Sources.Any(s => string.Equals(s.Id, created.Id, StringComparison.OrdinalIgnoreCase)))
        {
            var src = new SourceEntry
            {
                Id = created.Id,
                Name = created.Name,
                Publisher = result.Publisher,
                LicenseType = string.IsNullOrWhiteSpace(result.License) ? "Freeware" : result.License,
                Architecture = "x64",
                OfficialWebsite = result.WebsiteUrl,
                DirectDownloadUrl = result.DirectDownloadUrl ?? string.Empty,
                GitHubRepo = result.GitHubRepo ?? string.Empty,
                WingetId = result.WingetId ?? string.Empty,
                Sha256 = result.Sha256 ?? string.Empty,
                HasPortableVersion = result.HasPortableVersion,
                DistributionNote = result.DistributionNote,
                Notes = $"Добавлено через онлайн-поиск ({result.SourceKind})."
            };
            Sources.Add(new SourceItemViewModel(src, _settings.AllowAlternativeSources));
            SaveSourcesConfig(out _);
        }

        RebuildProfileViews();
        ApplyManageFilter();
        SyncSourcesLinkedCards();
        ApplySourcesFilter();
        ShowToast($"Добавлено в каталог и sources.json: {created.Name}", "#10B981");
    }

    private void AddOrUpdateCustomEntryFromOnline(
        OnlineSearchResultItem result,
        OnlineDownloadCandidate candidate,
        string savedExecutablePath)
    {
        string relPath = _paths.ToPortablePath(savedExecutablePath).Path;
        bool add = _dialogs.ShowConfirm(
            "Добавить в каталог apps.json?",
            $"Добавить загруженную программу «{result.Title}» в каталог Luma-ToolKit?",
            $"Относительный путь будет сохранён автоматически: {relPath}",
            "Добавить в каталог",
            "Не добавлять");

        if (!add) return;

        ProgramType pType = candidate.IsPortable && result.HasPortableVersion != false
            ? ProgramType.Portable
            : ProgramType.Installer;

        var usedIds = new HashSet<string>(_allCards.Select(c => c.Id), StringComparer.OrdinalIgnoreCase);
        string id = IdGenerator.EnsureUnique(IdGenerator.Slugify(result.Title), result.Title, usedIds);

        var entry = new AppEntry
        {
            Id = id,
            SourceId = id,
            Name = result.Title,
            Description = result.Description,
            Category = string.IsNullOrWhiteSpace(result.SuggestedCategory) ? "Other" : result.SuggestedCategory,
            Profiles = [ProfileKeys.Shared],
            ProgramType = pType.ToString(),
            Path = relPath,
            MainExecutable = relPath,
            Architecture = string.IsNullOrWhiteSpace(candidate.Architecture) ? "x64" : candidate.Architecture,
            Sha256 = candidate.Sha256 ?? string.Empty
        };

        var card = CreateCard(entry);
        _allCards.Add(card);
        SaveAppsConfig(out _);

        var src = new SourceEntry
        {
            Id = id,
            Name = result.Title,
            Publisher = result.Publisher,
            LicenseType = string.IsNullOrWhiteSpace(result.License) ? "Freeware" : result.License,
            Architecture = candidate.Architecture,
            OfficialWebsite = result.WebsiteUrl,
            DirectDownloadUrl = result.DirectDownloadUrl ?? string.Empty,
            GitHubRepo = result.GitHubRepo ?? string.Empty,
            WingetId = result.WingetId ?? string.Empty,
            Sha256 = candidate.Sha256 ?? string.Empty,
            HasPortableVersion = result.HasPortableVersion,
            DistributionNote = result.DistributionNote,
            Notes = $"Загружено через {candidate.OriginLabel}."
        };
        Sources.Add(new SourceItemViewModel(src, _settings.AllowAlternativeSources));
        SaveSourcesConfig(out _);

        RebuildProfileViews();
        ApplyManageFilter();
        SyncSourcesLinkedCards();
        ApplySourcesFilter();
        _ = card.LoadIconAsync(_iconExtractor, CancellationToken.None);
        ShowToast($"«{result.Title}» добавлено в каталог!", "#10B981");
    }
}
