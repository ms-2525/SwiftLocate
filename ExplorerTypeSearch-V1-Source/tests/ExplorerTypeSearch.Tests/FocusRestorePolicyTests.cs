using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Focus-handover contract (see <see cref="FocusRestorePolicy"/>): a hidden
/// Global Search that still owns the foreground hands it back to the window
/// the owner was using, and a hide caused by clicking elsewhere never pulls
/// focus back. These are pure handle truth tables; Win32 delivery is proven
/// by the live walkthrough, not here.
/// </summary>
public sealed class FocusRestorePolicyTests
{
    private static readonly IntPtr Search = new(0x5EA2);
    private static readonly IntPtr Terminal = new(0x7E4);

    [Fact]
    public void HiddenWindow_StillOwningForeground_GivesItBack()
    {
        // The owner's 2026-11-14 report: hiding the topmost search window
        // left GetForegroundWindow pointing at the hidden HWND, so the
        // console behind received no keys until it was clicked.
        Assert.Equal(
            Terminal,
            FocusRestorePolicy.Target(Search, Search, Terminal));
    }

    [Fact]
    public void ForegroundClearedByTheHide_GivesItBack()
    {
        Assert.Equal(
            Terminal,
            FocusRestorePolicy.Target(Search, IntPtr.Zero, Terminal));
    }

    [Fact]
    public void AnotherWindow_AlreadyForeground_IsNeverDisturbed()
    {
        // The owner clicked / Alt-Tabbed elsewhere: focus is already where
        // they want it, so the hide must not pull it back.
        IntPtr other = new(0x9001);
        Assert.Equal(
            IntPtr.Zero,
            FocusRestorePolicy.Target(Search, other, Terminal));
    }

    [Fact]
    public void NoPreviousOwner_LeavesFocusAlone()
    {
        Assert.Equal(
            IntPtr.Zero,
            FocusRestorePolicy.Target(Search, Search, IntPtr.Zero));
    }

    [Fact]
    public void PreviousOwnerBeingTheHiddenWindow_IsNotRestored()
    {
        Assert.Equal(
            IntPtr.Zero,
            FocusRestorePolicy.Target(Search, Search, Search));
    }

    [Fact]
    public void NoHiddenWindow_LeavesFocusAlone()
    {
        Assert.Equal(
            IntPtr.Zero,
            FocusRestorePolicy.Target(IntPtr.Zero, IntPtr.Zero, Terminal));
    }
}
