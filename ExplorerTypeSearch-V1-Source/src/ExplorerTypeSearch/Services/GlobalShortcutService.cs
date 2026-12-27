using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole owner of Global Search's global shortcut (owner requirement
/// 2026-11-11: a user-defined hotkey, e.g. "Ctrl twice"). Two mechanisms,
/// because Windows offers no single API for both shapes:
/// <list type="bullet">
/// <item>a CHORD (<c>ctrl+alt+space</c>) uses <c>RegisterHotKey</c> on the
/// screen thread's window — no hook, no key observation at all;</item>
/// <item>a DOUBLE TAP (<c>double-ctrl</c>) needs a low-level keyboard hook,
/// because no registration can express "tap the modifier twice". That hook
/// is strictly observational: it always chains (never swallows) and it runs
/// on the shared <see cref="ListenerThread"/>, never the screen thread.</item>
/// </list>
/// While the component is off, nothing is registered and the hook is down.
/// Every failure is fail-soft: Global Search stays reachable from the lens and
/// tray, and one Information line records the outcome. Never throws.
/// </summary>
public sealed class GlobalShortcutService : IDisposable
{
    private const int WmHotkey = 0x0312;

    /// <summary>
    /// How often the double-tap hook is put back. Windows silently removes a
    /// low-level hook whose callback misses LowLevelHooksTimeout and leaves the
    /// old handle looking live, so nothing can notice the loss — a busy box
    /// (the Release log carries 0.8-5.0 s key.dispatch stalls) drops the hook
    /// and the hotkey then does nothing until the next resume/unlock re-armed
    /// it. The keyboard and snippet listeners already re-install every second
    /// for exactly this reason (<see cref="FileWindowListener"/>, 
    /// <see cref="SnippetExpander"/>); this is the same rule, same interval.
    /// </summary>
    private const int RepairIntervalMs = 1000;

    private readonly ListenerThread _thread;
    private readonly bool _ownsThread;
    private readonly Action _onTrigger;
    private DoubleTapHook? _hook;
    private System.Threading.Timer? _repair;
    private HwndSource? _source;
    private short _hotkeyId;
    private ShortcutGesture _gesture = ShortcutGesture.Default;
    private bool _active;
    private bool _disposed;

    /// <summary>
    /// Creates the service. <paramref name="listenerThread"/> is supplied by
    /// the composition root (the app already owns one for the typing hook);
    /// null creates a private one that this instance disposes.
    /// </summary>
    public GlobalShortcutService(Action onTrigger, ListenerThread? listenerThread = null)
    {
        _onTrigger = onTrigger ?? throw new ArgumentNullException(nameof(onTrigger));
        _ownsThread = listenerThread is null;
        _thread = listenerThread ?? new ListenerThread();
    }

    /// <summary>True while a gesture is registered and listening.</summary>
    public bool IsActive => _active;

    /// <summary>The gesture currently registered.</summary>
    public ShortcutGesture Gesture => _gesture;

    /// <summary>
    /// Last failure in plain English (null when nothing failed). Drives the
    /// settings row sentence ("That shortcut is used by another app…").
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Applies (or replaces) the gesture. Off tears everything down first, so
    /// switching shapes never leaves a stale registration behind. Returns the
    /// plain-English error, or null on success. A refused gesture never costs
    /// the owner a working shortcut: the previous one is put back before this
    /// returns (docs/Global-Search-Spec.md rule 9). Never throws.
    /// </summary>
    public string? Apply(ShortcutGesture gesture, bool enabled)
    {
        try
        {
            if (_disposed)
                return null;
            ShortcutGesture previous = _gesture;
            bool wasActive = _active;
            string? error = ApplyCore(gesture, enabled);
            if (error is null || !enabled || !wasActive)
                return error;
            // The new gesture was refused (or could not start). Put the one
            // that worked back, so a refused change is never a downgrade to
            // "no shortcut at all".
            _gesture = previous;
            if (ApplyCore(previous, enabled: true) is not null)
                AppLogger.GlobalSearchShortcutSetFailed("restore", 0);
            LastError = error;
            return error;
        }
        catch (Exception ex)
        {
            LastError = "The shortcut could not be set up.";
            AppLogger.Unexpected("shortcut", AppLogger.ErrorCategory(ex));
            return LastError;
        }
    }

    private string? ApplyCore(ShortcutGesture gesture, bool enabled)
    {
        Stop();
        _gesture = gesture ?? ShortcutGesture.Default;
        LastError = null;
        if (!enabled)
            return null;
        if (!_gesture.IsValid())
        {
            _gesture = ShortcutGesture.Default;
            LastError = "That shortcut is not allowed. Using Ctrl Ctrl.";
        }

        if (_gesture.IsDoubleTap)
            return StartDoubleTap();
        return StartChord();
    }

    /// <summary>Tears the registration down (component off, exit, resume).</summary>
    public void Stop()
    {
        try
        {
            StopRepair();
            if (_hotkeyId != 0 && _source is not null)
            {
                try { Native.UnregisterHotKey(_source.Handle, _hotkeyId); } catch { }
            }
            _hotkeyId = 0;
            if (_source is not null)
            {
                try { _source.RemoveHook(OnWindowMessage); } catch { }
                try { _source.Dispose(); } catch { }
                _source = null;
            }
            StopHook();
            _active = false;
        }
        catch { }
    }

    /// <summary>
    /// Re-installs whatever was active (used after sleep/unlock, where
    /// Windows drops a low-level hook silently). Never throws.
    /// </summary>
    public void Repair()
    {
        try
        {
            if (!_active)
                return;
            Apply(_gesture, enabled: true);
        }
        catch { }
    }

    private string? StartChord()
    {
        try
        {
            if (_thread is not null && _ownsThread)
                _thread.Start();
            _source = new HwndSource(new HwndSourceParameters("SwiftLocateGlobalSearchHotkey")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ParentWindow = Native.HwndMessage,
            });
            _source.AddHook(OnWindowMessage);
            _hotkeyId = 1;
            bool ok = Native.RegisterHotKey(
                _source.Handle, _hotkeyId,
                (uint)_gesture.ModifierMask() | Native.ModNoRepeat,
                (uint)_gesture.FinalVirtualKey());
            if (!ok)
            {
                int error = Marshal.GetLastWin32Error();
                Stop();
                LastError = "That shortcut is used by another app — try another.";
                AppLogger.GlobalSearchShortcutSetFailed("registered", error);
                return LastError;
            }
            _active = true;
            LastError = null;
            AppLogger.GlobalSearchShortcutArmed("chord");
            return null;
        }
        catch (Exception ex)
        {
            Stop();
            // Could not even build the message window (no WPF dispatcher, or
            // a refused desktop): say what to do, not what broke.
            LastError = "That shortcut could not be registered here. Try another.";
            AppLogger.GlobalSearchShortcutSetFailed("register", 0);
            AppLogger.Unexpected("shortcut", AppLogger.ErrorCategory(ex));
            return LastError;
        }
    }

    private string? StartDoubleTap()
    {
        try
        {
            if (_thread is not null && _ownsThread)
                _thread.Start();
            _hook = new DoubleTapHook(_gesture.DoubleTapModifier, () => Trigger());
            _hook.Start(_thread!);
            StartRepair();
            _active = true;
            LastError = null;
            AppLogger.GlobalSearchShortcutArmed("hook");
            return null;
        }
        catch (Exception ex)
        {
            StopRepair();
            StopHook();
            LastError = "The shortcut listener could not start.";
            AppLogger.GlobalSearchShortcutSetFailed("hook", 0);
            AppLogger.Unexpected("shortcut", AppLogger.ErrorCategory(ex));
            return LastError;
        }
    }

    private void StopHook()
    {
        try
        {
            _hook?.Dispose();
        }
        catch { }
        _hook = null;
    }

    /// <summary>
    /// Arms the one-second hook repair (the double-tap shape only; a chord is a
    /// RegisterHotKey registration that Windows does not drop). Idempotent.
    /// Never throws.
    /// </summary>
    private void StartRepair()
    {
        if (_repair is not null)
            return;
        try
        {
            _repair = new System.Threading.Timer(
                _ =>
                {
                    try
                    {
                        // Re-install on the listener thread that owns the hook,
                        // exactly like FileWindowListener/SnippetExpander: a
                        // Restart from the wrong thread would move the hook and
                        // let a busy screen drop it again.
                        _thread.Post(RepairHook);
                    }
                    catch { }
                },
                null,
                RepairIntervalMs,
                RepairIntervalMs);
        }
        catch { }
    }

    private void StopRepair()
    {
        try
        {
            _repair?.Dispose();
        }
        catch { }
        _repair = null;
    }

    /// <summary>
    /// Puts a silently dropped double-tap hook back. Windows keeps the old
    /// handle non-zero, so this is the only way to notice the loss. Never throws.
    /// </summary>
    private void RepairHook()
    {
        if (_disposed || !_active)
            return;
        try { _hook?.Restart(); }
        catch (Exception ex) { AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
    }

    private void Trigger()
    {
        try
        {
            if (_disposed)
                return;
            // NEVER touch the dispatcher from inside a low-level hook
            // callback. Opening Global Search keeps the UI thread busy, and a
            // late hook callback is silently REMOVED by Windows
            // (LowLevelHooksTimeout) — that is why the second Ctrl tap did
            // nothing after the first open. Hand the work to the pool so the
            // callback always returns immediately.
            ThreadPool.QueueUserWorkItem(_ => RunTrigger());
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("shortcut", AppLogger.ErrorCategory(ex));
        }
    }

    private void RunTrigger()
    {
        try
        {
            if (_disposed)
                return;
            // Off the hook thread on purpose (see Trigger): one Information
            // line per press, so the Release log can tell "the hook never saw
            // it" from "it fired but the window did not open".
            AppLogger.GlobalSearchShortcutFired();
            _onTrigger();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("shortcut", AppLogger.ErrorCategory(ex));
        }
    }

    private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        try
        {
            if (msg == WmHotkey && wParam == (IntPtr)_hotkeyId)
            {
                handled = true;
                Trigger();
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        try
        {
            _disposed = true;
            Stop();
            if (_ownsThread)
                _thread.Dispose();
        }
        catch { }
    }

    /// <summary>
    /// Low-level keyboard hook that watches ONE modifier and reports a clean
    /// double tap. Observational by construction: the callback always chains,
    /// and it performs only O(1) reads plus the pure
    /// <see cref="DoubleTapDetector"/> decision. Modifier and other-key
    /// state come from the same thread-local style the typing hook uses.
    /// </summary>
    private sealed class DoubleTapHook : GlobalHook
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WmKeyDown = 0x0100;
        private const int WmSysKeyDown = 0x0104;
        private const int WmKeyUp = 0x0101;
        private const int WmSysKeyUp = 0x0105;

        private static readonly int[] Modifiers =
            [ShortcutGesture.VkControl, ShortcutGesture.VkShift, ShortcutGesture.VkMenu, 0x5B, 0x5C];

        private readonly DoubleTapDetector _detector;
        private readonly Action _fire;
        private ListenerThread? _thread;

        public DoubleTapHook(int modifierVk, Action fire)
        {
            _detector = new DoubleTapDetector(modifierVk);
            _fire = fire;
        }

        public void Start(ListenerThread thread)
        {
            _thread = thread;
            thread.Invoke(() => Install(WH_KEYBOARD_LL, Callback));
        }

        public new void Dispose()
        {
            try
            {
                if (_thread is not null)
                {
                    try { _thread.Invoke(Unhook); } catch { }
                }
                else
                {
                    Unhook();
                }
            }
            catch { }
            base.Dispose();
        }

        private void Unhook() => Pause();

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int message = (int)wParam;
                    bool isDown = message is WmKeyDown or WmSysKeyDown;
                    bool isUp = message is WmKeyUp or WmSysKeyUp;
                    if (isDown || isUp)
                    {
                        // A low-level hook reports the SIDE-SPECIFIC key
                        // (VK_LCONTROL 0xA2 for the left Ctrl key), while the
                        // gesture model uses the generic VK_CONTROL. Without
                        // normalizing, no Ctrl/Shift/Alt tap could ever match
                        // the detector (the shortcut silently never fired).
                        int vk = ShortcutGesture.NormalizeModifierVirtualKey(
                            Marshal.ReadInt32(lParam));
                        Observe(vk, isDown);
                    }
                }
                catch
                {
                    // The input chain outranks diagnostics: always chain.
                }
            }
            return Chain(nCode, wParam, lParam);
        }

        private void Observe(int vk, bool isDown)
        {
            bool isModifier = Modifiers.Contains(vk);
            if (isDown && !isModifier)
            {
                // A real key was typed: a held modifier was used as one.
                _detector.OnOtherKeyPressed();
                return;
            }
            if (isDown && vk != _detector.ModifierVirtualKey && IsHeld(vk))
            {
                _detector.OnOtherModifierHeld();
                return;
            }
            if (vk != _detector.ModifierVirtualKey)
                return;
            _detector.SyncSwallowedKeys(KeyboardHookService.SwallowedKeys);
            long ticks = Stopwatch.GetTimestamp();
            bool fired = _detector.Observe(new ModifierEvent(vk, isDown, ticks));
            AppLogger.GlobalSearchShortcutObserved(isDown, _detector.IsArmed, fired);
            if (fired)
                _fire();
        }

        private static bool IsHeld(int vk) =>
            (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;
    }

    private static class Native
    {
        public const uint ModNoRepeat = 0x4000;
        public static readonly IntPtr HwndMessage = new(-3);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
