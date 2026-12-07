using System.Windows.Input;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// ViewModel for creating or editing a source record inside sources.json.
/// </summary>
public sealed class SourceEditorViewModel : ObservableObject
{
    private string _id;
    private string _name;
    private string _publisher;
    private string _licenseType;
    private string _architecture;
    private string _officialWebsite;
    private string _directDownloadUrl;
    private readonly List<string> _fallbackDownloadUrls;
    private bool _isUserFile;
    private string _alternativeSource;
    private string _alternativeSourceName;
    private string _sha256;
    private bool _requiresAdmin;
    private string _githubRepo;
    private string _wingetId;
    private string _selectedPortableMode;
    private string _distributionNote;
    private string _notes;
    private string _validationError = string.Empty;

    public IReadOnlyList<string> PortableModeOptions { get; } =
    [
        "Не указано",
        "Есть Portable-версия",
        "Только Installer (нет Portable)"
    ];

    public SourceEditorViewModel(SourceEntry? existing = null)
    {
        IsEditMode = existing is not null;
        _id = existing?.Id ?? string.Empty;
        _name = existing?.Name ?? string.Empty;
        _publisher = existing?.Publisher ?? string.Empty;
        _licenseType = existing?.LicenseType ?? "Freeware";
        _architecture = existing?.Architecture ?? "x64";
        _officialWebsite = existing?.OfficialWebsite ?? string.Empty;
        _directDownloadUrl = existing?.DirectDownloadUrl ?? string.Empty;
        _fallbackDownloadUrls = existing?.FallbackDownloadUrls is { Count: > 0 } ? [.. existing.FallbackDownloadUrls] : [];
        _isUserFile = existing?.IsUserFile ?? false;
        _alternativeSource = existing?.AlternativeSource ?? string.Empty;
        _alternativeSourceName = existing?.AlternativeSourceName ?? "SoftPortal";
        _sha256 = existing?.Sha256 ?? string.Empty;
        _requiresAdmin = existing?.RequiresAdmin ?? false;
        _githubRepo = existing?.GitHubRepo ?? string.Empty;
        _wingetId = existing?.WingetId ?? string.Empty;
        _selectedPortableMode = existing?.HasPortableVersion switch
        {
            true => "Есть Portable-версия",
            false => "Только Installer (нет Portable)",
            null => "Не указано"
        };
        _distributionNote = existing?.DistributionNote ?? string.Empty;
        _notes = existing?.Notes ?? string.Empty;

        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));
    }

    public event Action<bool>? CloseRequested;

    public bool IsEditMode { get; }
    public string DialogTitle => IsEditMode ? "Редактировать источник" : "Добавить источник загрузки";
    public string SaveButtonText => IsEditMode ? "Сохранить источник" : "Добавить в sources.json";

    public string Id
    {
        get => _id;
        set => SetProperty(ref _id, value);
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                ValidationError = string.Empty;
            }
        }
    }

    public string Publisher
    {
        get => _publisher;
        set => SetProperty(ref _publisher, value);
    }

    public string LicenseType
    {
        get => _licenseType;
        set => SetProperty(ref _licenseType, value);
    }

    public string Architecture
    {
        get => _architecture;
        set => SetProperty(ref _architecture, value);
    }

    public string OfficialWebsite
    {
        get => _officialWebsite;
        set
        {
            if (SetProperty(ref _officialWebsite, value))
            {
                ValidationError = string.Empty;
            }
        }
    }

    public string DirectDownloadUrl
    {
        get => _directDownloadUrl;
        set
        {
            if (SetProperty(ref _directDownloadUrl, value))
            {
                ValidationError = string.Empty;
            }
        }
    }

    public string AlternativeSource
    {
        get => _alternativeSource;
        set
        {
            if (SetProperty(ref _alternativeSource, value))
            {
                ValidationError = string.Empty;
            }
        }
    }

    public string AlternativeSourceName
    {
        get => _alternativeSourceName;
        set => SetProperty(ref _alternativeSourceName, value);
    }

    public string Sha256
    {
        get => _sha256;
        set => SetProperty(ref _sha256, value);
    }

    public bool RequiresAdmin
    {
        get => _requiresAdmin;
        set => SetProperty(ref _requiresAdmin, value);
    }

    public string GitHubRepo
    {
        get => _githubRepo;
        set => SetProperty(ref _githubRepo, value);
    }

    public string WingetId
    {
        get => _wingetId;
        set => SetProperty(ref _wingetId, value);
    }

    public string SelectedPortableMode
    {
        get => _selectedPortableMode;
        set => SetProperty(ref _selectedPortableMode, value);
    }

    public string DistributionNote
    {
        get => _distributionNote;
        set => SetProperty(ref _distributionNote, value);
    }

    public string Notes
    {
        get => _notes;
        set => SetProperty(ref _notes, value);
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

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public SourceEntry BuildResult() => new()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? IdGenerator.Slugify(Name) : IdGenerator.Slugify(Id),
        Name = Name.Trim(),
        Publisher = Publisher.Trim(),
        LicenseType = string.IsNullOrWhiteSpace(LicenseType) ? "Freeware" : LicenseType.Trim(),
        Architecture = string.IsNullOrWhiteSpace(Architecture) ? "x64" : Architecture.Trim(),
        OfficialWebsite = SourcesService.SanitizeHttpUrl(OfficialWebsite),
        DirectDownloadUrl = SourcesService.SanitizeHttpUrl(DirectDownloadUrl),
        FallbackDownloadUrls = SourcesService.SanitizeUrlList(_fallbackDownloadUrls),
        IsUserFile = _isUserFile,
        AlternativeSource = SourcesService.SanitizeHttpUrl(AlternativeSource),
        AlternativeSourceName = string.IsNullOrWhiteSpace(AlternativeSourceName) ? "SoftPortal" : AlternativeSourceName.Trim(),
        Sha256 = Sha256.Trim().Replace(" ", string.Empty).ToUpperInvariant(),
        RequiresAdmin = RequiresAdmin,
        GitHubRepo = SourcesService.SanitizeGitHubRepo(GitHubRepo),
        WingetId = WingetId.Trim(),
        HasPortableVersion = SelectedPortableMode switch
        {
            "Есть Portable-версия" => true,
            "Только Installer (нет Portable)" => false,
            _ => null
        },
        DistributionNote = DistributionNote.Trim(),
        Notes = Notes.Trim()
    };

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationError = "Укажите название программы / источника.";
            return;
        }

        if (!IsValidOptionalUrl(OfficialWebsite))
        {
            ValidationError = "Официальный сайт должен начинаться с https:// или http://.";
            return;
        }

        if (!IsValidOptionalUrl(DirectDownloadUrl))
        {
            ValidationError = "Прямая ссылка загрузки должна начинаться с https:// или http://.";
            return;
        }

        if (!IsValidOptionalUrl(AlternativeSource))
        {
            ValidationError = "Альтернативный источник должен начинаться с https:// или http://.";
            return;
        }

        string cleanedHash = Sha256.Trim().Replace(" ", string.Empty);
        if (!string.IsNullOrEmpty(cleanedHash) && cleanedHash.Length != 64)
        {
            ValidationError = "SHA-256 должен содержать ровно 64 шестнадцатеричных символа (или оставьте поле пустым).";
            return;
        }

        CloseRequested?.Invoke(true);
    }

    private static bool IsValidOptionalUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) || !string.IsNullOrEmpty(SourcesService.SanitizeHttpUrl(url));
}
