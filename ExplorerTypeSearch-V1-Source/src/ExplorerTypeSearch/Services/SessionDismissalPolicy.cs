namespace ExplorerTypeSearch.Services;

/// <summary>
/// Pure session-dismissal decisions: when an active search session must end
/// because user attention left the popup. Mirrors the <see cref="KeyOwnershipPolicy"/>
/// / <see cref="KeyDispatchPolicy"/> split — this class decides, <c>AppController</c>
/// executes, <c>SearchOrchestrator</c> owns the session state. No OS calls, no
/// logging, no WPF: every rule is unit-testable.
/// <para/>
/// The single user-facing rule: a session is keyboard-driven. It survives ANY
/// keystroke (letters, Shift+capitals, digits, special characters — typing
/// inside the session Explorer never dismisses), and it ends the moment
/// attention moves elsewhere: the foreground window stops being the session's
/// Explorer window (Alt+Tab, taskbar switch, Win/Start, dialogs, lock), or a
/// mouse button is pressed outside the popup (clicks on files, empty space,
/// nav pane, other apps, desktop, taskbar). Mouse WHEEL never dismisses —
/// scrolling the result list is interacting with the popup.
/// </summary>
public static class SessionDismissalPolicy
{
    /// <summary>
    /// True when a foreground change must end the session: a session is
    /// active AND the new foreground root is anything but the session HWND.
    /// <paramref name="foregroundRootHwnd"/> must already be GA_ROOT-resolved
    /// (see <c>ExplorerContextService.GetForegroundRoot</c>): the raw
    /// foreground handle is often a child (DirectUIHWND) of the session
    /// window, which would false-dismiss on every compare. Zero (resolution
    /// failed) also dismisses — fail-safe toward closing: when we cannot
    /// prove attention stayed, the session ends rather than going stale.
    /// </summary>
    public static bool ShouldDismissOnForeground(
        bool sessionActive, IntPtr sessionHwnd, IntPtr foregroundRootHwnd) =>
        sessionActive
        && sessionHwnd != IntPtr.Zero
        && foregroundRootHwnd != sessionHwnd;

    /// <summary>
    /// True when a mouse button press must end the session: a session is
    /// active AND the press landed outside the popup
    /// (<paramref name="clickInsidePopup"/> false). The view owns the
    /// geometry (physical-pixel → DIP conversion lives in the popup, which
    /// reports false while hidden) — this method owns only the decision, so
    /// a hidden/unknown popup can never veto a dismissal.
    /// </summary>
    public static bool ShouldDismissOnClick(bool sessionActive, bool clickInsidePopup) =>
        sessionActive && !clickInsidePopup;
}
