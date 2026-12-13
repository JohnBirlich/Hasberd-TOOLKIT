using LumaToolKit.Core.Utilities;
using Xunit;

namespace LumaToolKit.Tests;

public sealed class CategoryCatalogTests
{
    [Fact]
    public void ContainsAllSidebarCategoriesAndAssignableCategories()
    {
        Assert.NotEmpty(CategoryCatalog.AllSidebarCategories);
        Assert.Equal("All", CategoryCatalog.AllSidebarCategories[0].Key);
        Assert.Equal("Все программы", CategoryCatalog.AllSidebarCategories[0].DisplayName);

        // All non-"All" sidebar categories are assignable.
        Assert.DoesNotContain(CategoryCatalog.AssignableCategories, c => c.Key == "All");
        Assert.Equal(CategoryCatalog.AllSidebarCategories.Count - 1, CategoryCatalog.AssignableCategories.Count);

        // Core categories remain present after catalog expansion.
        string[] required = ["Browsers", "Network", "Utilities", "Diagnostics", "Development", "Multimedia", "Productivity", "Archives", "Other"];
        foreach (string key in required)
        {
            Assert.Contains(CategoryCatalog.AllSidebarCategories, c => c.Key == key);
            Assert.Contains(CategoryCatalog.AssignableCategories, c => c.Key == key);
        }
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
