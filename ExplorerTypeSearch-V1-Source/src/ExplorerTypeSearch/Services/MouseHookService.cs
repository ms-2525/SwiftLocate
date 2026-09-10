using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>Which mouse button went down (low-level hook observation only).</summary>
public enum MouseButton
{
    Left,
    Right,
    Middle,
    X,
}

/// <summary>
/// One observed button-down: physical-pixel cursor position plus button.
/// </summary>
public sealed record MouseClickEvent(int X, int Y, MouseButton Button);

/// <summary>
/// Process-wide low-level mouse observer (WH_MOUSE_LL — same no-injection
/// family as <see cref="KeyboardHookService"/>: our own process receives the
/// events, nothing is injected into other processes). OBSERVES ONLY: unlike
/// the keyboard hook it can never swallow — every event flows to
/// CallNextHookEx unconditionally, so clicks always reach their target.
/// <para/>
/// The callback captures only the cursor position + button from the
/// MSLLHOOKSTRUCT (two O(1) reads — the point already arrives in physical
/// pixels, no GetCursorPos needed) and hands them to the non-blocking
/// dispatch target; classification, popup hit-testing and dismissal all
/// happen on the dispatcher. No COM, WPF, disk I/O, logging, waits, or
/// sleeps here. Button-UP, moves and wheel events are ignored at the
/// callback (wheel scrolling must never dismiss a session).
/// </summary>
public sealed class MouseHookService : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int WM_XBUTTONDOWN = 0x020B;
    // MSLLHOOKSTRUCT layout: pt.x(0) pt.y(4) mouseData(8) flags(12) time(16) extra(20).
    private const int PointXOffset = 0;
    private const int PointYOffset = 4;

    private IntPtr _hook;
    private HookProc? _proc;
    private Action<MouseClickEvent>? _dispatch;
    private Func<bool>? _isActive;

    /// <summary>
    /// Installs the hook. <paramref name="dispatch"/> receives button-down
    /// events and MUST be non-blocking (enqueue only, e.g.
    /// Dispatcher.BeginInvoke). <paramref name="isActive"/> is a fast
    /// volatile read (e.g. session-active flag): while idle, clicks are not
    /// even dispatched, so the hook costs one boolean read per click when
    /// the app has nothing to dismiss.
    /// </summary>
    public void Start(Action<MouseClickEvent> dispatch, Func<bool>? isActive = null)
    {
        if (_hook != IntPtr.Zero) return;

        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _isActive = isActive;
        _proc = HookCallback;
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _hook = NativeMethods.SetWindowsHookEx(
            WH_MOUSE_LL,
            _proc,
            NativeMethods.GetModuleHandle(module.ModuleName),
            0);

        if (_hook == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // Observe-only: capture point + button, dispatch, ALWAYS chain.
        // The try/catch mirrors KeyboardHookService — the input chain
        // outranks diagnostics (a throwing dispatch means teardown is in
        // progress; freezing the user's mouse is never acceptable).
        if (nCode >= 0 && _isActive?.Invoke() == true)
        {
            MouseButton? button = ((int)wParam) switch
            {
                WM_LBUTTONDOWN => MouseButton.Left,
                WM_RBUTTONDOWN => MouseButton.Right,
                WM_MBUTTONDOWN => MouseButton.Middle,
                WM_XBUTTONDOWN => MouseButton.X,
                _ => null,
            };
            if (button.HasValue)
            {
                try
                {
                    int x = Marshal.ReadInt32(lParam, PointXOffset);
                    int y = Marshal.ReadInt32(lParam, PointYOffset);
                    _dispatch?.Invoke(new MouseClickEvent(x, y, button.Value));
                }
                catch
                {
                }
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        _proc = null;
        _dispatch = null;
        _isActive = null;
    }

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    private static class NativeMethods
    {
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string? lpModuleName);
    }
}
