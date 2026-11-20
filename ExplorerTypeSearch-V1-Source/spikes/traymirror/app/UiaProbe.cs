using System.Windows.Automation;

namespace TrayMirror;

/// <summary>
/// Reads the tray boundaries from UI Automation — the only documented way to
/// separate the notification icons from the clock on Windows 11, where the tray
/// is XAML and has no child window for either. Never throws.
/// </summary>
internal static class UiaProbe
{
    public static void Dump(IntPtr taskbar)
    {
        try
        {
            AutomationElement root = AutomationElement.FromHandle(taskbar);
            Walk(root, 1, 0);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  UIA failed: {ex.GetType().Name}");
        }
    }

    private static void Walk(AutomationElement element, int depth, int level)
    {
        if (level > 3)
            return;
        TreeWalker walker = TreeWalker.RawViewWalker;
        AutomationElement? child = walker.GetFirstChild(element);
        while (child is not null)
        {
            System.Windows.Rect r = child.Current.BoundingRectangle;
            Console.WriteLine($"  UIA{depth} {child.Current.ControlType.ProgrammaticName} |{child.Current.Name}| " +
                              $"{r.Left:0},{r.Top:0} {r.Width:0}x{r.Height:0} cls={child.Current.ClassName} id={child.Current.AutomationId}");
            Walk(child, depth + 1, level + 1);
            child = walker.GetNextSibling(child);
        }
    }
}
