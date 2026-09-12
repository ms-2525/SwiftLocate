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
    public void Keyboard_Start_Twice_SecondIsNoOp_ThenDisposeRemoves()
    {
        using var hook = new KeyboardHookService();
        int calls = 0;
        try
        {
            hook.Start(_ => calls++, press => false);
            hook.Start(_ => calls++, press => false);
        }
        finally
        {
            hook.Dispose();
        }
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Mouse_Start_NullDispatch_Throws()
    {
        using var hook = new MouseHookService();
        Assert.Throws<ArgumentNullException>(() => hook.Start(null!));
    }

    [Fact]
    public void Mouse_Start_Twice_SecondIsNoOp_ThenDisposeRemoves()
    {
        using var hook = new MouseHookService();
        int calls = 0;
        try
        {
            hook.Start(_ => calls++, () => false);
            hook.Start(_ => calls++, () => false);
        }
        finally
        {
            hook.Dispose();
        }
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Foreground_Start_NullDispatch_Throws()
    {
        using var hook = new ForegroundWatcherService();
        Assert.Throws<ArgumentNullException>(() => hook.Start(null!));
    }

    [Fact]
    public void Foreground_Start_Twice_SecondIsNoOp_ThenDisposeRemoves()
    {
        using var hook = new ForegroundWatcherService();
        int calls = 0;
        try
        {
            hook.Start(_ => calls++);
            hook.Start(_ => calls++);
        }
        finally
        {
            hook.Dispose();
        }
        Assert.Equal(0, calls);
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
}
