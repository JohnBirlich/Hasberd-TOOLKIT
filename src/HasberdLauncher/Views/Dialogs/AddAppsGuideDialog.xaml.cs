using System.IO;
using System.Windows;
using System.Windows.Input;
using HasberdLauncher.Core.Services;
using HasberdLauncher.Core.Utilities;
using HasberdLauncher.Native;

namespace HasberdLauncher.Views.Dialogs;

public partial class AddAppsGuideDialog : Window
{
    private readonly IProgramLauncherService _launcher;
    private readonly IProgramsStructureService _structure;
    private readonly string _fullGuideText;
    private readonly IReadOnlyList<ProgramFolderSpec> _allSpecs;

    public AddAppsGuideDialog(
        IProgramLauncherService launcher,
        IProgramsStructureService structure,
        string activeStorageRoot)
    {
        InitializeComponent();
        _launcher = launcher;
        _structure = structure;
        _fullGuideText = UsbHierarchyCatalog.BuildCustomAppsGuideText();
        _allSpecs = UsbHierarchyCatalog.BuiltInProgramFolders;

        ActiveRootText.Text = $"Активное хранилище: {activeStorageRoot}";
        PathsItemsControl.ItemsSource = _allSpecs;
        FullGuideTextBox.Text = _fullGuideText;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    private void OnFilterTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        string q = FilterTextBox.Text?.Trim() ?? string.Empty;
        if (q.Length == 0)
        {
            PathsItemsControl.ItemsSource = _allSpecs;
            return;
        }

        PathsItemsControl.ItemsSource = _allSpecs
            .Where(s =>
                s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.ExampleWindowsPath.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.ProfileFolder.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.CategoryFolder.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                s.StorageSubfolder.Contains(q, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string path } && !string.IsNullOrWhiteSpace(path))
        {
            try
            {
                Clipboard.SetText(path);
                FeedbackText.Text = $"Скопирован путь: {path}";
            }
            catch
            {
                FeedbackText.Text = "Не удалось скопировать в буфер обмена.";
            }
        }
    }

    private void OnCopyAllGuideClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_fullGuideText);
            FeedbackText.Text = "Полная инструкция скопирована в буфер обмена.";
        }
        catch
        {
            FeedbackText.Text = "Не удалось скопировать инструкцию.";
        }
    }

    private void OnOpenTxtGuideClick(object sender, RoutedEventArgs e)
    {
        string? guidePath = _structure.EnsureGuideFile(overwrite: false);
        if (string.IsNullOrWhiteSpace(guidePath) || !File.Exists(guidePath))
        {
            FeedbackText.Text = "Папка Programs ещё не создана — сначала нажмите «Проверить диски / Создать папки».";
            return;
        }

        _launcher.OpenTextFile(guidePath, out string? err);
        FeedbackText.Text = err is null
            ? $"Открыт файл: {guidePath}"
            : $"Не удалось открыть файл: {err}";
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
