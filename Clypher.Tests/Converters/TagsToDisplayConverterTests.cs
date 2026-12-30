using System.Globalization;
using Clypher.Converters;
using Clypher.Models;
using Clypher.Resources;

namespace Clypher.Tests.Converters;

public class TagsToDisplayConverterTests
{
    private readonly TagsToDisplayConverter _sut = new();

    [Fact]
    public void TagsToDisplayConverter_WithMultipleTags_ShouldJoinNamesWithComma()
    {
        var tags = new List<Tag> { new() { Name = "front" }, new() { Name = "urgent" } };

        var result = _sut.Convert(tags, typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("front, urgent", result);
    }

    [Fact]
    public void TagsToDisplayConverter_WithEmptyList_ShouldReturnPlaceholder()
    {
        var result = _sut.Convert(new List<Tag>(), typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal(Strings.QuickSearch_Label_NoTag, result);
    }
}
