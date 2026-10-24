using System.Reflection;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The listener installs on its own thread only while a file window is in
/// front, and comes back after it was paused. Real hooks are removed before
/// the test returns.
/// </summary>
public sealed class FileWindowListenerTests
{
    [Fact]
    public void Follow_Explorer_Installs_OtherProgram_Removes()
    {
        using var keyboard = new KeyboardHookService();
        using var listener = new FileWindowListener(keyboard);
        try
        {
            listener.Start(static _ => { }, static _ => false, listenNow: false);
            Assert.False(IsInstalled(keyboard));

            listener.Follow("CabinetWClass", ownProcess: false);
            listener.WaitIdle();
            Assert.True(IsInstalled(keyboard));

            listener.Follow("CabinetWClass", ownProcess: false);
            listener.WaitIdle();
            Assert.True(IsInstalled(keyboard));

            listener.Follow("Chrome_WidgetWin_1", ownProcess: false);
            listener.WaitIdle();
            Assert.False(IsInstalled(keyboard));

            listener.Follow("#32770", ownProcess: false);
            listener.WaitIdle();
            Assert.True(IsInstalled(keyboard));
        }
        finally
        {
            listener.Dispose();
        }

        Assert.False(IsInstalled(keyboard));
    }

    [Fact]
    public void Repair_WhileListening_ReinstallsADroppedHook()
    {
        using var keyboard = new KeyboardHookService();
        using var listener = new FileWindowListener(keyboard);
        try
        {
            listener.Start(static _ => { }, static _ => false, listenNow: false);
            listener.Follow("ExploreWClass", ownProcess: false);
            listener.WaitIdle();
            IntPtr first = HookHandle(keyboard);
            Assert.NotEqual(IntPtr.Zero, first);
            Assert.True(UnhookWindowsHookEx(first));

            listener.Repair();
            IntPtr second = HookHandle(keyboard);
            Assert.NotEqual(IntPtr.Zero, second);
            Assert.NotEqual(first, second);
        }
        finally
        {
            listener.Dispose();
        }
    }

    [Fact]
    public void Repair_WhileAway_DoesNotInstall()
    {
        using var keyboard = new KeyboardHookService();
        using var listener = new FileWindowListener(keyboard);
        try
        {
            listener.Start(static _ => { }, static _ => false, listenNow: false);
            listener.Repair();
            Assert.False(IsInstalled(keyboard));
        }
        finally
        {
            listener.Dispose();
        }
    }

    [Fact]
    public void Start_AfterDispose_InstallsAgain()
    {
        using (var firstKeyboard = new KeyboardHookService())
        using (var first = new FileWindowListener(firstKeyboard))
        {
            first.Start(static _ => { }, static _ => false, listenNow: false);
        }

        using var keyboard = new KeyboardHookService();
        using var second = new FileWindowListener(keyboard);
        second.Start(static _ => { }, static _ => false, listenNow: false);
        second.Follow("CabinetWClass", ownProcess: false);
        second.WaitIdle();
        Assert.True(IsInstalled(keyboard));
    }

    [Fact]
    public void WhileOff_AQuietMomentLooksAtTheWindowInFront()
    {
        int looks = 0;
        using var keyboard = new KeyboardHookService();
        using var listener = new FileWindowListener(keyboard);
        try
        {
            listener.Start(static _ => { }, static _ => false, listenNow: false, lookAgain: () => looks++);
            listener.Pulse();
            Assert.Equal(1, looks);
        }
        finally
        {
            listener.Dispose();
        }
    }

    [Fact]
    public void Start_NullDispatch_Throws()
    {
        using var keyboard = new KeyboardHookService();
        using var listener = new FileWindowListener(keyboard);
        Assert.Throws<ArgumentNullException>(() => listener.Start(null!, static _ => false, false));
    }

    private static bool IsInstalled(GlobalHook hook) =>
        (bool)typeof(GlobalHook)
            .GetProperty("IsInstalled", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(hook)!;

    private static IntPtr HookHandle(GlobalHook hook) =>
        (IntPtr)typeof(GlobalHook)
            .GetField("_hook", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(hook)!;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);
}
