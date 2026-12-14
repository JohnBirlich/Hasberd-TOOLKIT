using System.Xml.Linq;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class ThemeResourceDictionaryTests
{
    private static readonly string RepoRoot = FindRepoRoot();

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
