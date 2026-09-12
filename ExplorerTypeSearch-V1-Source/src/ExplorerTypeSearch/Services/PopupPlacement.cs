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
    /// Single owner: the caller must not carry a literal copy.
    /// </summary>
    public const double Margin = 12;

    /// <summary>
    /// Anchors bottom-right of Explorer, clamped into the work area. All
    /// coordinates in DIPs. Preserves the long-standing anchor contract:
    /// the right/bottom clamp touches the work-area edge (no extra margin),
    /// the Explorer anchor keeps <see cref="Margin"/>.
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
}
