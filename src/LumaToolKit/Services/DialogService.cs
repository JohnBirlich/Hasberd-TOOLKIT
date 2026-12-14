using System.IO;
using System.Windows;
using LumaToolKit.Core.Models;
using LumaToolKit.Core.Services;
using LumaToolKit.ViewModels;
using LumaToolKit.Views.Dialogs;
using Microsoft.Win32;

namespace LumaToolKit.Services;

/// <summary>
/// Concrete WPF implementation opening custom dark-themed dialogs owned by the active window.
/// </summary>
public sealed class DialogService : IDialogService
{
    private readonly IPathService _paths;
    private readonly ILoggerService _logger;
    private readonly IDriveMonitorService _driveMonitor;
    private readonly IProgramLauncherService _launcher;
    private readonly IProgramScannerService _scanner;
    private readonly IIconExtractorService _iconExtractor;
    private readonly IProgramsStructureService _programsStructure;
    private readonly Func<int> _getLogRetentionDays;

    public DialogService(
        IPathService paths,
        ILoggerService logger,
        IDriveMonitorService driveMonitor,
        IProgramLauncherService launcher,
        IProgramScannerService scanner,
        IIconExtractorService iconExtractor,
        IProgramsStructureService programsStructure,
        Func<int> getLogRetentionDays)
    {
        _paths = paths;
        _logger = logger;
        _driveMonitor = driveMonitor;
        _launcher = launcher;
        _scanner = scanner;
        _iconExtractor = iconExtractor;
        _programsStructure = programsStructure;
        _getLogRetentionDays = getLogRetentionDays;
    }

    public string? BrowseExecutableFile(string? initialDirectory)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Выберите исполняемый файл или установщик",
            Filter = "Приложения и установщики (*.exe;*.msi)|*.exe;*.msi|Скрипты (*.bat;*.cmd)|*.bat;*.cmd|Все файлы (*.*)|*.*",
            CheckFileExists = true,
            CheckPathExists = true,
            Multiselect = false,
            DereferenceLinks = true
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        Window? owner = GetOwnerWindow();
        bool? result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return result == true ? dialog.FileName : null;
    }

    public AppEntry? ShowAppEditor(AppEntry? existingEntry, string? defaultCategoryKey = null, string? defaultProfileKey = null)
    {
        var vm = new AppEditorViewModel(
            _paths,
            _iconExtractor,
            BrowseExecutableFile,
            existingEntry,
            defaultCategoryKey,
            defaultProfileKey);

        var dialog = new AppEditorDialog(vm);
        AttachOwner(dialog);
        return dialog.ShowDialog() == true ? vm.BuildResult() : null;
    }

    public SourceEntry? ShowSourceEditor(SourceEntry? existingEntry = null)
    {
        var vm = new SourceEditorViewModel(existingEntry);
        var dialog = new SourceEditorDialog(vm);
        AttachOwner(dialog);
        return dialog.ShowDialog() == true ? vm.BuildResult() : null;
    }

    public bool ShowConfirm(
        string title,
        string message,
        string? detail = null,
        string confirmText = "Подтвердить",
        string cancelText = "Отмена",
        bool isDanger = false)
    {
        // Confirmations disabled by user request.
        return true;
    }

    public void ShowMessage(string title, string message, string? detail = null, DialogTone tone = DialogTone.Info)
    {
        title = LocalizationService.Translate(title);
        message = LocalizationService.Translate(message);
        detail = string.IsNullOrWhiteSpace(detail) ? detail : LocalizationService.Translate(detail);
        var dialog = new MessageDialog(title, message, detail, tone);
        AttachOwner(dialog);
        dialog.ShowDialog();
    }

    public LauncherSettings? ShowSettings(LauncherSettings currentSettings)
    {
        var vm = new SettingsViewModel(currentSettings, _paths, _driveMonitor, _launcher, _programsStructure);
        var dialog = new SettingsDialog(vm);
        AttachOwner(dialog);
        return dialog.ShowDialog() == true ? vm.BuildResult() : null;
    }

    public void ShowLogs()
    {
        var vm = new LogsViewModel(_logger, _paths, _launcher, _getLogRetentionDays());
        var dialog = new LogsDialog(vm);
        AttachOwner(dialog);
        dialog.ShowDialog();
    }

    public void ShowUsbInfo(Action? onFoldersCreated = null)
    {
        var vm = new UsbInfoViewModel(_driveMonitor, _paths, _launcher, onFoldersCreated);
        var dialog = new UsbInfoDialog(vm);
        AttachOwner(dialog);
        dialog.ShowDialog();
    }

    public void ShowAddAppsGuide()
    {
        var dialog = new AddAppsGuideDialog(_launcher, _programsStructure, _paths.ActiveStorageRoot);
        AttachOwner(dialog);
        dialog.ShowDialog();
    }

    public ProfilesConfig? ShowProfileManager(ProfilesConfig currentConfig)
    {
        var vm = new ProfileManagerViewModel(currentConfig);
        var dialog = new ProfileManagerDialog(vm);
        AttachOwner(dialog);
        return dialog.ShowDialog() == true && vm.TryBuildResult(out var result, out _) ? result : null;
    }

    public IReadOnlyList<AppEntry>? ShowScanPrograms(IReadOnlyList<AppEntry> existingEntries)
    {
        var vm = new ScanProgramsViewModel(_scanner, _paths, existingEntries);
        var dialog = new ScanProgramsDialog(vm);
        AttachOwner(dialog);
        return dialog.ShowDialog() == true ? vm.GetSelectedEntries() : null;
    }

    private static Window? GetOwnerWindow()
    {
        var app = Application.Current;
        if (app is null)
        {
            return null;
        }

        foreach (Window win in app.Windows)
        {
            if (win.IsActive && win.IsVisible)
            {
                return win;
            }
        }

        return app.MainWindow is { IsVisible: true } main ? main : null;
    }

    private static void AttachOwner(Window dialog)
    {
        Window? owner = GetOwnerWindow();
        if (owner is not null && !ReferenceEquals(owner, dialog))
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
    }
}
