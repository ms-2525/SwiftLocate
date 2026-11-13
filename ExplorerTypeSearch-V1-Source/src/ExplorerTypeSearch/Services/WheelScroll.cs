using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Delta-proportional vertical wheel scrolling for every ScrollViewer in the
/// app (App.xaml attaches <see cref="Handle"/> as an implicit style).
/// Stock WPF ignores the delta MAGNITUDE: one wheel message always scrolls a
/// fixed step (48px, or three rows), so a precision trackpad — which sends a
/// burst of messages whose deltas are far below one 120 notch — scrolls once
/// per message and races (dotnet/wpf#5936). Here one notch still moves the
/// same distance Windows maps it to (three lines: WPF's own 48px, or three
/// rows in a list), so a notched wheel is unchanged while a trackpad follows
/// the finger. The results list opts into pixel scroll units
/// (VirtualizingPanel.ScrollUnit) so a trackpad can move it by a fraction of
/// a row.
/// </summary>
public static class WheelScroll
{
    /// <summary>One wheel notch. Same value as <see cref="System.Windows.Input.Mouse.MouseWheelDeltaForOneLine"/>.</summary>
    public const int NotchDelta = 120;

    /// <summary>Lines a notch scrolls. WPF's own wheel step is three (48px at <see cref="TextLineHeight"/>).</summary>
    public const double LinesPerNotch = 3.0;

    /// <summary>One text line in device-independent pixels (WPF's own line delta).</summary>
    public const double TextLineHeight = 16.0;

    /// <summary>
    /// Offset we have already asked each viewer to reach but WPF has not
    /// applied yet. <c>ScrollToVerticalOffset</c> queues a layout command and
    /// coalesces repeated calls, while <see cref="ScrollViewer.VerticalOffset"/>
    /// only follows on LayoutUpdated — so a trackpad burst (many messages per
    /// frame) must add to the pending target, not to a stale applied offset.
    /// </summary>
    private static readonly ConditionalWeakTable<ScrollViewer, PendingOffset> Pending = new();

    private sealed class PendingOffset
    {
        public double Offset;
        public bool Has;
    }

    /// <summary>
    /// Signed distance for <paramref name="delta"/> at <paramref name="lineHeight"/>.
    /// Positive (wheel up) is subtracted from the offset, matching Windows'
    /// wheel direction.
    /// </summary>
    public static double PixelsForDelta(int delta, double lineHeight)
        => delta / (double)NotchDelta * LinesPerNotch * lineHeight;

    /// <summary>
    /// Scrolls <paramref name="scroller"/> by <paramref name="delta"/> when it
    /// is the innermost vertically scrollable surface under the pointer.
    /// Returns false when something else owns the wheel (an inner scroller
    /// that can still move, no room left, or a zero delta) so stock routing
    /// can continue.
    /// </summary>
    public static bool Handle(ScrollViewer scroller, int delta, DependencyObject? pointerTarget)
    {
        if (delta == 0 || scroller.ScrollableHeight <= 0)
            return false;
        if (!ReferenceEquals(scroller, ScrollableUnder(pointerTarget ?? scroller)))
            return false;

        double distance = ScrollsByItem(scroller)
            ? delta / (double)NotchDelta * LinesPerNotch
            : PixelsForDelta(delta, LineHeight(scroller));
        if (distance == 0)
            return false;

        PendingOffset pending = Pending.GetValue(scroller, static viewer =>
        {
            var state = new PendingOffset();
            // ScrollChanged clears the burst target: the queued offset is now
            // live, or something else (scrollbar, keyboard) moved the viewer.
            viewer.ScrollChanged += static (sender, _) =>
            {
                if (sender is ScrollViewer moved && Pending.TryGetValue(moved, out PendingOffset? state))
                    state.Has = false;
            };
            return state;
        });
        if (!pending.Has)
            pending.Offset = scroller.VerticalOffset;

        // Whole units keep text crisp; the pending target is clamped here so
        // an end-of-list target equals what WPF will actually apply.
        double target = Math.Clamp(
            Math.Round(pending.Offset - distance), 0, scroller.ScrollableHeight);
        pending.Offset = target;
        pending.Has = true;
        scroller.ScrollToVerticalOffset(target);
        return true;
    }

    /// <summary>
    /// One row for an item list (so a notch still means three rows, as in
    /// Explorer), one text line for a document-like surface.
    /// </summary>
    public static double LineHeight(ScrollViewer scroller)
    {
        if (scroller.Content is ItemsPresenter presenter
            && VisualTreeHelper.GetChildrenCount(presenter) > 0
            && VisualTreeHelper.GetChild(presenter, 0) is System.Windows.Controls.Panel panel
            && panel.Children.Count > 0
            && panel.Children[0] is FrameworkElement row
            && row.ActualHeight > 0)
        {
            return row.ActualHeight;
        }
        return TextLineHeight;
    }

    /// <summary>
    /// Nearest ScrollViewer from <paramref name="target"/> upwards that has
    /// room to scroll. A pinned inner viewer (single-line text box, one-line
    /// path box) never eats the wheel meant for its host.
    /// </summary>
    private static ScrollViewer? ScrollableUnder(DependencyObject target)
    {
        for (DependencyObject? node = target; node is not null; node = ParentOf(node))
        {
            if (node is ScrollViewer scroller && scroller.ScrollableHeight > 0)
                return scroller;
        }
        return null;
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        if (node is Visual or Visual3D)
            return VisualTreeHelper.GetParent(node);
        if (node is FrameworkContentElement content)
            return content.Parent ?? ContentOperations.GetParent(content);
        return LogicalTreeHelper.GetParent(node);
    }

    /// <summary>
    /// True when the viewer scrolls in items instead of pixels: only then the
    /// offset is an item index and a "line" is one row. The results list opts
    /// into pixel units so a trackpad can move it by a fraction of a row;
    /// every plain ScrollViewer is physical (pixel) scrolling already.
    /// </summary>
    private static bool ScrollsByItem(ScrollViewer scroller)
        => scroller.CanContentScroll
           && scroller.TemplatedParent is ItemsControl owner
           && VirtualizingPanel.GetScrollUnit(owner) == ScrollUnit.Item;
}
