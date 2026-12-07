using System.IO;
using System.Windows;
using System.Windows.Media;
using HasberdLauncher.Core.Models;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;
using HasberdLauncher.Services;

namespace HasberdLauncher.ViewModels;

/// <summary>
/// ViewModel backing each portable application card (and list row) in the main catalog.
/// </summary>
public sealed class AppCardViewModel : ObservableObject
{
    private bool _isAvailable;
    private bool _isPortablePath;
    private string? _resolvedPath;
    private string _workingDirectory = string.Empty;
    private string _fileSizeText = string.Empty;
    private ImageSource? _icon;
    private CategoryDefinition _categoryDef;

    public AppCardViewModel(AppEntry entry, IPathService paths)
    {
        Entry = entry;
        _categoryDef = CategoryCatalog.GetDefinition(entry.Category);
        RefreshAvailability(paths);
    }

    public AppEntry Entry { get; }

    public string Name => Entry.Name;
    public string Description => Entry.Description;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Entry.Description);
    public string DisplayDescription => HasDescription ? Entry.Description : "Портативное приложение USB";

    public string CategoryKey => _categoryDef.Key;
    public string CategoryDisplayName => _categoryDef.DisplayName;
    public string CategoryAccentHex => _categoryDef.AccentHex;
    public string CategoryBadgeBackgroundHex => _categoryDef.BadgeBackgroundHex;
    public string CategoryIconKey => _categoryDef.IconKey;

    public string RelativePath => Entry.Path;
    public string Arguments => Entry.Arguments;
    public bool HasArguments => !string.IsNullOrWhiteSpace(Entry.Arguments);
    public string ArgumentsTooltip => $"Аргументы запуска: {Entry.Arguments}";

    public bool RunAsAdmin => Entry.RunAsAdmin;

    public string? ResolvedPath
    {
        get => _resolvedPath;
        private set => SetProperty(ref _resolvedPath, value);
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        private set => SetProperty(ref _workingDirectory, value);
    }

    public bool IsAvailable
    {
        get => _isAvailable;
        private set
        {
            if (SetProperty(ref _isAvailable, value))
            {
                OnPropertyChanged(nameof(IsMissing));
                OnPropertyChanged(nameof(LaunchButtonTooltip));
                OnPropertyChanged(nameof(PathTooltip));
            }
        }
    }

    public bool IsMissing => !IsAvailable;

    public bool IsPortablePath
    {
        get => _isPortablePath;
        private set => SetProperty(ref _isPortablePath, value);
    }

    public string FileSizeText
    {
        get => _fileSizeText;
        private set => SetProperty(ref _fileSizeText, value);
    }

    public ImageSource? Icon
    {
        get => _icon;
        private set
        {
            if (SetProperty(ref _icon, value))
            {
                OnPropertyChanged(nameof(HasIcon));
            }
        }
    }

    public bool HasIcon => Icon is not null;

    public string LaunchButtonTooltip
    {
        get
        {
            if (IsMissing)
            {
                return $"Файл не найден: {RelativePath}";
            }

            return RunAsAdmin
                ? $"Запустить «{Name}» от имени администратора"
                : $"Запустить «{Name}» напрямую с накопителя";
        }
    }

    public string PathTooltip =>
        IsAvailable && !string.IsNullOrEmpty(ResolvedPath)
            ? $"Относительный путь: {RelativePath}\nПолный путь: {ResolvedPath}\nРазмер EXE: {FileSizeText}"
            : $"Относительный путь: {RelativePath}\nСтатус: файл отсутствует на накопителе";

    /// <summary>
    /// Updates metadata bindings after editing the underlying AppEntry.
    /// </summary>
    public void ApplyUpdatedEntry(AppEntry updated, IPathService paths)
    {
        Entry.Name = updated.Name;
        Entry.Description = updated.Description;
        Entry.Category = CategoryCatalog.NormalizeAssignableKey(updated.Category);
        Entry.Path = updated.Path;
        Entry.Arguments = updated.Arguments;
        Entry.RunAsAdmin = updated.RunAsAdmin;

        _categoryDef = CategoryCatalog.GetDefinition(Entry.Category);

        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(HasDescription));
        OnPropertyChanged(nameof(DisplayDescription));
        OnPropertyChanged(nameof(CategoryKey));
        OnPropertyChanged(nameof(CategoryDisplayName));
        OnPropertyChanged(nameof(CategoryAccentHex));
        OnPropertyChanged(nameof(CategoryBadgeBackgroundHex));
        OnPropertyChanged(nameof(CategoryIconKey));
        OnPropertyChanged(nameof(RelativePath));
        OnPropertyChanged(nameof(Arguments));
        OnPropertyChanged(nameof(HasArguments));
        OnPropertyChanged(nameof(ArgumentsTooltip));
        OnPropertyChanged(nameof(RunAsAdmin));
        OnPropertyChanged(nameof(LaunchButtonTooltip));

        Icon = null;
        RefreshAvailability(paths);
    }

    /// <summary>
    /// Re-evaluates relative path and EXE existence on the current drive letter.
    /// </summary>
    public void RefreshAvailability(IPathService paths)
    {
        string? resolved = paths.TryResolvePath(Entry.Path);
        ResolvedPath = resolved;
        IsPortablePath = paths.IsOnSameDrive(Entry.Path);

        bool exists = false;
        string sizeText = string.Empty;
        string workDir = string.Empty;

        if (!string.IsNullOrEmpty(resolved))
        {
            workDir = Path.GetDirectoryName(resolved) ?? string.Empty;
            try
            {
                if (File.Exists(resolved))
                {
                    exists = true;
                    sizeText = ByteSizeFormatter.Format(new FileInfo(resolved).Length);
                }
            }
            catch
            {
                exists = false;
            }
        }

        WorkingDirectory = workDir;
        FileSizeText = sizeText;
        IsAvailable = exists;

        if (!exists)
        {
            Icon = null;
        }
    }

    /// <summary>
    /// Extracts the native EXE icon asynchronously without blocking the UI thread.
    /// </summary>
    public async Task LoadIconAsync(IIconExtractorService iconExtractor, CancellationToken cancellationToken)
    {
        if (!IsAvailable || string.IsNullOrEmpty(ResolvedPath))
        {
            Icon = null;
            return;
        }

        ImageSource? extracted = await iconExtractor
            .ExtractIconAsync(ResolvedPath, preferredSize: 48, cancellationToken)
            .ConfigureAwait(false);

        if (cancellationToken.IsCancellationRequested)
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
            if (!cancellationToken.IsCancellationRequested)
            {
                Icon = extracted;
            }
        });
    }
}
