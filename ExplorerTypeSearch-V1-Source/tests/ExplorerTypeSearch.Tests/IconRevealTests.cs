using System.Windows.Threading;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The shared trailing icon schedule (UI/IconReveal) — the one owner behind
/// both the Explorer popup's and Global Search's row icons. Driven through
/// <see cref="IconReveal.Advance"/> (the timer's own step), so batch size,
/// supersession and stop conditions are proven without waiting on a clock.
/// </summary>
public sealed class IconRevealTests
{
    private static IconReveal NewReveal(Func<bool>? stillValid = null) =>
        new(Dispatcher.CurrentDispatcher, stillValid);

    [Fact]
    public void Schedule_FillsFourPerStep_ThenReportsDone()
    {
        using IconReveal reveal = NewReveal();
        var filled = new List<int>();
        reveal.Arm(10, filled.Add);

        Assert.True(reveal.Advance());
        Assert.Equal(new[] { 0, 1, 2, 3 }, filled);

        Assert.True(reveal.Advance());
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, filled);

        // The last step is short (rows 8 and 9) and reports nothing pending.
        Assert.False(reveal.Advance());
        Assert.Equal(10, filled.Count);
        Assert.Equal(8, filled[8]);
        Assert.Equal(9, filled[9]);
        Assert.Equal(0, reveal.Pending);
    }

    [Fact]
    public void ARearm_DropsTheOlderList_TheScreenHasOnlyTheNewRows()
    {
        using IconReveal reveal = NewReveal();
        var stale = new List<int>();
        var current = new List<int>();

        reveal.Arm(4, stale.Add);
        reveal.Arm(2, current.Add);
        reveal.Advance();

        Assert.Empty(stale);
        Assert.Equal(new[] { 0, 1 }, current);
    }

    [Fact]
    public void Cancel_FillsNothing_AndForgetsTheRows()
    {
        using IconReveal reveal = NewReveal();
        var filled = new List<int>();
        reveal.Arm(4, filled.Add);
        Assert.Equal(4, reveal.Pending);

        reveal.Cancel();

        Assert.False(reveal.Advance());
        Assert.Empty(filled);
        Assert.Equal(0, reveal.Pending);
    }

    [Fact]
    public void AHostThatSaysItIsGone_ResolvesNoIcons()
    {
        using IconReveal reveal = NewReveal(() => false);
        var filled = new List<int>();
        reveal.Arm(3, filled.Add);

        Assert.False(reveal.Advance());
        Assert.Empty(filled);
        // The run is still pending: a host that comes back can flush it.
        Assert.Equal(3, reveal.Pending);
    }

    [Fact]
    public void Flush_FillsEveryPendingRow()
    {
        using IconReveal reveal = NewReveal();
        var filled = new List<int>();
        reveal.Arm(9, filled.Add);

        reveal.Flush();

        Assert.Equal(9, filled.Count);
        Assert.Equal(Enumerable.Range(0, 9), filled);
        Assert.Equal(0, reveal.Pending);
    }
}
