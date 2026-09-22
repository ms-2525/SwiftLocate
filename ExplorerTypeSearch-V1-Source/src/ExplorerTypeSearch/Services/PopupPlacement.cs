namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole popup-placement math owner: anchors the fixed-size popup to the
/// Explorer window's bottom-right corner and clamps it into the working
/// area. Pure (all inputs are DIPs) so mixed-DPI conversion lives with the
/// caller (<c>SearchPopup.PositionNearExplorer</c>) and every edge is
/// unit-testable here. Fail-closed: an oversized popup pins to the
/// work-area origin rather than overflowing both sides.
/// </summary>
public static class PopupPlacement
{
    /// <summary>
    /// Gap between the Explorer corner and the popup, and the anchor inset.
    /// Zero: the popup sits flush against Explorer's bottom-right edge (owner
    /// request 2026-09-12 — no gap). Single owner: the caller must not carry
    /// a literal copy.
    /// </summary>
    public const double Margin = 0;

    /// <summary>
    /// Anchors bottom-right of Explorer, clamped into the work area. All
    /// coordinates in DIPs. Preserves the long-standing anchor contract:
    /// both the Explorer anchor and the right/bottom clamp touch their edge
    /// with <see cref="Margin"/> (zero: no gap).
    /// </summary>
    public static (double Left, double Top) Compute(
        double explorerRightDip,
        double explorerBottomDip,
        double popupWidth,
        double popupHeight,
        double workLeft,
        double workTop,
        double workRight,
        double workBottom,
        double margin = Margin)
    {
        double left = explorerRightDip - popupWidth - margin;
        double top = explorerBottomDip - popupHeight - margin;

        // Oversized popup (work area narrower/shorter than the window):
        // Max picks the origin so it overflows one side only, never both.
        left = Math.Max(workLeft, Math.Min(left, workRight - popupWidth));
        top = Math.Max(workTop, Math.Min(top, workBottom - popupHeight));

        return (left, top);
    }

    /// <summary>
    /// Physical-pixel placement for the popup: scales the DIP-sized window and
    /// its margin by the Explorer monitor's scale, then anchors/clamps in the
    /// same physical screen pixels the caller passes to Win32
    /// <c>SetWindowPos</c>. This is the unit that must cross the WPF boundary —
    /// <c>Window.Left/Top</c> are 1/96" logical and get re-scaled by the
    /// window's current monitor DPI, which misplaces the popup on mixed-DPI
    /// desktops (dotnet/wpf#4127). A non-positive scale falls back to 100%.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) ComputePhysical(
        double explorerRightPx,
        double explorerBottomPx,
        double popupWidthDip,
        double popupHeightDip,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double scale)
    {
        // Broken DPI readout (non-positive or non-finite) must never
        // zero-size or Inf-size the popup: fall back to 100% identity.
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        double width = Math.Round(popupWidthDip * scale);
        double height = Math.Round(popupHeightDip * scale);
        var (left, top) = Compute(
            explorerRightPx, explorerBottomPx, width, height,
            workLeftPx, workTopPx, workRightPx, workBottomPx,
            Margin * scale);
        return (left, top, width, height);
    }
}
