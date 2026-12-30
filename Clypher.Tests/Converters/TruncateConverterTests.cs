using System.Globalization;
using Clypher.Views;

namespace Clypher.Tests.Converters;

public class TruncateConverterTests
{
    private readonly TruncateConverter _sut = new();

    [Fact]
    public void TruncateConverter_WithInternalCarriageReturnLineFeed_ShouldFlattenToSingleSpace()
    {
        var result = _sut.Convert("première\r\ndeuxième", typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("première deuxième", result);
    }

    [Fact]
    public void TruncateConverter_WithTabsAndConsecutiveSpaces_ShouldFlattenToSingleSpaces()
    {
        var result = _sut.Convert("un\t\ndeux    trois", typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("un deux trois", result);
    }

    [Fact]
    public void TruncateConverter_WithLeadingAndTrailingWhitespace_ShouldTrim()
    {
        var result = _sut.Convert("  bonjour\n", typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("bonjour", result);
    }

    [Fact]
    public void TruncateConverter_WithLongMultilineText_ShouldCutTheFlattenedText()
    {
        // Régression : la coupe porte sur le texte aplati, pas sur le
        // texte brut (où les retours à la ligne consommeraient la troncature).
        var raw = string.Join("\r\n", Enumerable.Repeat(new string('a', 10), 9));
        var flattened = string.Join(" ", Enumerable.Repeat(new string('a', 10), 9));
        var expected = flattened[..80] + "...";

        var result = _sut.Convert(raw, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void TruncateConverter_WithNull_ShouldReturnEmpty()
    {
        var result = _sut.Convert(null, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void TruncateConverter_WithShortTextWithoutSuperfluousWhitespace_ShouldReturnItUnchanged()
    {
        var result = _sut.Convert("bonjour", typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("bonjour", result);
    }
}
