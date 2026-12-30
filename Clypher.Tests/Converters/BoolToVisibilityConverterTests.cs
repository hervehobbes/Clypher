using System.Windows;
using Clypher.Converters;

namespace Clypher.Tests.Converters;

public class BoolToVisibilityConverterTests
{
    private readonly BoolToVisibilityConverter _sut = new();

    [Fact]
    public void BoolToVisibilityConverter_WithTrue_ShouldReturnVisible()
    {
        var result = _sut.Convert(true, typeof(Visibility), null, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(Visibility.Visible, result);
    }

    [Fact]
    public void BoolToVisibilityConverter_WithFalse_ShouldReturnCollapsed()
    {
        var result = _sut.Convert(false, typeof(Visibility), null, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(Visibility.Collapsed, result);
    }

    [Fact]
    public void BoolToVisibilityConverter_WithTrueAndInvertParameter_ShouldReturnCollapsed()
    {
        var result = _sut.Convert(true, typeof(Visibility), "Invert", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(Visibility.Collapsed, result);
    }
}
