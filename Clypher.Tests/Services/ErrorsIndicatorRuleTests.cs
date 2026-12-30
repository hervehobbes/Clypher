using Clypher.Services;

namespace Clypher.Tests.Services;

public class ErrorsIndicatorRuleTests
{
    [Fact]
    public void IsVisible_NullLastSeenAndErrorPresent_ReturnsTrue()
    {
        Assert.True(ErrorsIndicatorRule.IsVisible(new DateTime(2026, 1, 1), errorsLastSeenAt: null));
    }

    [Fact]
    public void IsVisible_TimestampAfterLastSeen_ReturnsTrue()
    {
        var lastSeen = new DateTime(2026, 1, 1);
        var latestError = new DateTime(2026, 1, 2);

        Assert.True(ErrorsIndicatorRule.IsVisible(latestError, lastSeen));
    }

    [Fact]
    public void IsVisible_TimestampAtOrBeforeLastSeen_ReturnsFalse()
    {
        var lastSeen = new DateTime(2026, 1, 2);
        var latestError = new DateTime(2026, 1, 1);

        Assert.False(ErrorsIndicatorRule.IsVisible(latestError, lastSeen));
    }

    [Fact]
    public void IsVisible_NoError_ReturnsFalse()
    {
        Assert.False(ErrorsIndicatorRule.IsVisible(latestErrorTimestamp: null, errorsLastSeenAt: null));
    }
}
