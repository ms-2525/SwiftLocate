using Microsoft.Win32;

namespace ExplorerTypeSearch.Services;

/// <summary>What just brought the machine's attention back.</summary>
public enum SystemAttention
{
    /// <summary>The machine woke from sleep or hibernation.</summary>
    Resume,

    /// <summary>This session was unlocked (or reconnected) after being away.</summary>
    Unlock,

    /// <summary>The display topology changed (resolution, monitor added/removed).</summary>
    DisplayChange,
}

/// <summary>
/// Sole owner of "attention just came back" signals: sleep/hibernate resume,
/// session unlock/remote reconnect, and display-topology change. The
/// controller re-arms everything Windows can silently take away while the
/// machine sleeps or the session is locked — the global input hooks (a
/// low-level hook whose callback misses the system timeout is removed and its
/// old handle stays non-zero, so nothing else in the app can notice that
/// typing stopped working), the warm popup/placement pin, Shell COM, and the
/// fast-start Explorer prime. Without this, only restarting the app restores
/// typing.
/// <para/>
/// <see cref="SystemEvents"/> raises its events on its own dedicated thread
/// with a message pump; the controller marshals each signal to the
/// dispatcher. Handlers never throw — a watcher failure must never take the
/// app down. The wake/suspend mappings are pure and unit-tested
/// (<see cref="ClassifyPowerMode"/>, <see cref="ClassifySessionSwitch"/>).
/// </summary>
public sealed class PowerSessionWatcher : IDisposable
{
    private Action<SystemAttention>? _dispatch;

    /// <summary>
    /// Subscribes to the three attention-return signals. Idempotent — a
    /// second call is a no-op. <paramref name="dispatch"/> MUST be
    /// non-blocking (the controller posts to its dispatcher); it runs on the
    /// SystemEvents thread. Never throws.
    /// </summary>
    public void Start(Action<SystemAttention> dispatch)
    {
        if (_dispatch is not null) return;
        _dispatch = dispatch ?? throw new ArgumentNullException(nameof(dispatch));
        try { SystemEvents.PowerModeChanged += OnPowerModeChanged; } catch { }
        try { SystemEvents.SessionSwitch += OnSessionSwitch; } catch { }
        try { SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; } catch { }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (ClassifyPowerMode(e.Mode) is SystemAttention attention)
            Raise(attention);
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (ClassifySessionSwitch(e.Reason) is SystemAttention attention)
            Raise(attention);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Raise(SystemAttention.DisplayChange);

    private void Raise(SystemAttention attention)
    {
        try { _dispatch?.Invoke(attention); } catch { }
    }

    /// <summary>
    /// Pure mapping (unit-tested): only <see cref="PowerModes.Resume"/> is an
    /// attention return. Suspend and status-change are deliberately ignored.
    /// </summary>
    public static SystemAttention? ClassifyPowerMode(PowerModes mode) =>
        mode == PowerModes.Resume ? SystemAttention.Resume : null;

    /// <summary>
    /// Pure mapping (unit-tested): this session's attention came back. An
    /// unlock or a remote reconnect both mean the user is back in front of
    /// the same desktop; every other session reason (lock, logoff, remote
    /// disconnect) is not a return.
    /// </summary>
    public static SystemAttention? ClassifySessionSwitch(SessionSwitchReason reason) =>
        reason switch
        {
            SessionSwitchReason.SessionUnlock => SystemAttention.Unlock,
            SessionSwitchReason.RemoteConnect => SystemAttention.Unlock,
            _ => null,
        };

    public void Dispose()
    {
        // SystemEvents is process-global: leave no handler behind. Each
        // remove is guarded — teardown must never throw.
        try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
        try { SystemEvents.SessionSwitch -= OnSessionSwitch; } catch { }
        try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
        _dispatch = null;
    }
}
