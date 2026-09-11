using System.Reflection;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Foreground-watcher dispatch contract. The production wiring
/// (<c>AppController.Start</c>) installs the watcher with NO gate so dialog
/// folder-follow can observe every foreground move; the dispatch target
/// self-guards session work. The callback's gate check must therefore treat
/// a null gate as "no gate" — the earlier <c>_isActive?.Invoke() != true</c>
/// form dropped EVERY event under the ungated wiring, silently killing
/// Alt+Tab dismissal (reported live).
/// <para/>
/// The callback is private by necessity (its only production caller is the
/// WinEvent hook, which cannot run in a test), so it is driven via
/// reflection with the hook NOT installed — no global hook is left behind.
/// </summary>
public sealed class ForegroundWatcherTests
{
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const int OBJID_WINDOW = 0;

    private static readonly MethodInfo CallbackMethod =
        typeof(ForegroundWatcherService).GetMethod(
            "WinEventCallback", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly FieldInfo DispatchField =
        typeof(ForegroundWatcherService).GetField(
            "_dispatch", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly FieldInfo IsActiveField =
        typeof(ForegroundWatcherService).GetField(
            "_isActive", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>Invokes the private callback on an uninstalled watcher.</summary>
    private static void Fire(ForegroundWatcherService watcher, IntPtr hwnd) =>
        CallbackMethod.Invoke(
            watcher,
            new object[] { IntPtr.Zero, EVENT_SYSTEM_FOREGROUND, hwnd, OBJID_WINDOW, 0, 0u, 0u });

    [Fact]
    public void NullGate_DispatchesEveryForegroundMove()
    {
        // Production shape: no gate, so idle moves reach dialog folder-follow.
        var dispatched = new List<IntPtr>();
        using var watcher = new ForegroundWatcherService();
        DispatchField.SetValue(watcher, new Action<IntPtr>(dispatched.Add));
        IsActiveField.SetValue(watcher, null);

        var hwnd = new IntPtr(0x1234);
        Fire(watcher, hwnd);

        Assert.Equal([hwnd], dispatched);
    }

    [Fact]
    public void FalseGate_SuppressesDispatch()
    {
        var dispatched = new List<IntPtr>();
        using var watcher = new ForegroundWatcherService();
        DispatchField.SetValue(watcher, new Action<IntPtr>(dispatched.Add));
        IsActiveField.SetValue(watcher, new Func<bool>(() => false));

        Fire(watcher, new IntPtr(0x1234));

        Assert.Empty(dispatched);
    }

    [Fact]
    public void TrueGate_Dispatches()
    {
        var dispatched = new List<IntPtr>();
        using var watcher = new ForegroundWatcherService();
        DispatchField.SetValue(watcher, new Action<IntPtr>(dispatched.Add));
        IsActiveField.SetValue(watcher, new Func<bool>(() => true));

        var hwnd = new IntPtr(0x1234);
        Fire(watcher, hwnd);

        Assert.Equal([hwnd], dispatched);
    }

    [Fact]
    public void ZeroHwnd_IsIgnored()
    {
        var dispatched = new List<IntPtr>();
        using var watcher = new ForegroundWatcherService();
        DispatchField.SetValue(watcher, new Action<IntPtr>(dispatched.Add));
        IsActiveField.SetValue(watcher, null);

        Fire(watcher, IntPtr.Zero);

        Assert.Empty(dispatched);
    }
}
