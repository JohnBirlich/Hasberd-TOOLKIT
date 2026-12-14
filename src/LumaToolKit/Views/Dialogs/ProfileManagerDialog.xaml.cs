using System.Windows;
using System.Windows.Input;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Dialogs;

public partial class ProfileManagerDialog : Window
{
    public ProfileManagerDialog(ProfileManagerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private ProfileManagerViewModel Vm => (ProfileManagerViewModel)DataContext;

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (!Vm.TryBuildResult(out _, out string error))
        {
            MessageBox.Show(error, "Профили", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
            e.Handled = true;
        }
    }
}
