using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HasberdLauncher.Native;

namespace HasberdLauncher.Views.Dialogs;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(
        string title,
        string message,
        string? detail,
        string confirmText,
        string cancelText,
        bool isDanger)
    {
        InitializeComponent();

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmText;
        CancelButton.Content = cancelText;

        if (!string.IsNullOrWhiteSpace(detail))
        {
            DetailText.Text = detail;
            DetailBox.Visibility = Visibility.Visible;
        }

        if (isDanger)
        {
            TopAccentBar.Fill = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            IconBadge.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xEF, 0x44, 0x44));
            BadgeIconPath.Fill = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71));
            ConfirmButton.Style = (Style)FindResource("DangerButtonStyle");
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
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
        }
    }
}
