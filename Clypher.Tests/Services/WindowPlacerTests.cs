using System.Windows;
using Clypher.Services;

namespace Clypher.Tests.Services;

public class WindowPlacerTests
{
    [Fact]
    public void CenteredRect_FitsInContainer_IsCentered()
    {
        var container = new Rect(0, 0, 1920, 1040);

        var rect = WindowPlacer.CenteredRect(container, new Size(900, 700));

        Assert.Equal(510, rect.Left);
        Assert.Equal(170, rect.Top);
    }

    [Fact]
    public void CenteredRect_OffsetContainer_UsesContainerOrigin()
    {
        // Écran secondaire à droite du principal : le centrage doit se faire
        // dans ses coordonnées, pas autour de (0,0).
        var container = new Rect(1920, 0, 1920, 1040);

        var rect = WindowPlacer.CenteredRect(container, new Size(900, 700));

        Assert.Equal(2430, rect.Left);
        Assert.Equal(170, rect.Top);
    }

    [Fact]
    public void CenteredRect_LargerThanContainer_IsPinnedToTopLeft()
    {
        var container = new Rect(0, 0, 1000, 800);

        var rect = WindowPlacer.CenteredRect(container, new Size(1200, 900));

        Assert.Equal(0, rect.Left);
        Assert.Equal(0, rect.Top);
        Assert.Equal(1200, rect.Width);
        Assert.Equal(900, rect.Height);
    }

    [Fact]
    public void CenteredRect_WiderThanContainer_HorizontallyPinned_VerticallyCentered()
    {
        var container = new Rect(0, 0, 600, 800);

        var rect = WindowPlacer.CenteredRect(container, new Size(900, 700));

        Assert.Equal(0, rect.Left);
        Assert.Equal(50, rect.Top);
    }

    [Fact]
    public void RestoredRect_InsideWorkArea_IsUnchanged()
    {
        var rect = WindowPlacer.RestoredRect(new Rect(100, 100, 680, 400), [new Rect(0, 0, 1920, 1040)]);

        Assert.Equal(new Rect(100, 100, 680, 400), rect);
    }

    [Fact]
    public void RestoredRect_OnSecondaryMonitor_StaysThere()
    {
        // Écran secondaire à droite : la fenêtre mémorisée dessus n'est pas
        // ramenée sur le premier écran.
        var areas = new[] { new Rect(0, 0, 1920, 1040), new Rect(1920, 0, 1920, 1040) };

        var rect = WindowPlacer.RestoredRect(new Rect(2200, 300, 680, 400), areas);

        Assert.Equal(new Rect(2200, 300, 680, 400), rect);
    }

    [Fact]
    public void RestoredRect_PartlyOffScreen_IsPulledBackInside()
    {
        var rect = WindowPlacer.RestoredRect(new Rect(1700, 900, 680, 400), [new Rect(0, 0, 1920, 1040)]);

        Assert.Equal(new Rect(1240, 640, 680, 400), rect);
    }

    [Fact]
    public void RestoredRect_StraddlingTwoMonitors_GoesToTheLargerShare()
    {
        var areas = new[] { new Rect(0, 0, 1920, 1040), new Rect(1920, 0, 1920, 1040) };

        var rect = WindowPlacer.RestoredRect(new Rect(1800, 100, 680, 400), areas);

        Assert.Equal(new Rect(1920, 100, 680, 400), rect);
    }

    [Fact]
    public void RestoredRect_NoMonitorShowsIt_ReturnsNull()
    {
        Assert.Null(WindowPlacer.RestoredRect(new Rect(4000, 100, 680, 400), [new Rect(0, 0, 1920, 1040)]));
        Assert.Null(WindowPlacer.RestoredRect(new Rect(4000, 100, 680, 400), []));
    }

    [Fact]
    public void RestoredRect_LargerThanWorkArea_IsShrunkAndPinned()
    {
        var rect = WindowPlacer.RestoredRect(new Rect(-50, -50, 1200, 900), [new Rect(0, 0, 1000, 800)]);

        Assert.Equal(new Rect(0, 0, 1000, 800), rect);
    }

    [Fact]
    public void CarriedOverRect_SameMonitor_IsUnchanged()
    {
        var area = new Rect(0, 0, 1920, 1040);

        var rect = WindowPlacer.CarriedOverRect(new Rect(100, 100, 680, 400), [area], area);

        Assert.Equal(new Rect(100, 100, 680, 400), rect);
    }

    [Fact]
    public void CarriedOverRect_OtherMonitor_KeepsRelativeOffset()
    {
        // Mémorisée sur l'écran secondaire (2200 = 1920 + 280) : le même décalage
        // par rapport au coin de l'écran, rejoué sur l'écran primaire.
        var areas = new[] { new Rect(0, 0, 1920, 1040), new Rect(1920, 0, 1920, 1040) };

        var rect = WindowPlacer.CarriedOverRect(new Rect(2200, 300, 680, 400), areas, new Rect(0, 0, 1920, 1040));

        Assert.Equal(new Rect(280, 300, 680, 400), rect);
    }

    [Fact]
    public void CarriedOverRect_TargetLeftOfPrimary_UsesTargetOrigin()
    {
        var areas = new[] { new Rect(0, 0, 1920, 1040), new Rect(-1920, 0, 1920, 1080) };

        var rect = WindowPlacer.CarriedOverRect(new Rect(100, 100, 500, 350), areas, new Rect(-1920, 0, 1920, 1080));

        Assert.Equal(new Rect(-1820, 100, 500, 350), rect);
    }

    [Fact]
    public void CarriedOverRect_OtherMonitorSmaller_IsPulledBackInside()
    {
        // Décalage relatif (3000-1920, 700-0) qui dépasserait la cible : resserré
        // à ses bords comme RestoredRect.
        var areas = new[] { new Rect(0, 0, 1920, 1040), new Rect(1920, 0, 1920, 1200) };

        var rect = WindowPlacer.CarriedOverRect(new Rect(3000, 700, 680, 400), areas, new Rect(0, 0, 1280, 680));

        Assert.Equal(new Rect(600, 280, 680, 400), rect);
    }

    [Fact]
    public void CarriedOverRect_LargerThanTarget_IsShrunkAndPinned()
    {
        var areas = new[] { new Rect(0, 0, 1920, 1040), new Rect(1920, 0, 1920, 1040) };

        var rect = WindowPlacer.CarriedOverRect(new Rect(1920, 0, 1600, 1000), areas, new Rect(0, 0, 1280, 680));

        Assert.Equal(new Rect(0, 0, 1280, 680), rect);
    }

    [Fact]
    public void CarriedOverRect_NoMonitorShowsIt_IsCenteredOnTarget()
    {
        var rect = WindowPlacer.CarriedOverRect(new Rect(5000, 100, 600, 400), [new Rect(0, 0, 1920, 1040)], new Rect(0, 0, 1920, 1040));

        Assert.Equal(new Rect(660, 320, 600, 400), rect);
    }
}
