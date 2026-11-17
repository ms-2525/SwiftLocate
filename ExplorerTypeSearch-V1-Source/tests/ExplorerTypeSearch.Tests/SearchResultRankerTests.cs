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
        Assert.Equal(["apple.txt", "a-app.txt", "sapphire.txt", "pineapple.txt"],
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

    // ---- name quality: exact → prefix → word boundary → contains ----

    [Fact]
    public void ExactName_BeatsEveryPrefixAndContainsMatch()
    {
        // Owner report 2026-11-15: the item actually named after the typed
        // word must be first, not lost among names that merely contain it.
        var shaped = SearchResultRanker.Shape(
            [File("my sharex notes.txt"), File("sharex-backup.txt"), File("sharex")],
            "sharex", 12);

        Assert.Equal(
            ["sharex", "sharex-backup.txt", "my sharex notes.txt"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void WordBoundary_BeatsAMidWordContains()
    {
        // "grapple" sorts first alphabetically and contains "app" mid-word;
        // the boundary match must still win (fzf's boundary bonus).
        var shaped = SearchResultRanker.Shape(
            [File("grapple.txt"), File("z-app.txt")], "app", 12);

        Assert.Equal(["z-app.txt", "grapple.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void EarlierNameMatch_BeatsLaterNameMatchInTheSameTier()
    {
        // Owner report 2026-11-16: typing "monitormanager exe" painted two
        // screenshots (..._Everything_monitormanager.exe_-_Everything.png)
        // ABOVE MonitorManager.exe itself. All three match both words in
        // order (same tier, same word count), so the tie used to fall to
        // alphabetical — and "2026…" sorts before "Monitor…". The earliest
        // match position now decides first.
        var shot = new SearchResult(
            "2026-09-20_20-23-38-376_Everything_monitormanager.exe_-_Everything.png",
            @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-09\2026-09-20_20-23-38-376_Everything_monitormanager.exe_-_Everything.png",
            false);
        var exe = new SearchResult(
            "MonitorManager.exe",
            @"C:\Users\mayan\CascadeProjects\Multi Monitor\Visual Studio\bin\MonitorManager.exe",
            false);

        var shaped = SearchResultRanker.Shape(
            [shot, exe], ["monitormanager", "exe"], SearchMatchMode.And, 12);

        Assert.Equal(["MonitorManager.exe", shot.Name], shaped.Select(r => r.Name));
    }

    [Fact]
    public void EarlierSingleWordMatch_BeatsLaterOneInTheSameTier()
    {
        // Both are mid-word contains matches, so the tier is identical — but
        // "bapp" matches at index 1 while "axapp" matches at index 2, and
        // alphabetical alone would put "axapp" first ('a' < 'b').
        var shaped = SearchResultRanker.Shape(
            [File("axapp.txt"), File("bapp.txt")], "app", 12);

        Assert.Equal(["bapp.txt", "axapp.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void CamelHump_CountsAsAWordBoundary()
    {
        var shaped = SearchResultRanker.Shape(
            [File("preimage.txt"), File("coverInvoice.pdf")], "invoice", 12);

        Assert.Equal(["coverInvoice.pdf"], shaped.Select(r => r.Name));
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
    public void PathMode_NearerPathMatch_BeatsDeeperPathMatches()
    {
        // Strict AND (owner request 2026-11-16): every word must match
        // somewhere. All three rows match both words through the full path;
        // the folder whose match ends nearest its own name wins (fzf pathname
        // tiebreak + more name words), so it still leads its month subfolders.
        SearchResult folder = new("Screenshots", @"C:\Users\mayan\Documents\ShareX\Screenshots", true);
        SearchResult march = new("2026-03", @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-03", true);
        SearchResult november = new("2026-11", @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-11", true);

        var shaped = SearchResultRanker.Shape(
            [march, november, folder], ["screenshot", "sharex"], SearchMatchMode.And, 12,
            matchPath: true);

        Assert.Equal(["Screenshots", "2026-03", "2026-11"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void PathMode_DropsNamePartial_WhenPathMissesAWord()
    {
        // Strict AND: `swift .exe` must not keep Rebuild-SwiftLocate.cmd —
        // its name matches `swift` but neither its name nor its full path
        // contains `.exe`.
        SearchResult partial = new(
            "Rebuild-SwiftLocate.cmd",
            @"C:\Work\scripts\Rebuild-SwiftLocate.cmd", false);
        SearchResult full = new(
            "SwiftLocate_Dev.exe",
            @"C:\Work\bin\SwiftLocate_Dev.exe", false);

        var shaped = SearchResultRanker.Shape(
            [partial, full], ["swift", ".exe"], SearchMatchMode.And, 12,
            matchPath: true);

        Assert.Equal(["SwiftLocate_Dev.exe"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void PathMode_MoreMatchedNameWords_RankHigherInsideTheNameTier()
    {
        SearchResult one = new("Screenshots", @"D:\ShareX\Screenshots", true);
        SearchResult two = new("ShareX Screenshots", @"D:\ShareX Screenshots", true);

        var shaped = SearchResultRanker.Shape(
            [one, two], ["screenshot", "sharex"], SearchMatchMode.And, 12, matchPath: true);

        Assert.Equal(["ShareX Screenshots", "Screenshots"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void PathMode_ClosestMatchToTheName_WinsInsideOnePathTier()
    {
        // Both match through "ShareX"; "Zeta" sits directly inside it while
        // "Alpha" is one level deeper, so alphabetical order would be wrong.
        // This is fzf's `pathname` tiebreak: prefer the match nearest the name.
        SearchResult near = new("Zeta", @"C:\Documents\ShareX\Zeta", true);
        SearchResult far = new("Alpha", @"C:\Documents\ShareX\Screenshots\Alpha", true);

        var shaped = SearchResultRanker.Shape(
            [far, near], ["sharex"], SearchMatchMode.And, 12, matchPath: true);

        Assert.Equal(["Zeta", "Alpha"], shaped.Select(r => r.Name));
    }

    // ---- usage tiebreak (docs/Recent-Logic.md rule 16) ----

    /// <summary>0-based position in the given list, -1 when absent.</summary>
    private static Func<string, int> Usage(params string[] paths) =>
        path => Array.FindIndex(
            paths, p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Usage_WinsInsideTheNameBand()
    {
        var shaped = SearchResultRanker.Shape(
            [File("apple.txt"), File("apricot.txt")], "ap", 12,
            usageRank: Usage(@"C:\Top\apricot.txt"));

        Assert.Equal(["apricot.txt", "apple.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void Usage_LiftsAPrefixNameMatchAboveAnUnusedExactName()
    {
        // Owner report 2026-11-15: typing "publish" listed every folder named
        // publish on the whole disk and their own publish.cmd was nowhere to
        // be seen. A name match the owner has opened before leads the name
        // band — the 19 identical unopened "publish" folders stay below it.
        SearchResult exactUnused = new("publish", @"C:\gradle\docs\publish", true);
        SearchResult exactUnused2 = new("publish", @"C:\Android\src\publish", true);
        SearchResult usedFile = new("publish.cmd", @"C:\Work\Visual Studio\publish.cmd", false);

        var shaped = SearchResultRanker.Shape(
            [exactUnused, exactUnused2, usedFile], ["publish"], SearchMatchMode.And, 12,
            matchPath: true, usageRank: Usage(@"C:\Work\Visual Studio\publish.cmd"));

        Assert.Equal(
            ["publish.cmd", "publish", "publish"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void Usage_NeverLiftsAPathOnlyRowAboveANameMatch()
    {
        // Strict AND: a true name match (both words in the name) stays in
        // the name band — first inside that band, but below every name match
        // a used path row can never rise.
        SearchResult name = new("ShareX Screenshots", @"D:\ShareX Screenshots", true);
        SearchResult usedPath = new("2026-03", @"D:\ShareX\Screenshots\2026-03", true);
        SearchResult plainPath = new("2026-11", @"D:\ShareX\Screenshots\2026-11", true);
        SearchResult usedDeep = new("Alpha", @"D:\ShareX\Screenshots\Archive\Alpha", true);

        var shaped = SearchResultRanker.Shape(
            [plainPath, usedDeep, name, usedPath],
            ["screenshot", "sharex"], SearchMatchMode.And, 12, matchPath: true,
            usageRank: Usage(
                @"D:\ShareX\Screenshots\2026-03",
                @"D:\ShareX\Screenshots\Archive\Alpha"));

        Assert.Equal(["ShareX Screenshots", "2026-03", "Alpha", "2026-11"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void Usage_UnknownPathOrNoProvider_KeepsTheOldOrder()
    {
        var candidates = new[] { File("apple.txt"), File("application.txt"), File("apricot.txt") };
        var plain = SearchResultRanker.Shape(candidates, "ap", 12).Select(r => r.Name).ToList();
        var unknown = SearchResultRanker.Shape(
                candidates, "ap", 12, usageRank: Usage(@"C:\Top\something-else.txt"))
            .Select(r => r.Name).ToList();

        Assert.Equal(["apple.txt", "application.txt", "apricot.txt"], plain);
        Assert.Equal(plain, unknown);
    }

    [Fact]
    public void Usage_ThrowingProvider_CountsAsNeverUsed()
    {
        var shaped = SearchResultRanker.Shape(
            [File("apple.txt"), File("apricot.txt")], "ap", 12,
            usageRank: _ => throw new InvalidOperationException("store"));

        Assert.Equal(["apple.txt", "apricot.txt"], shaped.Select(r => r.Name));
    }

    [Fact]
    public void Usage_KindOnlyList_PutsUsedRowsFirst()
    {
        var shaped = SearchResultRanker.ShapeAll(
            [File("zeta.txt"), File("alpha.txt")], 12, Usage(@"C:\Top\zeta.txt"));

        Assert.Equal(["zeta.txt", "alpha.txt"], shaped.Select(r => r.Name));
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
        // "sapphire" matches at index 1, "pineapple" at index 4: same tier,
        // so the earlier position wins (owner rule 2026-11-16).
        Assert.Equal(["apple.txt", "a-app.txt", "sapphire.txt", "pineapple.txt"], legacy);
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
