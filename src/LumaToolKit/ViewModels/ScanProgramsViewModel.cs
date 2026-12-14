using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;

namespace LumaToolKit.ViewModels;

public sealed class ScanCandidateItem : ObservableObject
{
    private readonly Action _onSelectionChanged;
    private bool _isSelected;
    private string _name;
    private string _description;
    private CategoryDefinition _selectedCategory;
    private string _selectedProfileBucket;
    private ProgramType _selectedProgramType;
    private DiscoveredExeOption _selectedExecutable;

    public ScanCandidateItem(DiscoveredExecutable executable, Action onSelectionChanged)
    {
        _onSelectionChanged = onSelectionChanged;
        _name = executable.SuggestedName;
        _description = executable.SuggestedDescription;
        ProgramFolderRelativePath = string.IsNullOrWhiteSpace(executable.ProgramFolderRelativePath)
            ? executable.RelativePath
            : executable.ProgramFolderRelativePath;

        Categories = CategoryCatalog.AssignableCategories;
        ProfileOptions = [ProfileKeys.Shared, ProfileKeys.Basic, ProfileKeys.Advanced];
        ProgramTypeOptions = [ProgramType.Portable, ProgramType.Installer, ProgramType.Package];

        _selectedCategory = Categories.FirstOrDefault(c =>
            string.Equals(c.Key, executable.SuggestedCategory, StringComparison.OrdinalIgnoreCase)) ?? Categories[^1];

        _selectedProfileBucket = ProfileOptions.FirstOrDefault(p =>
            string.Equals(p, executable.SuggestedProfile, StringComparison.OrdinalIgnoreCase)) ?? ProfileKeys.Shared;

        _selectedProgramType = executable.SuggestedProgramType == ProgramType.System
            ? ProgramType.Portable
            : executable.SuggestedProgramType;

        CandidateExecutables = executable.CandidateExecutables is { Count: > 0 }
            ? executable.CandidateExecutables
            : [new DiscoveredExeOption(
                Path.GetFileName(executable.RelativePath),
                executable.RelativePath,
                executable.FullPath,
                string.Empty,
                _selectedProgramType,
                executable.FileSizeBytes)];

        _selectedExecutable = CandidateExecutables.FirstOrDefault(o =>
            string.Equals(o.RelativePath, executable.RelativePath, StringComparison.OrdinalIgnoreCase))
            ?? CandidateExecutables[0];
    }

    public IReadOnlyList<CategoryDefinition> Categories { get; }
    public IReadOnlyList<string> ProfileOptions { get; }
    public IReadOnlyList<ProgramType> ProgramTypeOptions { get; }
    public IReadOnlyList<DiscoveredExeOption> CandidateExecutables { get; }

    public string ProgramFolderRelativePath { get; }
    public bool HasMultipleExecutables => CandidateExecutables.Count > 1;
    public string MultipleExeHint => HasMultipleExecutables
        ? $"В папке найдено {CandidateExecutables.Count} EXE/MSI — выберите главный:"
        : string.Empty;

    public string RelativePath => SelectedExecutable.RelativePath;
    public string SizeText => ByteSizeFormatter.Format(SelectedExecutable.FileSizeBytes);

    public DiscoveredExeOption SelectedExecutable
    {
        get => _selectedExecutable;
        set
        {
            if (value is not null && SetProperty(ref _selectedExecutable, value))
            {
                OnPropertyChanged(nameof(RelativePath));
                OnPropertyChanged(nameof(SizeText));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                _onSelectionChanged();
            }
        }
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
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

    public string SelectedProfileBucket
    {
        get => _selectedProfileBucket;
        set => SetProperty(ref _selectedProfileBucket, value);
    }

    public ProgramType SelectedProgramType
    {
        get => _selectedProgramType;
        set => SetProperty(ref _selectedProgramType, value);
    }
}

/// <summary>
/// ViewModel for explicit, read-only scanning of the selected ../Programs/ tree by category/app/type folders.
/// Groups multiple EXEs inside the same program/Package folder so the user can choose the main executable manually.
/// Never executes any discovered file.
/// </summary>
public sealed class ScanProgramsViewModel : ObservableObject
{
    private readonly IProgramScannerService _scanner;
    private readonly IPathService _paths;
    private readonly IReadOnlyList<AppEntry> _existingEntries;

    private bool _isScanning;
    private int _selectedCount;
    private string _statusText = "Сканирование папки Programs...";

    public ScanProgramsViewModel(
        IProgramScannerService scanner,
        IPathService paths,
        IReadOnlyList<AppEntry> existingEntries)
    {
        _scanner = scanner;
        _paths = paths;
        _existingEntries = existingEntries;

        SelectAllCommand = new RelayCommand(() => SetAllSelection(true), () => Candidates.Count > 0 && !IsScanning);
        SelectNoneCommand = new RelayCommand(() => SetAllSelection(false), () => SelectedCount > 0 && !IsScanning);
        RescanCommand = new AsyncRelayCommand(RunScanAsync, () => !IsScanning);
        ImportSelectedCommand = new RelayCommand(() => CloseRequested?.Invoke(true), () => SelectedCount > 0 && !IsScanning);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));

        _ = RunScanAsync();
    }

    public event Action<bool>? CloseRequested;

    public ObservableCollection<ScanCandidateItem> Candidates { get; } = [];
    public string ProgramsDirectory => _paths.ProgramsDirectory;

    public bool IsScanning
    {
        get => _isScanning;
        private set
        {
            if (SetProperty(ref _isScanning, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public int SelectedCount
    {
        get => _selectedCount;
        private set
        {
            if (SetProperty(ref _selectedCount, value))
            {
                OnPropertyChanged(nameof(ImportButtonText));
            }
        }
    }

    public string ImportButtonText => SelectedCount > 0
        ? $"Добавить выбранные ({SelectedCount})"
        : "Добавить выбранные";

    public bool HasCandidates => Candidates.Count > 0;
    public bool IsEmpty => !IsScanning && Candidates.Count == 0;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand RescanCommand { get; }
    public ICommand ImportSelectedCommand { get; }
    public ICommand CancelCommand { get; }

    public IReadOnlyList<AppEntry> GetSelectedEntries() =>
        Candidates
            .Where(c => c.IsSelected)
            .Select(c =>
            {
                string cleanName = string.IsNullOrWhiteSpace(c.Name)
                    ? Path.GetFileNameWithoutExtension(c.RelativePath)
                    : c.Name.Trim();

                string id = IdGenerator.Slugify(cleanName);
                var additional = c.CandidateExecutables
                    .Select(o => o.RelativePath)
                    .Where(p => !string.Equals(p, c.RelativePath, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                return new AppEntry
                {
                    Id = id,
                    Name = cleanName,
                    Description = c.Description.Trim(),
                    Category = c.SelectedCategory.Key,
                    Profiles = CategoryCatalog.ProfileBucketToList(c.SelectedProfileBucket),
                    ProgramType = ProgramTypeHelper.ToKey(c.SelectedProgramType),
                    Path = c.ProgramFolderRelativePath,
                    MainExecutable = c.RelativePath,
                    AdditionalExecutables = additional,
                    Arguments = string.Empty,
                    SilentArguments = string.Empty,
                    SupportsSilentInstall = false,
                    RunAsAdmin = false, // Always non-elevated by default for safety.
                    SourceId = id,
                    IsBrowser = string.Equals(c.SelectedCategory.Key, "Browsers", StringComparison.OrdinalIgnoreCase)
                };
            })
            .ToArray();

    private async Task RunScanAsync()
    {
        IsScanning = true;
        Candidates.Clear();
        UpdateSelectedCount();
        StatusText = "Пассивный поиск EXE/MSI по структуре Programs/Категория/Программа (файлы НЕ запускаются)...";

        IReadOnlyList<DiscoveredExecutable> found = await Task.Run(
            () => _scanner.ScanProgramsDirectory(_existingEntries));

        foreach (var exe in found)
        {
            Candidates.Add(new ScanCandidateItem(exe, UpdateSelectedCount));
        }

        IsScanning = false;
        OnPropertyChanged(nameof(HasCandidates));
        OnPropertyChanged(nameof(IsEmpty));

        if (!Directory.Exists(_paths.ProgramsDirectory))
        {
            StatusText = "Папка ../Programs не найдена. Создайте структуру USB в разделе информации о диске.";
        }
        else if (Candidates.Count == 0)
        {
            StatusText = "Новых незарегистрированных программ не найдено.";
        }
        else
        {
            StatusText = $"Найдено программ: {Candidates.Count}. Проверьте профиль, категорию, тип и главный EXE перед добавлением.";
        }
    }

    private void SetAllSelection(bool selected)
    {
        foreach (var item in Candidates)
        {
            item.IsSelected = selected;
        }

        UpdateSelectedCount();
    }

    private void UpdateSelectedCount() =>
        SelectedCount = Candidates.Count(c => c.IsSelected);
}
