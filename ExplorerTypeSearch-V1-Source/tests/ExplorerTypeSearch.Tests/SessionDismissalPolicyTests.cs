using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Dismissal-decision contract (see <see cref="SessionDismissalPolicy"/>):
/// no keystroke ever dismisses (covered by the dispatch/ownership suites —
/// typing of any kind keeps the session), while any attention shift ends it.
/// These are pure truth tables: same/different/zero handles, inside/outside
/// clicks, active/idle. OS delivery (hooks, WinEvent, hit-testing) is proven
/// by the owner walkthrough, not here.
/// </summary>
public sealed class SessionDismissalPolicyTests
{
    private static readonly IntPtr Session = new(0x5E55);
    private static readonly IntPtr Other = new(0x0E4);

    // ---- foreground ----

    [Fact]
    public void Foreground_Idle_NeverDismisses()
    {
        Assert.False(SessionDismissalPolicy.ShouldDismissOnForeground(false, Session, Other));
        Assert.False(SessionDismissalPolicy.ShouldDismissOnForeground(false, Session, Session));
        Assert.False(SessionDismissalPolicy.ShouldDismissOnForeground(false, IntPtr.Zero, Other));
    }

    [Fact]
    public void Foreground_SameWindow_KeepsSession()
    {
        Assert.False(SessionDismissalPolicy.ShouldDismissOnForeground(true, Session, Session));
    }

    [Fact]
    public void Foreground_OtherWindow_Dismisses()
    {
        Assert.True(SessionDismissalPolicy.ShouldDismissOnForeground(true, Session, Other));
    }

    [Fact]
    public void Foreground_UnresolvableZero_DismissesFailSafe()
    {
        // GetForegroundWindow/GA_ROOT failed: we cannot prove attention
        // stayed, so the session ends rather than going stale.
        Assert.True(SessionDismissalPolicy.ShouldDismissOnForeground(true, Session, IntPtr.Zero));
    }

    [Fact]
    public void Foreground_ZeroSession_NeverDismisses()
    {
        Assert.False(SessionDismissalPolicy.ShouldDismissOnForeground(true, IntPtr.Zero, Other));
    }

    // ---- clicks ----

    [Fact]
    public void Click_Idle_NeverDismisses()
    {
        Assert.False(SessionDismissalPolicy.ShouldDismissOnClick(false, clickInsidePopup: false));
        Assert.False(SessionDismissalPolicy.ShouldDismissOnClick(false, clickInsidePopup: true));
    }

    [Fact]
    public void Click_InsidePopup_KeepsSession()
    {
        Assert.False(SessionDismissalPolicy.ShouldDismissOnClick(true, clickInsidePopup: true));
    }

    [Fact]
    public void Click_OutsidePopup_Dismisses()
    {
        // Covers clicks on files, empty space, nav pane, other apps,
        // desktop and taskbar alike — the view reports all of them as
        // outside, and the decision does not distinguish.
        Assert.True(SessionDismissalPolicy.ShouldDismissOnClick(true, clickInsidePopup: false));
    }
}
