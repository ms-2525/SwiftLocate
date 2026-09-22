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
}
