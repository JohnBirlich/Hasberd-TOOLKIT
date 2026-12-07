using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;
using HasberdLauncher.Services;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// ViewModel for the Add / Edit Portable Program dialog.
/// Automatically converts selected EXE paths into drive-letter-independent relative paths
/// and reads file metadata + native icon preview without executing the file.
/// </summary>
public sealed class AppEditorViewModel : ObservableObject
{
    private readonly IPathService _paths;
    private readonly IIconExtractorService _iconExtractor;
    private readonly Func<string?, string?> _browseExe;
    private CancellationTokenSource? _iconCts;

    private string _name = string.Empty;
    private string _description = string.Empty;
    private CategoryDefinition _selectedCategory;
    private string _pathText = string.Empty;
    private string _arguments = string.Empty;
    private bool _runAsAdmin;
    private ImageSource? _previewIcon;
    private string _resolvedPathPreview = string.Empty;
    private string _fileStatusText = "Выберите EXE-файл или укажите относительный путь";
    private bool _fileExists;
    private bool _isExternalDriveWarning;
    private string _validationError = string.Empty;

    public AppEditorViewModel(
        IPathService paths,
        IIconExtractorService iconExtractor,
        Func<string?, string?> browseExe,
        AppEntry? existingEntry = null,
        string? defaultCategoryKey = null)
    {
        _paths = paths;
        _iconExtractor = iconExtractor;
        _browseExe = browseExe;

        IsEditMode = existingEntry is not null;
        Categories = CategoryCatalog.AssignableCategories;

        string initialCatKey = existingEntry is not null
            ? CategoryCatalog.NormalizeAssignableKey(existingEntry.Category)
            : CategoryCatalog.NormalizeAssignableKey(defaultCategoryKey);

        _selectedCategory = Categories.FirstOrDefault(c =>
            string.Equals(c.Key, initialCatKey, StringComparison.OrdinalIgnoreCase)) ?? Categories[^1];

        if (existingEntry is not null)
        {
            _name = existingEntry.Name;
            _description = existingEntry.Description;
            _pathText = existingEntry.Path;
            _arguments = existingEntry.Arguments;
            _runAsAdmin = existingEntry.RunAsAdmin;
        }

        BrowseExeCommand = new RelayCommand(BrowseExecutable);
        ConvertToRelativeCommand = new RelayCommand(NormalizePathToPortable, () => !string.IsNullOrWhiteSpace(PathText));
        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));

        EvaluatePathAndPreview();
    }

    public event Action<bool>? CloseRequested;

    public bool IsEditMode { get; }
    public string DialogTitle => IsEditMode ? "Редактировать программу" : "Добавить программу";
    public string DialogSubtitle => IsEditMode
        ? "Измените параметры отображения, категорию или аргументы запуска"
        : "Выберите исполняемый файл на USB — путь автоматически станет относительным";
    public string SaveButtonText => IsEditMode ? "Сохранить изменения" : "Добавить в каталог";

    public IReadOnlyList<CategoryDefinition> Categories { get; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                ClearValidationError();
            }
        }
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public CategoryDefinition SelectedCategory
    {
        get => _selectedCategory;
        set => SetProperty(ref _selectedCategory, value);
    }

    public string PathText
    {
        get => _pathText;
        set
        {
            if (SetProperty(ref _pathText, value))
            {
                ClearValidationError();
                EvaluatePathAndPreview();
            }
        }
    }

    public string Arguments
    {
        get => _arguments;
        set => SetProperty(ref _arguments, value);
    }

    public bool RunAsAdmin
    {
        get => _runAsAdmin;
        set => SetProperty(ref _runAsAdmin, value);
    }

    public ImageSource? PreviewIcon
    {
        get => _previewIcon;
        private set
        {
            if (SetProperty(ref _previewIcon, value))
            {
                OnPropertyChanged(nameof(HasPreviewIcon));
            }
        }
    }

    public bool HasPreviewIcon => PreviewIcon is not null;

    public string ResolvedPathPreview
    {
        get => _resolvedPathPreview;
        private set => SetProperty(ref _resolvedPathPreview, value);
    }

    public string FileStatusText
    {
        get => _fileStatusText;
        private set => SetProperty(ref _fileStatusText, value);
    }

    public bool FileExists
    {
        get => _fileExists;
        private set => SetProperty(ref _fileExists, value);
    }

    public bool IsExternalDriveWarning
    {
        get => _isExternalDriveWarning;
        private set => SetProperty(ref _isExternalDriveWarning, value);
    }

    public string ValidationError
    {
        get => _validationError;
        private set
        {
            if (SetProperty(ref _validationError, value))
            {
                OnPropertyChanged(nameof(HasValidationError));
            }
        }
    }

    public bool HasValidationError => !string.IsNullOrWhiteSpace(ValidationError);

    public ICommand BrowseExeCommand { get; }
    public ICommand ConvertToRelativeCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public AppEntry BuildResult()
    {
        (string portablePath, bool isPortable) = _paths.ToPortablePath(PathText);
        string finalPath = isPortable ? portablePath : PathText.Trim().Replace('\\', '/');

        return new AppEntry
        {
            Name = Name.Trim(),
            Description = Description.Trim(),
            Category = SelectedCategory.Key,
            Path = finalPath,
            Arguments = Arguments.Trim(),
            RunAsAdmin = RunAsAdmin
        };
    }

    public void CancelPendingWork()
    {
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _iconCts = null;
    }

    private void BrowseExecutable()
    {
        string? initialDir = null;

        string? currentResolved = _paths.TryResolvePath(PathText);
        if (!string.IsNullOrEmpty(currentResolved))
        {
            string? dir = Path.GetDirectoryName(currentResolved);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                initialDir = dir;
            }
        }

        if (initialDir is null)
        {
            string categoryFolder = Path.Combine(_paths.ProgramsDirectory, SelectedCategory.FolderName);
            if (Directory.Exists(categoryFolder))
            {
                initialDir = categoryFolder;
            }
            else if (Directory.Exists(_paths.ProgramsDirectory))
            {
                initialDir = _paths.ProgramsDirectory;
            }
            else if (Directory.Exists(_paths.UsbContainerDirectory))
            {
                initialDir = _paths.UsbContainerDirectory;
            }
        }

        string? chosen = _browseExe(initialDir);
        if (string.IsNullOrWhiteSpace(chosen))
        {
            return;
        }

        (string portable, bool isPortable) = _paths.ToPortablePath(chosen);
        PathText = isPortable ? portable : chosen.Replace('\\', '/');

        // Auto-detect category from folder name inside ../Programs/ when adding a new app.
        if (!IsEditMode)
        {
            string detectedCat = CategoryCatalog.DetectFromPath(PathText);
            CategoryDefinition? match = Categories.FirstOrDefault(c =>
                string.Equals(c.Key, detectedCat, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                SelectedCategory = match;
            }
        }

        // Fill Name and Description automatically from PE metadata if blank.
        string fallbackName = Path.GetFileNameWithoutExtension(chosen);
        (string suggestedName, string suggestedDesc) = ProgramScannerService.ReadMetadataSafely(chosen, fallbackName);

        if (string.IsNullOrWhiteSpace(Name))
        {
            Name = suggestedName;
        }

        if (string.IsNullOrWhiteSpace(Description) && !string.IsNullOrWhiteSpace(suggestedDesc))
        {
            Description = suggestedDesc;
        }
    }

    private void NormalizePathToPortable()
    {
        (string portable, bool isPortable) = _paths.ToPortablePath(PathText);
        if (isPortable && !string.IsNullOrWhiteSpace(portable))
        {
            PathText = portable;
        }
    }

    private void EvaluatePathAndPreview()
    {
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _iconCts = null;

        if (string.IsNullOrWhiteSpace(PathText))
        {
            ResolvedPathPreview = string.Empty;
            FileExists = false;
            IsExternalDriveWarning = false;
            FileStatusText = "Выберите EXE-файл или укажите относительный путь (например: ../Programs/Archives/7-Zip/7zFM.exe)";
            PreviewIcon = null;
            return;
        }

        string? resolved = _paths.TryResolvePath(PathText);
        if (resolved is null)
        {
            ResolvedPathPreview = string.Empty;
            FileExists = false;
            IsExternalDriveWarning = false;
            FileStatusText = "Путь содержит недопустимые символы";
            PreviewIcon = null;
            return;
        }

        ResolvedPathPreview = resolved;
        bool sameDrive = _paths.IsOnSameDrive(resolved);
        IsExternalDriveWarning = !sameDrive;

        bool exists = false;
        try
        {
            exists = File.Exists(resolved);
        }
        catch
        {
            exists = false;
        }

        FileExists = exists;
        if (exists)
        {
            string size = string.Empty;
            try
            {
                size = $" • {ByteSizeFormatter.Format(new FileInfo(resolved).Length)}";
            }
            catch
            {
                // Ignore transient size read error.
            }

            FileStatusText = sameDrive
                ? $"Файл найден (портативный путь){size}"
                : $"Файл найден на другом диске{size}";

            var cts = new CancellationTokenSource();
            _iconCts = cts;
            _ = LoadPreviewIconAsync(resolved, cts.Token);
        }
        else
        {
            FileStatusText = "Файл пока не найден — запись можно сохранить, карточка будет отмечена как отсутствующая";
            PreviewIcon = null;
        }
    }

    private async Task LoadPreviewIconAsync(string resolvedPath, CancellationToken token)
    {
        ImageSource? icon = await _iconExtractor.ExtractIconAsync(resolvedPath, 48, token).ConfigureAwait(false);
        if (token.IsCancellationRequested)
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        await dispatcher.InvokeAsync(() =>
        {
            if (!token.IsCancellationRequested)
            {
                PreviewIcon = icon;
            }
        });
    }

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationError = "Укажите название программы.";
            return;
        }

        if (string.IsNullOrWhiteSpace(PathText))
        {
            ValidationError = "Укажите путь к EXE-файлу программы.";
            return;
        }

        if (_paths.TryResolvePath(PathText) is null)
        {
            ValidationError = "Указанный путь содержит недопустимые символы.";
            return;
        }

        CancelPendingWork();
        CloseRequested?.Invoke(true);
    }

    private void ClearValidationError()
    {
        if (!string.IsNullOrEmpty(ValidationError))
        {
            ValidationError = string.Empty;
        }
    }
}
