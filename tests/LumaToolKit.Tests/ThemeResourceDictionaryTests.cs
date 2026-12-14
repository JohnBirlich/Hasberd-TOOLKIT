using System.Xml.Linq;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ThemeResourceDictionaryTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void CategorySidebarLinks_UseMainNavigationTypographyAndSeparateCounts()
    {
        string windowPath = Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "MainWindow.xaml");
        XDocument window = XDocument.Load(windowPath);
        XElement categories = window.Descendants()
            .Single(element => element.Name.LocalName == "ItemsControl" &&
                               (string?)element.Attribute("ItemsSource") == "{Binding Categories}");
        XElement categoryButton = categories.Descendants()
            .Single(element => element.Name.LocalName == "Button" &&
                               (string?)element.Attribute("Style") == "{StaticResource SidebarUtilityButtonStyle}");
        XElement label = categoryButton.Descendants()
            .Single(element => element.Name.LocalName == "TextBlock" &&
                               (string?)element.Attribute("Text") == "{Binding DisplayName}");
        XDocument controls = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Themes", "Controls.xaml"));
        XElement navStyle = controls.Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                               (string?)element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key") == "SidebarNavRadioStyle");
        string navFontSize = navStyle.Descendants()
            .Single(element => element.Name.LocalName == "Setter" && (string?)element.Attribute("Property") == "FontSize")
            .Attribute("Value")!.Value;

        Assert.Equal(navFontSize, (string?)categoryButton.Attribute("FontSize"));
        Assert.Null(label.Attribute("FontSize"));
        Assert.Contains(categoryButton.Descendants(), element =>
            element.Name.LocalName == "ColumnDefinition" && (string?)element.Attribute("Width") == "Auto");
    }

    [Fact]
    public void ThemeServiceBatchesPaletteReplacementAndHasAcrylicFallback()
    {
        string themeService = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Services", "ThemeService.cs"));
        string backdropHelper = File.ReadAllText(Path.Combine(RepoRoot, "src", "LumaToolKit", "Native", "WindowBackdropHelper.cs"));

        Assert.Contains("dictionaries[existingIndex] = replacement", themeService, StringComparison.Ordinal);
        Assert.Contains("AccentState.EnableAcrylicBlurBehind", backdropHelper, StringComparison.Ordinal);
        Assert.Contains("WithAlpha(p.BgBase, reduceTransparency ? (byte)255 : (byte)0xD8)", themeService, StringComparison.Ordinal);
    }

    [Fact]
    public void ColorsDictionary_DoesNotDeclareDuplicateResourceKeys()
    {
        string path = Path.Combine(RepoRoot, "src", "LumaToolKit", "Themes", "Colors.xaml");
        XDocument document = XDocument.Load(path);
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

        string[] duplicateKeys = document
            .Descendants()
            .Attributes(xaml + "Key")
            .Select(attribute => attribute.Value)
            .GroupBy(key => key, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(duplicateKeys);
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "LumaToolKit.sln")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate LumaToolKit.sln from test base directory.");
    }
}
