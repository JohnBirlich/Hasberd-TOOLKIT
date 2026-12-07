using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// ViewModel displaying detailed USB / Ventoy storage status, detected ISO images,
/// and the expected directory structure status.
/// </summary>
public sealed class UsbInfoViewModel : ObservableObject
{
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IPathService _paths;
    private readonly IProgramLauncherService _launcher;
    private readonly Action? _onFoldersCreated;

    private bool _isAvailable;
    private string _driveRoot = string.Empty;
    private string _volumeLabel = string.Empty;
    private string _fileSystem = string.Empty;
    private string _driveTypeLabel = string.Empty;
    private string _totalSpaceText = "—";
    private string _usedSpaceText = "—";
    private string _freeSpaceText = "—";
    private double _usedPercent;
    private string _percentSummary = string.Empty;
    private bool _isLowSpace;
    private bool _isCriticalSpace;
    private string _errorMessage = string.Empty;
    private string _feedbackText = string.Empty;
    private int _missingFoldersCount;

    public UsbInfoViewModel(
        IDriveMonitorService driveMonitor,
        IPathService paths,
        IProgramLauncherService launcher,
        Action? onFoldersCreated = null)
    {
        _driveMonitor = driveMonitor;
        _paths = paths;
        _launcher = launcher;
        _onFoldersCreated = onFoldersCreated;

        RefreshCommand = new RelayCommand(LoadStatus);
        CreateMissingFoldersCommand = new RelayCommand(CreateMissingFolders, () => HasMissingFolders && IsAvailable);
        OpenUsbRootCommand = new RelayCommand(() => OpenFolder(_paths.UsbContainerDirectory));
        OpenProgramsCommand = new RelayCommand(() => OpenFolder(_paths.ProgramsDirectory));
        OpenDriversCommand = new RelayCommand(() => OpenFolder(_paths.DriversDirectory));
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke());

        LoadStatus();
    }

    public event Action? CloseRequested;

    public ObservableCollection<IsoImageInfo> IsoImages { get; } = [];
    public ObservableCollection<UsbFolderStatus> ExpectedFolders { get; } = [];

    public string LauncherPath => _paths.BaseDirectory;
    public string ProgramsPath => _paths.ProgramsDirectory;
    public string DriversPath => _paths.DriversDirectory;

    public bool IsAvailable
    {
        get => _isAvailable;
        private set => SetProperty(ref _isAvailable, value);
    }

    public string DriveRoot
    {
        get => _driveRoot;
        private set => SetProperty(ref _driveRoot, value);
    }

    public string VolumeLabel
    {
        get => _volumeLabel;
        private set => SetProperty(ref _volumeLabel, value);
    }

    public string FileSystem
    {
        get => _fileSystem;
        private set => SetProperty(ref _fileSystem, value);
    }

    public string DriveTypeLabel
    {
        get => _driveTypeLabel;
        private set => SetProperty(ref _driveTypeLabel, value);
    }

    public string TotalSpaceText
    {
        get => _totalSpaceText;
        private set => SetProperty(ref _totalSpaceText, value);
    }

    public string UsedSpaceText
    {
        get => _usedSpaceText;
        private set => SetProperty(ref _usedSpaceText, value);
    }

    public string FreeSpaceText
    {
        get => _freeSpaceText;
        private set => SetProperty(ref _freeSpaceText, value);
    }

    public double UsedPercent
    {
        get => _usedPercent;
        private set => SetProperty(ref _usedPercent, value);
    }

    public string PercentSummary
    {
        get => _percentSummary;
        private set => SetProperty(ref _percentSummary, value);
    }

    public bool IsLowSpace
    {
        get => _isLowSpace;
        private set => SetProperty(ref _isLowSpace, value);
    }

    public bool IsCriticalSpace
    {
        get => _isCriticalSpace;
        private set => SetProperty(ref _isCriticalSpace, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasIsoImages => IsoImages.Count > 0;
    public string IsoSummary => HasIsoImages
        ? $"Обнаружено ISO-образов: {IsoImages.Count}"
        : "ISO-образы в корне накопителя не обнаружены (Windows10.iso, Windows11.iso)";

    public int MissingFoldersCount
    {
        get => _missingFoldersCount;
        private set
        {
            if (SetProperty(ref _missingFoldersCount, value))
            {
                OnPropertyChanged(nameof(HasMissingFolders));
                OnPropertyChanged(nameof(FoldersSummary));
            }
        }
    }

    public bool HasMissingFolders => MissingFoldersCount > 0;
    public string FoldersSummary => HasMissingFolders
        ? $"Отсутствует папок: {MissingFoldersCount}"
        : "Структура каталогов Programs/, Runtimes/, Drivers/ и Scripts/ полностью готова";

    public string FeedbackText
    {
        get => _feedbackText;
        private set
        {
            if (SetProperty(ref _feedbackText, value))
            {
                OnPropertyChanged(nameof(HasFeedback));
            }
        }
    }

    public bool HasFeedback => !string.IsNullOrWhiteSpace(FeedbackText);

    public ICommand RefreshCommand { get; }
    public ICommand CreateMissingFoldersCommand { get; }
    public ICommand OpenUsbRootCommand { get; }
    public ICommand OpenProgramsCommand { get; }
    public ICommand OpenDriversCommand { get; }
    public ICommand CloseCommand { get; }

    private void LoadStatus()
    {
        DriveStatusInfo info = _driveMonitor.GetStatus(includeDetails: true);

        IsAvailable = info.IsAvailable;
        DriveRoot = info.DriveRoot;
        VolumeLabel = info.VolumeLabel;
        FileSystem = info.FileSystem;
        DriveTypeLabel = info.DriveTypeLabel;
        IsLowSpace = info.IsLowSpace;
        IsCriticalSpace = info.IsCriticalSpace;
        ErrorMessage = info.ErrorMessage ?? string.Empty;

        if (info.IsAvailable)
        {
            TotalSpaceText = ByteSizeFormatter.Format(info.TotalBytes);
            UsedSpaceText = ByteSizeFormatter.Format(info.UsedBytes);
            FreeSpaceText = ByteSizeFormatter.Format(info.FreeBytes);
            UsedPercent = info.UsedPercent;
            PercentSummary = string.Format(
                CultureInfo.GetCultureInfo("ru-RU"),
                "Занято {0:0.#}% • Свободно {1:0.#}%",
                info.UsedPercent,
                info.FreePercent);
        }
        else
        {
            TotalSpaceText = "—";
            UsedSpaceText = "—";
            FreeSpaceText = "—";
            UsedPercent = 0;
            PercentSummary = "Нет данных";
        }

        IsoImages.Clear();
        foreach (var iso in info.IsoImages)
        {
            IsoImages.Add(iso);
        }
        OnPropertyChanged(nameof(HasIsoImages));
        OnPropertyChanged(nameof(IsoSummary));

        ExpectedFolders.Clear();
        int missing = 0;
        foreach (var folder in info.ExpectedFolders)
        {
            ExpectedFolders.Add(folder);
            if (!folder.Exists)
            {
                missing++;
            }
        }
        MissingFoldersCount = missing;
    }

    private void CreateMissingFolders()
    {
        int created = _driveMonitor.EnsureUsbFolderStructure(out string? error);
        if (error is not null)
        {
            FeedbackText = $"Ошибка создания папок: {error}";
            return;
        }

        LoadStatus();
        FeedbackText = created > 0
            ? $"Создано недостающих папок: {created}."
            : "Все папки уже присутствуют.";

        if (created > 0)
        {
            _onFoldersCreated?.Invoke();
        }
    }

    private void OpenFolder(string path)
    {
        if (!_launcher.OpenFolderInExplorer(path, null, out string? error))
        {
            FeedbackText = error ?? "Не удалось открыть папку.";
        }
    }
}
