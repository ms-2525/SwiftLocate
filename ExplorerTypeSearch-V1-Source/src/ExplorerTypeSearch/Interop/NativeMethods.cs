using System.Runtime.InteropServices;
using System.Text;

namespace ExplorerTypeSearch.Interop;

/// <summary>
/// Single owner of generic Win32 window P/Invoke (foreground/ancestor names,
/// geometry, DPI, extended styles). Previously each caller carried a private
/// copy (context service + popup); hook-specific imports stay with their
/// owners instead — <see cref="Services.GlobalHook"/> (SetWindowsHookEx
/// family), <see cref="Services.KeyboardHookService"/> (Translate key-state
/// mapping), <see cref="Services.ForegroundWatcherService"/> (WinEvent) —
/// because each is used in exactly one place next to its struct/delegate.
/// </summary>
public static class NativeMethods
{
    private const uint GA_ROOT = 2;

    /// <summary>
    /// Top-level window owning <paramref name="hwnd"/> (the foreground
    /// handle is often a DirectUIHWND child — comparing it raw against a
    /// session HWND would false-dismiss). Falls back to the handle itself
    /// when it has no ancestor; Zero in → Zero out. Never throws.
    /// </summary>
    public static IntPtr GetRootWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return IntPtr.Zero;
        try
        {
            IntPtr root = GetAncestor(hwnd, GA_ROOT);
            return root == IntPtr.Zero ? hwnd : root;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    // NOTE: GetDpiForWindow lives in user32.dll (winuser.h), NOT shcore.dll.
    // A wrong-DLL P/Invoke throws EntryPointNotFound and silently fell back
    // to 96 DPI, double-scaling every coordinate on scaled monitors.
    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    /// <summary>
    /// Live modifier/key probe for <see cref="Services.KeyboardHookService"/>
    /// and <see cref="Services.KeyboardEvent.Translate"/> (the only two
    /// key-state readers — hook-thread modifier snapshot + dispatcher
    /// character mapping share this one import).
    /// </summary>
    [DllImport("user32.dll")]
    public static extern short GetKeyState(int nVirtKey);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
}
