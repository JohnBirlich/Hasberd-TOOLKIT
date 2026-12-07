using HasberdLauncher.Core.Utilities;
using Xunit;

namespace HasberdLauncher.Tests;

public sealed class ByteSizeFormatterTests
{
    [Theory]
    [InlineData(0, "0 Б")]
    [InlineData(-100, "0 Б")]
    [InlineData(512, "512 Б")]
    [InlineData(1024, "1 КБ")]
    [InlineData(1024L * 1024 * 5, "5 МБ")]
    [InlineData(1024L * 1024 * 1024 * 16, "16 ГБ")]
    public void Format_ProducesExpectedRussianUnits(long bytes, string expected)
    {
        Assert.Equal(expected, ByteSizeFormatter.Format(bytes));
    }
}
