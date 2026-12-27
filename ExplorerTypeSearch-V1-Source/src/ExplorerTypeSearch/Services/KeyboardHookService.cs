using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

public sealed class KeyboardHookService : GlobalHook
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_SHIFT = 0x10;
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;
    // KBDLLHOOKSTRUCT.flags bit: Alt was down AT EVENT TIME.
    private const uint LLKHF_ALTDOWN = 0x20;
    // KBDLLHOOKSTRUCT layout: vkCode(0) scanCode(4) flags(8) time(12) extra(16).
    private const int FlagsOffset = 8;

    private Action<KeyboardEvent>? _dispatch;
    private Func<KeyPress, bool>? _sessionOwnsKey;

    /// <summary>
    /// Installs the hook. <paramref name="dispatch"/> receives captured key
    /// events and MUST be non-blocking (enqueue only, e.g. Dispatcher.BeginInvoke):
    /// it runs on the system hook thread and must return promptly so the
    /// input chain is never stalled. <paramref name="sessionOwnsKey"/> is a
    /// fast O(1) predicate (see <see cref="KeyOwnershipPolicy"/> plus the
    /// caller's foreground gate <c>SessionDismissalPolicy.IsForegroundOnSession</c>):
    /// while it returns true for a press, the key is both dispatched (so the
    /// session acts on it) and swallowed (so Explorer does not ALSO act on
    /// it). It may read cheap user32 state (foreground root) but must stay
    /// non-blocking. Everything else passes through via CallNextHookEx untouched.
    /// The callback performs only O(1) user32 reads (vk + 4 modifier probes)
    /// plus the two calls above — no ToUnicode, COM, Everything, WPF, disk
    /// I/O, logging, waits, sleeps, or classification.
    /// </summary>
    public void Start(Action<KeyboardEvent> dispatch, Func<KeyPress, bool>? sessionOwnsKey = null)
    {
        if (IsInstalled) return;

        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _sessionOwnsKey = sessionOwnsKey;
        Install(WH_KEYBOARD_LL, HookCallback);
    }

    private static long _swallowedKeys;

    /// <summary>
    /// Keys swallowed so far. Hooks installed before this one never see those
    /// keys, so the double-tap shortcut reads this to know a key was typed.
    /// </summary>
    internal static long SwallowedKeys => Interlocked.Read(ref _swallowedKeys);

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
                // Shift is captured alongside (press-time truth for Delete vs
                // Shift+Delete): it stays OUT of KeyPress (TDD §7.3 Shift is
                // transparent for ownership — both Delete variants are
                // swallowed for timing control) and travels on the event.
                bool shift = IsDown(VK_SHIFT);
                // The dispatch event carries the same press-time modifier
                // snapshot (for exact-chord decisions like Ctrl+A); the
                // ownership predicate keeps its own KeyPress copy.
                // Stopwatch ticks are O(1) and allocation-free: stamping the
                // press time here (never logging — forbidden on this thread)
                // is what lets the dispatcher report true keypress→pixels
                // latency instead of the session.start→popup.show middle
                // slice that understates perceived show/hide time.
                long hookTimestamp = Stopwatch.GetTimestamp();
                _dispatch?.Invoke(KeyboardEvent.FromVirtualKey(vk, press.Ctrl, press.Alt, press.Win, hookTimestamp, shift));
                if (_sessionOwnsKey?.Invoke(press) == true)
                {
                    Interlocked.Increment(ref _swallowedKeys);
                    return (IntPtr)1;
                }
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

        return Chain(nCode, wParam, lParam);
    }

    // GetAsyncKeyState, not GetKeyState. The hook runs on the listener
    // thread, and GetKeyState only sees keys that thread has pumped.
    private static bool IsDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;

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

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _dispatch = null;
        _sessionOwnsKey = null;
    }
}

/// <summary>
/// One key-down as the hook saw it. A <c>readonly record struct</c> on purpose:
/// this is built inside the low-level hook callback, where the documented
/// failure mode of being slow is that Windows removes the hook silently and
/// permanently (there is no way for the app to detect it). A reference type
/// would allocate per keystroke and could trigger a GC while the callback is
/// holding up the system-wide input chain; a struct never allocates. It is
/// ~32 bytes, so copying it is far cheaper than a heap allocation.
/// </summary>
public readonly record struct KeyboardEvent(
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
    bool IsEnd = false,
    // Stopwatch ticks captured on the hook thread AT PRESS TIME (see
    // HookCallback). 0 = unknown (synthetic/test events). Lets the
    // dispatcher compute true keypress→action latency: hook→dispatch wait,
    // classification, ShowFor, and first presented frame are otherwise all
    // unlogged, so session.start→popup.show alone understates the
    // user-perceived show/hide time. Ticks only — never wall-clock or keys.
    long HookTimestamp = 0,
    // Shift state AT PRESS TIME (see HookCallback). Shift stays transparent
    // everywhere else (TDD §7.3: never a modifier for printables/session
    // ownership) — its sole consumer is Delete vs Shift+Delete (recycle vs
    // permanent) in KeyDispatchPolicy. Default false keeps existing
    // constructions/tests compiling.
    bool Shift = false)
{
    public static KeyboardEvent FromVirtualKey(
        int vk, bool ctrl = false, bool alt = false, bool win = false, long hookTimestamp = 0, bool shift = false) => new(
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
        vk == 0x23,
        hookTimestamp,
        shift);

    public (char? Character, bool IsPrintable, bool IsModified) Translate()
    {
        // Press-time modifiers, captured on the listener thread. Re-reading
        // GetKeyState here would see the screen thread, which does not.
        if (Ctrl || Alt || Win)
            return (null, false, true);

        var state = new byte[256];
        for (int vk = 0; vk < 256; vk++)
        {
            if ((NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0)
                state[vk] = 0x80;
        }
        if (Shift)
            state[0x10] = 0x80;
        // Caps, Num, and Scroll toggles are global. The down bit stays from
        // the async read above.
        state[0x14] = (byte)(state[0x14] | (NativeMethods.GetKeyState(0x14) & 1));
        state[0x90] = (byte)(state[0x90] | (NativeMethods.GetKeyState(0x90) & 1));
        state[0x91] = (byte)(state[0x91] | (NativeMethods.GetKeyState(0x91) & 1));

        var sb = new StringBuilder(4);
        int rc = Native.ToUnicode((uint)VirtualKey, Native.MapVirtualKey((uint)VirtualKey, 0), state, sb, sb.Capacity, 0);
        if (rc <= 0) return (null, false, false);

        char c = sb[0];
        return (char.IsControl(c) ? null : c, !char.IsControl(c), false);
    }

    private static class Native
    {
        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int ToUnicode(uint wVirtKey, uint wScanCode, byte[] lpKeyState, [Out] StringBuilder pwszBuff, int cchBuff, uint wFlags);
    }
}
