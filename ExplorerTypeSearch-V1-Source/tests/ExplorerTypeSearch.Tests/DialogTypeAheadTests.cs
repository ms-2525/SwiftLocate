using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

public sealed class DialogTypeAheadTests
{
    [Fact]
    public void WaitBefore_FirstNameDoesNotWait()
    {
        Assert.Equal(0, DialogTypeAhead.WaitBefore(5_000, lastChar: 0, DialogTypeAhead.GapMs));
    }

    [Fact]
    public void WaitBefore_RecentNameWaitsOutTheGap()
    {
        Assert.Equal(400, DialogTypeAhead.WaitBefore(now: 1_600, lastChar: 1_000, gapMs: 1_000));
    }

    [Fact]
    public void WaitBefore_OldNameDoesNotWait()
    {
        Assert.Equal(0, DialogTypeAhead.WaitBefore(now: 3_000, lastChar: 1_000, gapMs: 1_000));
    }
}
