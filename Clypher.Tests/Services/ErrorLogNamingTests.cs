using Clypher.Services;

namespace Clypher.Tests.Services;

public class ErrorLogNamingTests
{
    private static readonly DateTime Ts = new(2026, 1, 15, 9, 30, 12, 345);

    [Fact]
    public void BuildFileName_IncludesMilliseconds()
    {
        var name = ErrorLogNaming.BuildFileName("thumbnail", Ts, _ => false);

        Assert.Equal("thumbnail-error-20260115-093012-345.log", name);
    }

    [Fact]
    public void BuildFileName_CollisionAtMillisecond_Suffixes2()
    {
        var name = ErrorLogNaming.BuildFileName(
            "thumbnail", Ts, n => n == "thumbnail-error-20260115-093012-345.log");

        Assert.Equal("thumbnail-error-20260115-093012-345-2.log", name);
    }

    [Fact]
    public void BuildFileName_CrashCategory_KeepsHistoricalPrefix()
    {
        var name = ErrorLogNaming.BuildFileName("crash", Ts, _ => false);

        Assert.Equal("crash-20260115-093012-345.log", name);
        Assert.DoesNotContain("-error-", name);
    }

    [Fact]
    public void BuildFileName_CrashCollision_Suffixes2()
    {
        var name = ErrorLogNaming.BuildFileName(
            "crash", Ts, n => n == "crash-20260115-093012-345.log");

        Assert.Equal("crash-20260115-093012-345-2.log", name);
    }

    [Fact]
    public void BuildFileName_RepeatedCollisions_Suffixes3ThenBeyond()
    {
        var taken = new HashSet<string>
        {
            "thumbnail-error-20260115-093012-345.log",
            "thumbnail-error-20260115-093012-345-2.log",
        };

        var name = ErrorLogNaming.BuildFileName("thumbnail", Ts, taken.Contains);

        Assert.Equal("thumbnail-error-20260115-093012-345-3.log", name);
    }
}
