using Clypher.Models;
using Clypher.Services;
using Moq;

namespace Clypher.Tests.Services;

public class ClipboardExclusionDetectorTests
{
    private readonly Mock<IClipboardFormatProbe> _probeMock = new();

    private ClipboardExclusionDetector CreateSut() => new(_probeMock.Object);

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_NoFormatPresent_ReturnsNull()
    {
        // Arrange
        _probeMock.Setup(p => p.IsFormatAvailable(It.IsAny<string>())).Returns(false);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithIgnoreFormat_ReturnsIgnoreFormat()
    {
        // Arrange
        _probeMock.Setup(p => p.IsFormatAvailable(ClipboardExclusionDetector.IgnoreFormat)).Returns(true);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Equal(ClipboardExclusionDetector.IgnoreFormat, result);
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithExcludeFormat_ReturnsExcludeFormat()
    {
        // Arrange
        _probeMock.Setup(p => p.IsFormatAvailable(ClipboardExclusionDetector.ExcludeFormat)).Returns(true);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Equal(ClipboardExclusionDetector.ExcludeFormat, result);
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithHistoryFormatDwordZero_ReturnsHistoryFormat()
    {
        // Arrange
        _probeMock.Setup(p => p.IsFormatAvailable(ClipboardExclusionDetector.HistoryFormat)).Returns(true);
        _probeMock.Setup(p => p.GetDwordData(ClipboardExclusionDetector.HistoryFormat)).Returns(0u);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Equal(ClipboardExclusionDetector.HistoryFormat, result);
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithHistoryFormatDwordOne_ReturnsNull()
    {
        // Arrange
        _probeMock.Setup(p => p.IsFormatAvailable(ClipboardExclusionDetector.HistoryFormat)).Returns(true);
        _probeMock.Setup(p => p.GetDwordData(ClipboardExclusionDetector.HistoryFormat)).Returns(1u);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithHistoryFormatDwordUnreadable_ReturnsHistoryFormat()
    {
        // Arrange — fail-closed : valeur illisible => capture refusée
        _probeMock.Setup(p => p.IsFormatAvailable(ClipboardExclusionDetector.HistoryFormat)).Returns(true);
        _probeMock.Setup(p => p.GetDwordData(ClipboardExclusionDetector.HistoryFormat)).Returns((uint?)null);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Equal(ClipboardExclusionDetector.HistoryFormat, result);
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithOptionDisabled_ReturnsNullWithoutProbing()
    {
        // Arrange — option décochée : la sonde ne doit même pas être interrogée
        var settings = new AppSettings { RespectClipboardExclusionFormats = false };
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(settings);

        // Assert
        Assert.Null(result);
        _probeMock.VerifyNoOtherCalls();
    }

    [Fact]
    public void ClipboardExclusionDetector_GetExclusionReason_WithAllFormatsPresent_ReturnsIgnoreFormatFirst()
    {
        // Arrange — ordre de priorité : Clipboard Viewer Ignore l'emporte
        _probeMock.Setup(p => p.IsFormatAvailable(It.IsAny<string>())).Returns(true);
        _probeMock.Setup(p => p.GetDwordData(ClipboardExclusionDetector.HistoryFormat)).Returns(0u);
        var sut = CreateSut();

        // Act
        var result = sut.GetExclusionReason(new AppSettings());

        // Assert
        Assert.Equal(ClipboardExclusionDetector.IgnoreFormat, result);
    }
}
