using System.Runtime.InteropServices;

namespace TrayMirror;

internal static partial class Native
{
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("shcore.dll")] private static extern int SetProcessDpiAwareness(int value);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    internal static int GetSystemMetricsSafe() => GetSystemMetrics(80); // SM_CMONITORS

    /// <summary>Per-monitor v2 so a mirror is measured in the same physical pixels DWM uses.</summary>
    internal static void SetProcessDpiAwarenessContextIfAvailable()
    {
        try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
        try { _ = SetProcessDpiAwareness(2); } catch { }
    }

    internal static string ClassName(IntPtr hwnd)
    {
        var buffer = new char[256];
        int n = GetClassName(hwnd, buffer, buffer.Length);
        return n <= 0 ? string.Empty : new string(buffer, 0, n);
    }
}
