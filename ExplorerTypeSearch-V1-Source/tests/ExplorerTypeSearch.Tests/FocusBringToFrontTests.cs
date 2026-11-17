using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The fourth eligibility check of docs/Open-Folder-Focus-Logic.md — "forced
/// to the foreground and verified" — against a fake desktop. Before
/// 17/11/2026 this step had no test at all (audit I4) and checked the
/// foreground once instead of polling ~120 ms (audit F12).
/// </summary>
public sealed class FocusBringToFrontTests
{
    private static readonly IntPtr Target = new(0x1234);
    private static readonly IntPtr Other = new(0x9999);

    /// <summary>A desktop whose foreground changes only when the test says so.</summary>
    private sealed class FakeDesktop
    {
        public IntPtr Foreground = Other;
        public bool Iconic;
        public bool AllowSetForeground;
        public int SwitchLandsAfterMs = -1; // -1 = never lands
        public int Slept;
        public readonly List<string> Calls = new();

        public bool Run() => ExplorerSelectionService.BringToFront(
            Target,
            _ => Iconic,
            _ => { Calls.Add("restore"); Iconic = false; },
            () => Foreground,
            _ =>
            {
                Calls.Add("set");
                if (AllowSetForeground) Foreground = Target;
                return AllowSetForeground;
            },
            _ =>
            {
                Calls.Add("switch");
                if (SwitchLandsAfterMs == 0) Foreground = Target;
            },
            ms =>
            {
                Slept += ms;
                if (SwitchLandsAfterMs > 0 && Slept >= SwitchLandsAfterMs) Foreground = Target;
            });
    }

    [Fact]
    public void AlreadyInFront_IsTrue_WithoutAnyHandover()
    {
        var desktop = new FakeDesktop { Foreground = Target };

        Assert.True(desktop.Run());
        Assert.Empty(desktop.Calls);
    }

    [Fact]
    public void Minimised_IsRestoredFirst()
    {
        var desktop = new FakeDesktop { Iconic = true, AllowSetForeground = true };

        Assert.True(desktop.Run());
        Assert.Equal(["restore", "set"], desktop.Calls);
    }

    [Fact]
    public void RefusedSetForeground_FallsBackToSwitchToThisWindow()
    {
        var desktop = new FakeDesktop { SwitchLandsAfterMs = 0 };

        Assert.True(desktop.Run());
        Assert.Equal(["set", "switch"], desktop.Calls);
        Assert.Equal(0, desktop.Slept);
    }

    [Fact]
    public void LateActivation_WithinThePoll_CountsAsFocused()
    {
        // The handover lands 60 ms later: an immediate check said "no" and
        // opened a duplicate window.
        var desktop = new FakeDesktop { SwitchLandsAfterMs = 60 };

        Assert.True(desktop.Run());
        Assert.Equal(60, desktop.Slept);
    }

    [Fact]
    public void NeverLands_IsFalse_AfterAbout120Ms()
    {
        var desktop = new FakeDesktop();

        Assert.False(desktop.Run());
        Assert.Equal(120, desktop.Slept);
        Assert.Equal(120, ExplorerSelectionService.FocusPollMs);
    }

    [Fact]
    public void BlankOrMissingFolder_IsFalse_WithoutTouchingTheDesktop()
    {
        Assert.False(ExplorerSelectionService.TryFocusExistingFolder(null));
        Assert.False(ExplorerSelectionService.TryFocusExistingFolder("   "));
        Assert.False(ExplorerSelectionService.TryFocusExistingFolder(
            Path.Combine(Path.GetTempPath(), "ets-missing-" + Guid.NewGuid().ToString("N"))));
    }
}
