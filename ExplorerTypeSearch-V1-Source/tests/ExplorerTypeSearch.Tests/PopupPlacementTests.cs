using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Guards popup placement across monitor switches (2026-09-12: popup
/// overflowed the right/bottom edge on the FHD laptop after use on the 32"
/// 1440p monitor — the old absolute-coordinate / single-scale divide
/// inflated the work area on mixed-DPI setups). All inputs are DIPs; the
/// Win32 physical→DIP conversion lives in the view, the clamp lives here.
/// </summary>
public sealed class PopupPlacementTests
{
    private const double PopupW = 640;
    private const double PopupH = 450;

    private static void AssertContained(
        (double Left, double Top) pos,
        double waLeft, double waTop, double waRight, double waBottom)
    {
        Assert.True(pos.Left >= waLeft, $"left={pos.Left} < waLeft={waLeft}");
        Assert.True(pos.Top >= waTop, $"top={pos.Top} < waTop={waTop}");
        Assert.True(pos.Left + PopupW <= waRight, $"right={pos.Left + PopupW} > waRight={waRight}");
        Assert.True(pos.Top + PopupH <= waBottom, $"bottom={pos.Top + PopupH} > waBottom={waBottom}");
    }

    [Fact]
    public void ExplorerBottomRight_AnchorsFlush_InsideWorkArea()
    {
        // FHD laptop @125%: work (0,0)-(1536,864) DIPs, Explorer at edge.
        // Flush contract: the popup's right/bottom edge lands exactly on the
        // Explorer corner (no gap), not merely inside the work area.
        var pos = PopupPlacement.Compute(1536, 864, PopupW, PopupH, 0, 0, 1536, 864);
        Assert.Equal(0, PopupPlacement.Margin);
        Assert.Equal(1536, pos.Left + PopupW);
        Assert.Equal(864, pos.Top + PopupH);
        AssertContained(pos, 0, 0, 1536, 864);
    }

    [Fact]
    public void MixedDpiSecondaryMonitor_TrueDipInputs_StayOnScreen()
    {
        // Laptop 1536 DIPs wide primary + 1440p @100% secondary to the right:
        // work (1536,0)-(4096,1440). Explorer bottom-right TRUE DIPs 4016.
        // The old bug fed absolute-physical/scale (4400/4480) → left 3748,
        // 384 DIPs past the edge. Correct inputs must contain the popup.
        var pos = PopupPlacement.Compute(4016, 1400, PopupW, PopupH, 1536, 0, 4096, 1440);
        Assert.Equal(4016 - PopupW - PopupPlacement.Margin, pos.Left);
        AssertContained(pos, 1536, 0, 4096, 1440);
    }

    [Fact]
    public void PhysicalPlacement_Laptop150_UpperMonitor175_StaysOnLaptop()
    {
        // Owner's real setup: laptop 1920x1200 @150% (work 0,0-1920,1128),
        // upper monitor at (-304,-1440) @175%. Explorer maximized on the
        // laptop => physical bottom-right ~1931,1139 (DWM border). The popup
        // is DIP-sized (640x450) and must be scaled to 150% physical and stay
        // inside the laptop work area. The old code fed physical numbers to
        // Window.Left/Top, which WPF re-scaled by the popup's 175% monitor DPI
        // => off-screen (2238,1185). Regression guard for dotnet/wpf#4127.
        var (left, top, width, height) = PopupPlacement.ComputePhysical(
            1931, 1139, PopupW, PopupH, 0, 0, 1920, 1128, 1.5);

        Assert.Equal(960d, width);
        Assert.Equal(675d, height);
        Assert.True(left >= 0 && left + width <= 1920, $"left={left} w={width}");
        Assert.True(top >= 0 && top + height <= 1128, $"top={top} h={height}");
    }

    [Fact]
    public void PhysicalPlacement_UpperMonitor175_NegativeOrigin_StaysOnMonitor()
    {
        // Explorer on the upper 175% monitor, whose work area has a negative
        // origin: (-304,-1440)-(2256,-84). Physical inputs must clamp inside
        // that rect, not past it.
        var (left, top, width, height) = PopupPlacement.ComputePhysical(
            2256, -84, PopupW, PopupH, -304, -1440, 2256, -84, 1.75);

        Assert.Equal(1120d, width);
        Assert.Equal(788d, height);
        Assert.True(left >= -304 && left + width <= 2256, $"left={left} w={width}");
        Assert.True(top >= -1440 && top + height <= -84, $"top={top} h={height}");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void PhysicalPlacement_NonPositiveScale_FallsBackToFullSize(double scale)
    {
        // A broken DPI readout must never zero-size or misplace the popup:
        // non-positive/NaN scale falls back to 100% (identity).
        var (left, top, width, height) = PopupPlacement.ComputePhysical(
            1931, 1139, PopupW, PopupH, 0, 0, 1920, 1128, scale);

        Assert.Equal(640d, width);
        Assert.Equal(450d, height);
        Assert.True(left >= 0 && left + width <= 1920, $"left={left} w={width}");
        Assert.True(top >= 0 && top + height <= 1128, $"top={top} h={height}");
    }

    [Fact]
    public void ExplorerPastEdge_ClampsToWorkAreaEdge()
    {
        // Maximized/fullscreen Explorer: anchor would overshoot the edge.
        var pos = PopupPlacement.Compute(5000, 2000, PopupW, PopupH, 1536, 0, 4096, 1440);
        Assert.Equal(4096 - PopupW, pos.Left);
        Assert.Equal(1440 - PopupH, pos.Top);
        AssertContained(pos, 1536, 0, 4096, 1440);
    }

    [Fact]
    public void NegativeOriginMonitor_StaysOnScreen()
    {
        // Laptop secondary to the LEFT of the external: work (-1536,0)-(0,864).
        var pos = PopupPlacement.Compute(0, 864, PopupW, PopupH, -1536, 0, 0, 864);
        AssertContained(pos, -1536, 0, 0, 864);
    }

    [Fact]
    public void ExplorerNearTopLeft_PinsToWorkAreaOrigin()
    {
        var pos = PopupPlacement.Compute(100, 100, PopupW, PopupH, 0, 0, 1536, 864);
        Assert.Equal(0, pos.Left);
        Assert.Equal(0, pos.Top);
    }

    [Fact]
    public void OversizedPopup_PinsToOrigin_NeverOverflowsBothSides()
    {
        // Work area smaller than the popup (tiny scaled display): pin origin.
        var pos = PopupPlacement.Compute(400, 300, PopupW, PopupH, 0, 0, 500, 400);
        Assert.Equal(0, pos.Left);
        Assert.Equal(0, pos.Top);
    }

    [Fact]
    public void PrimaryWorkAreaFallback_AnchorsLikeBefore()
    {
        // Same contract as the old SystemParameters.WorkArea fallback path.
        var pos = PopupPlacement.Compute(1536, 864, PopupW, PopupH, 0, 0, 1536, 864);
        Assert.Equal(1536 - PopupW - PopupPlacement.Margin, pos.Left);
        Assert.Equal(864 - PopupH - PopupPlacement.Margin, pos.Top);
    }

    [Fact]
    public void PhysicalPlacement_RoundsHalfToEven()
    {
        var (_, _, width, _) = PopupPlacement.ComputePhysical(
            100, 100, 641, 450, 0, 0, 2000, 2000, 0.5);
        Assert.Equal(320d, width); // 320.5 ToEven
    }

    [Fact]
    public void Compute_NonZeroMargin_InsetsAnchor()
    {
        var pos = PopupPlacement.Compute(1000, 800, 100, 50, 0, 0, 1000, 800, margin: 10);
        Assert.Equal(890, pos.Left);
        Assert.Equal(740, pos.Top);
    }
}
