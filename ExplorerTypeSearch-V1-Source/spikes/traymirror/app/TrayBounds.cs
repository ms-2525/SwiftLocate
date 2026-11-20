using System.Windows.Automation;

namespace TrayMirror;

/// <summary>
/// Finds the tray strip boundaries on a taskbar. On Windows 11 the tray is
/// XAML: there is no child window for the icons or the clock, so UI Automation
/// is the only documented source. Class names (not names) are matched, because
/// the visible text is localized. Never throws.
/// </summary>
internal static class TrayBounds
{
    private const string ClockClass = "SystemTray.OmniButtonLeft";
    private const string NotificationsClass = "SystemTray.OmniButtonRight";
    private const string IconClassPrefix = "SystemTray.";

    /// <summary>
    /// Screen-pixel left edge of the first tray item and of the clock. When the
    /// clock cannot be found, the notifications button is used, which mirrors
    /// the clock too (documented fallback).
    /// </summary>
    public static bool TryRead(IntPtr taskbar, out int stripLeft, out int stripRight)
    {
        stripLeft = 0;
        stripRight = 0;
        int clockLeft = 0;
        int notificationsLeft = 0;
        try
        {
            AutomationElement root = AutomationElement.FromHandle(taskbar);
            Walk(root, 0, ref stripLeft, ref clockLeft, ref notificationsLeft);
        }
        catch
        {
            return false;
        }
        stripRight = clockLeft != 0 ? clockLeft : notificationsLeft;
        return stripLeft != 0 && stripRight > stripLeft;
    }

    private static void Walk(AutomationElement element, int level, ref int stripLeft, ref int clockLeft, ref int notificationsLeft)
    {
        if (level > 4)
            return;
        TreeWalker walker = TreeWalker.RawViewWalker;
        AutomationElement? child = walker.GetFirstChild(element);
        while (child is not null)
        {
            string cls = child.Current.ClassName ?? string.Empty;
            double left = child.Current.BoundingRectangle.Left;
            if (cls.StartsWith(IconClassPrefix, StringComparison.Ordinal) && left > 0)
            {
                if (cls == ClockClass) clockLeft = (int)Math.Round(left);
                else if (cls == NotificationsClass) notificationsLeft = (int)Math.Round(left);
                else if (stripLeft == 0 || left < stripLeft) stripLeft = (int)Math.Round(left);
            }
            Walk(child, level + 1, ref stripLeft, ref clockLeft, ref notificationsLeft);
            child = walker.GetNextSibling(child);
        }
    }

    /// <summary>Rects and handles of every taskbar window, primary first.</summary>
    public static IEnumerable<IntPtr> Taskbars()
    {
        var found = new List<IntPtr>();
        Native.EnumWindows((hwnd, _) =>
        {
            string cls = Native.ClassName(hwnd);
            if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                found.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
