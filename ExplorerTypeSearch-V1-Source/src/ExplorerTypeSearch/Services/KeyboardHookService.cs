using System.Runtime.InteropServices;
using System.Text;

namespace ExplorerTypeSearch.Services;

public sealed class KeyboardHookService : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    // KBDLLHOOKSTRUCT.flags bit: Alt was down AT EVENT TIME.
    private const uint LLKHF_ALTDOWN = 0x20;
    // KBDLLHOOKSTRUCT layout: vkCode(0) scanCode(4) flags(8) time(12) extra(16).
    private const int FlagsOffset = 8;

    private IntPtr _hook;
    private HookProc? _proc;
    private Action<KeyboardEvent>? _dispatch;
    private Func<KeyPress, bool>? _sessionOwnsKey;

    /// <summary>
    /// Installs the hook. <paramref name="dispatch"/> receives captured key
    /// events and MUST be non-blocking (enqueue only, e.g. Dispatcher.BeginInvoke):
    /// it runs on the system hook thread and must return promptly so the
    /// input chain is never stalled. <paramref name="sessionOwnsKey"/> is a
    /// fast pure predicate (see <see cref="KeyOwnershipPolicy"/>): while it
    /// returns true for a press, the key is both dispatched (so the session
    /// acts on it) and swallowed (so Explorer does not ALSO act on it).
    /// Everything else passes through via CallNextHookEx untouched.
    /// The callback performs only O(1) user32 reads (vk + 4 modifier probes)
    /// plus the two calls above — no ToUnicode, COM, Everything, WPF, disk
    /// I/O, logging, waits, sleeps, or classification.
    /// </summary>
    public void Start(Action<KeyboardEvent> dispatch, Func<KeyPress, bool>? sessionOwnsKey = null)
    {
        if (_hook != IntPtr.Zero) return;

        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _sessionOwnsKey = sessionOwnsKey;
        _proc = HookCallback;
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        using var module = process.MainModule!;
        _hook = NativeMethods.SetWindowsHookEx(
            WH_KEYBOARD_LL,
            _proc,
            NativeMethods.GetModuleHandle(module.ModuleName),
            0);

        if (_hook == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // Extremely lightweight by contract: capture the virtual-key code
        // only (vkCode is the first field), probe the modifier state
        // (synchronous user32 reads + the event's own Alt flag — no
        // blocking, no COM), hand both to the non-blocking dispatch/
        // ownership targets, and return. No ToUnicode, COM, Everything, WPF,
        // disk I/O, logging, waits, sleeps, or classification here — all of
        // that happens on the dispatcher.
        // CallNextHookEx must ALWAYS run so keystrokes pass through untouched
        // even if dispatch fails, EXCEPT for session-owned keys (typing
        // keys + Up/Down/Delete/Enter/Backspace and exact Ctrl+A while a
        // session owns them — see KeyOwnershipPolicy).
        if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
        {
            try
            {
                int vk = Marshal.ReadInt32(lParam);
                var press = new KeyPress(
                    vk, IsDown(VK_CONTROL), IsAltDown(lParam), IsDown(VK_LWIN) || IsDown(VK_RWIN));
                // The dispatch event carries the same press-time modifier
                // snapshot (for exact-chord decisions like Ctrl+A); the
                // ownership predicate keeps its own KeyPress copy.
                _dispatch?.Invoke(KeyboardEvent.FromVirtualKey(vk, press.Ctrl, press.Alt, press.Win));
                if (_sessionOwnsKey?.Invoke(press) == true)
                    return (IntPtr)1;
            }
            catch
            {
                // The input chain outranks diagnostics: dispatch is specified
                // non-blocking (BeginInvoke), so an exception here means the
                // dispatcher is tearing down. Swallowing is the documented,
                // narrow exception to the no-swallow rule — the alternative
                // is freezing the user's keyboard.
            }
        }

        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool IsDown(int vk) => (NativeMethods.GetKeyState(vk) & 0x8000) != 0;

    /// <summary>
    /// Alt state = event-time flag OR live key state. The KBDLLHOOKSTRUCT
    /// LLKHF_ALTDOWN bit is sampled by the system when the event is injected;
    /// GetKeyState alone can misread a modifier that was held during the
    /// press but released before our callback runs (observed live with
    /// synthetic Alt+Enter on a loaded box: Alt misread as up → session
    /// wrongly activated instead of passing Properties through). Either
    /// source reporting down means down.
    /// </summary>
    private static bool IsAltDown(IntPtr lParam)
    {
        try
        {
            if (((uint)Marshal.ReadInt32(lParam, FlagsOffset) & LLKHF_ALTDOWN) != 0)
                return true;
        }
        catch { }
        return IsDown(VK_MENU);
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
        _sessionOwnsKey = null;
    }

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern short GetKeyState(int nVirtKey);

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

public sealed record KeyboardEvent(
    int VirtualKey,
    bool IsEscape,
    bool IsBackspace,
    bool IsEnter,
    bool IsUp,
    bool IsDown,
    // Modifier snapshot captured by the hook AT PRESS TIME (see Start call
    // site). Default false keeps existing constructions/tests compiling.
    // Translate() intentionally still reads LIVE state for character
    // mapping; these exist only for exact-chord decisions (Ctrl+A query
    // select) that need the press-time truth, not a later sample.
    bool Ctrl = false,
    bool Alt = false,
    bool Win = false,
    // Arrow/edit flags for session-owned editing keys (Left/Right/Delete)
    // plus session-owned jump keys (Home/End: first/last OUR result).
    // Trailing optionals: existing constructions keep compiling.
    bool IsLeft = false,
    bool IsRight = false,
    bool IsDelete = false,
    bool IsHome = false,
    bool IsEnd = false)
{
    public static KeyboardEvent FromVirtualKey(
        int vk, bool ctrl = false, bool alt = false, bool win = false) => new(
        vk,
        vk == 0x1B,
        vk == 0x08,
        vk == 0x0D,
        vk == 0x26,
        vk == 0x28,
        ctrl,
        alt,
        win,
        vk == 0x25,
        vk == 0x27,
        vk == 0x2E,
        vk == 0x24,
        vk == 0x23);

    public (char? Character, bool IsPrintable, bool IsModified) Translate()
    {
        bool ctrl = (Native.GetKeyState(0x11) & 0x8000) != 0;
        bool alt = (Native.GetKeyState(0x12) & 0x8000) != 0;
        bool win = (Native.GetKeyState(0x5B) & 0x8000) != 0 || (Native.GetKeyState(0x5C) & 0x8000) != 0;
        bool modified = ctrl || alt || win;
        if (modified) return (null, false, true);

        var state = new byte[256];
        Native.GetKeyboardState(state);
        var sb = new StringBuilder(4);
        int rc = Native.ToUnicode((uint)VirtualKey, Native.MapVirtualKey((uint)VirtualKey, 0), state, sb, sb.Capacity, 0);
        if (rc <= 0) return (null, false, false);

        char c = sb[0];
        return (char.IsControl(c) ? null : c, !char.IsControl(c), false);
    }

    private static class Native
    {
        [DllImport("user32.dll")]
        public static extern short GetKeyState(int nVirtKey);

        [DllImport("user32.dll")]
        public static extern bool GetKeyboardState(byte[] lpKeyState);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ToUnicode(uint wVirtKey, uint wScanCode, byte[] lpKeyState, [Out] StringBuilder pwszBuff, int cchBuff, uint wFlags);
    }
}
