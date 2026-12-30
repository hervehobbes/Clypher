using Clypher;

namespace Clypher.Tests;

public class AppTests
{
    [Fact]
    public void ParseDataDirArg_WithFlag_ReturnsValue()
    {
        Assert.Equal("C:\\foo", App.ParseDataDirArg(["--data-dir", "C:\\foo"]));
    }

    [Fact]
    public void ParseDataDirArg_WithoutArgs_ReturnsNull()
    {
        Assert.Null(App.ParseDataDirArg([]));
    }

    [Fact]
    public void ParseDataDirArg_WithOtherArgs_ReturnsNull()
    {
        Assert.Null(App.ParseDataDirArg(["--autre-chose"]));
    }
}
