namespace TrayMirror;

/// <summary>A rectangle in physical pixels; screen or window coordinates.</summary>
internal readonly record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>
/// The pure rules of the mirror: what to crop and where to put the window.
/// No Win32, no UIA — so the numbers can be pinned by tests.
/// </summary>
internal static class Geometry
{
    /// <summary>
    /// The source crop inside the primary taskbar: from the first tray icon to
    /// the clock. Clamped to the taskbar so a stale boundary can never produce
    /// a rectangle outside it.
    /// </summary>
    public static Rect Crop(Rect taskbar, int stripLeftScreen, int stripRightScreen)
    {
        int left = Math.Clamp(stripLeftScreen, taskbar.Left, taskbar.Right);
        int right = Math.Clamp(stripRightScreen, left, taskbar.Right);
        return new Rect(left - taskbar.Left, 0, right - taskbar.Left, taskbar.Height);
    }

    /// <summary>
    /// The mirror's screen rectangle: right-aligned to the secondary taskbar's
    /// clock, same top and height as the taskbar, never wider than the room
    /// between the taskbar's left edge and that clock.
    /// </summary>
    public static Rect Destination(Rect secondaryTaskbar, int clockLeftScreen, int stripWidth)
    {
        int right = Math.Clamp(clockLeftScreen, secondaryTaskbar.Left, secondaryTaskbar.Right);
        int width = Math.Max(0, Math.Min(stripWidth, right - secondaryTaskbar.Left));
        return new Rect(right - width, secondaryTaskbar.Top, right, secondaryTaskbar.Bottom);
    }
}
