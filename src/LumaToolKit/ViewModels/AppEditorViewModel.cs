using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.Core.Utilities;
using LumaToolKit.Services;

namespace LumaToolKit.ViewModels;

/// <summary>
/// ViewModel for the Add / Edit Program dialog (v2.0 schema with Profiles, ProgramType, MainExecutable,
/// WorkingDirectory override, verified SilentArguments, Architecture, and SHA-256).
/// </summary>
public sealed class AppEditorViewModel : ObservableObject
{
    private readonly IPathService _paths;
    private readonly IIconExtractorService _iconExtractor;
    private readonly Func<string?, string?> _browseExe;
    private readonly AppEntry? _existingEntry;
    private CancellationTokenSource? _iconCts;

    private string _id = string.Empty;
    private string _name = string.Empty;
    private string _description = string.Empty;
    private CategoryDefinition _selectedCategory;
    private ProgramType _selectedProgramType = ProgramType.Portable;
    private bool _includeInBasic = true;
    private bool _includeInAdvanced = true;
    private string _extraProfilesText = string.Empty;
    private string _pathText = string.Empty;
    private string _mainExecutableText = string.Empty;
    private string _workingDirectoryText = string.Empty;
    private string _arguments = string.Empty;
    private string _silentArguments = string.Empty;
    private bool _supportsSilentInstall;
    private string _architecture = "x64";
    private string _sha256 = string.Empty;
    private string _sourceId = string.Empty;
    private bool _runAsAdmin;
    private bool _isRecommended;
    private bool _isBrowser;
    private bool _isRuntime;

    private bool _hasSecondaryVariant;
    private ProgramType _secondaryProgramType = ProgramType.Installer;
    private string _secondaryPathText = string.Empty;
    private string _secondaryMainExecutableText = string.Empty;
    private string _secondaryLabel = string.Empty;

    private ImageSource? _previewIcon;
    private string _resolvedPathPreview = string.Empty;
    private string _fileStatusText = "Выберите EXE/MSI/BAT файл или укажите относительный путь";
    private bool _fileExists;
    private bool _isExternalDriveWarning;
    private string _validationError = string.Empty;

    public AppEditorViewModel(
        IPathService paths,
        IIconExtractorService iconExtractor,
        Func<string?, string?> browseExe,
        AppEntry? existingEntry = null,
        string? defaultCategoryKey = null,
        string? defaultProfileKey = null)
    {
        _paths = paths;
        _iconExtractor = iconExtractor;
        _browseExe = browseExe;
        _existingEntry = existingEntry;

        IsEditMode = existingEntry is not null;
        Categories = CategoryCatalog.AssignableCategories;
        ProgramTypes = [ProgramType.Portable, ProgramType.Installer, ProgramType.Package, ProgramType.System];
        Architectures = ["x64", "x86", "x64/x86", "ARM64"];

        string initialCatKey = existingEntry is not null
            ? CategoryCatalog.NormalizeAssignableKey(existingEntry.Category)
            : CategoryCatalog.NormalizeAssignableKey(defaultCategoryKey);

        _selectedCategory = Categories.FirstOrDefault(c =>
            string.Equals(c.Key, initialCatKey, StringComparison.OrdinalIgnoreCase)) ?? Categories[^1];

        if (existingEntry is not null)
        {
            _id = existingEntry.Id;
            _name = existingEntry.Name;
            _description = existingEntry.Description;
            _selectedProgramType = existingEntry.ParsedProgramType;
            _includeInBasic = existingEntry.BelongsToProfile(ProfileKeys.Basic);
            _includeInAdvanced = existingEntry.BelongsToProfile(ProfileKeys.Advanced);
            var extras = (existingEntry.Profiles ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Where(p => !string.Equals(p, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(p, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(p, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase)
                         && !string.Equals(p, ProfileKeys.All, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            _extraProfilesText = string.Join(", ", extras);
            _pathText = existingEntry.Path;
            _mainExecutableText = existingEntry.MainExecutable;
            _workingDirectoryText = existingEntry.WorkingDirectory;
            _arguments = existingEntry.Arguments;
            _silentArguments = existingEntry.SilentArguments;
            _supportsSilentInstall = existingEntry.SupportsSilentInstall;
            _architecture = string.IsNullOrWhiteSpace(existingEntry.Architecture) ? "x64" : existingEntry.Architecture;
            _sha256 = existingEntry.Sha256;
            _sourceId = existingEntry.SourceId;
            _runAsAdmin = existingEntry.RunAsAdmin;
            _isRecommended = existingEntry.IsRecommended;
            _isBrowser = existingEntry.IsBrowser;
            _isRuntime = existingEntry.IsRuntime;

            var secondary = existingEntry.Variants?.FirstOrDefault();
            if (secondary is not null)
            {
                _hasSecondaryVariant = true;
                _secondaryProgramType = secondary.ParsedProgramType;
                _secondaryPathText = secondary.Path ?? string.Empty;
                _secondaryMainExecutableText = secondary.MainExecutable ?? string.Empty;
                _secondaryLabel = secondary.Label ?? string.Empty;
            }
        }
        else if (!string.IsNullOrWhiteSpace(defaultProfileKey))
        {
            string norm = ProfileKeys.Normalize(defaultProfileKey);
            _includeInBasic = norm == ProfileKeys.Basic;
            _includeInAdvanced = norm == ProfileKeys.Advanced;
        }

        BrowseExeCommand = new RelayCommand(BrowseExecutable);
        ConvertToRelativeCommand = new RelayCommand(NormalizePathToPortable, () => !string.IsNullOrWhiteSpace(PathText) || !string.IsNullOrWhiteSpace(MainExecutableText));
        SaveCommand = new RelayCommand(Save);
        CancelCommand = new RelayCommand(() => CloseRequested?.Invoke(false));

        EvaluatePathAndPreview();
    }

    public event Action<bool>? CloseRequested;

    public bool IsEditMode { get; }
    public string DialogTitle => IsEditMode ? "Редактировать программу" : "Добавить программу";
    public string DialogSubtitle => IsEditMode
        ? "Настройте профили (Basic/Advanced), тип пакета, главный EXE, рабочую папку и аргументы"
        : "Выберите файл на USB — путь автоматически станет относительным, без привязки к букве диска";
    public string SaveButtonText => IsEditMode ? "Сохранить изменения" : "Добавить в каталог";

    public IReadOnlyList<CategoryDefinition> Categories { get; }
    public IReadOnlyList<ProgramType> ProgramTypes { get; }
    public IReadOnlyList<string> Architectures { get; }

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
        set
        {
            if (SetProperty(ref _selectedCategory, value) &&
                string.Equals(value.Key, "Browsers", StringComparison.OrdinalIgnoreCase))
            {
                IsBrowser = true;
            }
        }
    }

    public ProgramType SelectedProgramType
    {
        get => _selectedProgramType;
        set
        {
            if (SetProperty(ref _selectedProgramType, value))
            {
                OnPropertyChanged(nameof(IsSystemType));
                EvaluatePathAndPreview();
            }
        }
    }

    public bool IsSystemType => SelectedProgramType == ProgramType.System;

    public bool IncludeInBasic
    {
        get => _includeInBasic;
        set
        {
            if (SetProperty(ref _includeInBasic, value))
            {
                ClearValidationError();
                OnPropertyChanged(nameof(ProfileScopeHint));
            }
        }
    }

    public bool IncludeInAdvanced
    {
        get => _includeInAdvanced;
        set
        {
            if (SetProperty(ref _includeInAdvanced, value))
            {
                ClearValidationError();
                OnPropertyChanged(nameof(ProfileScopeHint));
            }
        }
    }

    public string ExtraProfilesText
    {
        get => _extraProfilesText;
        set
        {
            if (SetProperty(ref _extraProfilesText, value))
            {
                ClearValidationError();
                OnPropertyChanged(nameof(ProfileScopeHint));
            }
        }
    }

    public string ProfileScopeHint
    {
        get
        {
            var extras = ParseExtraProfiles();
            string baseHint = (IncludeInBasic, IncludeInAdvanced) switch
            {
                (true, true) => "Общая программа (видна в Basic и Advanced)",
                (true, false) => "Тег Basic (видна в Basic и в Advanced — Advanced включает Basic)",
                (false, true) => "Тег Advanced (видна только в фильтре Advanced)",
                _ => extras.Count > 0 ? "Только пользовательские профили" : "Выберите хотя бы один тег"
            };
            return extras.Count > 0 ? baseHint + $" + {string.Join(", ", extras)}" : baseHint;
        }
    }

    private List<string> ParseExtraProfiles()
    {
        return (ExtraProfilesText ?? string.Empty)
            .Split(new[] { ',', ';', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Trim())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Where(p => !string.Equals(p, ProfileKeys.Basic, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(p, ProfileKeys.Advanced, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(p, ProfileKeys.Shared, StringComparison.OrdinalIgnoreCase)
                     && !string.Equals(p, ProfileKeys.All, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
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

    public string MainExecutableText
    {
        get => _mainExecutableText;
        set
        {
            if (SetProperty(ref _mainExecutableText, value))
            {
                ClearValidationError();
                EvaluatePathAndPreview();
            }
        }
    }

    public string WorkingDirectoryText
    {
        get => _workingDirectoryText;
        set => SetProperty(ref _workingDirectoryText, value);
    }

    public string Arguments
    {
        get => _arguments;
        set => SetProperty(ref _arguments, value);
    }

    public string SilentArguments
    {
        get => _silentArguments;
        set
        {
            if (SetProperty(ref _silentArguments, value) && string.IsNullOrWhiteSpace(value))
            {
                SupportsSilentInstall = false;
            }
        }
    }

    public bool SupportsSilentInstall
    {
        get => _supportsSilentInstall;
        set => SetProperty(ref _supportsSilentInstall, value);
    }

    public string Architecture
    {
        get => _architecture;
        set => SetProperty(ref _architecture, value);
    }

    public string Sha256
    {
        get => _sha256;
        set
        {
            if (SetProperty(ref _sha256, value))
            {
                ClearValidationError();
            }
        }
    }

    public string SourceId
    {
        get => _sourceId;
        set => SetProperty(ref _sourceId, value);
    }

    public bool RunAsAdmin
    {
        get => _runAsAdmin;
        set => SetProperty(ref _runAsAdmin, value);
    }

    public bool IsRecommended
    {
        get => _isRecommended;
        set => SetProperty(ref _isRecommended, value);
    }

    public bool IsBrowser
    {
        get => _isBrowser;
        set => SetProperty(ref _isBrowser, value);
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

    public bool HasSecondaryVariant
    {
        get => _hasSecondaryVariant;
        set => SetProperty(ref _hasSecondaryVariant, value);
    }

    public ProgramType SecondaryProgramType
    {
        get => _secondaryProgramType;
        set => SetProperty(ref _secondaryProgramType, value);
    }

    public string SecondaryPathText
    {
        get => _secondaryPathText;
        set => SetProperty(ref _secondaryPathText, value ?? string.Empty);
    }

    public string SecondaryMainExecutableText
    {
        get => _secondaryMainExecutableText;
        set => SetProperty(ref _secondaryMainExecutableText, value ?? string.Empty);
    }

    public string SecondaryLabel
    {
        get => _secondaryLabel;
        set => SetProperty(ref _secondaryLabel, value ?? string.Empty);
    }

    public ICommand BrowseExeCommand { get; }
    public ICommand ConvertToRelativeCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    public AppEntry BuildResult()
    {
        string finalMain = NormalizeIfPortable(MainExecutableText);
        string finalPath = NormalizeIfPortable(PathText);
        string finalWork = NormalizeIfPortable(WorkingDirectoryText);

        if (string.IsNullOrWhiteSpace(finalPath) && !string.IsNullOrWhiteSpace(finalMain))
        {
            finalPath = finalMain;
        }
        else if (string.IsNullOrWhiteSpace(finalMain) && !string.IsNullOrWhiteSpace(finalPath) && !IsSystemType)
        {
            finalMain = finalPath;
        }

        var profiles = new List<string>(4);
        if (IncludeInBasic) profiles.Add(ProfileKeys.Basic);
        if (IncludeInAdvanced) profiles.Add(ProfileKeys.Advanced);
        foreach (string extra in ParseExtraProfiles())
        {
            if (!profiles.Contains(extra, StringComparer.OrdinalIgnoreCase))
            {
                profiles.Add(extra);
            }
        }
        if (profiles.Count == 0)
        {
            profiles.Add(ProfileKeys.Basic);
            profiles.Add(ProfileKeys.Advanced);
        }

        string cleanId = string.IsNullOrWhiteSpace(Id) ? IdGenerator.Slugify(Name) : IdGenerator.Slugify(Id);
        string cleanSilent = SilentArguments.Trim();

        var variants = new List<AppVariant>();
        if (HasSecondaryVariant)
        {
            string secMain = NormalizeIfPortable(SecondaryMainExecutableText);
            string secPath = NormalizeIfPortable(SecondaryPathText);
            if (string.IsNullOrWhiteSpace(secPath) && !string.IsNullOrWhiteSpace(secMain)) secPath = secMain;
            if (string.IsNullOrWhiteSpace(secMain) && !string.IsNullOrWhiteSpace(secPath)) secMain = secPath;
            if (!string.IsNullOrWhiteSpace(secMain) || !string.IsNullOrWhiteSpace(secPath))
            {
                variants.Add(new AppVariant
                {
                    ProgramType = ProgramTypeHelper.ToKey(SecondaryProgramType),
                    Path = secPath,
                    MainExecutable = secMain,
                    Label = string.IsNullOrWhiteSpace(SecondaryLabel) ? SecondaryProgramType.ToString() : SecondaryLabel.Trim()
                });
            }
        }
        // When unchecked, the secondary variant is removed. Extra variants beyond the first
        // are preserved only when the primary slot remains present (UI edits first slot only).
        if (HasSecondaryVariant && _existingEntry?.Variants is { Count: > 1 })
        {
            variants.AddRange(_existingEntry.Variants.Skip(1).Select(v => v.Clone()));
        }

        return new AppEntry
        {
            Id = cleanId,
            Name = Name.Trim(),
            Description = Description.Trim(),
            Category = SelectedCategory.Key,
            Profiles = profiles,
            ProgramType = ProgramTypeHelper.ToKey(SelectedProgramType),
            Path = finalPath,
            MainExecutable = finalMain,
            AdditionalExecutables = _existingEntry is not null ? [.. _existingEntry.AdditionalExecutables] : [],
            Arguments = Arguments.Trim(),
            SilentArguments = cleanSilent,
            SupportsSilentInstall = SupportsSilentInstall && !string.IsNullOrWhiteSpace(cleanSilent),
            WorkingDirectory = finalWork,
            RunAsAdmin = RunAsAdmin,
            SourceId = string.IsNullOrWhiteSpace(SourceId) ? cleanId : SourceId.Trim(),
            Architecture = string.IsNullOrWhiteSpace(Architecture) ? "x64" : Architecture.Trim(),
            Sha256 = Sha256.Trim().Replace(" ", string.Empty).ToUpperInvariant(),
            IsBrowser = IsBrowser || string.Equals(SelectedCategory.Key, "Browsers", StringComparison.OrdinalIgnoreCase),
            IsRuntime = _isRuntime,
            IsRecommended = IsRecommended,
            InstalledDetectPaths = _existingEntry is not null ? [.. _existingEntry.InstalledDetectPaths] : [],
            Variants = variants
        };
    }

    public void CancelPendingWork()
    {
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _iconCts = null;
    }

    private string NormalizeIfPortable(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        if (raw.Contains('%')) return raw.Trim();
        (string portable, bool isPortable) = _paths.ToPortablePath(raw);
        return isPortable ? portable : raw.Trim().Replace('\\', '/');
    }

    private void BrowseExecutable()
    {
        string? initialDir = null;
        string targetProbe = !string.IsNullOrWhiteSpace(MainExecutableText) ? MainExecutableText : PathText;
        string? currentResolved = _paths.TryResolvePath(targetProbe);
        if (!string.IsNullOrEmpty(currentResolved))
        {
            string? dir = Directory.Exists(currentResolved) ? currentResolved : Path.GetDirectoryName(currentResolved);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                initialDir = dir;
            }
        }

        if (initialDir is null && Directory.Exists(_paths.ProgramsDirectory))
        {
            initialDir = _paths.ProgramsDirectory;
        }

        string? chosen = _browseExe(initialDir);
        if (string.IsNullOrWhiteSpace(chosen))
        {
            return;
        }

        (string portable, bool isPortable) = _paths.ToPortablePath(chosen);
        string chosenValue = isPortable ? portable : chosen.Replace('\\', '/');
        MainExecutableText = chosenValue;

        if (string.IsNullOrWhiteSpace(PathText) || !IsEditMode)
        {
            // Store root program folder when placed under Installer/Portable/Package, otherwise the file path.
            string? fileDir = Path.GetDirectoryName(chosen);
            if (!string.IsNullOrEmpty(fileDir))
            {
                string leaf = Path.GetFileName(fileDir);
                if (leaf.Equals("Installer", StringComparison.OrdinalIgnoreCase) ||
                    leaf.Equals("Portable", StringComparison.OrdinalIgnoreCase) ||
                    leaf.Equals("Package", StringComparison.OrdinalIgnoreCase))
                {
                    string? rootDir = Path.GetDirectoryName(fileDir);
                    if (!string.IsNullOrEmpty(rootDir))
                    {
                        PathText = NormalizeIfPortable(rootDir);
                    }
                    else
                    {
                        PathText = chosenValue;
                    }
                }
                else
                {
                    PathText = chosenValue;
                }
            }
            else
            {
                PathText = chosenValue;
            }
        }

        if (!IsEditMode)
        {
            string detectedCat = CategoryCatalog.DetectFromPath(chosenValue);
            CategoryDefinition? match = Categories.FirstOrDefault(c =>
                string.Equals(c.Key, detectedCat, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                SelectedCategory = match;
            }

            string detectedProfile = CategoryCatalog.DetectProfileFromPath(chosenValue);
            IncludeInBasic = detectedProfile is ProfileKeys.Shared or ProfileKeys.Basic;
            IncludeInAdvanced = detectedProfile is ProfileKeys.Shared or ProfileKeys.Advanced;

            SelectedProgramType = CategoryCatalog.DetectProgramTypeFromPath(chosenValue);
        }

        string fallbackName = Path.GetFileNameWithoutExtension(chosen);
        (string suggestedName, string suggestedDesc) = ProgramScannerService.ReadMetadataSafely(chosen, fallbackName);
        if (string.IsNullOrWhiteSpace(Name)) Name = suggestedName;
        if (string.IsNullOrWhiteSpace(Description) && !string.IsNullOrWhiteSpace(suggestedDesc)) Description = suggestedDesc;
    }

    private void NormalizePathToPortable()
    {
        if (!string.IsNullOrWhiteSpace(PathText))
        {
            PathText = NormalizeIfPortable(PathText);
        }

        if (!string.IsNullOrWhiteSpace(MainExecutableText))
        {
            MainExecutableText = NormalizeIfPortable(MainExecutableText);
        }

        if (!string.IsNullOrWhiteSpace(WorkingDirectoryText))
        {
            WorkingDirectoryText = NormalizeIfPortable(WorkingDirectoryText);
        }
    }

    private void EvaluatePathAndPreview()
    {
        _iconCts?.Cancel();
        _iconCts?.Dispose();
        _iconCts = null;

        string probe = !string.IsNullOrWhiteSpace(MainExecutableText) ? MainExecutableText : PathText;
        if (string.IsNullOrWhiteSpace(probe))
        {
            ResolvedPathPreview = string.Empty;
            FileExists = false;
            IsExternalDriveWarning = false;
            FileStatusText = IsSystemType
                ? "Системное приложение Windows (обнаруживается автоматически)"
                : "Выберите EXE/MSI/BAT файл или укажите относительный путь (напр. ../Programs/Shared/Utilities/MemReduct/Portable/memreduct.exe)";
            PreviewIcon = null;
            return;
        }

        string? resolved = _paths.TryResolvePath(probe);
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
        IsExternalDriveWarning = !IsSystemType && !sameDrive;

        bool exists = false;
        try { exists = File.Exists(resolved); }
        catch { exists = false; }

        FileExists = exists;
        if (exists)
        {
            string size = string.Empty;
            try { size = $" • {ByteSizeFormatter.Format(new FileInfo(resolved).Length)}"; }
            catch { /* ignore */ }

            FileStatusText = IsSystemType
                ? $"Системный файл найден{size}"
                : sameDrive
                    ? $"Файл найден (портативный путь USB){size}"
                    : $"Файл найден на другом диске{size}";

            if (Path.GetExtension(resolved).Equals(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var cts = new CancellationTokenSource();
                _iconCts = cts;
                _ = LoadPreviewIconAsync(resolved, cts.Token);
            }
            else
            {
                PreviewIcon = null;
            }
        }
        else if (Directory.Exists(resolved))
        {
            FileStatusText = "Папка найдена — укажите главный EXE или поместите файлы в Installer/Portable/Package";
            PreviewIcon = null;
        }
        else
        {
            FileStatusText = "Файл пока не найден — запись можно сохранить как шаблон в apps.json";
            PreviewIcon = null;
        }
    }

    private async Task LoadPreviewIconAsync(string resolvedPath, CancellationToken token)
    {
        ImageSource? icon = await _iconExtractor.ExtractIconAsync(resolvedPath, 48, token).ConfigureAwait(false);
        if (token.IsCancellationRequested) return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return;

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

        if (!IncludeInBasic && !IncludeInAdvanced && ParseExtraProfiles().Count == 0)
        {
            ValidationError = "Выберите хотя бы один профиль (Basic/Advanced или пользовательский тег).";
            return;
        }

        if (!IsSystemType && string.IsNullOrWhiteSpace(PathText) && string.IsNullOrWhiteSpace(MainExecutableText))
        {
            ValidationError = "Укажите путь к папке или исполняемому файлу программы.";
            return;
        }

        string cleanHash = Sha256.Trim().Replace(" ", string.Empty);
        if (!string.IsNullOrEmpty(cleanHash) && cleanHash.Length != 64)
        {
            ValidationError = "SHA-256 должен содержать ровно 64 шестнадцатеричных символа (или оставьте поле пустым).";
            return;
        }

        if (SupportsSilentInstall && string.IsNullOrWhiteSpace(SilentArguments))
        {
            ValidationError = "Для тихой установки укажите проверенные официальные аргументы (или отключите флаг).";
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
