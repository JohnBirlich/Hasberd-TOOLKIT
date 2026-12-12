using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LumaToolKit.ViewModels;

namespace LumaToolKit.Views.Pages;

public partial class CatalogPage : UserControl
{
    public CatalogPage()
    {
        InitializeComponent();
    }

    private void OnCardDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 &&
            sender is FrameworkElement { DataContext: AppCardViewModel card } &&
            DataContext is MainViewModel vm &&
            vm.LaunchAppCommand.CanExecute(card))
        {
            vm.LaunchAppCommand.Execute(card);
            e.Handled = true;
        }
    }
}
