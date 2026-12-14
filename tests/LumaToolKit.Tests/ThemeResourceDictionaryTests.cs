using System.Xml.Linq;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ThemeResourceDictionaryTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void SidebarCategories_UseMainNavigationStyleAndKeepSelectionCommand()
    {
        string windowPath = Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "MainWindow.xaml");
        XDocument window = XDocument.Load(windowPath);
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement categories = window.Descendants()
            .Single(element => element.Name.LocalName == "ItemsControl" &&
                               (string?)element.Attribute("ItemsSource") == "{Binding Categories}");
        XElement categoryRadio = categories.Descendants()
            .Single(element => element.Name.LocalName == "RadioButton");
        XElement label = categoryRadio.Descendants()
            .Single(element => element.Name.LocalName == "TextBlock" &&
                               (string?)element.Attribute("Text") == "{Binding DisplayName}");

        Assert.Equal("{StaticResource SidebarNavRadioStyle}", (string?)categoryRadio.Attribute("Style"));
        Assert.Equal("{Binding IsSelected, Mode=OneWay}", (string?)categoryRadio.Attribute("IsChecked"));
        Assert.Equal("{Binding DataContext.SelectCategoryCommand, RelativeSource={RelativeSource AncestorType=Window}}",
            (string?)categoryRadio.Attribute("Command"));
        Assert.Equal("{Binding}", (string?)categoryRadio.Attribute("CommandParameter"));
        Assert.Null(label.Attribute("FontSize"));
        Assert.DoesNotContain(window.Descendants(), element => element.Name.LocalName == "TextBlock" &&
            (string?)element.Attribute("Text") == "Каталог программ");
        Assert.Contains(categoryRadio.Descendants(), element =>
            element.Name.LocalName == "ColumnDefinition" && (string?)element.Attribute("Width") == "Auto");

        XElement navStyle = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Themes", "Controls.xaml"))
            .Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                               (string?)element.Attribute(xaml + "Key") == "SidebarNavRadioStyle");
        Assert.Contains(navStyle.Descendants(), element => element.Name.LocalName == "Setter" &&
            (string?)element.Attribute("Property") == "Padding" && (string?)element.Attribute("Value") == "10,8");
    }

    [Fact]
    public void CatalogCards_ShowFileVersionAndExposeVerificationWithoutBrowserSidebarEntry()
    {
        XDocument window = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "MainWindow.xaml"));
        Assert.DoesNotContain(window.Descendants(), element => element.Name.LocalName == "TextBlock" &&
            (string?)element.Attribute("Text") == "Браузеры и поиск");

        XDocument catalog = XDocument.Load(Path.Combine(RepoRoot, "src", "LumaToolKit", "Views", "Pages", "CatalogPage.xaml"));
        Assert.True(catalog.Descendants().Count(element => element.Name.LocalName == "TextBlock" &&
            (string?)element.Attribute("Text") == "{Binding VersionInfoText}") >= 2);
        Assert.True(catalog.Descendants().Count(element => element.Name.LocalName == "Button" &&
            (string?)element.Attribute("Command") == "{Binding DataContext.VerifyAppFileCommand, RelativeSource={RelativeSource AncestorType=UserControl}}") >= 2);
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
