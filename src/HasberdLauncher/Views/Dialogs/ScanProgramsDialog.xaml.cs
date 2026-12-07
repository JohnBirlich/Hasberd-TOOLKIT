using System.Windows;
using System.Windows.Input;
using HasberdLauncher.Native;
using HasberdLauncher.ViewModels;

namespace HasberdLauncher.Views.Dialogs;

public partial class ScanProgramsDialog : Window
{
    private readonly ScanProgramsViewModel _viewModel;

    public ScanProgramsDialog(ScanProgramsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.CloseRequested += OnCloseRequested;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= OnCloseRequested;
        base.OnClosed(e);
    }

    private void OnCloseRequested(bool accepted)
    {
        DialogResult = accepted;
        Close();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }
}
