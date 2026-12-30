using Clypher.Services;

namespace Clypher.Tests.Services;

public class AppPathsTests
{
    private const string Roaming = @"C:\Users\test\AppData\Roaming";

    [Fact]
    public void AppPaths_ResolveDataDirectory_NullOverride_FallsBackToRoamingClypher()
    {
        Assert.Equal(
            Path.Combine(Roaming, "Clypher"),
            AppPaths.ResolveDataDirectory(null, Roaming));
    }

    [Fact]
    public void AppPaths_ResolveDataDirectory_EmptyOverride_FallsBackToRoamingClypher()
    {
        Assert.Equal(
            Path.Combine(Roaming, "Clypher"),
            AppPaths.ResolveDataDirectory(string.Empty, Roaming));
    }

    [Fact]
    public void AppPaths_ResolveDataDirectory_WhitespaceOnlyOverride_ReturnedAsIs()
    {
        // IsNullOrEmpty (pas IsNullOrWhiteSpace) : sémantique de référence de
        // DbConnectionFactory, en production — une surcharge de blancs est traitée
        // comme un chemin, AppPaths ne doit pas en diverger.
        Assert.Equal("   ", AppPaths.ResolveDataDirectory("   ", Roaming));
    }

    [Fact]
    public void AppPaths_ResolveDataDirectory_NonEmptyOverride_ReturnedUnchanged()
    {
        Assert.Equal(
            @"C:\temp\clypher-test",
            AppPaths.ResolveDataDirectory(@"C:\temp\clypher-test", Roaming));
    }

    [Fact]
    public void AppPaths_ResolveDataDirectory_NonEmptyOverride_DoesNotContainRoamingPath()
    {
        var result = AppPaths.ResolveDataDirectory(@"C:\temp\clypher-test", Roaming);

        Assert.DoesNotContain(Roaming, result, StringComparison.Ordinal);
    }
}
