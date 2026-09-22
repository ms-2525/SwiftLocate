using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Ordering authority for stale-result rejection: only the latest request ID
/// may update the UI, regardless of completion order.
/// </summary>
public sealed class SearchRequestTrackerTests
{
    [Fact]
    public void FirstRequestIsCurrent()
    {
        var tracker = new SearchRequestTracker();
        var id = tracker.Next();
        Assert.True(tracker.IsCurrent(id));
    }

    [Fact]
    public void BeforeFirstNext_CurrentIsZero_AndIsCurrentZero()
    {
        var tracker = new SearchRequestTracker();
        Assert.Equal(0, tracker.Current);
        Assert.True(tracker.IsCurrent(0));
        Assert.False(tracker.IsCurrent(1));
    }

    [Fact]
    public void FirstNext_IsOne_ZeroBecomesStale()
    {
        var tracker = new SearchRequestTracker();
        Assert.Equal(1, tracker.Next());
        Assert.False(tracker.IsCurrent(0));
        Assert.True(tracker.IsCurrent(1));
    }

    [Fact]
    public void NegativeId_NeverCurrentAfterIssue()
    {
        var tracker = new SearchRequestTracker();
        tracker.Next();
        Assert.False(tracker.IsCurrent(-1));
    }

    [Fact]
    public void OlderRequestIsStaleOnceNewerIssued()
    {
        var tracker = new SearchRequestTracker();
        var old = tracker.Next();
        var latest = tracker.Next();
        Assert.False(tracker.IsCurrent(old));
        Assert.True(tracker.IsCurrent(latest));
    }

    [Fact]
    public void RapidTypingLeavesExactlyOneCurrentRequest()
    {
        var tracker = new SearchRequestTracker();
        long last = 0;
        for (int i = 0; i < 1000; i++)
            last = tracker.Next();

        Assert.True(tracker.IsCurrent(last));
        Assert.False(tracker.IsCurrent(last - 1));
        Assert.Equal(last, tracker.Current);
    }

    [Fact]
    public void ConcurrentIssueYieldsUniqueIdsWithSingleCurrent()
    {
        var tracker = new SearchRequestTracker();
        var ids = new System.Collections.Concurrent.ConcurrentBag<long>();
        Parallel.For(0, 200, _ => ids.Add(tracker.Next()));

        Assert.Equal(200, ids.Distinct().Count());
        Assert.Single(ids, id => tracker.IsCurrent(id));
        Assert.Equal(ids.Max(), tracker.Current);
    }
}
