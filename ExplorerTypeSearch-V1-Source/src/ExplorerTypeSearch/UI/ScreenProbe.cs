namespace ExplorerTypeSearch.UI;

/// <summary>
/// Screen probe for the global Global Search: the work area and DPI scale of the
/// monitor under the mouse. Uses the tray icon's own window handle (always
/// present in this process) as the DPI source, so a scaled monitor is read
/// correctly instead of assuming 96 DPI. Read by the composition root only;
/// null when nothing can be read, so Global Search stays closed rather than
/// guessing a position. Never throws.
/// </summary>
public static class ScreenProbe
{
    /// <summary>
    /// Work area + DPI scale of the monitor under the cursor, in physical
    /// pixels. Falls back to the primary screen, then to null.
    /// </summary>
    public static Services.GlobalSearchPlacement? MonitorUnderMouse()
    {
        try
        {
            System.Drawing.Point cursor = System.Windows.Forms.Cursor.Position;
            System.Windows.Forms.Screen? screen =
                System.Windows.Forms.Screen.FromPoint(cursor) ?? System.Windows.Forms.Screen.PrimaryScreen;
            if (screen is null)
                return null;
            System.Drawing.Rectangle work = screen.WorkingArea;
            return new Services.GlobalSearchPlacement(
                work.Left, work.Top, work.Right, work.Bottom, ScaleForScreen());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// DPI scale (physical px per DIP) for this process, read through the
    /// app's single DPI interop owner on a real window handle. A failed or
    /// non-finite read is 100% so Global Search still opens.
    /// </summary>
    private static double ScaleForScreen()
    {
        try
        {
            IntPtr hwnd = CurrentProcessWindow();
            uint dpi = hwnd == IntPtr.Zero ? 96 : Interop.NativeMethods.GetDpiForWindow(hwnd);
            if (dpi == 0)
                dpi = 96;
            double scale = dpi / 96.0;
            return double.IsFinite(scale) && scale > 0 ? scale : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    /// <summary>
    /// Any live window this process owns (the tray's hidden window is always
    /// present). Zero when nothing can be found.
    /// </summary>
    private static IntPtr CurrentProcessWindow()
    {
        try
        {
            using System.Diagnostics.Process process = System.Diagnostics.Process.GetCurrentProcess();
            return process.MainWindowHandle;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }
}
