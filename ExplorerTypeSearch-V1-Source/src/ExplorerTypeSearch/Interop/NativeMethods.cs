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

    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint MONITOR_DEFAULTTOPRIMARY = 1;

    /// <summary>
    /// Monitor containing <paramref name="hwnd"/> (or nearest). Used by popup
    /// placement to read the Explorer monitor's work area. Never throws past
    /// the P/Invoke (failure surfaces as Zero).
    /// </summary>
    [DllImport("user32.dll")]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    /// <summary>
    /// Monitor geometry (see GetMonitorInfo). <c>cbSize</c> must be set by the
    /// caller before the call. Work rect is physical pixels for a
    /// PerMonitorV2 process; pair it with <see cref="SetWindowPos"/> so the
    /// popup is placed in that same physical space.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    /// <summary>
    /// Win32 physical-pixel window placement (the popup's position owner).
    /// WPF's <c>Window.Left/Top</c> live in a 1/96" logical space that WPF
    /// re-scales by the window's CURRENT monitor DPI — feeding them
    /// per-monitor physical pixels lands the window off-screen on mixed-DPI
    /// desktops (dotnet/wpf#4127). Physical pixels are the only unit that is
    /// unambiguous across monitors, so the popup is placed through this call.
    /// Never throws past the P/Invoke (failure is the bool).
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    // Click-through while the popup is GPU-warm but not a session
    // (opacity 0, off-screen). Removed on ShowFor so lens/list clicks work.
    public const int WS_EX_TRANSPARENT = 0x00000020;

    // Dialog folder-follow steering (see FileDialogNavigator): address-bar
    // click + Enter, or filename-box SETTEXT + CBN_EDITCHANGE + IDOK — all
    // targeted at specific HWNDs, never global SendKeys (which would land
    // wherever focus happens to be).
    public const uint WM_COMMAND = 0x0111;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const int CBN_EDITCHANGE = 5;
    public const int BN_CLICKED = 0;
    public const int VK_RETURN = 0x0D;
    public const int MK_LBUTTON = 0x0001;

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

    /// <summary>
    /// Parent window of a child control (dialog folder-follow notifies the
    /// filename combo that its edit changed — the notification goes to the
    /// combo, not the dialog). Zero when there is none. Never throws
    /// (P/Invoke failure surfaces as Zero).
    /// </summary>
    [DllImport("user32.dll")]
    public static extern IntPtr GetParent(IntPtr hWnd);

    /// <summary>
    /// Owning process of a window (dialog folder-follow logs the picker app's
    /// process name — product names only, never user content — so a skip can
    /// be attributed to a custom picker). Zero on failure. Never throws.
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    /// <summary>
    /// Synchronous cross-thread message with a ceiling (dialog folder-follow
    /// notify + commit — the only caller is
    /// <see cref="Services.FileDialogNavigator"/>). Unlike SendMessage, a hung
    /// foreign dialog cannot block our dispatcher past <paramref name="uTimeout"/>
    /// (returns Zero on timeout → fail closed). Never throws (P/Invoke failure
    /// surfaces as Zero).
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SendMessageTimeoutW")]
    public static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    /// <summary>
    /// Posted (async) input to a specific HWND (address-bar Enter — ThioJoe
    /// shape). Unlike SendMessage, the dialog processes it as queued input.
    /// Never throws (P/Invoke failure surfaces as false).
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    public const uint SMTO_NORMAL = 0x0000;

    // Common Item Dialog control IDs (stable framework identifiers, same
    // precedent as ExplorerContextClassifier): 1148 = "File name:" combo,
    // 1 = Open/Save commit button, 1001 = address breadcrumb (toolbar or
    // edit once expanded). Navigation prefers the address band (ThioJoe
    // modern path — Save dialogs often have no 1148); filename + IDOK is
    // the fallback, with the original name restored.
    public const int DialogFileNameControlId = 1148;
    public const int DialogCommitButtonId = 1;
    public const int DialogAddressBandId = 1001;
    public const int WM_GETTEXT = 0x000D;
    public const int WM_SETTEXT = 0x000C;

    /// <summary>
    /// Client rect of a window (address-bar click: lParam of WM_LBUTTON*
    /// is client coordinates). False on failure. Never throws past the
    /// P/Invoke (failure is the bool).
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    /// <summary>
    /// Physical-pixel window under a screen point (outside-click dismissal:
    /// distinguishes clicks on our own chrome — lens menu, Features pop,
    /// tray menu — from clicks elsewhere). Returns Zero when none. Never
    /// throws past the P/Invoke (failure surfaces as Zero).
    /// </summary>
    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT point);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    /// <summary>Child-window enumeration callback. Return true to continue.</summary>
    public delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern int GetDlgCtrlID(IntPtr hWnd);

    // NOTE: EntryPoint is load-bearing — without it the runtime looks for a
    // literal "SendMessageText" export and throws EntryPointNotFound.
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
    public static extern int SendMessageText(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
}
