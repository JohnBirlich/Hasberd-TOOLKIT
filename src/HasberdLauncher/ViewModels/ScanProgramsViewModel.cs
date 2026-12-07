using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.ViewModels;

public sealed class ScanCandidateItem : ObservableObject
{
    private bool _isSelected;
    private string _name;
    private string _description;
    private CategoryDefinition _selectedCategory;

    public ScanCandidateItem(DiscoveredExecutable executable, Action onSelectionChanged)
    {
        _onSelectionChanged = onSelectionChanged;
        _name = executable.SuggestedName;
        _description = executable.SuggestedDescription;
        RelativePath = executable.RelativePath;
        FullPath = executable.FullPath;
        SizeText = ByteSizeFormatter.Format(executable.FileSizeBytes);
        Categories = CategoryCatalog.AssignableCategories;
        _selectedCategory = Categories.FirstOrDefault(c =>
            string.Equals(c.Key, executable.SuggestedCategory, StringComparison.OrdinalIgnoreCase)) ?? Categories[^1];
    }

    private readonly Action _onSelectionChanged;

    public IReadOnlyList<CategoryDefinition> Categories { get; }
    public string RelativePath { get; }
    public string FullPath { get; }
    public string SizeText { get; }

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
}

/// <summary>
/// ViewModel for explicit, read-only scanning of ../Programs/ to import uncatalogued EXE files.
/// Never executes any discovered executable.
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
            .Select(c => new AppEntry
            {
                Name = string.IsNullOrWhiteSpace(c.Name) ? Path.GetFileNameWithoutExtension(c.RelativePath) : c.Name.Trim(),
                Description = c.Description.Trim(),
                Category = c.SelectedCategory.Key,
                Path = c.RelativePath,
                Arguments = string.Empty,
                RunAsAdmin = false // Always non-elevated by default for safety.
            })
            .ToArray();

    private async Task RunScanAsync()
    {
        IsScanning = true;
        Candidates.Clear();
        UpdateSelectedCount();
        StatusText = "Поиск новых EXE-файлов в папке Programs (файлы не запускаются)...";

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
            StatusText = "Новых незарегистрированных EXE-файлов не найдено.";
        }
        else
        {
            StatusText = $"Найдено новых файлов: {Candidates.Count}. Отметьте нужные для добавления в apps.json.";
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
