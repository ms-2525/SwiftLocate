using System.Reflection;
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
}
