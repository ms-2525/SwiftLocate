namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole popup-placement math owner. File Explorer uses
/// <see cref="Compute"/>: inside the Explorer window, 1px in from that
/// window's bottom and right edges, and also inside the monitor work area.
/// A window smaller than the popup shrinks the popup; a larger window does
/// not stretch it. An Open or Save search uses
/// <see cref="ComputeTaskbarCorner"/>: the list's bottom-right rests on the
/// work area's bottom-right. While the folder panel is on,
/// <see cref="AlignDialogBesidePanel"/> is what moves the Open or Save
/// window itself so its visible left edge is 5 DIP past the panel. The
/// file window's rectangle is not an input to the search-list fit. Every
/// hover tooltip in the app uses <see cref="ComputeNearPointer"/>: below and
/// to the right of the cursor, never under it. Pure (every input shares one
/// unit) so mixed-DPI conversion lives with the caller.
/// </summary>
public static class PopupPlacement
{
    /// <summary>
    /// Gap between the popup and the bottom and right edges of the box it
    /// must stay inside, in the same unit as the coordinates passed to
    /// <see cref="Compute"/>. One: the owner asked for a 1px inset.
    /// <see cref="ComputePhysical"/> passes this unscaled, so the gap is
    /// one physical pixel rather than one DIP.
    /// </summary>
    public const double EdgeInset = 1;

    /// <summary>
    /// Gap between the folder panel's right edge and the Open or Save
    /// window, in DIPs. Scaled by the monitor DPI inside
    /// <see cref="AlignDialogBesidePanel"/> with the same rounding as the
    /// window sizes. It does not follow the popup-size slider.
    /// </summary>
    public const double BesidePanelGapDip = 5;

    /// <summary>
    /// Fits <paramref name="popupWidth"/> × <paramref name="popupHeight"/>
    /// into the overlap of the Explorer rect and the work area. Anchors to
    /// that overlap's bottom-right, inset by <paramref name="inset"/> on
    /// those two edges only. Shrinks when the overlap is smaller. Never
    /// stretches. An empty overlap (Explorer fully off this monitor) uses
    /// the work area. A non-positive or non-finite inset is no gap. A
    /// non-positive or non-finite popup size fills the inset box. When no
    /// rect is usable, returns a 1×1 box at the origin.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) Compute(
        double explorerLeft,
        double explorerTop,
        double explorerRight,
        double explorerBottom,
        double popupWidth,
        double popupHeight,
        double workLeft,
        double workTop,
        double workRight,
        double workBottom,
        double inset = EdgeInset)
    {
        double gap = double.IsFinite(inset) && inset > 0 ? inset : 0;
        if (!TryFitBox(
                explorerLeft, explorerTop, explorerRight, explorerBottom,
                workLeft, workTop, workRight, workBottom,
                out double boxLeft, out double boxTop, out double boxRight, out double boxBottom))
            return (0, 0, 1, 1);

        double roomW = boxRight - boxLeft;
        double roomH = boxBottom - boxTop;
        // Keep the gap only when a 1px sliver still fits beside it.
        double gapX = roomW >= gap + 1 ? gap : 0;
        double gapY = roomH >= gap + 1 ? gap : 0;
        double maxW = roomW - gapX;
        double maxH = roomH - gapY;

        double width = double.IsFinite(popupWidth) && popupWidth > 0
            ? Math.Min(popupWidth, maxW)
            : maxW;
        double height = double.IsFinite(popupHeight) && popupHeight > 0
            ? Math.Min(popupHeight, maxH)
            : maxH;

        return (boxRight - gapX - width, boxBottom - gapY - height, width, height);
    }

    /// <summary>
    /// Physical-pixel placement for <c>SetWindowPos</c>. Scales the DIP
    /// popup by the Explorer monitor's scale, then fits it with
    /// <see cref="Compute"/>. The inset stays one physical pixel. A
    /// non-positive or non-finite scale falls back to 100% so a broken DPI
    /// readout cannot zero the window.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) ComputePhysical(
        double explorerLeftPx,
        double explorerTopPx,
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
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        double width = Math.Round(popupWidthDip * scale);
        double height = Math.Round(popupHeightDip * scale);
        return Compute(
            explorerLeftPx, explorerTopPx, explorerRightPx, explorerBottomPx,
            width, height,
            workLeftPx, workTopPx, workRightPx, workBottomPx,
            EdgeInset);
    }

    /// <summary>
    /// Physical-pixel placement for an Open or Save search. The popup's
    /// bottom-right sits on the monitor work area's bottom-right: the right
    /// edge of that screen, resting on the top of a bottom taskbar. The
    /// file window is not an input, so moving or resizing it does not move
    /// this result. Scales the DIP size the same way as
    /// <see cref="ComputePhysical"/> (a non-positive or non-finite scale is
    /// 100%; half-pixels round to even). Shrinks only when the scaled popup
    /// is larger than the work area. No inset. A non-positive or non-finite
    /// side is one physical pixel. When the work area is not finite, returns
    /// a 1×1 box at the origin.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) ComputeTaskbarCorner(
        double popupWidthDip,
        double popupHeightDip,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        if (!AllFinite(workLeftPx, workTopPx, workRightPx, workBottomPx))
            return (0, 0, 1, 1);

        Order(workLeftPx, workTopPx, workRightPx, workBottomPx,
            out double left, out double top, out double right, out double bottom);
        if (right <= left)
            right = left + 1;
        if (bottom <= top)
            bottom = top + 1;

        double width = ScaleToPixels(popupWidthDip, scale);
        double height = ScaleToPixels(popupHeightDip, scale);
        double roomW = right - left;
        double roomH = bottom - top;
        if (width > roomW)
            width = roomW;
        if (height > roomH)
            height = roomH;
        return (right - width, bottom - height, width, height);
    }

    /// <summary>
    /// Physical-pixel placement for the folder panel beside an Open or Save
    /// search. The panel's bottom-LEFT sits on the monitor work area's
    /// bottom-left: the left edge of that screen, resting on the top of a
    /// bottom taskbar — mirroring <see cref="ComputeTaskbarCorner"/> (the
    /// search list keeps the bottom-right). Same DPI rounding, no inset,
    /// shrinks only when larger than the work area. The file window's
    /// rectangle is not an input. A non-positive or non-finite side is one
    /// physical pixel. When the work area is not finite, returns a 1×1 box
    /// at the origin.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) ComputeTaskbarBottomLeft(
        double popupWidthDip,
        double popupHeightDip,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        if (!AllFinite(workLeftPx, workTopPx, workRightPx, workBottomPx))
            return (0, 0, 1, 1);

        Order(workLeftPx, workTopPx, workRightPx, workBottomPx,
            out double left, out double top, out double right, out double bottom);
        if (right <= left)
            right = left + 1;
        if (bottom <= top)
            bottom = top + 1;

        double width = ScaleToPixels(popupWidthDip, scale);
        double height = ScaleToPixels(popupHeightDip, scale);
        double roomW = right - left;
        double roomH = bottom - top;
        if (width > roomW)
            width = roomW;
        if (height > roomH)
            height = roomH;
        return (left, bottom - height, width, height);
    }

    /// <summary>
    /// Centres a box in the monitor work area, shrinking it to fit. Used by
    /// the global search (no parent window: the mouse monitor's work
    /// area is the whole input). <paramref name="topBias"/> moves the box
    /// down from dead centre as a fraction of the leftover height (1/3 gives
    /// the Raycast-style high placement). A non-positive or non-finite size
    /// is one pixel; a non-finite work area returns a 1×1 box at the origin.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) ComputeCentred(
        double widthPx,
        double heightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double topBias = 0.0)
    {
        if (!AllFinite(workLeftPx, workTopPx, workRightPx, workBottomPx))
            return (0, 0, 1, 1);

        Order(workLeftPx, workTopPx, workRightPx, workBottomPx,
            out double left, out double top, out double right, out double bottom);
        if (right <= left)
            right = left + 1;
        if (bottom <= top)
            bottom = top + 1;

        double width = double.IsFinite(widthPx) && widthPx > 0 ? widthPx : 1;
        double height = double.IsFinite(heightPx) && heightPx > 0 ? heightPx : 1;
        double roomW = right - left;
        double roomH = bottom - top;
        if (width > roomW)
            width = roomW;
        if (height > roomH)
            height = roomH;

        double bias = double.IsFinite(topBias) ? Math.Clamp(topBias, 0.0, 1.0) : 0.0;
        double x = left + Math.Max(0, (roomW - width) / 2.0);
        double y = top + Math.Max(0, (roomH - height) * bias);
        return (x, y, width, height);
    }

    /// <summary>
    /// Gap from the pointer's hotspot to a tooltip's top-left corner, in
    /// DIPs, so it scales with the cursor bitmap (the arrow is about 12×19
    /// DIP, so these clear it). Not a spacing token: it is calibrated to the
    /// Windows pointer, which is why it lives here rather than in
    /// Tokens.xaml.
    /// </summary>
    public const double PointerGapXDip = 18;

    /// <inheritdoc cref="PointerGapXDip"/>
    public const double PointerGapYDip = 24;

    /// <summary>
    /// Where a hover tooltip sits: below-right of the pointer's hotspot, so
    /// the pointer never covers the first word. Slides left (then up) to stay
    /// inside the work area, and moves above the pointer when the room below
    /// is shorter than the tooltip. Physical pixels in and out (the caller
    /// reads the pointer, the tooltip window and the work area in that one
    /// unit); only the gaps are DIPs, scaled by <paramref name="scale"/>.
    /// A non-positive or non-finite scale is 100%. A non-finite work area
    /// skips the clamping. Never resizes the tooltip.
    /// </summary>
    public static (double Left, double Top) ComputeNearPointer(
        double pointerXPx,
        double pointerYPx,
        double widthPx,
        double heightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        double gapX = ScaleGap(PointerGapXDip, scale);
        double gapY = ScaleGap(PointerGapYDip, scale);
        double width = double.IsFinite(widthPx) && widthPx > 0 ? widthPx : 0;
        double height = double.IsFinite(heightPx) && heightPx > 0 ? heightPx : 0;
        double left = pointerXPx + gapX;
        double top = pointerYPx + gapY;

        if (!AllFinite(workLeftPx, workTopPx, workRightPx, workBottomPx))
            return (left, top);

        Order(workLeftPx, workTopPx, workRightPx, workBottomPx,
            out double boxLeft, out double boxTop, out double boxRight, out double boxBottom);

        if (left + width > boxRight)
            left = pointerXPx - gapX - width;
        // Math.Max last: a tooltip wider than the work area keeps its left
        // edge visible rather than starting off-screen.
        left = Math.Max(boxLeft, Math.Min(left, boxRight - width));

        if (top + height > boxBottom)
            top = pointerYPx - gapY - height;
        top = Math.Max(boxTop, Math.Min(top, boxBottom - height));

        return (left, top);
    }

    /// <summary>
    /// Where an Open or Save window should sit while the folder panel is
    /// showing. The window's visible left edge is
    /// <paramref name="panelRightPx"/> plus <paramref name="gapDip"/>
    /// (monitor DPI only). Its top and size stay, unless that would leave
    /// the work area: it shifts up or down first, then shrinks. When the
    /// panel leaves less than one pixel, or the work area is not finite,
    /// the current dialog rect is returned unchanged so the caller does
    /// not move it. A non-positive or non-finite gap is no gap. A
    /// non-positive or non-finite scale is 100%. A non-positive side is
    /// one pixel.
    /// </summary>
    public static (double Left, double Top, double Width, double Height) AlignDialogBesidePanel(
        double panelRightPx,
        double dialogLeftPx,
        double dialogTopPx,
        double dialogWidthPx,
        double dialogHeightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double scale,
        double gapDip = BesidePanelGapDip)
    {
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        double width = double.IsFinite(dialogWidthPx) && dialogWidthPx > 0 ? dialogWidthPx : 1;
        double height = double.IsFinite(dialogHeightPx) && dialogHeightPx > 0 ? dialogHeightPx : 1;
        double top = double.IsFinite(dialogTopPx) ? dialogTopPx : 0;
        double currentLeft = double.IsFinite(dialogLeftPx) ? dialogLeftPx : 0;
        var unchanged = (currentLeft, top, width, height);
        if (!double.IsFinite(panelRightPx) || !AllFinite(workLeftPx, workTopPx, workRightPx, workBottomPx))
            return unchanged;

        Order(workLeftPx, workTopPx, workRightPx, workBottomPx,
            out double boxLeft, out double boxTop, out double boxRight, out double boxBottom);
        if (boxRight <= boxLeft)
            boxRight = boxLeft + 1;
        if (boxBottom <= boxTop)
            boxBottom = boxTop + 1;

        double anchor = panelRightPx + ScaleGap(gapDip, scale);
        double roomW = boxRight - anchor;
        if (roomW < 1)
            return unchanged;

        if (width > roomW)
            width = roomW;
        double roomH = boxBottom - boxTop;
        if (height > roomH)
        {
            height = roomH;
            top = boxTop;
        }
        else
        {
            if (top < boxTop)
                top = boxTop;
            if (top + height > boxBottom)
                top = boxBottom - height;
        }
        return (anchor, top, width, height);
    }

    /// <summary>
    /// DIP gap to physical pixels. A missing, negative, or non-finite gap
    /// is no gap. Same half-to-even rounding as <see cref="ScaleToPixels"/>.
    /// A scale that overflows yields no gap so the rect stays finite.
    /// </summary>
    private static double ScaleGap(double gapDip, double scale)
    {
        if (!double.IsFinite(gapDip) || gapDip <= 0)
            return 0;
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        double px = Math.Round(gapDip * scale);
        if (!double.IsFinite(px) || px < 0)
            return 0;
        return px;
    }

    /// <summary>
    /// Fitted DIP side for a physical rect: the configured DIP size when the
    /// physical rect is not smaller (half-pixel tolerance), else the physical
    /// side converted back through the same scale — so a window clamped to a
    /// small work area fits its CONTENT, not only its HWND. Same rule for
    /// the search popup and the folder panel. A non-positive or non-finite
    /// scale counts as 100%. A non-finite result flows through so the caller
    /// can fall back.
    /// </summary>
    public static double FitDip(double configuredDip, double scale, double physicalPx)
    {
        if (!double.IsFinite(scale) || scale <= 0)
            scale = 1.0;
        double full = Math.Round(configuredDip * scale);
        return physicalPx + 0.5 >= full ? configuredDip : physicalPx / scale;
    }

    /// <summary>
    /// DIP side to physical pixels. A missing side is one pixel. A scale
    /// that overflows is larger than any work area, so the caller clamps it.
    /// </summary>
    private static double ScaleToPixels(double dip, double scale)
    {
        if (!double.IsFinite(dip) || dip <= 0)
            return 1;
        double px = Math.Round(dip * scale);
        if (!double.IsFinite(px))
            return double.MaxValue;
        if (px < 1)
            return 1;
        return px;
    }

    /// <summary>
    /// Overlap of the two rects. Either rect may arrive inverted; each is
    /// ordered first. Returns false only when neither rect is finite.
    /// </summary>
    private static bool TryFitBox(
        double explorerLeft,
        double explorerTop,
        double explorerRight,
        double explorerBottom,
        double workLeft,
        double workTop,
        double workRight,
        double workBottom,
        out double boxLeft,
        out double boxTop,
        out double boxRight,
        out double boxBottom)
    {
        bool explorerOk = AllFinite(explorerLeft, explorerTop, explorerRight, explorerBottom);
        bool workOk = AllFinite(workLeft, workTop, workRight, workBottom);
        if (!explorerOk && !workOk)
        {
            boxLeft = boxTop = boxRight = boxBottom = 0;
            return false;
        }

        Order(explorerLeft, explorerTop, explorerRight, explorerBottom,
            out double eLeft, out double eTop, out double eRight, out double eBottom);
        Order(workLeft, workTop, workRight, workBottom,
            out double wLeft, out double wTop, out double wRight, out double wBottom);

        if (explorerOk && workOk)
        {
            boxLeft = Math.Max(eLeft, wLeft);
            boxTop = Math.Max(eTop, wTop);
            boxRight = Math.Min(eRight, wRight);
            boxBottom = Math.Min(eBottom, wBottom);
            if (boxRight <= boxLeft || boxBottom <= boxTop)
            {
                boxLeft = wLeft;
                boxTop = wTop;
                boxRight = wRight;
                boxBottom = wBottom;
            }
        }
        else if (workOk)
        {
            boxLeft = wLeft;
            boxTop = wTop;
            boxRight = wRight;
            boxBottom = wBottom;
        }
        else
        {
            boxLeft = eLeft;
            boxTop = eTop;
            boxRight = eRight;
            boxBottom = eBottom;
        }

        // A zero-area box still has to produce a positive size.
        if (boxRight <= boxLeft)
            boxRight = boxLeft + 1;
        if (boxBottom <= boxTop)
            boxBottom = boxTop + 1;
        return true;
    }

    private static void Order(
        double left, double top, double right, double bottom,
        out double orderedLeft, out double orderedTop, out double orderedRight, out double orderedBottom)
    {
        orderedLeft = Math.Min(left, right);
        orderedRight = Math.Max(left, right);
        orderedTop = Math.Min(top, bottom);
        orderedBottom = Math.Max(top, bottom);
    }

    private static bool AllFinite(double a, double b, double c, double d) =>
        double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(c) && double.IsFinite(d);
}
