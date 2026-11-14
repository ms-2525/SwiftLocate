namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole decider for who owns the keyboard once Global Search hides itself.
/// Hiding a foreground window is not a foreground handover: Windows can keep
/// returning the now-hidden HWND from GetForegroundWindow, so keystrokes are
/// delivered to a window nobody can see and the app behind (a console
/// especially) receives nothing until it is clicked. The window therefore
/// hands the foreground back to whatever owned it before Global Search
/// appeared — but ONLY while this window still owns it. A hide that follows
/// the owner clicking or Alt-Tabbing elsewhere must never pull focus back
/// (docs/Global-Search-Spec.md: losing foreground closes, and the window
/// never steals focus back after it closes).
/// </summary>
public static class FocusRestorePolicy
{
    /// <summary>
    /// The handle to give the foreground back to, or <see cref="IntPtr.Zero"/>
    /// when hiding must leave focus alone. Never throws.
    /// </summary>
    public static IntPtr Target(
        IntPtr hiddenHwnd, IntPtr currentForeground, IntPtr previousForeground)
    {
        if (hiddenHwnd == IntPtr.Zero || previousForeground == IntPtr.Zero)
            return IntPtr.Zero;
        if (previousForeground == hiddenHwnd)
            return IntPtr.Zero;
        return currentForeground == hiddenHwnd || currentForeground == IntPtr.Zero
            ? previousForeground
            : IntPtr.Zero;
    }
}
