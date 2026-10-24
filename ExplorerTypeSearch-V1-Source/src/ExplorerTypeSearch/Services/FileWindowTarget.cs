namespace ExplorerTypeSearch.Services;

/// <summary>
/// Which window the keyboard listener follows. Explorer, a dialog, and our
/// own menu are the window in front. An Open or Save window that is only
/// the enabled popup of the program in front is followed too — the same
/// window the folder panel keeps showing after Alt+Tab. Zero means stay off.
/// Pure. Never throws.
/// </summary>
public static class FileWindowTarget
{
    public static IntPtr Resolve(
        IntPtr foregroundRoot,
        string? rootClass,
        bool ownProcess,
        Func<IntPtr, bool>? isPicker,
        Func<IntPtr, IntPtr>? enabledPopup)
    {
        try
        {
            if (FileWindowListenerPolicy.ShouldListen(rootClass, ownProcess))
                return foregroundRoot;
            return FolderPanelForeground.Resolve(foregroundRoot, isPicker, enabledPopup);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// True when <paramref name="window"/> is the enabled popup of
    /// <paramref name="foregroundRoot"/> and is a different window. One
    /// popup read, no picker walk, so the keyboard hook may call it.
    /// The walk that decides "is this popup an Open or Save window" stays
    /// in <see cref="Resolve"/>. Never throws.
    /// </summary>
    public static bool IsEnabledPopup(
        IntPtr foregroundRoot,
        IntPtr window,
        Func<IntPtr, IntPtr>? enabledPopup)
    {
        try
        {
            if (foregroundRoot == IntPtr.Zero
                || window == IntPtr.Zero
                || window == foregroundRoot
                || enabledPopup is null)
                return false;
            IntPtr popup = enabledPopup(foregroundRoot);
            return popup != IntPtr.Zero && popup != foregroundRoot && popup == window;
        }
        catch
        {
            return false;
        }
    }
}
