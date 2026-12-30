namespace Clypher.UiTests;

[Collection(nameof(ClypherUiCollection))]
public sealed class IsolatedDataBannerTests(ClypherUiFixture fixture)
{
    // Timeout : même rationale que QuickSearchSelectionTests/QuickSearchTabNavigationTests.
    private const int TimeoutMs = 20_000;

    [Fact(Timeout = TimeoutMs)]
    public async Task Window_WithIsolatedDataDir_ShowsBanner()
    {
        await Task.Run(() =>
        {
            // La fixture lance toujours Clypher.exe avec CLYPHER_DATA_DIR positionnée :
            // le bandeau doit donc être visible dans ces tests.
            var banner = fixture.MainWindow.FindFirstDescendant(cf => cf.ByAutomationId("IsolatedDataBanner"))
                ?? throw new InvalidOperationException("IsolatedDataBanner introuvable.");

            Assert.False(banner.IsOffscreen);
        });
    }
}
