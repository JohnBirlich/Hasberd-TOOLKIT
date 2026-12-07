using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HasberdLauncher.Native;
using HasberdLauncher.Services;

namespace HasberdLauncher.Views.Dialogs;

public partial class MessageDialog : Window
{
    public MessageDialog(string title, string message, string? detail, DialogTone tone)
    {
        InitializeComponent();

        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;

        if (!string.IsNullOrWhiteSpace(detail))
        {
            DetailTextBox.Text = detail;
            DetailTextBox.Visibility = Visibility.Visible;
        }

        ApplyTone(tone);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowDwmHelper.ApplyModernDarkFrame(this);
    }

    private void ApplyTone(DialogTone tone)
    {
        (Color accent, Color bg, string iconKey) = tone switch
        {
            DialogTone.Error => (Color.FromRgb(0xF8, 0x71, 0x71), Color.FromArgb(0x28, 0xEF, 0x44, 0x44), "IconWarning"),
            DialogTone.Warning => (Color.FromRgb(0xFB, 0xBF, 0x24), Color.FromArgb(0x28, 0xF5, 0x9E, 0x0B), "IconWarning"),
            DialogTone.Success => (Color.FromRgb(0x10, 0xB9, 0x81), Color.FromArgb(0x28, 0x10, 0xB9, 0x81), "IconCheck"),
            _ => (Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromArgb(0x26, 0x06, 0xB6, 0xD4), "IconInfo")
        };

        TopAccentBar.Fill = new SolidColorBrush(accent);
        IconBadge.Background = new SolidColorBrush(bg);
        BadgeIconPath.Fill = new SolidColorBrush(accent);
        if (TryFindResource(iconKey) is Geometry geo)
        {
            BadgeIconPath.Data = geo;
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.Enter)
        {
            DialogResult = true;
            Close();
        }
    }
}
