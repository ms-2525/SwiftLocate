using System.Reflection;
using System.Runtime.InteropServices;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Input-hook lifecycle: install guards, double-start idempotence, and
/// disposal. The callback bodies (swallow-or-pass, dispatch) need real OS
/// keystrokes/clicks and are covered by the interactive harness + owner
/// walkthrough, never faked here — these tests pin ONLY the wiring that
/// must never fail silently (a dead hook) or leak (an unremoved hook).
/// Each install is removed in a finally: no hook outlives its test.
/// <para/>
/// The double-start tests read the real hook handle through reflection:
/// without that, "second Start is a no-op" and "Dispose removes the hook"
/// are unobservable (a duplicate install or a failed unhook left both
/// assertions green — found by the 2026-09-28 test audit).
/// </summary>
public sealed class HookLifecycleTests
{
    [Fact]
    public void Keyboard_Start_NullDispatch_Throws()
    {
        using var hook = new KeyboardHookService();
        Assert.Throws<ArgumentNullException>(() => hook.Start(null!));
    }

    [Fact]
    public void Keyboard_Start_Twice_KeepsOneHook_ThenDisposeRemovesIt()
    {
        using var hook = new KeyboardHookService();
        try
        {
            hook.Start(static _ => { }, static _ => false);
            IntPtr first = HookHandle(hook);
            Assert.NotEqual(IntPtr.Zero, first);
            Assert.True(IsInstalled(hook));

            hook.Start(static _ => { }, static _ => false);
            Assert.Equal(first, HookHandle(hook));
        }
        finally
        {
            hook.Dispose();
        }
        Assert.False(IsInstalled(hook));
        Assert.Equal(IntPtr.Zero, HookHandle(hook));
    }

    [Fact]
    public void Mouse_Start_NullDispatch_Throws()
    {
        using var hook = new MouseHookService();
        Assert.Throws<ArgumentNullException>(() => hook.Start(null!));
    }

    [Fact]
    public void Keyboard_Restart_ReinstallsAnAlreadyDroppedHook()
    {
        // The real failure: Windows silently removes a timed-out low-level
        // hook while our handle field stays non-zero. Simulate exactly that
        // (unhook behind the service's back), then Restart must produce a
        // live hook again — proven by unhooking the NEW handle successfully.
        using var hook = new KeyboardHookService();
        hook.Start(static _ => { }, static _ => false);
        IntPtr first = HookHandle(hook);
        Assert.NotEqual(IntPtr.Zero, first);
        Assert.True(UnhookWindowsHookEx(first)); // Windows dropped it, field unchanged

        hook.Restart();
        IntPtr second = HookHandle(hook);
        Assert.NotEqual(IntPtr.Zero, second);
        Assert.True(IsInstalled(hook));
        Assert.True(UnhookWindowsHookEx(second)); // the new hook really exists
    }

    [Fact]
    public void Mouse_Restart_ReinstallsAnAlreadyDroppedHook()
    {
        using var hook = new MouseHookService();
        hook.Start(static _ => { }, static () => false);
        IntPtr first = HookHandle(hook);
        Assert.NotEqual(IntPtr.Zero, first);
        Assert.True(UnhookWindowsHookEx(first));

        hook.Restart();
        IntPtr second = HookHandle(hook);
        Assert.NotEqual(IntPtr.Zero, second);
        Assert.True(IsInstalled(hook));
        Assert.True(UnhookWindowsHookEx(second));
    }

    [Fact]
    public void Keyboard_Pause_DropsTheHook_RestartPutsItBack()
    {
        using var hook = new KeyboardHookService();
        hook.Start(static _ => { }, static _ => false);
        Assert.True(IsInstalled(hook));

        hook.Pause();
        Assert.False(IsInstalled(hook));
        Assert.Equal(IntPtr.Zero, HookHandle(hook));

        hook.Restart();
        IntPtr again = HookHandle(hook);
        Assert.NotEqual(IntPtr.Zero, again);
        Assert.True(IsInstalled(hook));
        Assert.True(UnhookWindowsHookEx(again));
    }

    [Fact]
    public void Restart_BeforeStart_IsSafeNoOp()
    {
        // The controller may call Restart on every system-attention return;
        // before Start it must install nothing and never throw.
        using var keyboard = new KeyboardHookService();
        using var mouse = new MouseHookService();
        keyboard.Restart();
        mouse.Restart();
        Assert.False(IsInstalled(keyboard));
        Assert.False(IsInstalled(mouse));
    }

    [Fact]
    public void Mouse_Start_Twice_KeepsOneHook_ThenDisposeRemovesIt()
    {
        using var hook = new MouseHookService();
        try
        {
            hook.Start(static _ => { }, static () => false);
            IntPtr first = HookHandle(hook);
            Assert.NotEqual(IntPtr.Zero, first);
            Assert.True(IsInstalled(hook));

            hook.Start(static _ => { }, static () => false);
            Assert.Equal(first, HookHandle(hook));
        }
        finally
        {
            hook.Dispose();
        }
        Assert.False(IsInstalled(hook));
        Assert.Equal(IntPtr.Zero, HookHandle(hook));
    }

    [Fact]
    public void Foreground_Start_NullDispatch_Throws()
    {
        using var hook = new ForegroundWatcherService();
        Assert.Throws<ArgumentNullException>(() => hook.Start(null!));
    }

    [Fact]
    public void Foreground_Start_Twice_AndDispose_NeverThrows()
    {
        // SetWinEventHook exposes no uninstall result to pin; this pins the
        // load-bearing wiring (install + double-start + dispose stay silent).
        using var hook = new ForegroundWatcherService();
        hook.Start(static _ => { });
        hook.Start(static _ => { });
        hook.Dispose();
    }

    [Fact]
    public void FreshHooks_DisposeWithoutStart_IsSafeNoOp()
    {
        using var keyboard = new KeyboardHookService();
        using var mouse = new MouseHookService();
        using var foreground = new ForegroundWatcherService();
        keyboard.Dispose();
        mouse.Dispose();
        foreground.Dispose();
    }

    private static bool IsInstalled(GlobalHook hook) =>
        (bool)typeof(GlobalHook)
            .GetProperty("IsInstalled", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(hook)!;

    private static IntPtr HookHandle(GlobalHook hook) =>
        (IntPtr)typeof(GlobalHook)
            .GetField("_hook", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(hook)!;

    /// <summary>Test-only: model Windows silently dropping a hook handle.</summary>
    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);
}
