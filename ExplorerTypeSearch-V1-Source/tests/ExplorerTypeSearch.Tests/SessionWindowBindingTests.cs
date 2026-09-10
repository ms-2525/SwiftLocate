using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the fast-path binding (owner requirement 2026-09-10: instant popup
/// while typing). The (HWND, title, focused-class) triple lets the
/// controller skip full classification per keystroke; the fail direction is
/// ALWAYS "no match → slow verified path". Empty captures must never match
/// (two consecutive failed captures matching each other would silently
/// search a stale folder).
/// </summary>
public sealed class SessionWindowBindingTests
{
    private static readonly IntPtr HwndA = new(0xA);
    private static readonly IntPtr HwndB = new(0xB);

    [Fact]
    public void IdenticalTriple_Matches()
    {
        var a = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.True(a.Matches(new SessionWindowBinding(HwndA, "Documents", "UIItem")));
    }

    [Fact]
    public void HwndChange_NoMatch_WindowSwitched()
    {
        var a = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.False(a.Matches(new SessionWindowBinding(HwndB, "Documents", "UIItem")));
    }

    [Fact]
    public void TitleChange_NoMatch_SameWindowNavigated()
    {
        // Alt+Up / breadcrumbs / mouse double-click into a subfolder keep
        // the HWND but change the title → must fall back to slow rebind.
        var a = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.False(a.Matches(new SessionWindowBinding(HwndA, "Downloads", "UIItem")));
    }

    [Fact]
    public void FocusClassChange_NoMatch_FocusLeftTheList()
    {
        // Clicking the address bar / rename / search box keeps HWND+title
        // but changes the focused class → keystrokes there must never be
        // mistaken for query input.
        var a = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.False(a.Matches(new SessionWindowBinding(HwndA, "Documents", "Edit")));
    }

    [Fact]
    public void EmptyCapture_NeverMatches_NotEvenItself()
    {
        // Two consecutive failed captures must not match each other.
        Assert.False(default(SessionWindowBinding).Matches(default));
        var bound = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.False(bound.Matches(default));
        Assert.False(default(SessionWindowBinding).Matches(bound));
    }

    [Fact]
    public void EmptyTitleOrFocus_NeverMatches()
    {
        var bound = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.False(bound.Matches(new SessionWindowBinding(HwndA, "", "UIItem")));
        Assert.False(bound.Matches(new SessionWindowBinding(HwndA, "Documents", "")));
    }

    [Fact]
    public void TitleCompare_IsCaseSensitive_Ordinal()
    {
        var a = new SessionWindowBinding(HwndA, "Documents", "UIItem");
        Assert.False(a.Matches(new SessionWindowBinding(HwndA, "documents", "UIItem")));
    }
}
