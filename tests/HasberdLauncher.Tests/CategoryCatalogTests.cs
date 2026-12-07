using HasberdLauncher.Core.Utilities;
using Xunit;

namespace HasberdLauncher.Tests;

public sealed class CategoryCatalogTests
{
    [Fact]
    public void ContainsAllNineSidebarCategoriesAndEightAssignableCategories()
    {
        Assert.Equal(9, CategoryCatalog.AllSidebarCategories.Count);
        Assert.Equal(8, CategoryCatalog.AssignableCategories.Count);
        Assert.Equal("Все программы", CategoryCatalog.AllSidebarCategories[0].DisplayName);
    }

    [Theory]
    [InlineData("Archives", "Archives")]
    [InlineData("archives", "Archives")]
    [InlineData("Архиваторы", "Archives")]
    [InlineData("archivers", "Archives")]
    [InlineData("All", "Other")]
    [InlineData("", "Other")]
    [InlineData("SomeUnknownValue", "Other")]
    public void NormalizeAssignableKey_MapsExpectedCanonicalKey(string input, string expected)
    {
        Assert.Equal(expected, CategoryCatalog.NormalizeAssignableKey(input));
    }

    [Theory]
    [InlineData("../Programs/Browsers/Firefox/firefox.exe", "Browsers")]
    [InlineData("../Programs/Diagnostics/CPU-Z/cpuz_x64.exe", "Diagnostics")]
    [InlineData("../Programs/Network/PuTTY/putty.exe", "Network")]
    [InlineData("../Programs/CustomFolder/tool.exe", "Other")]
    public void DetectFromPath_InfersCategoryFromProgramsSubfolder(string path, string expected)
    {
        Assert.Equal(expected, CategoryCatalog.DetectFromPath(path));
    }
}
