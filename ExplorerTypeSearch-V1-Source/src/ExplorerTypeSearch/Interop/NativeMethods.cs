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
/// All SendMessage-family calls are ceilinged (<see cref="MessageTimeoutMs"/>):
/// a hung foreign thread cannot block this process indefinitely.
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

    private const uint GW_ENABLEDPOPUP = 6;
    private const uint GW_OWNER = 4;

    /// <summary>
    /// The enabled popup owned by <paramref name="hwnd"/>. A modal Open or
    /// Save window is this popup while Alt+Tab has put its program in
    /// front. Returns <paramref name="hwnd"/> itself when it owns no enabled
    /// popup. Zero in → Zero out. Never throws.
    /// </summary>
    public static IntPtr GetEnabledPopup(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return IntPtr.Zero;
        try
        {
            return GetWindow(hwnd, GW_ENABLEDPOPUP);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// The window that owns <paramref name="hwnd"/>, or zero when it has
    /// no owner. Never throws.
    /// </summary>
    public static IntPtr GetOwner(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return IntPtr.Zero;
        try { return GetWindow(hwnd, GW_OWNER); }
        catch { return IntPtr.Zero; }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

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

    /// <summary>
    /// System caret blink time in milliseconds. <see cref="uint.MaxValue"/>
    /// means the caret should not blink.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern uint GetCaretBlinkTime();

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

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;

    /// <summary>Places the window above every non-topmost window.</summary>
    public static readonly IntPtr HWND_TOPMOST = new(-1);

    /// <summary>Drops a topmost window back into the normal band.</summary>
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public const int WM_WINDOWPOSCHANGING = 0x0046;

    /// <summary>
    /// Visible glass of a window, in the same physical pixels as
    /// <see cref="GetWindowRect"/>. Succeeds with 0. The rect excludes the
    /// invisible resize border, which sits outside the frame the user sees.
    /// </summary>
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(
        IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    /// <summary>
    /// <c>WM_WINDOWPOSCHANGING</c> payload. The popup overwrites
    /// <see cref="x"/>/<see cref="y"/>/<see cref="cx"/>/<see cref="cy"/> while
    /// a search is open so a later WPF layout cannot shift it.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_NOACTIVATE = 0x08000000;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    // Click-through while the popup is GPU-warm but not a session
    // (opacity 0, off-screen). Removed on ShowFor so lens/list clicks work.
    public const int WS_EX_TRANSPARENT = 0x00000020;

    // Dialog folder-follow steering (see FileDialogNavigator): Alt+D (only
    // after the picker is confirmed foreground) + SETTEXT + one Enter on
    // the address edit. Never global SendKeys, never the filename box /
    // IDOK. DM_SETDEFID parks the default button on Cancel around that
    // Enter so a leaked key cannot Save/Open.
    public const uint WM_COMMAND = 0x0111;
    /// <summary>Press a button. Posted, so a confirm dialog cannot trap the caller.</summary>
    public const uint BM_CLICK = 0x00F5;
    public const uint WM_USER = 0x0400;
    public const uint WM_NULL = 0x0000;
    public const uint WM_SETFOCUS = 0x0007;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_SYSKEYDOWN = 0x0104;
    public const uint WM_SYSKEYUP = 0x0105;
    public const uint DM_GETDEFID = WM_USER + 0;
    public const uint DM_SETDEFID = WM_USER + 1;
    public const int CBN_EDITCHANGE = 5;
    public const int VK_RETURN = 0x0D;
    public const int VK_MENU = 0x12;
    public const int VK_CONTROL = 0x11;
    public const uint MAPVK_VK_TO_VSC = 0;
    public const int IDOK = 1;
    public const int IDCANCEL = 2;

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

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    /// <summary>
    /// Parent window of a child control (dialog folder-follow notifies the
    /// address combo that its edit changed — the notification goes to the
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

    /// <summary>Ceiling for every SendMessage-family call (notify, def-id, GETTEXT/SETTEXT).</summary>
    public const uint MessageTimeoutMs = 2000;

    /// <summary>
    /// Synchronous cross-thread message with a ceiling (dialog folder-follow
    /// notify + ready-probe). Unlike SendMessage, a hung foreign dialog cannot
    /// block past <paramref name="uTimeout"/> (returns Zero on timeout → fail
    /// closed). Never throws (P/Invoke failure surfaces as Zero).
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SendMessageTimeoutW")]
    public static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SendMessageTimeoutW")]
    public static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    /// <summary>
    /// Posted (async) input to a specific HWND (address-bar Alt+D SYSKEY
    /// and one Enter — ThioJoe shape). Unlike SendMessage, the dialog
    /// processes it as queued input. Never throws (P/Invoke failure
    /// surfaces as false).
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// True while <paramref name="hWnd"/> still names a live window. Folder
    /// follow uses this after Enter: a Save dialog that vanished committed
    /// a file. Never throws (P/Invoke failure surfaces as false).
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(IntPtr hWnd);

    /// <summary>
    /// Value previously stored on a window with <see cref="SetProp"/>.
    /// Zero when the window has no such property. Properties die with the
    /// window, so a reused handle does not keep the old value.
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr GetProp(IntPtr hWnd, string lpString);

    /// <summary>
    /// Stores <paramref name="hData"/> on a window until it is destroyed or
    /// <see cref="RemoveProp"/> clears it. False on failure.
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetProp(IntPtr hWnd, string lpString, IntPtr hData);

    /// <summary>
    /// Removes a window property and returns the value it held. Zero when
    /// the window had none.
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr RemoveProp(IntPtr hWnd, string lpString);

    /// <summary>
    /// True while <paramref name="hWnd"/> is visible (file-list refocus skips
    /// zero-rect/hidden DirectUIHWND hosts). Never throws.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    /// <summary>
    /// Keyboard focus to <paramref name="hWnd"/> (file-list refocus after a
    /// Shell delete: the confirm dialog parks focus on the frame, not the
    /// list). Cross-thread use requires <see cref="AttachThreadInput"/>
    /// around it — see <c>ExplorerSelectionService.TryRefocusFileList</c>,
    /// the sole caller. Returns the previous focus, Zero on failure.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern IntPtr SetFocus(IntPtr hWnd);

    /// <summary>
    /// Brings a window's thread to the foreground. File-picker placement
    /// uses it only while that dialog is already the foreground window,
    /// so the file list can take keyboard focus inside it.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>Restores a minimised window to its previous size and place.</summary>
    public const int SW_RESTORE = 1;

    /// <summary>
    /// Shows, restores or hides <paramref name="hWnd"/>. The one caller is
    /// open-folder focus: a minimised Explorer window is restored before it is
    /// brought to the front. Never throws.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>True while <paramref name="hWnd"/> is minimised. Never throws.</summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(IntPtr hWnd);

    /// <summary>
    /// Shell activation primitive: the call the taskbar / Alt+Tab path uses
    /// to put a window in front, and it succeeds where the foreground lock
    /// refuses <see cref="SetForegroundWindow"/> (Global Search's global
    /// shortcut has no foreground rights of its own). No input-queue
    /// manipulation, so it cannot leave a console's focus state broken.
    /// <paramref name="altTab"/> true restores a minimized window.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern void SwitchToThisWindow(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool altTab);

    /// <summary>
    /// Virtual-key code for a character on the current layout, or -1 when
    /// the character has no key. The high byte is the shift state.
    /// </summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern short VkKeyScan(char ch);

    /// <summary>
    /// Joins two threads' input queues so one may set focus into the other's
    /// window (sole use: our dispatcher thread focusing Explorer's list).
    /// Attach, act, detach in a finally — a stranded attach merges input
    /// processing. Never throws past the P/Invoke.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    /// <summary>Calling (current) thread's OS id, for <see cref="AttachThreadInput"/>.</summary>
    [DllImport("kernel32.dll")]
    public static extern uint GetCurrentThreadId();

    /// <summary>
    /// True when <paramref name="hWnd"/> is a descendant of
    /// <paramref name="hWndParent"/>. Folder follow uses this to decide
    /// whether the foreground window is the picker itself. Never throws.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);

    /// <summary>
    /// Direct child with dialog control ID (IDOK/IDCANCEL). Nested children
    /// need <see cref="EnumChildWindows"/> instead. Zero on failure.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern IntPtr GetDlgItem(IntPtr hDlg, int nIDDlgItem);

    /// <summary>
    /// Per-thread GUI focus/capture (read-only — no AttachThreadInput).
    /// Folder follow refuses Enter unless <see cref="GUITHREADINFO.hwndFocus"/>
    /// is the address edit. <c>cbSize</c> must be set by the caller.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GUITHREADINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO pgui);

    public const uint SMTO_NORMAL = 0x0000;
    public const uint SMTO_ABORTIFHUNG = 0x0002;

    // Common Item Dialog control IDs (stable framework identifiers, same
    // precedent as ExplorerContextClassifier): 1001 = address breadcrumb
    // toolbar (presence gate before Alt+D); 1148 = "File name:" combo
    // (tests assert the typed name was left alone; production never writes
    // it). A 1001 Edit is the filename box on modern Save dialogs, not the
    // address band. Expanded address edit is 41477 (explorerframe). IDOK
    // (1) is the Save/Open button. Address-bar Enter never clicks it.
    // A search Enter on a file posts one BM_CLICK after that exact name
    // is in the file-name box. The caption is also read to classify the picker.
    public const int DialogFileNameControlId = 1148;
    public const int DialogAddressBandId = 1001;
    public const int DialogAddressEditId = 41477;
    /// <summary>File-type combo (cmb1). Not the file-name box.</summary>
    public const int DialogFileTypeComboId = 1136;
    public const int WM_GETTEXT = 0x000D;
    public const int WM_SETTEXT = 0x000C;

    /// <summary>
    /// VK → scan code (Alt+D lParam). Zero on failure.
    /// </summary>
    [DllImport("user32.dll")]
    public static extern uint MapVirtualKey(uint uCode, uint uMapType);

    /// <summary>
    /// Resolve a Windows indirect resource string (dialog folder-follow:
    /// localized Address-bar accelerator from explorerframe.dll). HRESULT
    /// 0 is success. Never throws past the P/Invoke.
    /// </summary>
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    public static extern int SHLoadIndirectString(
        string pszSource, StringBuilder pszOutBuf, uint cchOutBuf, IntPtr ppvReserved);

    /// <summary>
    /// Physical-pixel window under a screen point (outside-click dismissal:
    /// distinguishes clicks on our own chrome — lens menu, Features pop,
    /// tray menu — from clicks elsewhere). Returns Zero when none. Never
    /// throws past the P/Invoke (failure surfaces as Zero).
    /// </summary>
    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT point);

    /// <summary>
    /// Drop-down list of a combo (file-type box). False when the combo
    /// cannot be read. <paramref name="pcbi"/>.cbSize must be set by the caller.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref COMBOBOXINFO pcbi);

    [StructLayout(LayoutKind.Sequential)]
    public struct COMBOBOXINFO
    {
        public int cbSize;
        public RECT rcItem;
        public RECT rcButton;
        public uint stateButton;
        public IntPtr hwndCombo;
        public IntPtr hwndItem;
        public IntPtr hwndList;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    /// <summary>
    /// Pointer hotspot in physical pixels (this is a PerMonitorV2 process, so
    /// the value is not DPI-virtualised). The tooltip placement owner reads it
    /// once per tooltip open; failure is the bool, never an exception.
    /// </summary>
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    /// <summary>Child-window enumeration callback. Return true to continue.</summary>
    public delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumChildWindows(IntPtr hWndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern int GetDlgCtrlID(IntPtr hWnd);

    /// <summary>
    /// WM_GETTEXT / WM_SETTEXT with a ceiling. Returns the message result
    /// (GETTEXT char count, SETTEXT nonzero success) or 0 on timeout /
    /// failure / zero hwnd. A hung dialog thread cannot block past
    /// <see cref="MessageTimeoutMs"/>. Never throws.
    /// </summary>
    public static int SendMessageText(IntPtr hWnd, uint msg, IntPtr wParam, StringBuilder lParam)
    {
        try
        {
            if (hWnd == IntPtr.Zero || lParam is null)
                return 0;
            IntPtr ok = SendMessageTimeout(
                hWnd, msg, wParam, lParam,
                SMTO_NORMAL | SMTO_ABORTIFHUNG, MessageTimeoutMs, out IntPtr result);
            return ok == IntPtr.Zero ? 0 : unchecked((int)(nint)result);
        }
        catch
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
}
