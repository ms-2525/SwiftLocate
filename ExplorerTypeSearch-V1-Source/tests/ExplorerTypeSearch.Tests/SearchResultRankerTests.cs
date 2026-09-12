using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the relevance contract (owner requirement 2026-09-10): the best
/// match — the name STARTING with the query — ranks first, then the rest
/// alphabetically. The user's exact case: query "app" must surface "apple"
/// before "sapphire", which pure-alphabetical SDK order got wrong.
/// </summary>
public sealed class SearchResultRankerTests
{
    private static SearchResult File(string name) =>
        new(name, @"C:\Top\" + name, IsFolder: false);

    [Fact]
    public void PrefixMatch_BeatsContainsMatch_UsersExactCase()
    {
        // Discriminating case: "a-app.txt" sorts FIRST alphabetically
        // ('-' < 'p') but must NOT outrank the prefix match "apple.txt".
        // Pure-alphabetical SDK order gets this wrong (the user saw "sap"-
        // style contains-matches above "app"-style prefix matches).
        var shaped = SearchResultRanker.Shape(
            [File("sapphire.txt"), File("a-app.txt"), File("apple.txt"), File("pineapple.txt")],
            "app", 12);
        Assert.Equal(["apple.txt", "a-app.txt", "pineapple.txt", "sapphire.txt"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void PrefixGroup_SortedAlphabetically()
    {
        var shaped = SearchResultRanker.Shape(
            [File("application.txt"), File("apple.txt"), File("app.txt")], "app", 12);
        Assert.Equal(["app.txt", "apple.txt", "application.txt"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void Matching_IsCaseInsensitive()
    {
        var shaped = SearchResultRanker.Shape(
            [File("APPLE.txt"), File("cherry.txt")], "app", 12);
        Assert.Single(shaped);
        Assert.Equal("APPLE.txt", shaped[0].Name);
    }

    [Fact]
    public void PathOnlyMatch_FilteredOut_NameIsGroundTruth()
    {
        // Guards SDK versions that match the query against the full path:
        // only FILE-NAME matches may reach the popup.
        var shaped = SearchResultRanker.Shape(
            [new SearchResult("other.txt", @"C:\app\other.txt", false), File("apple.txt")],
            "app", 12);
        Assert.Single(shaped);
        Assert.Equal("apple.txt", shaped[0].Name);
    }

    [Fact]
    public void SingleWord_MatchesLegacyOverloadInBothModes()
    {
        // Contract lock: one word behaves exactly like the legacy query
        // overload, in AND and in OR (partial tiers are unreachable).
        var candidates = new[]
        {
            File("sapphire.txt"), File("a-app.txt"), File("apple.txt"),
            File("pineapple.txt"), File("cherry.txt"),
        };
        var legacy = SearchResultRanker.Shape(candidates, "app", 12).Select(r => r.Name).ToList();
        var and = SearchResultRanker.Shape(candidates, ["app"], SearchMatchMode.And, 12).Select(r => r.Name).ToList();
        var or = SearchResultRanker.Shape(candidates, ["app"], SearchMatchMode.Or, 12).Select(r => r.Name).ToList();
        Assert.Equal(["apple.txt", "a-app.txt", "pineapple.txt", "sapphire.txt"], legacy);
        Assert.Equal(legacy, and);
        Assert.Equal(legacy, or);
    }

    [Fact]
    public void Phrase_BeatsSameOrder_BeatsAnyOrder()
    {
        var candidates = new[]
        {
            File("report-annual-final.pdf"),   // all words, any order
            File("annual-x-report.pdf"),       // all words, same order
            File("annual report.pdf"),         // entire phrase
        };
        var shaped = SearchResultRanker.Shape(
            candidates, ["annual", "report"], SearchMatchMode.And, 12);
        Assert.Equal(
            ["annual report.pdf", "annual-x-report.pdf", "report-annual-final.pdf"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void And_FiltersPartialMatches()
    {
        var shaped = SearchResultRanker.Shape(
            [File("annual-only.pdf"), File("annual report.pdf"), File("zzz.pdf")],
            ["annual", "report"], SearchMatchMode.And, 12);
        Assert.Single(shaped);
        Assert.Equal("annual report.pdf", shaped[0].Name);
    }

    [Fact]
    public void Or_KeepsPartialMatches_FirstWordBeforeOtherWords()
    {
        var shaped = SearchResultRanker.Shape(
            [
                File("zzz.pdf"),
                File("x-report.pdf"),      // other word only
                File("annual-only.pdf"),   // first word only
                File("annual report.pdf"), // entire phrase
            ],
            ["annual", "report"], SearchMatchMode.Or, 12);
        Assert.Equal(
            ["annual report.pdf", "annual-only.pdf", "x-report.pdf"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void MultiWord_EmptyWords_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            SearchResultRanker.Shape([File("a.txt")], [], SearchMatchMode.And, 12));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SearchResultRanker.Shape([File("a.txt")], ["a"], SearchMatchMode.And, 0));
    }

    [Fact]
    public void MultiWord_RespectsMaxResults()
    {
        var candidates = new[]
        {
            File("annual-a.pdf"), File("annual-b.pdf"), File("annual-c.pdf"),
        };
        var shaped = SearchResultRanker.Shape(
            candidates, ["annual"], SearchMatchMode.And, 2);
        Assert.Equal(2, shaped.Count);
    }

    [Fact]
    public void MaxResults_CapsAfterRanking()
    {
        var candidates = Enumerable.Range(0, 20)
            .Select(i => File($"app{i:00}.txt"));
        var shaped = SearchResultRanker.Shape(candidates, "app", 5);
        Assert.Equal(5, shaped.Count);
        Assert.Equal("app00.txt", shaped[0].Name);
    }

    [Fact]
    public void NoMatches_ReturnsEmpty_PopupShowsNoMatchFound()
    {
        var shaped = SearchResultRanker.Shape([File("cherry.txt")], "zzz", 12);
        Assert.Empty(shaped);
    }

    [Fact]
    public void Guards_RejectBadInput()
    {
        Assert.Throws<ArgumentNullException>(() => SearchResultRanker.Shape(null!, "app", 12));
        Assert.Throws<ArgumentException>(() => SearchResultRanker.Shape([File("a.txt")], "", 12));
        Assert.Throws<ArgumentOutOfRangeException>(() => SearchResultRanker.Shape([File("a.txt")], "app", 0));
    }

    [Fact]
    public void Cap_SameInstance_WhenAtOrUnderLimit()
    {
        var ranked = Enumerable.Range(0, 50).Select(i => File($"a{i:00}.txt")).ToList();
        var (items, truncated) = SearchResultRanker.Cap(ranked, SearchResultRanker.VisibleCap);
        Assert.False(truncated);
        Assert.Same(ranked, items);

        var under = ranked.Take(3).ToList();
        var (underItems, underTruncated) = SearchResultRanker.Cap(under, SearchResultRanker.VisibleCap);
        Assert.False(underTruncated);
        Assert.Same(under, underItems);
    }

    [Fact]
    public void Cap_TruncatesAndFlags_WhenOverLimit()
    {
        var ranked = Enumerable.Range(0, 51).Select(i => File($"a{i:00}.txt")).ToList();
        var (items, truncated) = SearchResultRanker.Cap(ranked, SearchResultRanker.VisibleCap);
        Assert.True(truncated);
        Assert.Equal(50, items.Count);
        Assert.Equal("a00.txt", items[0].Name);
        Assert.Equal("a49.txt", items[49].Name);
        Assert.NotSame(ranked, items);
    }

    [Fact]
    public void Cap_Guards_RejectBadInput()
    {
        Assert.Throws<ArgumentNullException>(() => SearchResultRanker.Cap(null!, 50));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SearchResultRanker.Cap([File("a.txt")], 0));
    }
}
