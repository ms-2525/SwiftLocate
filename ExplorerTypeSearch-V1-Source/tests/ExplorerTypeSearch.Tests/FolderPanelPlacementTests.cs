using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The folder panel rests on the bottom-LEFT of the picker's monitor work
/// area (mirroring the search list's bottom-right): same DPI rounding, no
/// inset, shrinks only when larger than the work area. One method beside the
/// existing bottom-right one — no second placement function.
/// </summary>
public sealed class FolderPanelPlacementTests
{
    private const double PanelW = 448;
    private const double PanelH = 473;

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
    public void BottomLeft_RestsFlushOnTheWorkArea()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelW, pos.Width);
        Assert.Equal(PanelH, pos.Height);
        Assert.Equal(0d, pos.Left);
        Assert.Equal(1080d, pos.Top + pos.Height);
        AssertInsideBox(pos, 0, 0, 1920, 1080);
    }

    [Fact]
    public void BottomLeft_MirrorsBottomRightSize_ButLeftAnchored()
    {
        var left = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, 0, 0, 1920, 1080, 1);
        var right = PopupPlacement.ComputeTaskbarCorner(PanelW, PanelH, 0, 0, 1920, 1080, 1);

        Assert.Equal(right.Width, left.Width);
        Assert.Equal(right.Height, left.Height);
        Assert.Equal(right.Top, left.Top);
        Assert.Equal(0d, left.Left);
        Assert.Equal(1920d, right.Left + right.Width);
    }

    [Fact]
    public void BottomLeft_Scale150_UsesRoundedPhysicalSize()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, 0, 0, 1920, 1128, 1.5);

        Assert.Equal(672d, pos.Width);
        Assert.Equal(710d, pos.Height); // 473 * 1.5 = 709.5 rounds half to even
        Assert.Equal(0d, pos.Left);
        Assert.Equal(1128d, pos.Top + pos.Height);
    }

    [Fact]
    public void BottomLeft_Scale80_FollowsPopupSizeSlider()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW * 0.8, PanelH * 0.8, 0, 0, 1920, 1080, 1);

        Assert.Equal(358d, pos.Width); // 358.4 rounds down
        Assert.Equal(378d, pos.Height); // 378.4 rounds down
        Assert.Equal(0d, pos.Left);
        Assert.Equal(1080d, pos.Top + pos.Height);
    }

    [Fact]
    public void BottomLeft_WiderThanTheScreen_ShrinksWidthOnly()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(3000, 100, 0, 0, 1920, 1080, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(980d, pos.Top);
        Assert.Equal(1920d, pos.Width);
        Assert.Equal(100d, pos.Height);
    }

    [Fact]
    public void BottomLeft_TallerThanTheScreen_ShrinksHeightOnly()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(100, 4000, 0, 0, 1920, 1080, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(0d, pos.Top);
        Assert.Equal(100d, pos.Width);
        Assert.Equal(1080d, pos.Height);
    }

    [Fact]
    public void BottomLeft_HugeScale_FillsTheWorkArea()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, 10, 20, 1930, 1100, double.MaxValue);

        Assert.Equal(10d, pos.Left);
        Assert.Equal(20d, pos.Top);
        Assert.Equal(1920d, pos.Width);
        Assert.Equal(1080d, pos.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void BottomLeft_NonPositiveScale_FallsBackToFullSize(double scale)
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, 0, 0, 1920, 1128, scale);

        Assert.Equal(PanelW, pos.Width);
        Assert.Equal(PanelH, pos.Height);
        Assert.Equal(0d, pos.Left);
        Assert.Equal(1128d, pos.Top + pos.Height);
    }

    [Theory]
    [InlineData(0, 315)]
    [InlineData(-5, 315)]
    [InlineData(double.NaN, 315)]
    [InlineData(448, 0)]
    [InlineData(448, double.NaN)]
    public void BottomLeft_NonPositiveSide_IsOnePixel(double width, double height)
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(width, height, 0, 0, 1920, 1080, 1);

        Assert.Equal(width > 0 && double.IsFinite(width) ? width : 1d, pos.Width);
        Assert.Equal(height > 0 && double.IsFinite(height) ? height : 1d, pos.Height);
        Assert.Equal(0d, pos.Left);
        Assert.Equal(1080d, pos.Top + pos.Height);
    }

    [Theory]
    [InlineData(double.NaN, 0, 1920, 1080)]
    [InlineData(0, double.PositiveInfinity, 1920, 1080)]
    [InlineData(0, 0, double.NegativeInfinity, 1080)]
    public void BottomLeft_NonFiniteWorkArea_IsAOnePixelBox(
        double left, double top, double right, double bottom)
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, left, top, right, bottom, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(0d, pos.Top);
        Assert.Equal(1d, pos.Width);
        Assert.Equal(1d, pos.Height);
    }

    [Fact]
    public void BottomLeft_InvertedWorkArea_UsesTheOrderedCorner()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(100, 50, 1920, 1080, 0, 0, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(1030d, pos.Top);
        Assert.Equal(100d, pos.Width);
        Assert.Equal(50d, pos.Height);
    }

    [Fact]
    public void BottomLeft_NegativeMonitorOrigin_StaysOnThatMonitor()
    {
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, -304, -1440, 2256, -84, 1.75);

        Assert.Equal(784d, pos.Width);
        Assert.Equal(828d, pos.Height); // 827.75 rounds up
        Assert.Equal(-304d, pos.Left);
        Assert.Equal(-84d, pos.Top + pos.Height);
        AssertInsideBox(pos, -304, -1440, 2256, -84);
    }

    [Fact]
    public void BottomLeft_TaskbarOnTop_RestsBelowIt()
    {
        // Work area starts below a top taskbar: the panel still hugs the
        // work area's bottom-left, never the screen edge above it.
        var pos = PopupPlacement.ComputeTaskbarBottomLeft(PanelW, PanelH, 0, 40, 1920, 1080, 1);

        Assert.Equal(0d, pos.Left);
        Assert.Equal(1080d, pos.Top + pos.Height);
        Assert.True(pos.Top >= 40, $"top={pos.Top}");
    }
}
