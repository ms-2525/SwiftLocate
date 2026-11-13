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

    // ---- ~ path mode (docs/Global-Search-Path-Logic.md) ----

    [Fact]
    public void PathMode_KeepsPathOnlyRows_BelowNameMatches()
    {
        SearchResult name = new("GST Reconciliation", @"E:\Compliance\GST Reconciliation", true);
        SearchResult path = new("Notices 2026", @"D:\Work\GST Returns\Notices 2026", true);
        SearchResult none = new("Photos", @"D:\Pictures", true);

        var shaped = SearchResultRanker.Shape(
            [path, none, name], ["gst"], SearchMatchMode.And, 12, matchPath: true);

        Assert.Equal(["GST Reconciliation", "Notices 2026"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void PathModeOff_KeepsTodaysNameOnlyFilter()
    {
        SearchResult name = new("GST Reconciliation", @"E:\Compliance\GST Reconciliation", true);
        SearchResult path = new("Notices 2026", @"D:\Work\GST Returns\Notices 2026", true);

        var shaped = SearchResultRanker.Shape(
            [path, name], ["gst"], SearchMatchMode.And, 12);

        Assert.Single(shaped);
        Assert.Equal("GST Reconciliation", shaped[0].Name);
    }

    [Fact]
    public void PathMode_PhraseBeatsSameOrderBeatsAnyOrder()
    {
        SearchResult phrase = new("Notices", @"D:\Work\GST Returns\Notices", true);
        SearchResult sameOrder = new("Archive", @"D:\Work\GST\Returns\Archive", true);
        SearchResult anyOrder = new("Audit", @"D:\Work\Returns\GST\Audit", true);

        var shaped = SearchResultRanker.Shape(
            [anyOrder, sameOrder, phrase], ["gst", "returns"], SearchMatchMode.And, 12,
            matchPath: true);

        Assert.Equal(["Notices", "Archive", "Audit"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void PathMode_SameNameRows_AreDeterministicByFullPath()
    {
        SearchResult b = new("Clients", @"D:\B\Clients", true);
        SearchResult a = new("Clients", @"D:\A\Clients", true);

        var shaped = SearchResultRanker.Shape(
            [b, a], ["clients"], SearchMatchMode.And, 12, matchPath: true);

        Assert.Equal([@"D:\A\Clients", @"D:\B\Clients"], shaped.Select(r => r.FullPath));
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
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SearchResultRanker.Cap([File("a.txt")], -1));
    }

    [Fact]
    public void PhraseContainedNotPrefix_IsTier1_BeforeSameOrder()
    {
        // Tier 0 is prefix of the whole phrase; "x annual report.pdf" is
        // contained (tier 1) and must still beat same-order non-phrase.
        var shaped = SearchResultRanker.Shape(
            [File("annual-x-report.pdf"), File("x annual report.pdf")],
            ["annual", "report"], SearchMatchMode.And, 12);
        Assert.Equal(["x annual report.pdf", "annual-x-report.pdf"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void SameIgnoreCaseName_OrdinalTiebreakIsDeterministic()
    {
        var shaped = SearchResultRanker.Shape(
            [File("apple.txt"), File("Apple.txt")], "app", 12);
        // After ignore-case equality, ordinal puts 'A' (65) before 'a' (97).
        Assert.Equal(["Apple.txt", "apple.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void OverlappingRepeatedWord_IsAnyOrderNotSameOrder()
    {
        // "aaa" contains "aa" twice overlapping — InSameOrder advances
        // non-overlapping, so the second "aa" fails → tier 3. "aa-aa" is
        // same-order (tier 2) and must rank first.
        var shaped = SearchResultRanker.Shape(
            [File("aaa.txt"), File("aa-aa.txt")],
            ["aa", "aa"], SearchMatchMode.And, 12);
        Assert.Equal(["aa-aa.txt", "aaa.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void MultiWord_NullWordsOrNegativeMax_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            SearchResultRanker.Shape([File("a.txt")], null!, SearchMatchMode.And, 12));
        Assert.Throws<ArgumentNullException>(() =>
            SearchResultRanker.Shape(null!, ["a"], SearchMatchMode.And, 12));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SearchResultRanker.Shape([File("a.txt")], ["a"], SearchMatchMode.And, -1));
    }

    [Fact]
    public void UnknownMatchMode_TreatedAsAnd_DropsPartials()
    {
        var shaped = SearchResultRanker.Shape(
            [File("annual-only.pdf"), File("annual report.pdf")],
            ["annual", "report"], (SearchMatchMode)99, 12);
        Assert.Single(shaped);
        Assert.Equal("annual report.pdf", shaped[0].Name);
    }

    [Fact]
    public void EmptyCandidates_ReturnsEmpty()
    {
        Assert.Empty(SearchResultRanker.Shape(
            Array.Empty<SearchResult>(), "app", 12));
        Assert.Empty(SearchResultRanker.Shape(
            Array.Empty<SearchResult>(), ["app"], SearchMatchMode.And, 12));
    }

    [Fact]
    public void Cap_VisibleCapOne_KeepsFirstAndFlagsTruncation()
    {
        var ranked = new[] { File("a.txt"), File("b.txt") };
        var (items, truncated) = SearchResultRanker.Cap(ranked, 1);
        Assert.True(truncated);
        Assert.Single(items);
        Assert.Equal("a.txt", items[0].Name);
    }

    [Fact]
    public void MultiWord_RespectsMaxResults_KeepsBestRanked()
    {
        var candidates = new[]
        {
            File("zzz-annual.pdf"), File("annual report.pdf"), File("annual-a.pdf"),
        };
        var shaped = SearchResultRanker.Shape(
            candidates, ["annual"], SearchMatchMode.And, 2);
        Assert.Equal(["annual report.pdf", "annual-a.pdf"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void LiteralContains_Unchanged_WhenNoWildcard()
    {
        // Helper contract: no * / ? → today's contains match (separate
        // word or stuck inside a longer name).
        var shaped = SearchResultRanker.Shape(
            [File("invoice.pdf"), File("my-invoice.txt"), File("INV 2026.pdf"), File("other.txt")],
            "inv", 12);
        Assert.Equal(["INV 2026.pdf", "invoice.pdf", "my-invoice.txt"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void WildcardQuery_DoesNotLookForLiteralStarInTheName()
    {
        // If we Contains("Inv*"), every real file is dropped — Windows
        // names cannot hold *. Everything already filtered the set.
        var shaped = SearchResultRanker.Shape(
            [File("Invoice.pdf"), File("other.txt")], "Inv*", 12);
        Assert.Equal(["Invoice.pdf", "other.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void WildcardQuery_DoesNotReimplementEverythingGlob()
    {
        // my-invoice would be excluded by Everything for Inv*; the ranker
        // must not invent a second glob to drop it from a candidate list.
        var shaped = SearchResultRanker.Shape(
            [File("Inv"), File("Invoice.pdf"), File("my-invoice.txt")],
            "Inv*", 12);
        Assert.Equal(["Inv", "Invoice.pdf", "my-invoice.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void BareStar_KeepsEveryName()
    {
        var shaped = SearchResultRanker.Shape(
            [File("a.txt"), File("b.pdf")], "*", 12);
        Assert.Equal(["a.txt", "b.pdf"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void WildcardAndLiteral_LiteralWordStillRequired()
    {
        var shaped = SearchResultRanker.Shape(
            [File("Invoice.pdf"), File("Invoice 2026.pdf"), File("nope.txt")],
            ["Inv*", "2026"], SearchMatchMode.And, 12);
        Assert.Single(shaped);
        Assert.Equal("Invoice 2026.pdf", shaped[0].Name);
    }

    [Fact]
    public void FanOut_WildcardFirstWord_DoesNotPromoteLiteralOnlyHits()
    {
        // Engine lists: Inv* → Invoice.pdf; 2026 → report-2026.pdf.
        // Vacuous NameMatcher.Matches(Inv*) would rank the 2026-only file
        // as "all words". Provenance must keep Invoice.pdf first.
        var invStar = new[] { File("Invoice.pdf") };
        var y2026 = new[] { File("report-2026.pdf") };
        var both = new[] { File("Invoice 2026.pdf") };
        var shaped = SearchResultRanker.ShapeFromFanOut(
            [invStar.Concat(both).ToList(), y2026.Concat(both).ToList()],
            ["Inv*", "2026"], 12);
        Assert.Equal(
            ["Invoice 2026.pdf", "Invoice.pdf", "report-2026.pdf"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void FanOut_Guards_RejectBadInput()
    {
        Assert.Throws<ArgumentNullException>(() =>
            SearchResultRanker.ShapeFromFanOut(null!, ["a"], 12));
        Assert.Throws<ArgumentException>(() =>
            SearchResultRanker.ShapeFromFanOut([[File("a.txt")]], [], 12));
        Assert.Throws<ArgumentException>(() =>
            SearchResultRanker.ShapeFromFanOut([[File("a.txt")]], ["a", "b"], 12));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SearchResultRanker.ShapeFromFanOut([[File("a.txt")]], ["a"], 0));
    }

    [Fact]
    public void SingleWordWildcard_MatchesLegacyOverloadInBothModes()
    {
        var candidates = new[] { File("Inv"), File("Invoice.pdf"), File("my-invoice.txt") };
        var legacy = SearchResultRanker.Shape(candidates, "Inv*", 12).Select(r => r.Name).ToList();
        var and = SearchResultRanker.Shape(candidates, ["Inv*"], SearchMatchMode.And, 12).Select(r => r.Name).ToList();
        var or = SearchResultRanker.Shape(candidates, ["Inv*"], SearchMatchMode.Or, 12).Select(r => r.Name).ToList();
        Assert.Equal(["Inv", "Invoice.pdf", "my-invoice.txt"], legacy);
        Assert.Equal(legacy, and);
        Assert.Equal(legacy, or);
    }
}
