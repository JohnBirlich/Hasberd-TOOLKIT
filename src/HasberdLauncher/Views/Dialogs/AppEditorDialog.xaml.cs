using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HasberdLauncher.Native;
using HasberdLauncher.ViewModels;

namespace HasberdLauncher.Views.Dialogs;

public partial class AppEditorDialog : Window
{
    private readonly AppEditorViewModel _viewModel;

    public AppEditorDialog(AppEditorViewModel viewModel)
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
        _viewModel.CancelPendingWork();
        base.OnClosed(e);
    }

    private void OnCloseRequested(bool accepted)
    {
        if (accepted && Keyboard.FocusedElement is TextBox focusedTextBox)
        {
            focusedTextBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        }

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
