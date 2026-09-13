namespace ExplorerTypeSearch.Services;

/// <summary>
/// Pure file-list identification and post-delete focus-steer decisions.
/// Mirrors the <see cref="SessionDismissalPolicy"/> split: this class
/// decides, <c>ExplorerSelectionService</c> enumerates windows and executes.
/// No OS calls, no logging, no COM — every rule is unit-testable.
/// <para/>
/// Log-proven 2026-09-13: Explorer has several <c>DirectUIHWND</c> children.
/// The first visible one is the <c>DUIViewWndClassName</c> host (focusing it
/// classifies as Unknown, so typing never starts a search). The file list is
/// the <c>DirectUIHWND</c> (or classic <c>SysListView32</c>) whose parent is
/// <c>SHELLDLL_DefView</c>. After a Shell confirm dialog, Explorer parks
/// focus on the frame, that host HWND, or the nav-pane tree — none of those
/// is the user typing in the address bar, so they are steered back.
/// </summary>
public static class FileListFocusPolicy
{
    public const string DefViewClass = "SHELLDLL_DefView";
    public const string ItemsViewHwndClass = "DirectUIHWND";
    public const string ClassicListClass = "SysListView32";
    public const string DialogClass = "#32770";

    /// <summary>One enumerated child of an Explorer frame (or of a DefView).</summary>
    public readonly record struct ChildWindow(
        IntPtr Hwnd,
        string ClassName,
        string ParentClass,
        bool Visible);

    /// <summary>
    /// How to treat the current keyboard focus while settling after a Shell
    /// delete confirm.
    /// </summary>
    public enum Steer
    {
        /// <summary>Already on the items view — stop.</summary>
        Done,
        /// <summary>Limbo / wrong chrome — put focus on the items view.</summary>
        Steer,
        /// <summary>User is typing somewhere meaningful, or left the window.</summary>
        HandsOff,
    }

    /// <summary>
    /// True when <paramref name="childClass"/> is the items view of
    /// <paramref name="parentClass"/> <c>SHELLDLL_DefView</c>.
    /// </summary>
    public static bool IsItemsView(string parentClass, string childClass) =>
        string.Equals(parentClass, DefViewClass, StringComparison.Ordinal)
        && (string.Equals(childClass, ItemsViewHwndClass, StringComparison.Ordinal)
            || string.Equals(childClass, ClassicListClass, StringComparison.Ordinal));

    /// <summary>
    /// First visible items-view HWND. Never the first <c>DirectUIHWND</c>
    /// in z-order (that's the view host). Zero when none.
    /// </summary>
    public static IntPtr PickItemsView(IReadOnlyList<ChildWindow> children)
    {
        if (children is null)
            return IntPtr.Zero;
        foreach (var child in children)
        {
            if (child.Visible
                && child.Hwnd != IntPtr.Zero
                && IsItemsView(child.ParentClass, child.ClassName))
                return child.Hwnd;
        }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Post-delete settle decision. Hands off only when the user left the
    /// session window or is in a text/dialog surface. Frame, nav-pane tree,
    /// nowhere, and a <c>DirectUIHWND</c> that is not the items view are
    /// all steered — those are Explorer's dialog-restore limbo, not a
    /// user-driven focus change.
    /// </summary>
    public static Steer Decide(
        IntPtr explorerHwnd,
        IntPtr foregroundRoot,
        IntPtr focusHwnd,
        string focusClass,
        IntPtr targetHwnd)
    {
        if (explorerHwnd == IntPtr.Zero || foregroundRoot != explorerHwnd)
            return Steer.HandsOff;
        if (targetHwnd != IntPtr.Zero && focusHwnd == targetHwnd)
            return Steer.Done;
        if (IsUserOwnedSurface(focusClass))
            return Steer.HandsOff;
        return Steer.Steer;
    }

    private static bool IsUserOwnedSurface(string? focusClass)
    {
        if (string.IsNullOrEmpty(focusClass))
            return false;
        return focusClass.Contains("EDIT", StringComparison.OrdinalIgnoreCase)
            || focusClass.Contains("COMBO", StringComparison.OrdinalIgnoreCase)
            || string.Equals(focusClass, DialogClass, StringComparison.Ordinal);
    }
}
