using System.Globalization;
using Clypher.Converters;

namespace Clypher.Tests.Converters;

public class IndexToShortcutDigitConverterTests
{
    private readonly IndexToShortcutDigitConverter _sut = new();

    [Theory]
    [InlineData(0, "1")]
    [InlineData(8, "9")]
    [InlineData(9, "0")]
    public void IndexToShortcutDigitConverter_WithShortcutIndex_ShouldReturnItsDigit(int index, string expected)
    {
        var result = _sut.Convert(index, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(-1)]
    public void IndexToShortcutDigitConverter_WithOutOfRangeIndex_ShouldReturnEmpty(int index)
    {
        var result = _sut.Convert(index, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void IndexToShortcutDigitConverter_WithNonIntValue_ShouldReturnEmpty()
    {
        var result = _sut.Convert("3", typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(string.Empty, result);
    }
}
