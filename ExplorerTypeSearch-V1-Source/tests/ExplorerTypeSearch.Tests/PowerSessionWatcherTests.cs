using ExplorerTypeSearch.Services;
using Microsoft.Win32;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// System-attention recovery: the wake/unlock mappings are pure and pinned
/// here. The load-bearing re-arm is covered by
/// <c>HookLifecycleTests.Restart_ReinstallsAnAlreadyDroppedHook</c> (which
/// models Windows silently dropping a hook) plus the owner walkthrough; real
/// sleep/lock delivery needs the machine, no unit test can fake it.
/// </summary>
public sealed class PowerSessionWatcherTests
{
    [Fact]
    public void OnlyResume_IsAnAttentionReturn()
    {
        Assert.Equal<SystemAttention?>(SystemAttention.Resume, PowerSessionWatcher.ClassifyPowerMode(PowerModes.Resume));
        Assert.Null(PowerSessionWatcher.ClassifyPowerMode(PowerModes.Suspend));
        Assert.Null(PowerSessionWatcher.ClassifyPowerMode(PowerModes.StatusChange));
    }

    [Theory]
    [InlineData(SessionSwitchReason.SessionUnlock)]
    [InlineData(SessionSwitchReason.RemoteConnect)]
    public void ReturningSessionReasons_MapToUnlock(SessionSwitchReason reason) =>
        Assert.Equal<SystemAttention?>(SystemAttention.Unlock, PowerSessionWatcher.ClassifySessionSwitch(reason));

    [Theory]
    [InlineData(SessionSwitchReason.SessionLock)]
    [InlineData(SessionSwitchReason.SessionLogoff)]
    [InlineData(SessionSwitchReason.RemoteDisconnect)]
    [InlineData(SessionSwitchReason.ConsoleDisconnect)]
    public void LeavingSessionReasons_AreNotAttentionReturns(SessionSwitchReason reason) =>
        Assert.Null(PowerSessionWatcher.ClassifySessionSwitch(reason));

    [Fact]
    public void DisposeWithoutStart_IsSafeNoOp()
    {
        var watcher = new PowerSessionWatcher();
        watcher.Dispose();
        watcher.Dispose();
    }
}
