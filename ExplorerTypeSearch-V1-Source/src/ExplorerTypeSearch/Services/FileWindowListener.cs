using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Turns the keyboard listener on only while a file window (or our own
/// menu) is in front, on a private thread, and keeps a backup so a letter
/// still opens the search list if Windows drops the main hook. Sleep,
/// unlock, and a restarted File Explorer call <see cref="Repair"/>.
/// </summary>
public sealed class FileWindowListener : IDisposable
{
    private readonly KeyboardHookService _keyboard;
    private readonly ListenerThread _thread;
    private readonly KeyBackupListener _backup;
    private readonly BackupKeyGate _gate = new();
    private readonly bool _ownsThread;
    private Action<KeyboardEvent>? _dispatch;
    private Func<KeyPress, bool>? _swallow;
    private bool _hookStarted;
    private bool _listening;
    private bool _want;
    private bool _loggedInstall;
    private bool _booted;
    private bool _disposed;
    private Action? _lookAgain;

    public FileWindowListener(KeyboardHookService keyboard)
        : this(keyboard, new ListenerThread(), new KeyBackupListener(), ownsThread: true)
    {
    }

    internal FileWindowListener(
        KeyboardHookService keyboard, ListenerThread thread, KeyBackupListener backup, bool ownsThread)
    {
        _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
        _thread = thread ?? throw new ArgumentNullException(nameof(thread));
        _backup = backup ?? throw new ArgumentNullException(nameof(backup));
        _ownsThread = ownsThread;
    }

    public void Start(
        Action<KeyboardEvent> dispatch, Func<KeyPress, bool>? swallow, bool listenNow, Action? lookAgain = null)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(FileWindowListener));
        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        _swallow = swallow;
        _lookAgain = lookAgain;
        _thread.Start();
        _booted = true;
        _thread.Invoke(() => _backup.Create(OnBackupKey, OnTick));
        if (!listenNow)
            return;
        _thread.Invoke(() =>
        {
            _want = true;
            Enable();
        });
    }

    public void Follow(string? rootClass, bool ownProcess)
    {
        if (_disposed)
            return;
        bool want = FileWindowListenerPolicy.ShouldListen(rootClass, ownProcess);
        _thread.Post(() =>
        {
            _want = want;
            TryMatch();
        });
    }

    /// <summary>
    /// Puts a live listener back after sleep, unlock, or a display change.
    /// No-op when no file window is in front. Runs on the listener thread.
    /// </summary>
    public void Repair()
    {
        if (_disposed)
            return;
        _thread.Invoke(() =>
        {
            if (!_listening)
                return;
            try
            {
                _keyboard.Restart();
                _backup.Enable();
            }
            catch (Exception ex)
            {
                AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            }
        });
    }

    /// <summary>
    /// One quiet moment while the listener is off. Tests call this instead of
    /// waiting for the one-second timer. The timer calls it too.
    /// </summary>
    internal void Pulse()
    {
        if (_disposed || !_booted)
            return;
        _thread.Invoke(OnTick);
    }

    /// <summary>Blocks until follow/repair work already queued has finished.</summary>
    public void WaitIdle()
    {
        if (_disposed)
            return;
        _thread.Invoke(() => { });
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            if (_booted)
            {
                _thread.Invoke(() =>
                {
                    try { _backup.Dispose(); }
                    catch (Exception ex) { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
                    try { _keyboard.Pause(); }
                    catch (Exception ex) { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
                    _listening = false;
                    _want = false;
                });
            }
        }
        catch (Exception ex)
        {
            try { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
            catch { }
        }
        if (_ownsThread)
            _thread.Dispose();
    }

    private void TryMatch()
    {
        try
        {
            if (_want && !_listening)
                Enable();
            else if (!_want && _listening)
                Disable();
        }
        catch (Exception ex)
        {
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
        }
    }

    private void Enable()
    {
        if (!_hookStarted)
        {
            _keyboard.Start(OnPrimary, _swallow);
            _hookStarted = true;
        }
        else
        {
            _keyboard.Restart();
        }
        _backup.Enable();
        _listening = true;
        if (!_loggedInstall)
        {
            AppLogger.HookInstalled();
            _loggedInstall = true;
        }
    }

    private void Disable()
    {
        try { _backup.Disable(); } catch { }
        _keyboard.Pause();
        _listening = false;
    }

    private void OnTick()
    {
        if (_want && !_listening)
        {
            TryMatch();
            return;
        }
        if (!_listening)
        {
            // A file window that was already open never sends a "came to
            // the front" signal. Ask the controller to look again.
            try { _lookAgain?.Invoke(); }
            catch (Exception ex) { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
            return;
        }
        try { _keyboard.Restart(); }
        catch (Exception ex)
        {
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
        }
    }

    private void OnPrimary(KeyboardEvent key)
    {
        _gate.NotePrimary(key.VirtualKey, Environment.TickCount64);
        _dispatch?.Invoke(key);
    }

    private void OnBackupKey(int virtualKey)
    {
        if (!_gate.Accept(virtualKey, Environment.TickCount64))
            return;
        _dispatch?.Invoke(KeyboardEvent.FromVirtualKey(
            virtualKey,
            ctrl: IsDown(0x11),
            alt: IsDown(0x12),
            win: IsDown(0x5B) || IsDown(0x5C),
            hookTimestamp: System.Diagnostics.Stopwatch.GetTimestamp(),
            shift: IsDown(0x10)));
        if (!_hookStarted)
            return;
        try { _keyboard.Restart(); }
        catch (Exception ex)
        {
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
        }
    }

    private static bool IsDown(int virtualKey) =>
        (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;
}
