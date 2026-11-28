using System.Diagnostics;
using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The Win32 host for system-wide text expansion (docs/Snippets-Logic.md).
/// Owns ONE always-on observational keyboard hook on its own
/// <see cref="ListenerThread"/> while the master switch is ON: it resolves the
/// typed character, feeds <see cref="SnippetEngine"/>, and hands a completed
/// trigger to the thread pool for injection. The hook NEVER swallows — the
/// target app keeps every typed character and receives Backspace + the
/// expansion afterwards.
/// Matching rules live in <see cref="SnippetMatcher"/> / <see cref="SnippetEngine"/>;
/// this type only resolves characters, guards the context, and injects.
/// Never throws into the hook chain.
/// </summary>
public interface ISnippetExpander : IDisposable
{
    /// <summary>Starts the listener thread (no hook yet) and applies the saved switch.</summary>
    void Start();

    /// <summary>Turns the global hook on or off and persists nothing.</summary>
    void SetEnabled(bool enabled);

    /// <summary>Replaces the snippets the engine matches against.</summary>
    void SetSnippets(IReadOnlyList<SnippetItem>? items);

    /// <summary>
    /// A mouse click happened somewhere (docs/Snippets-Logic.md Rule 5: any
    /// click clears the typed tail, even inside the same control). Forgets the
    /// buffer on the listener thread; never throws.
    /// </summary>
    void NotifyExternalClick();
}

/// <summary>
/// Production <see cref="ISnippetExpander"/>. Construction allocates no hook;
/// <see cref="Start"/> creates the listener thread and installs the hook only
/// when the master switch is on. Tests never construct this type (a low-level
/// hook would touch the desktop); they prove the pure engine instead.
/// </summary>
public sealed class SnippetExpander : ISnippetExpander
{
    /// <summary>Wait before injection, so the target app settles the trigger's last key.</summary>
    public const int TriggerSettleMs = 20;

    private const int VkBack = 0x08;
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkLShift = 0xA0;
    private const int VkRShift = 0xA1;
    private const int VkMenu = 0x12;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    private readonly Func<bool>? _ownSurfaceActive;
    private readonly Func<string?, string?, bool> _inject;
    private readonly Action? _onExpanded;
    private readonly ListenerThread _thread;
    private readonly bool _ownsThread;
    private readonly SnippetHook _hook = new();
    private readonly SnippetEngine _engine = new();
    private System.Threading.Timer? _repair;
    private SnippetContext _context;
    private volatile bool _enabled;
    private bool _started;
    private bool _hookStarted;
    private volatile bool _disposed;

    /// <summary>
    /// Creates the expander. Never throws.
    /// </summary>
    /// <param name="ownSurfaceActive">
    /// Answers "is one of SwiftLocate's focus-less surfaces owning the
    /// keyboard right now?" (search list, folder panel filter, lens menu) and
    /// must be cheap.
    /// </param>
    /// <param name="inject">Production <see cref="SnippetInjector.Inject"/>.</param>
    /// <param name="thread">Listener thread; tests may supply a fake.</param>
    /// <param name="onExpanded">
    /// Runs once after a successful injection (production: the chime). Audio
    /// is never allowed to affect the expansion, so it is invoked in a
    /// swallowed try.
    /// </param>
    public SnippetExpander(
        Func<bool>? ownSurfaceActive = null,
        Func<string?, string?, bool>? inject = null,
        ListenerThread? thread = null,
        Action? onExpanded = null)
    {
        _ownSurfaceActive = ownSurfaceActive;
        _inject = inject ?? SnippetInjector.Inject;
        _onExpanded = onExpanded;
        _ownsThread = thread is null;
        _thread = thread ?? new ListenerThread();
    }

    /// <summary>
    /// Starts the listener thread and applies the saved switch. Fail-soft: a
    /// refused hook is logged and the app keeps running (the repair timer
    /// retries while the switch is on). Never throws.
    /// </summary>
    public void Start()
    {
        if (_disposed || _started)
            return;
        try
        {
            _thread.Start();
        }
        catch (Exception ex)
        {
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            return;
        }
        _started = true;
        if (_enabled)
            Enable();
    }

    /// <summary>Applies the master switch. Never throws.</summary>
    public void SetEnabled(bool enabled)
    {
        if (_disposed)
            return;
        _enabled = enabled;
        if (!_started)
            return;
        if (enabled)
            Enable();
        else
            Disable();
    }

    /// <summary>Replaces the match list (no effect on the installed hook).</summary>
    public void SetSnippets(IReadOnlyList<SnippetItem>? items) => _engine.SetItems(items);

    /// <summary>
    /// A mouse click happened somewhere: forget the typed tail on the
    /// listener thread (the engine lives there; posting keeps one writer).
    /// Cheap when the switch is off (one volatile read, no post). Never throws.
    /// </summary>
    public void NotifyExternalClick()
    {
        if (_disposed || !_enabled)
            return;
        try
        {
            _thread.Post(() =>
            {
                try
                {
                    if (!_enabled || _disposed)
                        return;
                    _engine.Clear();
                }
                catch { }
            });
        }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _enabled = false;
        StopRepair();
        try
        {
            _thread.Post(() =>
            {
                try { _hook.Pause(); } catch { }
                _engine.Reset();
            });
        }
        catch { }
        // Only the thread this instance created may be disposed; an injected
        // listener thread belongs to its owner (same rule as the sibling
        // listeners).
        if (_ownsThread)
        {
            try { _thread.Dispose(); } catch { }
        }
        try { _hook.Dispose(); } catch { }
    }

    private void Enable()
    {
        _thread.Post(() =>
        {
            try
            {
                if (!_enabled || _disposed)
                    return;
                // Start the repair timer FIRST: a refused install must be
                // retried, not left silent until the process restarts.
                StartRepair();
                if (!_hookStarted)
                {
                    _hook.Start(OnKey);
                    _hookStarted = true;
                }
                else
                {
                    _hook.Restart();
                }
                _engine.Reset();
            }
            catch (Exception ex)
            {
                AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            }
        });
    }

    private void Disable()
    {
        _thread.Post(() =>
        {
            try
            {
                StopRepair();
                _hook.Pause();
                _engine.Reset();
            }
            catch { }
        });
    }

    private void StartRepair()
    {
        if (_repair is not null)
            return;
        _repair = new System.Threading.Timer(
            _ =>
            {
                try { _thread.Post(Repair); } catch { }
            },
            null,
            1000,
            1000);
    }

    private void StopRepair()
    {
        try
        {
            _repair?.Dispose();
            _repair = null;
        }
        catch { }
    }

    /// <summary>Puts a silently dropped hook back while the switch is on.</summary>
    private void Repair()
    {
        if (!_enabled || _disposed)
            return;
        try { _hook.Restart(); }
        catch (Exception ex) { AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
    }

    /// <summary>
    /// One key-down from the hook thread. Deliberately O(1): a few user32
    /// reads, one character resolve, and a thread-pool hand-off on a match —
    /// no logging, no I/O, no dispatcher work.
    /// </summary>
    private void OnKey(int virtualKey, long extraInfo)
    {
        try
        {
            if (!_enabled || _disposed)
                return;
            // Our own injected output: never typed into the buffer, so an
            // expansion whose text recreates its trigger fires exactly once.
            // The buffer is cleared here too (not only by the engine's own
            // reset) so the marker contract holds on its own.
            if ((ulong)extraInfo == SnippetInjector.Marker)
            {
                _engine.Clear();
                return;
            }
            if (IsDown(VkControl) || IsDown(VkMenu) || IsDown(VkLWin) || IsDown(VkRWin))
            {
                _engine.Clear();
                return;
            }
            // Our focus-less surfaces are our own UI, not the app's text.
            if (_ownSurfaceActive?.Invoke() == true)
            {
                _engine.Clear();
                return;
            }
            SnippetContext context = ReadContext();
            if (context != _context)
            {
                _context = context;
                _engine.Clear();
            }
            if (IsOwnProcess(context.Foreground))
            {
                _engine.Clear();
                return;
            }
            // Rule 5: Shift is transparent. A Shift key-down must not clear the
            // tail, or an @gm@ trigger (whose last @ needs Shift) could never
            // fire on a normal keyboard.
            if (IsShiftKey(virtualKey))
                return;

            KeyboardEvent key = KeyboardEvent.FromVirtualKey(
                virtualKey,
                hookTimestamp: Stopwatch.GetTimestamp(),
                shift: IsDown(VkShift));
            (char? Character, bool IsPrintable, bool IsModified) translated = key.Translate();
            if (translated.IsPrintable && translated.Character is char c)
            {
                SnippetExpansion? expansion = _engine.Type(c);
                if (expansion is not null)
                    Expand(expansion.Value, context);
                return;
            }
            if (virtualKey == VkBack)
            {
                _engine.Backspace();
                return;
            }
            _engine.Clear();
        }
        catch
        {
            _engine.Clear();
        }
    }

    /// <summary>
    /// True for the three Shift virtual-key codes. Shift is transparent to the
    /// typing buffer (docs/Snippets-Logic.md rule 5); every other non-printable
    /// key still clears it. Never throws.
    /// </summary>
    internal static bool IsShiftKey(int virtualKey) =>
        virtualKey is VkShift or VkLShift or VkRShift;

    /// <summary>
    /// Injects on the pool, never the hook thread. Re-checks the foreground
    /// window and our own surfaces first, so a focus change between the last
    /// character and the injection aborts silently. Never throws.
    /// </summary>
    private void Expand(SnippetExpansion expansion, SnippetContext context)
    {
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                Thread.Sleep(TriggerSettleMs);
                if (!_enabled || _disposed)
                    return;
                if (_ownSurfaceActive?.Invoke() == true)
                    return;
                SnippetContext now = ReadContext();
                if (now != context || IsOwnProcess(now.Foreground))
                    return;
                // Date/time variables resolve at expansion moment, so the
                // typed text is always "now" (rule 15). The saved template
                // stays untouched; a bad format is left literal.
                string resolved = SnippetDateTime.Resolve(expansion.Text, DateTime.Now);
                bool injected = _inject(expansion.Trigger, resolved);
                if (injected)
                {
                    AppLogger.SnippetExpanded(expansion.Trigger.Length, resolved.Length);
                    try { _onExpanded?.Invoke(); } catch { }
                }
                else
                {
                    AppLogger.SnippetInjectFailed("sendinput");
                }
            }
            catch (Exception ex)
            {
                AppLogger.SnippetInjectFailed(AppLogger.ErrorCategory(ex));
            }
        });
    }

    private static SnippetContext ReadContext()
    {
        try
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero)
                return default;
            uint threadId = NativeMethods.GetWindowThreadProcessId(foreground, out _);
            IntPtr focus = IntPtr.Zero;
            if (threadId != 0)
            {
                var info = new NativeMethods.GUITHREADINFO
                {
                    cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>(),
                };
                if (NativeMethods.GetGUIThreadInfo(threadId, ref info))
                    focus = info.hwndFocus;
            }
            return new SnippetContext(foreground, focus);
        }
        catch
        {
            return default;
        }
    }

    private static bool IsOwnProcess(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint processId);
            return processId == Environment.ProcessId;
        }
        catch
        {
            return false;
        }
    }

    // GetAsyncKeyState, not GetKeyState: the hook runs on the listener thread.
    private static bool IsDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;

    private readonly record struct SnippetContext(IntPtr Foreground, IntPtr Focus);

    /// <summary>
    /// The observational keyboard hook: reads the virtual key and
    /// <c>KBDLLHOOKSTRUCT.dwExtraInfo</c> (offset 16 on x64) and always
    /// chains. It can never swallow a key.
    /// </summary>
    private sealed class SnippetHook : GlobalHook
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WmKeyDown = 0x0100;
        private const int WmSysKeyDown = 0x0104;
        private const int ExtraInfoOffset = 16;

        private Action<int, long>? _observe;

        /// <summary>Installs on the CALLING thread (must be the listener thread).</summary>
        public void Start(Action<int, long> observe)
        {
            _observe = observe;
            Install(WH_KEYBOARD_LL, Callback);
        }

        protected override void Dispose(bool disposing)
        {
            _observe = null;
            base.Dispose(disposing);
        }

        private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 &&
                (wParam == (IntPtr)WmKeyDown || wParam == (IntPtr)WmSysKeyDown))
            {
                try
                {
                    int virtualKey = Marshal.ReadInt32(lParam);
                    long extraInfo = Marshal.ReadInt64(lParam, ExtraInfoOffset);
                    _observe?.Invoke(virtualKey, extraInfo);
                }
                catch
                {
                    // The input chain outranks diagnostics: always chain.
                }
            }
            return Chain(nCode, wParam, lParam);
        }
    }
}
