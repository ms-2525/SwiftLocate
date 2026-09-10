using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Foreground-change watcher (EVENT_SYSTEM_FOREGROUND via SetWinEventHook —
/// no injection: with WINEVENT_OUTOFCONTEXT the system posts the events to
/// OUR thread's queue, nothing runs inside other processes). Lets the app
/// end a session the moment attention leaves the session window (Alt+Tab,
/// taskbar switch, Win/Start, dialogs, lock) instead of discovering it on
/// the next keystroke.
/// <para/>
/// Install on the UI thread (AppController.Start runs there): OUTOFCONTEXT
/// delivery targets the installing thread's message queue, and WPF pumps
/// one. The callback captures only the foreground HWND (O(1)) and hands it
/// to the non-blocking dispatch target; GA_ROOT resolution + the dismissal
/// decision happen on the dispatcher. Own-process foreground events are NOT
/// filtered: our only foreground-capable window is the tray menu, and a
/// session open behind it should still end. Never throws out of the
/// callback (a WinEventProc has no chain to protect, but an exception
/// crossing the native boundary is fatal — so it cannot happen).
/// </summary>
public sealed class ForegroundWatcherService : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const int OBJID_WINDOW = 0x00000000;

    private IntPtr _hook;
    private WinEventProc? _proc;
    private Action<IntPtr>? _dispatch;
    private Func<bool>? _isActive;

    /// <summary>
    /// Installs the watcher. <paramref name="dispatch"/> receives foreground
    /// window handles and MUST be non-blocking (enqueue only, e.g.
    /// Dispatcher.BeginInvoke). <paramref name="isActive"/> gates dispatch
    /// the same way as the hooks (no session → no work).
    /// </summary>
    public void Start(Action<IntPtr> dispatch, Func<bool>? isActive = null)
    {
        if (_hook != IntPtr.Zero) return;

        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _isActive = isActive;
        _proc = WinEventCallback;
        _hook = NativeMethods.SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);

        if (_hook == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    private void WinEventCallback(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        // Foreground window-changes only (idObject == OBJID_WINDOW skips
        // object-level events some providers emit under this event).
        if (eventType != EVENT_SYSTEM_FOREGROUND || idObject != OBJID_WINDOW || hwnd == IntPtr.Zero)
            return;
        if (_isActive?.Invoke() != true)
            return;
        try
        {
            _dispatch?.Invoke(hwnd);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
        _proc = null;
        _dispatch = null;
        _isActive = null;
    }

    private delegate void WinEventProc(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    private static class NativeMethods
    {
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWinEventHook(
            uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventProc lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWinEvent(IntPtr hWinEvent);
    }
}
