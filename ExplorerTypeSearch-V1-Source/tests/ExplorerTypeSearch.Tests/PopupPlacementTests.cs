using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The popup stays inside the Explorer window and the monitor work area,
/// 1px in from the bottom and right of that box. A smaller window shrinks
/// it; a larger window does not stretch it. Mixed-DPI placement stays in
/// physical pixels (dotnet/wpf#4127).
/// </summary>
public sealed class PopupPlacementTests
{
    private const double PopupW = 640;
    private const double PopupH = 450;

    private static void AssertInsideBox(
        (double Left, double Top, double Width, double Height) pos,
        double boxLeft, double boxTop, double boxRight, double boxBottom)
    {
        Assert.True(pos.Width > 0, $"width={pos.Width}");
        Assert.True(pos.Height > 0, $"height={pos.Height}");
        Assert.True(pos.Left >= boxLeft, $"left={pos.Left} < {boxLeft}");
        Assert.True(pos.Top >= boxTop, $"top={pos.Top} < {boxTop}");
        Assert.True(pos.Left + pos.Width <= boxRight + 0.001, $"right={pos.Left + pos.Width} > {boxRight}");
        Assert.True(pos.Top + pos.Height <= boxBottom + 0.001, $"bottom={pos.Top + pos.Height} > {boxBottom}");
    }

    [Fact]
    public void EdgeInset_IsOnePixel()
    {
        Assert.Equal(1, PopupPlacement.EdgeInset);
    }

    [Fact]
    public void LargeExplorer_KeepsFullSize_OnePixelInsideBottomRight()
    {
        // Explorer fills the screen. The panel keeps 640x450 and sits 1px
        // in from the bottom and right edges.
        var pos = PopupPlacement.Compute(0, 0, 1536, 864, PopupW, PopupH, 0, 0, 1536, 864);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(1536 - 1 - PopupW, pos.Left);
        Assert.Equal(864 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 0, 0, 1536, 864);
    }

    [Fact]
    public void ExplorerInsideScreen_AnchorsToTheWindow_NotTheScreenEdge()
    {
        // Not maximized: the screen continues past Explorer. The panel's
        // right and bottom stay 1px inside Explorer, not out on the desktop.
        var pos = PopupPlacement.Compute(400, 200, 1400, 900, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(1400 - 1 - PopupW, pos.Left);
        Assert.Equal(900 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 400, 200, 1400, 900);
    }

    [Fact]
    public void NarrowExplorer_ShrinksWidth_AndStaysInside()
    {
        var pos = PopupPlacement.Compute(100, 50, 600, 850, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(499, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(100, pos.Left);
        Assert.Equal(850 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 100, 50, 600, 850);
    }

    [Fact]
    public void ShortExplorer_ShrinksHeight_AndStaysInside()
    {
        var pos = PopupPlacement.Compute(100, 50, 1200, 350, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(299, pos.Height);
        Assert.Equal(1200 - 1 - PopupW, pos.Left);
        Assert.Equal(50, pos.Top);
        AssertInsideBox(pos, 100, 50, 1200, 350);
    }

    [Fact]
    public void ExplorerSmallerOnBothAxes_ShrinksBoth_DoesNotStretchALargeWindow()
    {
        var shrunk = PopupPlacement.Compute(10, 20, 200, 180, PopupW, PopupH, 0, 0, 1920, 1080);
        Assert.Equal(189, shrunk.Width);
        Assert.Equal(159, shrunk.Height);
        Assert.Equal(10, shrunk.Left);
        Assert.Equal(20, shrunk.Top);
        AssertInsideBox(shrunk, 10, 20, 200, 180);

        var large = PopupPlacement.Compute(0, 0, 2000, 1500, PopupW, PopupH, 0, 0, 1920, 1080);
        Assert.Equal(PopupW, large.Width);
        Assert.Equal(PopupH, large.Height);
        AssertInsideBox(large, 0, 0, 1920, 1080);
    }

    [Fact]
    public void ExplorerPastTheScreen_UsesTheVisibleOverlap()
    {
        // Maximized windows report a rect slightly past the work area.
        var pos = PopupPlacement.Compute(1536, -8, 5000, 2000, PopupW, PopupH, 1536, 0, 4096, 1440);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(4096 - 1 - PopupW, pos.Left);
        Assert.Equal(1440 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 1536, 0, 4096, 1440);
    }

    [Fact]
    public void ExplorerPartlyOffTheLeft_StaysInTheVisiblePart()
    {
        var pos = PopupPlacement.Compute(-100, 100, 300, 900, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(299, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(0, pos.Left);
        Assert.Equal(900 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 0, 100, 300, 900);
    }

    [Fact]
    public void ExplorerFullyOffThisMonitor_FallsBackOntoTheWorkArea()
    {
        var pos = PopupPlacement.Compute(-800, -800, -100, -100, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(1920 - 1 - PopupW, pos.Left);
        Assert.Equal(1080 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 0, 0, 1920, 1080);
    }

    [Fact]
    public void NegativeOriginMonitor_StaysOnThatMonitor()
    {
        var pos = PopupPlacement.Compute(-1536, 0, 0, 864, PopupW, PopupH, -1536, 0, 0, 864);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(0 - 1 - PopupW, pos.Left);
        Assert.Equal(864 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, -1536, 0, 0, 864);
    }

    [Theory]
    [InlineData(3, 1, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(1, 1, 1)]
    public void TinyBox_StaysInside_AndDropsTheInsetWhenItCannotFit(double room, double inset, double expected)
    {
        var pos = PopupPlacement.Compute(
            10, 20, 10 + room, 20 + room, PopupW, PopupH, 0, 0, 4000, 4000, inset);

        Assert.Equal(expected, pos.Width);
        Assert.Equal(expected, pos.Height);
        Assert.Equal(10, pos.Left);
        Assert.Equal(20, pos.Top);
        AssertInsideBox(pos, 10, 20, 10 + room, 20 + room);
        if (room >= inset + 1)
        {
            Assert.Equal(10 + room - inset, pos.Left + pos.Width);
            Assert.Equal(20 + room - inset, pos.Top + pos.Height);
        }
    }

    [Fact]
    public void InvertedExplorerRect_IsTreatedAsTheSameWindow()
    {
        var pos = PopupPlacement.Compute(600, 850, 100, 50, PopupW, PopupH, 0, 0, 1920, 1080);
        var forward = PopupPlacement.Compute(100, 50, 600, 850, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(forward, pos);
    }

    [Fact]
    public void NonFinitePopupSize_FillsTheInsetBox()
    {
        var pos = PopupPlacement.Compute(0, 0, 800, 600, -5, double.NaN, 0, 0, 1920, 1080);

        Assert.Equal(799, pos.Width);
        Assert.Equal(599, pos.Height);
        Assert.Equal(0, pos.Left);
        Assert.Equal(0, pos.Top);
        AssertInsideBox(pos, 0, 0, 800, 600);
    }

    [Fact]
    public void NonFiniteExplorer_UsesTheWorkArea()
    {
        var pos = PopupPlacement.Compute(double.NaN, 0, 10, 10, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(1920 - 1 - PopupW, pos.Left);
        Assert.Equal(1080 - 1 - PopupH, pos.Top);
    }

    [Fact]
    public void NonFiniteEverything_ReturnsAOnePixelBox()
    {
        var pos = PopupPlacement.Compute(
            double.NaN, double.NaN, double.NaN, double.NaN,
            PopupW, PopupH,
            double.PositiveInfinity, 0, 10, 10);

        Assert.Equal((0d, 0d, 1d, 1d), pos);
    }

    [Theory]
    [InlineData(0, 900, 750)]
    [InlineData(10, 890, 740)]
    [InlineData(-4, 900, 750)]
    [InlineData(double.NaN, 900, 750)]
    public void Inset_PullsInFromBottomAndRight_OrIsIgnoredWhenNotPositive(double inset, double left, double top)
    {
        var pos = PopupPlacement.Compute(0, 0, 1000, 800, 100, 50, 0, 0, 1000, 800, inset);

        Assert.Equal(100, pos.Width);
        Assert.Equal(50, pos.Height);
        Assert.Equal(left, pos.Left);
        Assert.Equal(top, pos.Top);
    }

    [Fact]
    public void MixedDpiSecondaryMonitor_StaysOnThatMonitor()
    {
        var pos = PopupPlacement.Compute(1536, 0, 4016, 1400, PopupW, PopupH, 1536, 0, 4096, 1440);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(4016 - 1 - PopupW, pos.Left);
        Assert.Equal(1400 - 1 - PopupH, pos.Top);
        AssertInsideBox(pos, 1536, 0, 4016, 1400);
    }

    [Fact]
    public void PhysicalPlacement_Laptop150_UpperMonitor175_StaysOnLaptop()
    {
        // Laptop 1920x1200 @150% (work 0,0-1920,1128). Explorer's window rect
        // overshoots that work area (DWM). The popup is scaled to 150% and
        // must stay inside the visible overlap, 1px in from the bottom-right.
        var pos = PopupPlacement.ComputePhysical(
            -8, -8, 1931, 1139, PopupW, PopupH, 0, 0, 1920, 1128, 1.5);

        Assert.Equal(960d, pos.Width);
        Assert.Equal(675d, pos.Height);
        Assert.Equal(1920 - 1 - 960d, pos.Left);
        Assert.Equal(1128 - 1 - 675d, pos.Top);
        AssertInsideBox(pos, 0, 0, 1920, 1128);
    }

    [Fact]
    public void PhysicalPlacement_UpperMonitor175_NegativeOrigin_StaysOnMonitor()
    {
        var pos = PopupPlacement.ComputePhysical(
            -304, -1440, 2256, -84, PopupW, PopupH, -304, -1440, 2256, -84, 1.75);

        Assert.Equal(1120d, pos.Width);
        Assert.Equal(788d, pos.Height);
        Assert.Equal(2256 - 1 - 1120d, pos.Left);
        Assert.Equal(-84 - 1 - 788d, pos.Top);
        AssertInsideBox(pos, -304, -1440, 2256, -84);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void PhysicalPlacement_NonPositiveScale_FallsBackToFullSize(double scale)
    {
        var pos = PopupPlacement.ComputePhysical(
            0, 0, 1931, 1139, PopupW, PopupH, 0, 0, 1920, 1128, scale);

        Assert.Equal(640d, pos.Width);
        Assert.Equal(450d, pos.Height);
        Assert.Equal(1920 - 1 - 640d, pos.Left);
        Assert.Equal(1128 - 1 - 450d, pos.Top);
        AssertInsideBox(pos, 0, 0, 1920, 1128);
    }

    [Fact]
    public void PhysicalPlacement_RoundsHalfToEven_AndInsetStaysOnePixel()
    {
        var pos = PopupPlacement.ComputePhysical(
            0, 0, 2000, 2000, 641, 450, 0, 0, 2000, 2000, 0.5);

        Assert.Equal(320d, pos.Width); // 320.5 rounds half to even
        Assert.Equal(225d, pos.Height);
        Assert.Equal(2000 - 1 - 320d, pos.Left);
    }

    [Fact]
    public void PhysicalPlacement_ShortExplorer_ShrinksTheScaledHeight()
    {
        // 150% popup is 675px tall. A 400px-tall Explorer must shrink it
        // and keep the bottom 1px inside the window.
        var pos = PopupPlacement.ComputePhysical(
            100, 100, 1600, 500, PopupW, PopupH, 0, 0, 1920, 1080, 1.5);

        Assert.Equal(960d, pos.Width);
        Assert.Equal(399d, pos.Height);
        Assert.Equal(1600 - 1 - 960d, pos.Left);
        Assert.Equal(100, pos.Top);
        AssertInsideBox(pos, 100, 100, 1600, 500);
    }

    [Fact]
    public void TaskbarCorner_RestsFlushOnTheWorkArea()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, 0, 0, 1920, 1080, 1);

        Assert.Equal(PopupW, pos.Width);
        Assert.Equal(PopupH, pos.Height);
        Assert.Equal(1920d, pos.Left + pos.Width);
        Assert.Equal(1080d, pos.Top + pos.Height);
        AssertInsideBox(pos, 0, 0, 1920, 1080);
    }

    [Fact]
    public void TaskbarCorner_DoesNotShrinkToAPickerSizedWindow()
    {
        var corner = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, 0, 0, 1920, 1080, 1);
        var fitted = PopupPlacement.Compute(10, 20, 200, 180, PopupW, PopupH, 0, 0, 1920, 1080);

        Assert.Equal(PopupW, corner.Width);
        Assert.Equal(PopupH, corner.Height);
        Assert.True(fitted.Width < corner.Width);
        Assert.True(fitted.Height < corner.Height);
    }

    [Fact]
    public void TaskbarCorner_Scale150_UsesRoundedPhysicalSize()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, 0, 0, 1920, 1128, 1.5);

        Assert.Equal(960d, pos.Width);
        Assert.Equal(675d, pos.Height);
        Assert.Equal(1920d, pos.Left + pos.Width);
        Assert.Equal(1128d, pos.Top + pos.Height);
    }

    [Fact]
    public void TaskbarCorner_RoundsHalfToEven_AndStaysFlush()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(641, 451, 0, 0, 2000, 2000, 0.5);

        Assert.Equal(320d, pos.Width); // 320.5 rounds half to even
        Assert.Equal(226d, pos.Height); // 225.5 rounds half to even
        Assert.Equal(2000d, pos.Left + pos.Width);
        Assert.Equal(2000d, pos.Top + pos.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void TaskbarCorner_NonPositiveScale_FallsBackToFullSize(double scale)
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, 0, 0, 1920, 1128, scale);

        Assert.Equal(640d, pos.Width);
        Assert.Equal(450d, pos.Height);
        Assert.Equal(1920d, pos.Left + pos.Width);
        Assert.Equal(1128d, pos.Top + pos.Height);
    }

    [Fact]
    public void TaskbarCorner_HugeScale_FillsTheWorkArea()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, 10, 20, 1930, 1100, double.MaxValue);

        Assert.Equal(10d, pos.Left);
        Assert.Equal(20d, pos.Top);
        Assert.Equal(1920d, pos.Width);
        Assert.Equal(1080d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_WiderThanTheScreen_ShrinksWidthOnly()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(3000, 100, 0, 0, 1920, 1080, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(980d, pos.Top);
        Assert.Equal(1920d, pos.Width);
        Assert.Equal(100d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_TallerThanTheScreen_ShrinksHeightOnly()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(100, 4000, 0, 0, 1920, 1080, 1);

        Assert.Equal(1820d, pos.Left);
        Assert.Equal(0d, pos.Top);
        Assert.Equal(100d, pos.Width);
        Assert.Equal(1080d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_ExactWorkArea_StaysFullSize()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(1920, 1080, 0, 0, 1920, 1080, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(0d, pos.Top);
        Assert.Equal(1920d, pos.Width);
        Assert.Equal(1080d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_OnePixelPastTheWorkArea_ShrinksThatPixel()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(1921, 1081, 0, 0, 1920, 1080, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(0d, pos.Top);
        Assert.Equal(1920d, pos.Width);
        Assert.Equal(1080d, pos.Height);
    }

    [Theory]
    [InlineData(0, 450)]
    [InlineData(-5, 450)]
    [InlineData(double.NaN, 450)]
    [InlineData(640, 0)]
    [InlineData(640, double.NaN)]
    public void TaskbarCorner_NonPositiveSide_IsOnePixel(double width, double height)
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(width, height, 0, 0, 1920, 1080, 1);

        Assert.Equal(width > 0 && double.IsFinite(width) ? width : 1d, pos.Width);
        Assert.Equal(height > 0 && double.IsFinite(height) ? height : 1d, pos.Height);
        Assert.Equal(1920d, pos.Left + pos.Width);
        Assert.Equal(1080d, pos.Top + pos.Height);
    }

    [Theory]
    [InlineData(double.NaN, 0, 1920, 1080)]
    [InlineData(0, double.PositiveInfinity, 1920, 1080)]
    [InlineData(0, 0, double.NegativeInfinity, 1080)]
    public void TaskbarCorner_NonFiniteWorkArea_IsAOnePixelBox(
        double left, double top, double right, double bottom)
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, left, top, right, bottom, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(0d, pos.Top);
        Assert.Equal(1d, pos.Width);
        Assert.Equal(1d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_InvertedWorkArea_UsesTheOrderedCorner()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(100, 50, 1920, 1080, 0, 0, 1);

        Assert.Equal(1820d, pos.Left);
        Assert.Equal(1030d, pos.Top);
        Assert.Equal(100d, pos.Width);
        Assert.Equal(50d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_ZeroAreaWorkArea_ExpandsToOnePixel()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(100, 50, 10, 20, 10, 20, 1);

        Assert.Equal(10d, pos.Left);
        Assert.Equal(20d, pos.Top);
        Assert.Equal(1d, pos.Width);
        Assert.Equal(1d, pos.Height);
    }

    [Fact]
    public void TaskbarCorner_NegativeMonitorOrigin_StaysOnThatMonitor()
    {
        var pos = PopupPlacement.ComputeTaskbarCorner(PopupW, PopupH, -304, -1440, 2256, -84, 1.75);

        Assert.Equal(1120d, pos.Width);
        Assert.Equal(788d, pos.Height);
        Assert.Equal(2256d, pos.Left + pos.Width);
        Assert.Equal(-84d, pos.Top + pos.Height);
        AssertInsideBox(pos, -304, -1440, 2256, -84);
    }

    [Fact]
    public void FitDip_RoomForTheFullSize_KeepsTheConfiguredDip()
    {
        // 640 DIP at 150% is 960 physical; a rect that big keeps 640.
        Assert.Equal(640d, PopupPlacement.FitDip(640, 1.5, 960));
        Assert.Equal(640d, PopupPlacement.FitDip(640, 1.5, 1200));
    }

    [Fact]
    public void FitDip_ClampedRect_ConvertsThePhysicalSideBackThroughTheScale()
    {
        // 640 DIP at 150% shrunk to 300 physical reflows as 200 DIP.
        Assert.Equal(200d, PopupPlacement.FitDip(640, 1.5, 300));
        // At 100% the physical side IS the DIP side.
        Assert.Equal(300d, PopupPlacement.FitDip(448, 1.0, 300));
    }

    [Fact]
    public void FitDip_HalfPixelBoundary_AtFullKeepsConfigured_BelowConverts()
    {
        // 959.5 + 0.5 >= 960: the half-pixel tolerance keeps the DIP size.
        Assert.Equal(640d, PopupPlacement.FitDip(640, 1.5, 959.5));
        // One physical pixel lower is a genuine clamp: 959 / 1.5 DIP.
        Assert.Equal(959d / 1.5, PopupPlacement.FitDip(640, 1.5, 959), 10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void FitDip_NonPositiveOrNonFiniteScale_Uses100Percent(double scale)
    {
        Assert.Equal(300d, PopupPlacement.FitDip(448, scale, 300));
    }

    [Fact]
    public void FitDip_NonFinitePhysical_FlowsThrough_ForTheCallerToFallBack()
    {
        Assert.False(double.IsFinite(PopupPlacement.FitDip(448, 1.5, double.NaN)));
    }

    [Fact]
    public void BesidePanelGapDip_IsFiveDip()
    {
        Assert.Equal(5d, PopupPlacement.BesidePanelGapDip);
    }

    [Fact]
    public void DialogBesidePanel_StartsFiveDipPastThePanel_AndKeepsItsPlace()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 100, 80, 700, 500, 0, 0, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(80d, pos.Top);
        Assert.Equal(700d, pos.Width);
        Assert.Equal(500d, pos.Height);
        AssertInsideBox(pos, 0, 0, 1920, 1080);
    }

    [Fact]
    public void DialogBesidePanel_Scale150_RoundsTheGapHalfToEven()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            672, 10, 40, 800, 600, 0, 0, 1920, 1128, 1.5);

        Assert.Equal(680d, pos.Left); // 5 * 1.5 = 7.5 rounds to even
        Assert.Equal(40d, pos.Top);
        Assert.Equal(800d, pos.Width);
        Assert.Equal(600d, pos.Height);
    }

    [Fact]
    public void DialogBesidePanel_TooWide_ShrinksToTheWorkArea()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 0, 40, 1600, 500, 0, 0, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(40d, pos.Top);
        Assert.Equal(1467d, pos.Width);
        Assert.Equal(500d, pos.Height);
        Assert.Equal(1920d, pos.Left + pos.Width);
    }

    [Fact]
    public void DialogBesidePanel_OnePixelPastTheRight_ShrinksThatPixel()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 0, 40, 1468, 200, 0, 0, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(1467d, pos.Width);
    }

    [Fact]
    public void DialogBesidePanel_ExactRemainingRoom_KeepsFullWidth()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 0, 40, 1467, 200, 0, 0, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(1467d, pos.Width);
    }

    [Fact]
    public void DialogBesidePanel_TooLow_SlidesUpWithoutShrinking()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 20, 800, 700, 500, 0, 0, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(580d, pos.Top);
        Assert.Equal(500d, pos.Height);
        Assert.Equal(1080d, pos.Top + pos.Height);
    }

    [Fact]
    public void DialogBesidePanel_AboveTheWorkArea_SlidesDown()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 20, -40, 700, 500, 0, 30, 1920, 1080, 1);

        Assert.Equal(30d, pos.Top);
        Assert.Equal(500d, pos.Height);
    }

    [Fact]
    public void DialogBesidePanel_TallerThanTheScreen_FillsTheWorkHeight()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 20, 10, 700, 4000, 0, 40, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(40d, pos.Top);
        Assert.Equal(1040d, pos.Height);
    }

    [Fact]
    public void DialogBesidePanel_NoRoomBesideThePanel_LeavesTheDialogAlone()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            1920, 100, 80, 700, 500, 0, 0, 1920, 1080, 1);

        Assert.Equal(100d, pos.Left);
        Assert.Equal(80d, pos.Top);
        Assert.Equal(700d, pos.Width);
        Assert.Equal(500d, pos.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void DialogBesidePanel_MissingGap_SitsFlushOnThePanel(double gapDip)
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 10, 20, 400, 300, 0, 0, 1920, 1080, 1, gapDip);

        Assert.Equal(448d, pos.Left);
        Assert.Equal(20d, pos.Top);
        Assert.Equal(400d, pos.Width);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void DialogBesidePanel_NonPositiveScale_UsesAFiveDipGap(double scale)
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 10, 20, 400, 300, 0, 0, 1920, 1080, scale);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(20d, pos.Top);
    }

    [Theory]
    [InlineData(0, 300)]
    [InlineData(-5, 300)]
    [InlineData(double.NaN, 300)]
    [InlineData(400, 0)]
    [InlineData(400, double.NaN)]
    public void DialogBesidePanel_NonPositiveSide_IsOnePixel(double width, double height)
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 10, 20, width, height, 0, 0, 1920, 1080, 1);

        Assert.Equal(453d, pos.Left);
        Assert.Equal(20d, pos.Top);
        Assert.Equal(width > 0 && double.IsFinite(width) ? width : 1d, pos.Width);
        Assert.Equal(height > 0 && double.IsFinite(height) ? height : 1d, pos.Height);
    }

    [Theory]
    [InlineData(double.NaN, 0, 1920, 1080)]
    [InlineData(0, double.PositiveInfinity, 1920, 1080)]
    [InlineData(0, 0, double.NegativeInfinity, 1080)]
    public void DialogBesidePanel_NonFiniteWorkArea_LeavesTheDialogAlone(
        double left, double top, double right, double bottom)
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            448, 100, 80, 700, 500, left, top, right, bottom, 1);

        Assert.Equal(100d, pos.Left);
        Assert.Equal(80d, pos.Top);
        Assert.Equal(700d, pos.Width);
        Assert.Equal(500d, pos.Height);
    }

    [Fact]
    public void DialogBesidePanel_InvertedWorkArea_UsesTheOrderedBox()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            100, 10, 20, 80, 40, 1920, 1080, 0, 0, 1);

        Assert.Equal(105d, pos.Left);
        Assert.Equal(20d, pos.Top);
        Assert.Equal(80d, pos.Width);
        Assert.Equal(40d, pos.Height);
        AssertInsideBox(pos, 0, 0, 1920, 1080);
    }

    [Fact]
    public void DialogBesidePanel_NegativeMonitor_StaysOnThatMonitor()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            480, -200, -200, 700, 100, -304, -1440, 2256, -84, 1.75);

        Assert.Equal(489d, pos.Left); // 5 * 1.75 = 8.75 rounds to 9
        Assert.Equal(-200d, pos.Top);
        Assert.Equal(700d, pos.Width);
        Assert.Equal(100d, pos.Height);
        AssertInsideBox(pos, -304, -1440, 2256, -84);
    }

    [Fact]
    public void DialogBesidePanel_NonFinitePanelEdge_LeavesTheDialogAlone()
    {
        var pos = PopupPlacement.AlignDialogBesidePanel(
            double.NaN, 100, 80, 700, 500, 0, 0, 1920, 1080, 1);

        Assert.Equal(100d, pos.Left);
        Assert.Equal(80d, pos.Top);
        Assert.Equal(700d, pos.Width);
        Assert.Equal(500d, pos.Height);
    }

    // Every hover tooltip: below and to the RIGHT of the pointer hotspot, never
    // under it (owner report 2026-11-20: WPF's own Mouse placement opened LEFT
    // of the cursor on this machine and overlapped the arrow at 150%).

    [Fact]
    public void NearPointer_SitsBelowRightOfTheHotspot()
    {
        var pos = PopupPlacement.ComputeNearPointer(
            100, 100, 120, 30, 0, 0, 1920, 1080, 1.0);

        Assert.Equal(100 + PopupPlacement.PointerGapXDip, pos.Left);
        Assert.Equal(100 + PopupPlacement.PointerGapYDip, pos.Top);
    }

    [Fact]
    public void NearPointer_GapsScaleWithTheMonitor()
    {
        // 150%: 18/24 DIP become 27/36 physical pixels, so the pointer box
        // (which scales too) is still cleared.
        var pos = PopupPlacement.ComputeNearPointer(
            100, 100, 180, 45, 0, 0, 2880, 1620, 1.5);

        Assert.Equal(127d, pos.Left);
        Assert.Equal(136d, pos.Top);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void NearPointer_NonPositiveOrNonFiniteScale_Uses100Percent(double scale)
    {
        var pos = PopupPlacement.ComputeNearPointer(100, 100, 120, 30, 0, 0, 1920, 1080, scale);

        Assert.Equal(118d, pos.Left);
        Assert.Equal(124d, pos.Top);
    }

    [Fact]
    public void NearPointer_NoRoomOnTheRight_OpensLeftOfThePointer_StillInside()
    {
        var pos = PopupPlacement.ComputeNearPointer(
            1900, 100, 120, 30, 0, 0, 1920, 1080, 1.0);

        Assert.Equal(1900 - 18 - 120, pos.Left);
        Assert.Equal(124d, pos.Top);
    }

    [Fact]
    public void NearPointer_NoRoomBelow_OpensAboveThePointer()
    {
        var pos = PopupPlacement.ComputeNearPointer(
            500, 1070, 120, 30, 0, 0, 1920, 1080, 1.0);

        Assert.Equal(518d, pos.Left);
        Assert.Equal(1070 - 24 - 30, pos.Top);
    }

    [Fact]
    public void NearPointer_TooltipWiderThanTheWorkArea_KeepsItsLeftEdgeVisible()
    {
        // The clamp can never put the tooltip left of the work area.
        var pos = PopupPlacement.ComputeNearPointer(
            50, 50, 400, 30, 0, 0, 100, 1080, 1.0);

        Assert.Equal(0d, pos.Left);
    }

    [Fact]
    public void NearPointer_NonFiniteWorkArea_KeepsThePlainBelowRightSpot()
    {
        var pos = PopupPlacement.ComputeNearPointer(
            1800, 1000, 120, 30, double.NaN, double.NaN, double.NaN, double.NaN, 1.0);

        Assert.Equal(1818d, pos.Left);
        Assert.Equal(1024d, pos.Top);
    }

    [Fact]
    public void NearPointer_InvertedWorkArea_UsesTheOrderedRect()
    {
        var pos = PopupPlacement.ComputeNearPointer(
            1900, 1070, 120, 30, 1920, 1080, 0, 0, 1.0);

        Assert.Equal(1900 - 18 - 120, pos.Left);
        Assert.Equal(1070 - 24 - 30, pos.Top);
    }
}
