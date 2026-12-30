using Clypher.Models;
using Clypher.Services;

namespace Clypher.Tests.Models;

public class ErrorLogEntryTests
{
    [Fact]
    public void TryFromFileName_ValidErrorFile_ParsesCategoryAndTimestamp()
    {
        var ok = ErrorLogEntry.TryFromFileName("clipboard-capture-error-20260115-093012.log", out var entry);

        Assert.True(ok);
        Assert.Equal("clipboard-capture", entry!.Category);
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 12), entry.Timestamp);
    }

    [Fact]
    public void TryFromFileName_CrashFile_UsesCrashCategory()
    {
        var ok = ErrorLogEntry.TryFromFileName("crash-20260115-093012.log", out var entry);

        Assert.True(ok);
        Assert.Equal("crash", entry!.Category);
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 12), entry.Timestamp);
    }

    [Fact]
    public void TryFromFileName_NameBuiltForCrash_RoundTrips()
    {
        var ts = new DateTime(2026, 1, 15, 9, 30, 12, 345);
        var fileName = ErrorLogNaming.BuildFileName("crash", ts, _ => false);

        var ok = ErrorLogEntry.TryFromFileName(fileName, out var entry);

        Assert.True(ok);
        Assert.Equal("crash", entry!.Category);
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 12).AddMilliseconds(345), entry.Timestamp);
    }

    [Fact]
    public void TryFromFileName_CrashWithCollisionSuffix_Parses()
    {
        var ok = ErrorLogEntry.TryFromFileName("crash-20260115-093012-345-2.log", out var entry);

        Assert.True(ok);
        Assert.Equal("crash", entry!.Category);
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 12).AddMilliseconds(345), entry.Timestamp);
    }

    [Fact]
    public void TryFromFileName_DiagnosticFile_Rejected()
    {
        var ok = ErrorLogEntry.TryFromFileName("clipboard-diag.log", out var entry);

        Assert.False(ok);
        Assert.Null(entry);
    }

    [Fact]
    public void TryFromFileName_UnreadableTimestamp_Rejected()
    {
        var ok = ErrorLogEntry.TryFromFileName("script-error-not-a-date.log", out var entry);

        Assert.False(ok);
        Assert.Null(entry);
    }

    [Fact]
    public void TryFromFileName_NewFormatWithMilliseconds_Parses()
    {
        var ok = ErrorLogEntry.TryFromFileName("script-error-20260115-093012-345.log", out var entry);

        Assert.True(ok);
        Assert.Equal("script", entry!.Category);
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 12).AddMilliseconds(345), entry.Timestamp);
    }

    [Fact]
    public void TryFromFileName_SuffixedFormat_Parses()
    {
        var ok = ErrorLogEntry.TryFromFileName("script-error-20260115-093012-345-2.log", out var entry);

        Assert.True(ok);
        Assert.Equal(new DateTime(2026, 1, 15, 9, 30, 12).AddMilliseconds(345), entry!.Timestamp);
    }

    [Fact]
    public void TryFromFileName_TwoDigitMilliseconds_Rejected()
    {
        var ok = ErrorLogEntry.TryFromFileName("script-error-20260115-093012-34.log", out var entry);

        Assert.False(ok);
        Assert.Null(entry);
    }

    [Fact]
    public void TryFromFileName_CategoryContainingHyphen_ParsesCorrectly()
    {
        var ok = ErrorLogEntry.TryFromFileName("usage-counters-error-20260115-093012.log", out var entry);

        Assert.True(ok);
        Assert.Equal("usage-counters", entry!.Category);
    }
}
