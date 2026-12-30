using System.Text.Json;
using Clypher.Models;

namespace Clypher.Tests.Models;

public class WindowBoundsTests
{
    private static readonly JsonSerializerOptions CaseInsensitiveOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    [Fact]
    public void AppSettings_WindowBounds_RoundTripThroughJson()
    {
        var settings = new AppSettings { EditHtmlWindowBounds = new WindowBounds(10, 20, 640, 480) };

        var roundTripped = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings), CaseInsensitiveOptions);

        Assert.NotNull(roundTripped);
        Assert.Equal(new WindowBounds(10, 20, 640, 480), roundTripped.EditHtmlWindowBounds);
        Assert.Null(roundTripped.EditTextWindowBounds);
        Assert.Null(roundTripped.ImagePreviewWindowBounds);
    }
}
