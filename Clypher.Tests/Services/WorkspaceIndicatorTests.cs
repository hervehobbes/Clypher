using System.Globalization;
using Clypher.Helpers;
using Clypher.Models;
using Clypher.Resources;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class WorkspaceIndicatorTests
{
    [Fact]
    public void For_Default_NoBannerAndProductTooltip()
    {
        var indicator = WorkspaceIndicator.For(
            new Workspace { Id = Workspace.DefaultId }, CultureInfo.GetCultureInfo("fr"));

        Assert.Null(indicator.BannerName);
        Assert.Null(indicator.BannerColor);
        Assert.Equal("Clypher", indicator.TrayToolTip);
    }

    [Fact]
    public void For_Other_BannerNameAndColor()
    {
        var workspace = new Workspace { Id = 2, Name = "Tests", Color = "#D13438" };

        var indicator = WorkspaceIndicator.For(workspace, culture: null);

        Assert.Equal("Tests", indicator.BannerName);
        Assert.Equal("#D13438", indicator.BannerColor);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("fr")]
    public void For_Other_TooltipFormatsResource(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var workspace = new Workspace { Id = 2, Name = "Tests", Color = "#D13438" };

        var indicator = WorkspaceIndicator.For(workspace, culture);

        Assert.Equal(
            string.Format(AppCulture.Formatting, Strings.ResourceManager.GetString("Tray_Tooltip_Workspace", culture)!, "Tests"),
            indicator.TrayToolTip);
    }
}
