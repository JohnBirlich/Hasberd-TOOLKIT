using System.Windows;
using System.Windows.Input;
using HasberdLauncher.Native;
using HasberdLauncher.ViewModels;

namespace HasberdLauncher.Views.Dialogs;

public partial class LogsDialog : Window
{
    private readonly LogsViewModel _viewModel;

    public LogsDialog(LogsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.CloseRequested += Close;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CloseRequested -= Close;
        base.OnClosed(e);
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
    }
}
