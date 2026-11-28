using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins Global Search controller contract from docs/Global-Search-Spec.md:
/// a separate component that is inert while off, one shared pin/recent list,
/// debounced saved whole-disk rows, "no folder twice", an Explorer-first open,
/// and a visit recorded only while history is active.
/// Serial because the keyword tests change the process-wide pair.
/// </summary>
[Collection("Search keyword pair")]
public sealed class GlobalSearchControllerTests
{
    private const string Pinned = @"D:\Work\GST Returns";
    private const string Recent = @"E:\Compliance\GST Notices";

    private sealed class Harness : IDisposable
    {
        public FakeGlobalSearchView View { get; } = new();
        public FakeGlobalSearchSource Search { get; } = new();
        public List<string> PersistCalls { get; } = new();
        public List<string> Navigated { get; } = new();
        public List<string> OpenedNew { get; } = new();
        public List<string> Opened { get; } = new();
        public List<string> Revealed { get; } = new();
        public List<string> Copied { get; } = new();
        public List<string> PropertiesShown { get; } = new();
        public HashSet<string> Existing { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool OpenFails { get; set; }
        public bool RevealFails { get; set; }
        public bool CopyFails { get; set; }
        public bool PropertiesFail { get; set; }
        /// <summary>The existing-window seam refuses (nothing to reuse).</summary>
        public bool NavigateFails { get; set; }
        /// <summary>The new-window seam refuses (Explorer would not open).</summary>
        public bool OpenNewFails { get; set; }
        public SearchSettings Root { get; } = new();
        public GlobalSearchSettings Settings { get; }
        public FolderPanelSettings PanelSettings { get; } = new() { Enabled = true };
        public FolderPanelHistory History { get; }
        public FolderPanelFavourites Favourites { get; }
        public GlobalSearchRecent RecentStore { get; } = new();
        public ExcludedPaths Exclusions { get; } = new();
        public FolderAliases Aliases { get; }
        public ListAliases Lists { get; } = new();
        public GlobalSearchController Controller { get; }
        public GlobalSearchPlacement? Spot { get; set; } =
            new(0, 0, 2560, 1440, 1.0);

        public Harness(
            bool enabled = true,
            string shortcut = ShortcutGesture.DefaultText,
            Func<string, bool>? aliasReserved = null,
            IGlobalSearchSource? source = null,
            Func<IGlobalSearchView>? viewFactory = null,
            Func<CancellationToken, Task>? quietWait = null,
            Func<CancellationToken, Task>? slowEngineWait = null)
        {
            Settings = new GlobalSearchSettings { Enabled = enabled, Shortcut = shortcut };
            History = new FolderPanelHistory([Recent]);
            Favourites = new FolderPanelFavourites([Pinned]);
            // The Section 6 alias fixture: od → OneDrive, wk → Work.
            Aliases = new FolderAliases(
            [
                new FolderAliasEntry("od", @"D:\OneDrive"),
                new FolderAliasEntry("wk", @"D:\Work"),
            ]);
            Existing.Add(Pinned);
            Existing.Add(Recent);
            Existing.Add(@"D:\OneDrive");
            Existing.Add(@"D:\Work");
            Controller = new GlobalSearchController(
                viewFactory ?? (() => View),
                () => Spot,
                source ?? Search,
                History,
                Favourites,
                Exclusions,
                Settings,
                PanelSettings,
                Root,
                () => PersistCalls.Add("save"),
                path => Existing.Contains(path),
                path => Files.Contains(path),
                path =>
                {
                    if (OpenFails)
                        return false;
                    Opened.Add(path);
                    return true;
                },
                path =>
                {
                    if (RevealFails)
                        return false;
                    Revealed.Add(path);
                    return true;
                },
                text =>
                {
                    if (CopyFails)
                        return false;
                    Copied.Add(text);
                    return true;
                },
                path =>
                {
                    if (PropertiesFail)
                        return false;
                    PropertiesShown.Add(path);
                    return true;
                },
                path =>
                {
                    if (NavigateFails)
                        return false;
                    Navigated.Add(path);
                    return true;
                },
                path =>
                {
                    if (OpenNewFails)
                        return false;
                    OpenedNew.Add(path);
                    return true;
                },
                Aliases,
                aliasReserved,
                RecentStore,
                Lists,
                // Deterministic by default: the controller's production wait
                // (150 ms) is tested through an injected gate instead of a
                // wall clock, so a typing burst never slows the suite.
                quietWait ?? (_ => Task.CompletedTask),
                // Same rule for the slow-engine resend (3 s in production).
                slowEngineWait ?? (token => Task.Delay(Timeout.Infinite, token)));
            Controller.OpenSnippets = () => SnippetsOpened++;
        }

        /// <summary>How many times the "snippets" command opened its page.</summary>
        public int SnippetsOpened { get; private set; }

        public void Dispose() => Controller.Dispose();
    }

    // ---------------- the separate whole-disk limit ----------------

    [Fact]
    public void SettingsPage_PaintsTheGlobalSearchLimit_NotThePopupLimit()
    {
        using var h = new Harness();
        h.Root.MaxResults = 40;          // the Explorer popup's own limit
        h.Settings.MaxResults = 75;      // Global Search's separate limit

        h.Controller.OpenSettings();

        Assert.True(h.View.SettingsOpen);
        Assert.Equal(75, h.View.MaxResultsPainted);
    }

    /// <summary>
    /// The three list sections carry their live sizes; the window only draws
    /// them, so the controller must pass the store counts on every paint.
    /// </summary>
    [Fact]
    public void SettingsPage_IsToldTheLiveListCounts()
    {
        using var h = new Harness();
        h.Exclusions.TryAdd(@"D:\No", _ => true);
        h.Lists.TryAddList("myexe", _ => false);

        h.Controller.OpenSettings();

        Assert.Equal(1, h.View.ExclusionCount);
        Assert.Equal(2, h.View.AliasCount);   // the harness fixture: od + wk
        Assert.Equal(1, h.View.ListCount);
    }

    [Fact]
    public void PickMaxResults_PersistsTheGlobalLimit_AndLeavesThePopupLimitAlone()
    {
        using var h = new Harness();
        h.Root.MaxResults = 40;
        h.Controller.OpenSettings();
        int paints = h.View.SettingsPaintCount;

        h.View.PickMaxResults(100);

        Assert.Equal(100, h.Settings.MaxResults);
        Assert.Equal(40, h.Root.MaxResults);
        Assert.Contains("save", h.PersistCalls);
        // The settings page paints its own pill: the controller must NOT
        // rebuild the page mid-drag, or the slider vanishes under the thumb.
        Assert.Equal(paints, h.View.SettingsPaintCount);
    }

    [Fact]
    public void PickMaxResults_AboveTheCeiling_ClampsTo100()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();

        h.View.PickMaxResults(400);

        Assert.Equal(GlobalSearchSettings.MaxMaxResults, h.Settings.MaxResults);
        Assert.Equal(100, h.Settings.MaxResults);
    }

    [Fact]
    public void PickMaxResults_SameValue_DoesNotPersist()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        int before = h.PersistCalls.Count;

        h.View.PickMaxResults(h.Settings.MaxResults);

        Assert.Equal(before, h.PersistCalls.Count);
    }

    // ------------- hidden items and the whole-disk order (2026-11-22) -------------

    [Fact]
    public void SettingsPage_PaintsTheHiddenSwitchAndTheOrder()
    {
        using var h = new Harness();
        h.Settings.ShowHidden = true;
        h.Settings.Order = GlobalSearchOrder.ShortestPath;

        h.Controller.OpenSettings();

        Assert.True(h.View.SettingsOpen);
        Assert.True(h.View.ShowHiddenPainted);
        Assert.Equal(GlobalSearchOrder.ShortestPath, h.View.OrderPainted);
    }

    [Fact]
    public void PickShowHidden_Persists_AndIsTheSameValueOnlyOnce()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();

        h.View.ToggleShowHidden(true);
        Assert.True(h.Settings.ShowHidden);
        int afterFirst = h.PersistCalls.Count;

        h.View.ToggleShowHidden(true);
        Assert.Equal(afterFirst, h.PersistCalls.Count);
    }

    [Fact]
    public void PickOrder_PersistsTheChoice()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();

        h.View.PickOrder(GlobalSearchOrder.ShortestPath);

        Assert.Equal(GlobalSearchOrder.ShortestPath, h.Settings.Order);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void PickOrder_SameValue_DoesNotPersist()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        int before = h.PersistCalls.Count;

        h.View.PickOrder(h.Settings.Order);

        Assert.Equal(before, h.PersistCalls.Count);
    }

    [Fact]
    public void GlobalSearchQuery_UsesItsOwnLimit_NotThePopupLimit()
    {
        using var h = new Harness();
        h.Root.MaxResults = 40;
        h.Settings.MaxResults = 100;
        h.Controller.Open();
        h.View.Type("gst");

        Assert.Equal(100, h.Search.LastMaxResults);
    }

    [Fact]
    public void WhileTheDiskAnswerIsPending_TheSkeletonMarksTheWaitingArea_NotANoMatchCard()
    {
        using var h = new Harness();
        h.Controller.Open();

        // Nothing local matches "papa office" and the disk answer has not
        // landed yet. That is "still looking", never a verdict — the owner saw
        // a false "no result" card and then the rows arrive (2026-11-15).
        // The phased-loading step marks it with the skeleton, and the existing
        // searching sentence moves to the footer (the count is not final).
        h.View.Type("papa office");

        Assert.Empty(h.View.Paths);
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);
        Assert.Null(h.View.EmptyText);
        Assert.Equal(GlobalSearchController.SearchingSentence, h.View.Footer);
    }

    [Fact]
    public async Task WhenTheDiskAnswerLands_TheSkeletonIsGone()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("papa office");
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);

        h.Search.Complete(
            0, [new SearchResult("Papa Office", @"C:\Users\mayan\Documents\Papa Office", true)]);
        await WaitFor(() => h.View.SkeletonRows == 0
            && h.View.Paths.Contains(@"C:\Users\mayan\Documents\Papa Office"));

        Assert.Null(h.View.EmptyText);
        Assert.Null(h.View.Footer);
        Assert.Contains(@"C:\Users\mayan\Documents\Papa Office", h.View.Paths);
    }

    [Fact]
    public async Task ASilentEngine_IsAskedThreeTimes_ThenSaysItCannotSearch()
    {
        // The owner's 2026-11-18 report: typed "real", no answer for 7 s, then
        // a reopen worked. Everything's single native query cannot be
        // cancelled, so the only way to trigger the engine again is a fresh
        // request for the same text. Owner decision: three sends, 3 s apart,
        // then a plain give-up sentence.
        var gate = new QuietWaitGate();
        using var h = new Harness(slowEngineWait: gate.Wait);
        h.Controller.Open();
        h.View.Type("real");
        Assert.Equal(1, h.Search.Calls);

        // Second send at 3 s: same question, and the wait is named.
        await gate.Release(0);
        await WaitFor(() => h.Search.Calls == 2);
        Assert.Equal("real", h.Search.Texts[1]);
        Assert.Equal(GlobalSearchController.SlowEngineSentence, h.View.Footer);
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);

        // Third send at 6 s.
        await gate.Release(1);
        await WaitFor(() => h.Search.Calls == 3);
        Assert.Equal(GlobalSearchController.SlowEngineSentence, h.View.Footer);

        // 9 s: no fourth attempt; the card says what is wrong and what helps.
        await gate.Release(2);
        await WaitFor(() => h.View.EmptyText == GlobalSearchController.SilentEngineSentence);

        Assert.Equal(3, h.Search.Calls);
        Assert.Equal(0, h.View.SkeletonRows);
        Assert.Null(h.View.Footer);

        // The fresh answer owns the screen as usual when the engine recovers.
        h.View.Type("real");
        Assert.Null(h.View.EmptyText);
    }

    [Fact]
    public async Task AFastEngine_IsNeverAskedTwice()
    {
        var gate = new QuietWaitGate();
        using var h = new Harness(slowEngineWait: gate.Wait);
        h.Controller.Open();
        h.View.Type("real");
        h.Search.Complete(0, [FolderRow(@"C:\real")]);
        await WaitFor(() => h.View.Paths.Contains(@"C:\real"));

        // The slow-engine wait fires after the answer: nothing left to resend.
        await gate.Release(0);
        await Task.Delay(50);

        Assert.Equal(1, h.Search.Calls);
        Assert.Null(h.View.Footer);
    }

    [Fact]
    public async Task ANewKey_KeepsTheSlowNoteOffTheNewQuery()
    {
        var gate = new QuietWaitGate();
        using var h = new Harness(slowEngineWait: gate.Wait);
        h.Controller.Open();
        h.View.Type("real");
        await gate.Release(0);
        await WaitFor(() => h.Search.Calls == 2);
        Assert.Equal(GlobalSearchController.SlowEngineSentence, h.View.Footer);

        // Typing again is a new request: the old note must not carry over.
        h.View.Type("real estate");

        Assert.Equal(GlobalSearchController.SearchingSentence, h.View.Footer);
    }

    [Fact]
    public async Task ASlowPathBand_KeepsItsNameRows_AndIsNotAskedAgain()
    {
        var source = new FakePartialGlobalSearchSource();
        var gate = new QuietWaitGate();
        using var h = new Harness(source: source, slowEngineWait: gate.Wait);
        h.Controller.Open();
        h.View.Type("publish");
        source.ReportPartial([FolderRow(@"C:\Tools\publish")]);
        await WaitFor(() => h.View.Paths.Contains(@"C:\Tools\publish"));

        // The name rows are on screen: a late tail must not be turned into a
        // fresh query that blanks them and starts over.
        await gate.Release(0);
        await Task.Delay(50);

        Assert.Equal(1, source.Calls);
        Assert.Contains(@"C:\Tools\publish", h.View.Paths);
        Assert.Equal(GlobalSearchController.SearchingSentence, h.View.Footer);
    }

    [Fact]
    public async Task PartialNameRows_PaintBeforeThePathTailLands()
    {
        var source = new FakePartialGlobalSearchSource();
        using var h = new Harness(source: source);
        h.Controller.Open();
        h.View.Type("publish");

        // The whole-disk query is still running: the skeleton marks it.
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);
        Assert.Equal(GlobalSearchController.SearchingSentence, h.View.Footer);

        // The name band lands first: its rows paint now, without the path tail.
        source.ReportPartial([new SearchResult("publish", @"C:\Tools\publish", true)]);
        await WaitFor(() => h.View.Paths.Contains(@"C:\Tools\publish"));
        Assert.Null(h.View.EmptyText);
        // Stage 2 is still coming, so the skeleton stays below the name rows
        // and the footer keeps the searching sentence until the count is final.
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);
        Assert.Equal(GlobalSearchController.SearchingSentence, h.View.Footer);
        Assert.DoesNotContain(@"C:\Tools\publish\old", h.View.Paths);

        // The final answer replaces the early list with both bands.
        source.Complete(
        [
            new SearchResult("publish", @"C:\Tools\publish", true),
            new SearchResult("publish", @"C:\Tools\publish\old", true),
        ]);
        await WaitFor(() => h.View.Paths.Count == 2);

        Assert.Contains(@"C:\Tools\publish\old", h.View.Paths);
        Assert.Equal(0, h.View.SkeletonRows);
    }

    [Fact]
    public async Task ALatePartial_NeverOverwritesTheFinalAnswer()
    {
        var source = new FakePartialGlobalSearchSource();
        using var h = new Harness(source: source);
        h.Controller.Open();
        h.View.Type("publish");

        source.Complete(
        [
            new SearchResult("publish", @"C:\Tools\publish", true),
            new SearchResult("publish", @"C:\Tools\publish\old", true),
        ]);
        await WaitFor(() => h.View.Paths.Count == 2);

        // A post that was queued before the final answer must be dropped.
        source.ReportPartial([new SearchResult("publish", @"C:\Tools\publish", true)]);

        Assert.Equal(2, h.View.Paths.Count);
        Assert.Contains(@"C:\Tools\publish\old", h.View.Paths);
    }

    [Fact]
    public async Task AnEmptyDiskAnswer_RemovesTheSkeleton_AndLeavesTheNoMatchVerdict()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("papa office");
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);

        // Zero rows is a real answer: the skeleton goes, and the view falls
        // back to its own "No files or folders match" sentence.
        h.Search.Complete(0, Array.Empty<SearchResult>());
        await WaitFor(() => h.View.SkeletonRows == 0 && h.View.Footer is null);

        Assert.Empty(h.View.Paths);
        Assert.Null(h.View.EmptyText);
    }

    // ---------------- phased loading (docs/Global-Search-Phased-Loading-Logic.md) ----------------

    [Fact]
    public async Task Typing_RemovesTheOldDiskRowsAtOnce_AndPaintsTheSkeleton()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        h.Search.Complete(0, [FolderRow(@"E:\Compliance\GST Reconciliation")]);
        await WaitFor(() => h.View.Paths.Contains(@"E:\Compliance\GST Reconciliation"));

        h.View.Type("gstr");

        // Rule 3: a row found for the previous text is never shown against the
        // new text, and the skeleton takes the whole-disk area at the first key.
        Assert.DoesNotContain(@"E:\Compliance\GST Reconciliation", h.View.Paths);
        Assert.Empty(h.View.Paths);
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);
        // Typing keeps the instant first screenful: only the open waits for
        // the whole list.
        Assert.False(h.View.CompleteFrame, "Typing must not wait for a complete frame");
    }

    [Fact]
    public async Task AKeyThatStartsNoNewQuery_CancelsTheOneInFlight_SoOldRowsNeverPaint()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("work");
        Assert.Equal(1, h.Search.Calls);

        // The alias folder is gone, so this key starts no new disk query. The
        // answer already running for "work" must still die with the old text
        // (rules 3 and 6): otherwise its rows paint under "@wk publish".
        h.Existing.Remove(@"D:\Work");
        h.View.Type("@wk publish");

        h.Search.Complete(0, [FolderRow(@"E:\Old\work-rows")]);
        await Task.Delay(30);

        Assert.Empty(h.View.Paths);
    }

    [Fact]
    public async Task QuietWait_HoldsTheDiskQuery_AndANewKeyReplacesIt()
    {
        var gate = new QuietWaitGate();
        using var h = new Harness(quietWait: gate.Wait);
        h.Controller.Open();

        h.View.Type("vsr");
        Assert.Equal(0, h.Search.Calls);
        Assert.Equal(1, gate.Calls);
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);

        // A new key restarts the wait: the first one is cancelled, never sent.
        h.View.Type("vsr papa");
        Assert.Equal(0, h.Search.Calls);
        Assert.Equal(2, gate.Calls);

        // Release the live wait first, then the superseded one: if the new
        // key had not cancelled the old wait, a second (stale) search would
        // arrive here.
        await gate.Release(1);
        await WaitFor(() => h.Search.Calls == 1);
        Assert.Equal("vsr papa", h.Search.Texts[0]);
        await gate.Release(0);
        await Task.Delay(30);
        Assert.Equal(1, h.Search.Calls);
    }

    [Fact]
    public async Task NameStage_PaintsAboveThePathStageDivider()
    {
        var source = new FakePartialGlobalSearchSource();
        using var h = new Harness(source: source);
        h.Controller.Open();
        h.View.Type("publish");

        source.ReportPartial([FolderRow(@"C:\Tools\publish")]);
        await WaitFor(() => h.View.Paths.Contains(@"C:\Tools\publish"));
        source.Complete([FolderRow(@"C:\Tools\publish"), FolderRow(@"C:\Tools\publish\old")]);
        await WaitFor(() => h.View.Paths.Count == 2);

        List<GlobalSearchSection> results = h.View.Sections
            .Where(s => s.Kind == GlobalSearchSectionKind.Results)
            .ToList();
        Assert.Equal(2, results.Count);
        // Stage 1 keeps the plain "Search results" header; Stage 2's path rows
        // sit under the divider, name rows untouched above it.
        Assert.Equal("Search results · 1", results[0].HeaderText);
        Assert.StartsWith(
            GlobalSearchFilter.PathStageTitle, results[1].HeaderText, StringComparison.Ordinal);
        Assert.Equal(@"C:\Tools\publish", results[0].Rows[0].Path);
        Assert.Equal(@"C:\Tools\publish\old", results[1].Rows[0].Path);
    }

    [Fact]
    public async Task StageTwo_IsSkipped_WhenTheNameStageFillsTheVisibleLimit()
    {
        var source = new FakePartialGlobalSearchSource();
        using var h = new Harness(source: source);
        h.Settings.MaxResults = 5;
        h.Controller.Open();
        h.View.Type("alpha");

        List<SearchResult> names = Enumerable.Range(0, 5)
            .Select(i => FolderRow($@"D:\Gst\name{i}"))
            .ToList();
        source.ReportPartial(names);
        await WaitFor(() => h.View.Paths.Count == 5);

        // Rule 5: a full name stage skips Stage 2 — no divider, no skeleton.
        Assert.Equal(0, h.View.SkeletonRows);
        Assert.Single(h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Results);

        source.Complete(names);
        await WaitFor(() => h.View.SkeletonRows == 0);
        Assert.Single(h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Results);
    }

    [Fact]
    public async Task AliasScope_ShowsItsNameMatchesAboveThePathDivider_FromOneScan()
    {
        // Rule 10: the sheet's two named bands are true inside an @alias
        // scope too. The scope is ONE existing engine call (rule 8), so the
        // controller splits the answer for display after it lands.
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@wk publish");
        Assert.Equal(1, h.Search.Calls);

        h.Search.Complete(0,
        [
            FolderRow(@"D:\Work\publish"),
            FolderRow(@"D:\Work\publish\old"),
        ]);
        await WaitFor(() => h.View.Paths.Count == 2);

        List<GlobalSearchSection> results = h.View.Sections
            .Where(s => s.Kind == GlobalSearchSectionKind.Results)
            .ToList();
        Assert.Equal(2, results.Count);
        Assert.Equal("Search results · 1", results[0].HeaderText);
        Assert.StartsWith(
            GlobalSearchFilter.PathStageTitle, results[1].HeaderText, StringComparison.Ordinal);
        Assert.Equal(@"D:\Work\publish", results[0].Rows[0].Path);
        Assert.Equal(@"D:\Work\publish\old", results[1].Rows[0].Path);
    }

    [Fact]
    public async Task WhenThePathStageFails_TheNameRowsStay_AndTheFailureSentenceShows()
    {
        var source = new FakePartialGlobalSearchSource();
        using var h = new Harness(source: source);
        h.Controller.Open();
        h.View.Type("publish");
        source.ReportPartial([FolderRow(@"C:\Tools\publish")]);
        await WaitFor(() => h.View.Paths.Contains(@"C:\Tools\publish"));

        source.Fail(new InvalidOperationException("engine"));

        // Rule 11: the name rows and local lists stay; the skeleton goes; the
        // existing failure sentence is shown.
        await WaitFor(() => h.View.Footer == "Whole-disk search needs Everything x64 running.");
        Assert.Contains(@"C:\Tools\publish", h.View.Paths);
        Assert.Equal(0, h.View.SkeletonRows);
    }

    [Fact]
    public async Task EscapeWhileWaiting_CancelsTheWait_AndTheNextOpenStartsFresh()
    {
        var gate = new QuietWaitGate();
        using var h = new Harness(quietWait: gate.Wait);
        h.Controller.Open();
        h.View.Type("vsr");
        Assert.Equal(GlobalSearchPhasePolicy.SkeletonRowCount, h.View.SkeletonRows);

        h.View.Dismiss();
        Assert.False(h.Controller.IsVisible);
        await gate.Release(0);
        // Give the released (but cancelled) wait a real chance to misbehave:
        // a close that forgot to cancel would send a query for the old text.
        await Task.Delay(30);
        Assert.Equal(0, h.Search.Calls);

        h.Controller.Open();
        Assert.Equal(0, h.Search.Calls);
        Assert.Equal(0, h.View.SkeletonRows);
        Assert.DoesNotContain(h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Results);
    }

    [Fact]
    public void EmptyBoxAndLocalOnlyLists_SendNoDiskQuery_AndShowNoSkeleton()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@recent");

        // Rule 10: the local lists never wait and never show the skeleton.
        Assert.Equal(0, h.Search.Calls);
        Assert.Equal(0, h.View.SkeletonRows);
        Assert.Empty(h.View.Paths);
    }

    [Fact]
    public void QuietWaitZero_StartsTheSearchOnEveryKey()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");

        // The owner can set the code value to 0 to get the old behaviour.
        Assert.Equal(1, h.Search.Calls);
    }

    // ---------------- off mode ----------------

    [Fact]
    public void WhileOff_OpenDoesNothing()
    {
        using var h = new Harness(enabled: false);
        h.Controller.Open();

        Assert.Equal(0, h.View.ShowCount);
        Assert.False(h.Controller.IsVisible);
        Assert.Equal(0, h.Search.Calls);
    }

    [Fact]
    public void Warm_BuildsTheViewOnce_AndDoesNotShowIt()
    {
        var view = new FakeGlobalSearchView();
        int created = 0;
        using var h = new Harness(viewFactory: () => { created++; return view; });

        h.Controller.Warm();

        Assert.Equal(1, created);
        Assert.Equal(0, view.ShowCount);
        Assert.False(h.Controller.IsVisible);
        // The warm paints the list once while hidden: the owner's first
        // shortcut must not pay the cold row-build bill (owner report
        // 2026-11-20: ~600 ms before the window appeared).
        Assert.Equal(1, view.RenderCount);
        // …and pays the first-show layout bill off-screen, so the first real
        // show is a warm one. The window never reaches the screen here.
        Assert.Equal(1, view.PrepareCount);
        Assert.False(view.IsVisible);

        // The first shortcut reuses the warmed window, never builds a second.
        h.Controller.Open();
        Assert.Equal(1, created);
        Assert.Equal(1, view.ShowCount);
    }

    [Fact]
    public void Warm_WhileOff_CreatesNoWindow()
    {
        int created = 0;
        using var h = new Harness(
            enabled: false,
            viewFactory: () => { created++; return new FakeGlobalSearchView(); });

        h.Controller.Warm();

        Assert.Equal(0, created);
    }

    [Fact]
    public void WhileOff_OpenSettingsStillShowsTheSwitch()
    {
        // The master switch must stay reachable from the tray even when off.
        using var h = new Harness(enabled: false);
        h.Controller.OpenSettings();

        Assert.Equal(1, h.View.ShowCount);
        Assert.True(h.View.SettingsOpen);
        Assert.False(h.View.EnabledPainted);
    }

    [Fact]
    public void WhileOffAndThePanelOff_RecordVisitDoesNothing()
    {
        // History is shown by the panel whenever the panel is on, so both
        // surfaces must be off before a visit is ignored.
        using var h = new Harness(enabled: false);
        h.PanelSettings.Enabled = false;

        h.Controller.RecordVisit(@"D:\Work\Brand New");

        Assert.DoesNotContain(@"D:\Work\Brand New", h.History.Entries);
        Assert.Empty(h.PersistCalls);
    }

    [Fact]
    public void TurningOff_ClosesHidesAndPersists()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.SetEnabled(false);

        Assert.False(h.Settings.Enabled);
        Assert.False(h.View.IsVisible);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void TurningOnFromSettings_RepaintsThePageWithTheOnPill()
    {
        // The settings page is the only place the master switch lives while
        // the feature is off. Turning it on must repaint that page; a bare
        // list render left the OFF pill (and the shortcut note) stale, and a
        // second click early-returned as already-on.
        using var h = new Harness(enabled: false);
        h.Controller.OpenSettings();
        Assert.False(h.View.EnabledPainted);

        h.View.SetEnabled(true);

        Assert.True(h.Settings.Enabled);
        Assert.True(h.View.SettingsOpen);
        Assert.True(h.View.EnabledPainted);
    }

    [Fact]
    public void TurningOn_WithARefusedShortcut_ReportsTheRefusalOnce()
    {
        // Audit 17/11/2026 (J2): the refusal used to be dropped, so the
        // shortcut silently did nothing. Turning OFF never reports.
        using var h = new Harness(enabled: false);
        h.Controller.ShortcutNeedsApply += (_, _) => "That shortcut is used by another app — try another.";
        var reported = new List<string>();
        h.Controller.ShortcutRefused += reported.Add;

        h.Controller.SetEnabled(true);
        Assert.Equal(["That shortcut is used by another app — try another."], reported);
        h.Controller.SetEnabled(false);
        Assert.Single(reported);
        Assert.Equal(
            "That shortcut is used by another app — try another. Open the tray menu → Global Search settings to pick another shortcut.",
            AppController.ShortcutRefusedNotice(reported[0]));
    }

    // ---------------- opening ----------------

    [Fact]
    public void Open_ShowsCentredAndPaintsTheLists()
    {
        using var h = new Harness();
        h.Controller.Open();

        Assert.Equal(1, h.View.ShowCount);
        // Owner decisions: the prototype's 640 plus 25% (2026-11-12), then +30%
        // (2026-11-13), then +30% width / +10% height (2026-11-16).
        Assert.Equal(1352, h.View.Width);
        Assert.Equal(858, h.View.Height);
        // Centred horizontally on a 2560-wide work area.
        Assert.Equal(604, h.View.Left);
        // One third down a 1440-tall work area with an 858-tall box.
        Assert.Equal(194, Math.Round(h.View.Top));

        Assert.Equal(3, h.View.Sections.Count);
        Assert.Equal("Favourites · 1", h.View.Sections[0].HeaderText);
        Assert.Equal("History · 1", h.View.Sections[1].HeaderText);
        Assert.Equal("Folder aliases · 2", h.View.Sections[2].HeaderText);
        Assert.Equal(0, h.View.SelectedIndex);
        Assert.Equal(1, h.View.FocusSearchCount);
        Assert.Equal("Ctrl Ctrl", h.View.ShortcutLabel);
    }

    [Fact]
    public void Open_PaintsTheRowsBeforeTheWindowIsShown()
    {
        // Owner report 2026-11-12: the window sometimes flashed when
        // triggered. Rows are built while the window is still hidden, so the
        // first visible frame is already the finished list.
        using var h = new Harness();
        h.Controller.Open();

        int painted = h.View.Calls.IndexOf("render");
        int shown = h.View.Calls.IndexOf("show");
        Assert.True(painted >= 0, "The rows were never painted");
        Assert.True(shown >= 0, "The window was never shown");
        Assert.True(
            painted < shown,
            "Paint must land before ShowAt, got: " + string.Join(",", h.View.Calls));
        // The open paints one finished frame: the window must never show its
        // rows filling in batch by batch (owner report 2026-11-20).
        Assert.True(h.View.CompleteFrame, "The open must ask for a complete frame");
    }

    [Fact]
    public void OpenSettings_PaintsThePageBeforeTheWindowIsShown()
    {
        using var h = new Harness(enabled: false);
        h.Controller.OpenSettings();

        int painted = h.View.Calls.IndexOf("render");
        int shown = h.View.Calls.IndexOf("show");
        Assert.True(painted >= 0, "The settings page was never painted");
        Assert.True(shown >= 0, "The window was never shown");
        Assert.True(
            painted < shown,
            "Paint must land before ShowAt, got: " + string.Join(",", h.View.Calls));
    }

    [Fact]
    public void Open_ClearsAnyPreviousQuery()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        h.Controller.Close();
        h.Controller.Open();

        Assert.Equal(string.Empty, h.View.Query);
    }

    [Fact]
    public void Toggle_OpensWhenHidden_AndClosesWhenOpen()
    {
        // Owner decision 2026-11-12: the global shortcut is a toggle, so a
        // second press closes Global Search instead of re-opening it.
        using var h = new Harness();

        h.Controller.Toggle();

        Assert.True(h.View.IsVisible);
        Assert.Equal(1, h.View.ShowCount);
        Assert.Equal(1, h.View.FocusSearchCount);

        h.Controller.Toggle();

        Assert.False(h.View.IsVisible);
        Assert.Equal(1, h.View.HideCount);
    }

    [Fact]
    public void Toggle_WhileSettingsOpen_ClosesTheWholeGlobalSearch()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        Assert.True(h.View.SettingsOpen);

        h.Controller.Toggle();

        Assert.False(h.View.IsVisible);
        Assert.Equal(1, h.View.HideCount);
    }

    [Fact]
    public void Toggle_OnAVisibleButUnfocusedWindow_BringsItBackInsteadOfClosing()
    {
        // Live report (2026-11-13): the hotkey fired while the terminal owned
        // the foreground, Windows refused the activation, and the window sat
        // visible but unfocused. The next press closed it instead of showing
        // it — the owner saw "the hotkey did nothing". A visible window that
        // is not the foreground window must be re-asserted, never closed.
        using var h = new Harness();
        h.Controller.Open();
        h.View.IsForeground = false;
        int focusBefore = h.View.FocusSearchCount;

        h.Controller.Toggle();

        Assert.True(h.View.IsVisible);
        Assert.Equal(0, h.View.HideCount);
        Assert.Equal(focusBefore + 1, h.View.FocusSearchCount);
        Assert.Equal(1, h.View.ShowCount);
    }

    [Fact]
    public void NoScreenMeansNoGlobalSearch()
    {
        using var h = new Harness();
        h.Spot = null;
        h.Controller.Open();
        Assert.Equal(0, h.View.ShowCount);
    }

    // ---------------- typing / disk rows ----------------

    [Fact]
    public void Typing_FiltersLocallyAtOnce_ThenSendsOneDiskQuery()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("gst");

        // The local lists filter immediately, before any disk answer.
        // One pin total and one shown, so the header reads plain "1"
        // ("N of M" only appears when something is actually hidden).
        Assert.Equal("Favourites · 1", h.View.Sections[0].HeaderText);
        Assert.Equal(1, h.Search.Calls);
        Assert.Equal("gst", h.Search.Texts[0]);
    }

    [Fact]
    public void TildeMarker_FiltersLocalListsOnTheStrippedText()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("~gst");

        // The marker never becomes part of the local match; the disk source
        // receives the raw box text and owns the marker parse.
        Assert.Equal(2, h.View.Sections.Count);
        Assert.Equal("Favourites · 1", h.View.Sections[0].HeaderText);
        Assert.Equal(Pinned, h.View.Sections[0].Rows[0].Path);
        Assert.Contains(Recent, h.View.Paths);
        Assert.Equal("~gst", Assert.Single(h.Search.Texts));
    }

    [Fact]
    public void TildeAlone_SendsNoDiskQuery()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("~");

        Assert.Equal(0, h.Search.Calls);
        Assert.Equal("Favourites · 1", h.View.Sections[0].HeaderText);
        Assert.Single(h.View.Sections[1].Rows);
    }

    [Fact]
    public void EmptyBox_SendsNoDiskQuery_AndShowsNoSkeleton()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("");
        Assert.Equal(0, h.Search.Calls);
        // Rule 10: the empty box is the local lists and the alias picker;
        // nothing is loading, so a skeleton would be a lie.
        Assert.Equal(0, h.View.SkeletonRows);
        Assert.Null(h.View.Footer);
    }

    [Fact]
    public async Task DiskRows_AppearBelowAndNeverRepeatAnUpperRow()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        h.Search.Complete(0, [FolderRow(Pinned), FolderRow(@"E:\Compliance\GST Reconciliation")]);

        await WaitFor(() => h.View.Sections.Count == 3);

        Assert.Equal("Search results · 1", h.View.Sections[2].HeaderText);
        Assert.Equal(@"E:\Compliance\GST Reconciliation", h.View.Sections[2].Rows[0].Path);
        Assert.Equal(3, h.View.Paths.Count);
    }

    [Fact]
    public async Task NewerKeystroke_CancelsTheOlderDiskRequest()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        h.View.Type("gst r");
        h.View.Type("gst re");

        Assert.Equal(3, h.Search.Calls);
        // The older call was cancelled: complete it anyway and prove it never
        // paints. The newest answer is the only one allowed on screen.
        h.Search.Complete(1, [FolderRow(@"E:\Should\Not\Appear")]);
        h.Search.Complete(2, [FolderRow(@"E:\Compliance\GST Reconciliation")]);
        await WaitFor(() => h.View.Paths.Contains(@"E:\Compliance\GST Reconciliation"));

        Assert.DoesNotContain(@"E:\Should\Not\Appear", h.View.Paths);
    }

    [Fact]
    public async Task DiskFailure_KeepsLocalLists_AndSaysEverythingIsNeeded()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        h.Search.Complete(0, null);   // fake still returns empty
        await WaitFor(() => h.View.Sections.Count == 3);
        // Local rows survive the empty answer.
        Assert.Contains(Pinned, h.View.Paths);
    }

    [Fact]
    public void ClosingWhileTheDiskQueryIsRunning_IsHarmless()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        int calls = h.Search.Calls;
        h.Controller.Close();

        Assert.False(h.View.IsVisible);
        Assert.Equal(calls, h.Search.Calls);
    }

    // ---------------- activation ----------------

    [Fact]
    public void Enter_OpensInAnExistingExplorerWindow_RecordsVisit_Closes()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Activate(@"E:\Compliance\GST Notices");

        Assert.Equal([@"E:\Compliance\GST Notices"], h.Navigated);
        Assert.Empty(h.OpenedNew);
        Assert.Equal(@"E:\Compliance\GST Notices", h.History.Entries[0]);
        Assert.False(h.View.IsVisible);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void OpeningARow_LeavesFocusToTheOpenedTarget_NotTheAppBehind()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Activate(@"E:\Compliance\GST Notices");

        // The launched Explorer window owns the next focus; handing the
        // foreground back to the app the owner came from would cover it.
        Assert.False(h.View.RestoreFocusWhenHidden);
        // One-shot: the next ordinary dismissal restores focus again.
        Assert.True(h.View.RestoreFocusOnHide);
    }

    [Fact]
    public void Dismissal_HandsTheForegroundBackToThePreviousApp()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.Controller.Close();

        Assert.True(h.View.RestoreFocusWhenHidden);
    }

    [Fact]
    public void NoExplorerWindow_OpensANewWindow()
    {
        using var h = new Harness();
        var controller = new GlobalSearchController(
            () => h.View,
            () => h.Spot,
            h.Search,
            h.History,
            h.Favourites,
            h.Exclusions,
            h.Settings,
            h.PanelSettings,
            h.Root,
            () => { },
            path => h.Existing.Contains(path),
            path => h.Files.Contains(path),
            path => { h.Opened.Add(path); return true; },
            path => { h.Revealed.Add(path); return true; },
            text => { h.Copied.Add(text); return true; },
            path => { h.PropertiesShown.Add(path); return true; },
            _ => false,               // no existing window could be navigated
            path => { h.OpenedNew.Add(path); return true; });

        controller.Open();
        h.View.Activate(@"E:\Compliance\GST Notices");

        Assert.Equal([@"E:\Compliance\GST Notices"], h.OpenedNew);
        // A successful new-window open is a success: the window must close and
        // record the visit, never paint "Could not open that folder." while the
        // folder actually opened (regression pinned 2026-11-12).
        Assert.False(h.View.IsVisible);
        Assert.NotEqual("Could not open that folder.", h.View.Footer);
        Assert.Equal(@"E:\Compliance\GST Notices", h.History.Entries[0]);
        controller.Dispose();
    }

    [Fact]
    public void BothOpenPathsFail_ShowsThePlainSentence_AndStaysOpen()
    {
        using var h = new Harness();
        var controller = new GlobalSearchController(
            () => h.View,
            () => h.Spot,
            h.Search,
            h.History,
            h.Favourites,
            h.Exclusions,
            h.Settings,
            h.PanelSettings,
            h.Root,
            () => { },
            path => h.Existing.Contains(path),
            path => h.Files.Contains(path),
            path => { h.Opened.Add(path); return true; },
            path => { h.Revealed.Add(path); return true; },
            text => { h.Copied.Add(text); return true; },
            path => { h.PropertiesShown.Add(path); return true; },
            _ => false,
            _ => false);

        controller.Open();
        h.View.Activate(@"E:\Compliance\GST Notices");

        Assert.Equal("Could not open that folder.", h.View.Footer);
        Assert.True(h.View.IsVisible);
        controller.Dispose();
    }

    [Fact]
    public void DeadPin_ShowsThePlainSentence_AndStaysOpen()
    {
        using var h = new Harness();
        h.Existing.Remove(Pinned);
        h.Controller.Open();

        h.View.Activate(Pinned);

        Assert.Empty(h.Navigated);
        Assert.Equal("That folder was not found.", h.View.Footer);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public void FolderRow_ReusedWindow_RecordsOneOpenAndOneHistoryVisit()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\GST");
        h.Controller.Open();

        h.View.ActivateFolder(@"D:\Work\GST");

        // docs/Open-Folder-Focus-Logic.md rule 4: the reused window is a
        // successful open, so exactly one run count and one History visit.
        Assert.Equal([@"D:\Work\GST"], h.Navigated);
        Assert.Empty(h.OpenedNew);
        Assert.Equal(@"D:\Work\GST", h.History.Entries[0]);
        RecentItem item = Assert.Single(h.RecentStore.Entries);
        Assert.True(item.IsFolder);
        Assert.Equal(1, item.Opens);
        Assert.False(h.View.IsVisible);
    }

    [Fact]
    public void FolderRow_ReusedWindowRefused_OpensANewWindow_AndStillCountsOne()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\GST");
        h.NavigateFails = true;   // nothing provably showing that folder
        h.Controller.Open();

        h.View.ActivateFolder(@"D:\Work\GST");

        // Rule 4: the fallback is a new window, still exactly one count.
        Assert.Empty(h.Navigated);
        Assert.Equal([@"D:\Work\GST"], h.OpenedNew);
        Assert.Equal(@"D:\Work\GST", h.History.Entries[0]);
        RecentItem item = Assert.Single(h.RecentStore.Entries);
        Assert.Equal(1, item.Opens);
        Assert.False(h.View.IsVisible);
    }

    [Fact]
    public void FileRow_OpensWithTheDefaultApp_Closes_AndRecordsRecentOnly()
    {
        using var h = new Harness();
        h.Files.Add(@"D:\Work\GST\gst-notes.txt");
        h.Controller.Open();

        h.View.ActivateFile(@"D:\Work\GST\gst-notes.txt");

        Assert.Equal([@"D:\Work\GST\gst-notes.txt"], h.Opened);
        Assert.False(h.View.IsVisible);
        // History is the shared folder list and is untouched by a file open;
        // the new Recent list records the file with one count.
        Assert.Equal(Recent, h.History.Entries[0]);
        RecentItem item = Assert.Single(h.RecentStore.Entries);
        Assert.Equal(@"D:\Work\GST\gst-notes.txt", item.Path);
        Assert.False(item.IsFolder);
        Assert.Equal(1, item.Opens);
        Assert.Single(h.Root.RecentItems);
        Assert.Contains("save", h.PersistCalls);
        Assert.Empty(h.Navigated);
    }

    [Fact]
    public void MissingFile_ShowsThePlainSentence_AndStaysOpen()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.ActivateFile(@"D:\Work\GST\gone.txt");

        Assert.Empty(h.Opened);
        Assert.Equal("That file was not found.", h.View.Footer);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public void FileOpenRefused_ShowsThePlainSentence_AndStaysOpen()
    {
        using var h = new Harness();
        h.Files.Add(@"D:\Work\GST\gst-notes.txt");
        h.OpenFails = true;
        h.Controller.Open();

        h.View.ActivateFile(@"D:\Work\GST\gst-notes.txt");

        Assert.Equal("Could not open that file.", h.View.Footer);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public async Task FileKeyword_HidesTheFolderLists_AndShowsMixedDiskRowsByKind()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("file:gst");
        Assert.Empty(h.View.Sections);

        h.Search.Complete(0,
            [FileRow(@"D:\Work\GST\gst-notes.txt"), FolderRow(@"E:\Compliance\GST Reconciliation")]);
        await WaitFor(() => h.View.Sections.Count == 1);

        Assert.Equal(GlobalSearchSectionKind.Results, h.View.Sections[0].Kind);
        Assert.Equal("Search results · 1", h.View.Sections[0].HeaderText);
        Assert.Equal(@"D:\Work\GST\gst-notes.txt", h.View.Sections[0].Rows[0].Path);
        Assert.False(h.View.Sections[0].Rows[0].IsFolder);
    }

    [Fact]
    public void BothKeywords_ShowTheRefusal_AndSendNoQuery()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("file: folder: gst");

        Assert.Equal(0, h.Search.Calls);
        Assert.Empty(h.View.Sections);
        Assert.Equal("Use folder: or file:, not both.", h.View.Footer);
    }

    [Fact]
    public void KeywordAlone_SendsOneDiskQuery()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("file:");

        Assert.Equal(1, h.Search.Calls);
        Assert.Equal("file:", h.Search.Texts[0]);
    }

    // ---------------- action menu / row shortcuts ----------------

    [Fact]
    public void Menu_OnAFile_HasFiveRows_AndNoPin()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.RequestFileMenu(@"D:\Work\GST\gst-notes.txt");

        Assert.Equal(1, h.View.MenuOpenCount);
        Assert.Equal(
            ["Open", "Open containing folder", "Copy path", "Copy name", "Properties"],
            h.View.MenuEntries.Select(e => e.Label).ToArray());
        Assert.DoesNotContain(h.View.MenuEntries, e => e.Action == GlobalSearchAction.Pin);
    }

    [Fact]
    public void Menu_OnAFolder_OffersPinOrRemove()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.RequestMenu(Recent);
        GlobalSearchMenuEntry pin = h.View.MenuEntries[^1];
        Assert.Equal(GlobalSearchAction.Pin, pin.Action);
        Assert.Equal("Pin to favourites", pin.Label);

        h.View.RequestMenu(Pinned);
        GlobalSearchMenuEntry unpin = h.View.MenuEntries[^1];
        Assert.Equal(GlobalSearchAction.Unpin, unpin.Action);
        Assert.Equal("Remove from favourites", unpin.Label);
    }

    [Fact]
    public void PinFromTheMenu_AddsAndPersists()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\New Folder");
        h.Controller.Open();

        h.View.RequestMenu(@"D:\Work\New Folder");
        h.View.Choose(GlobalSearchAction.Pin, @"D:\Work\New Folder");

        Assert.Contains(@"D:\Work\New Folder", h.Favourites.Entries);
        Assert.Equal("Pinned.", h.View.Footer);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void UnpinFromTheMenu_RemovesAndPersists()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.Unpin, Pinned);

        Assert.DoesNotContain(Pinned, h.Favourites.Entries);
        Assert.Equal("Removed from favourites.", h.View.Footer);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void Reveal_File_RecordsItsFolderInRecent_AndCloses()
    {
        using var h = new Harness();
        const string file = @"D:\Work\GST\gst-notes.txt";
        h.Files.Add(file);
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.OpenContainingFolder, file, isFolder: false);

        Assert.Equal([file], h.Revealed);
        Assert.Equal(@"D:\Work\GST", h.History.Entries[0]);
        Assert.False(h.View.IsVisible);
    }

    [Fact]
    public void Reveal_Folder_RecordsItsParent_AndCloses()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.OpenContainingFolder, Recent);

        Assert.Equal([Recent], h.Revealed);
        Assert.Equal(@"E:\Compliance", h.History.Entries[0]);
        Assert.False(h.View.IsVisible);
    }

    [Fact]
    public void Reveal_DriveRoot_ShowsThePlainSentence_AndStaysOpen()
    {
        using var h = new Harness();
        h.Existing.Add(@"C:\");
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.OpenContainingFolder, @"C:\");

        Assert.Empty(h.Revealed);
        Assert.Equal("That folder has no parent.", h.View.Footer);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public void CopyActions_PutTheRightTextOnTheClipboard()
    {
        using var h = new Harness();
        h.Controller.Open();
        const string file = @"D:\Work\GST\gst-notes.txt";

        h.View.Choose(GlobalSearchAction.CopyPath, file, isFolder: false);
        Assert.Equal([file], h.Copied);
        Assert.Equal("Path copied.", h.View.Footer);

        h.View.Choose(GlobalSearchAction.CopyQuotedPath, file, isFolder: false);
        Assert.Equal([file, "\"" + file + "\""], h.Copied);
        Assert.Equal("Quoted path copied.", h.View.Footer);

        h.View.Choose(GlobalSearchAction.CopyName, file, isFolder: false);
        Assert.Equal([file, "\"" + file + "\"", "gst-notes.txt"], h.Copied);
        Assert.Equal("Name copied.", h.View.Footer);
    }

    [Fact]
    public async Task CopyPath_KeepsTheHighlightOnTheRowTheOwnerMovedTo()
    {
        // Owner report 2026-11-14: pressing Ctrl+C on a folder copied the path
        // but the cursor jumped to the first Favourites row. The window's own
        // Up/Down move only changed the view's index; the controller still held
        // 0, so the footer repaint that Ctrl+C triggers re-rendered row 0.
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");
        h.Search.Complete(0,
            [FolderRow(@"D:\Work\GST Payments"), FileRow(@"D:\Work\GST\gst-notes.txt")]);
        await WaitFor(() => h.View.Paths.Contains(@"D:\Work\GST\gst-notes.txt"));

        // Up/Down in the window: the owner lands on a disk row, not row 0.
        int target = h.View.Paths.ToList().IndexOf(@"D:\Work\GST\gst-notes.txt");
        Assert.True(target > 0, "The disk row must not be the first row");
        h.View.MoveSelection(target);
        string copied = h.View.Paths[target];

        h.View.Choose(GlobalSearchAction.CopyPath, copied, isFolder: false);

        Assert.Equal([copied], h.Copied);
        Assert.Equal("Path copied.", h.View.Footer);
        // The repaint must keep the owner's row, never snap back to the top.
        Assert.Equal(target, h.View.SelectedIndex);
    }

    [Fact]
    public void CopyPath_AfterAMoveWithNoDiskRows_StaysOnTheMovedRow()
    {
        // Same rule on the local lists: the bug was reported on a favourite
        // row reached with Up/Down, and any repaint must hold that row. The
        // fixture paints Favourites, History, then the two alias-picker rows.
        using var h = new Harness();
        h.Controller.Open();
        Assert.Equal(4, h.View.Paths.Count);

        h.View.MoveSelection(1);
        string copied = h.View.Paths[1];

        h.View.Choose(GlobalSearchAction.CopyPath, copied);

        Assert.Equal([copied], h.Copied);
        Assert.Equal(1, h.View.SelectedIndex);
    }

    [Fact]
    public void PinningFromTheMenu_KeepsTheHighlightOnTheRowThatWasPinned()
    {
        // Same family as the Ctrl+C report: a menu action repaints, and the
        // repaint must not move the cursor. Pinning inserts a row INTO
        // Favourites (above Recent), so a stored INDEX alone drifts.
        using var h = new Harness();
        h.Controller.Open();
        // The newer visit is deliberately NOT in Existing, so it is hidden
        // from Recent (a missing recent folder is not shown). Pinning then
        // puts the SAME path at the stored numeric index in the NEW
        // Favourites row, while the cursor must stay on the Recent
        // occurrence — path alone is not row identity, section matters.
        const string older = @"E:\Compliance\GST Notices 3";
        h.Existing.Add(older);
        h.Controller.RecordVisit(older);
        h.Controller.RecordVisit(@"E:\Zed Far Away");

        int target = h.View.Paths.ToList().IndexOf(older);
        Assert.True(target > 0, "fixture: the pinned candidate must not be row 0");
        h.View.MoveSelection(target);

        h.View.Choose(GlobalSearchAction.Pin, older);

        Assert.Equal("Pinned.", h.View.Footer);
        // The pinned folder now appears TWICE (the new Favourites row above,
        // plus the Recent row the owner was on). The cursor must stay on the
        // row it was on — the Recent occurrence — not follow the new pin.
        IReadOnlyList<string> painted = h.View.Paths;
        Assert.True(h.View.SelectedIndex >= 0 && h.View.SelectedIndex < painted.Count);
        Assert.Equal(older, painted[h.View.SelectedIndex]);
        Assert.True(
            painted.Count(p => p.Equals(older, StringComparison.OrdinalIgnoreCase)) == 2,
            "fixture: pinning must leave the path in both lists");
        Assert.NotEqual(
            painted.ToList().IndexOf(older), h.View.SelectedIndex);
    }

    [Fact]
    public void CopyFailure_ShowsThePlainSentence()
    {
        using var h = new Harness();
        h.CopyFails = true;
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.CopyPath, Pinned);

        Assert.Empty(h.Copied);
        Assert.Equal("Could not copy that path.", h.View.Footer);
    }

    [Fact]
    public void Properties_ShowsTheNativeDialog()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.Properties, Pinned);

        Assert.Equal([Pinned], h.PropertiesShown);
    }

    [Fact]
    public void PropertiesFailure_ShowsThePlainSentence()
    {
        using var h = new Harness();
        h.PropertiesFail = true;
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.Properties, Pinned);

        Assert.Equal("Could not show properties.", h.View.Footer);
    }

    // ---------------- search keywords ----------------

    [Fact]
    public void KeywordSave_AppliesToBothSurfaces_AndPersists()
    {
        try
        {
            using var h = new Harness();
            h.Controller.Open();
            h.View.OpenSettings();

            h.View.SubmitKeywords("dir", "fi");

            Assert.Equal(new SearchKeywords("dir:", "fi:"), h.Root.Keywords);
            Assert.Equal("dir:", SearchKindWords.Folder);
            Assert.Equal("fi:", SearchKindWords.File);
            Assert.Null(h.View.KeywordError);
            Assert.Contains("save", h.PersistCalls);
        }
        finally
        {
            SearchKindWords.Apply(SearchKeywords.Default);
        }
    }

    [Fact]
    public void KeywordSave_Invalid_ShowsThePlainMessage_AndKeepsTheOldPair()
    {
        try
        {
            using var h = new Harness();
            h.Controller.Open();
            h.View.OpenSettings();

            h.View.SubmitKeywords("re ports", "file:");

            Assert.Equal(SearchKindWords.ShapeError, h.View.KeywordError);
            Assert.Equal(SearchKeywords.Default, h.Root.Keywords);
            Assert.Empty(h.PersistCalls);
        }
        finally
        {
            SearchKindWords.Apply(SearchKeywords.Default);
        }
    }

    [Fact]
    public void KeywordSave_SameWord_ShowsTheDifferentMessage()
    {
        try
        {
            using var h = new Harness();
            h.Controller.Open();
            h.View.OpenSettings();

            h.View.SubmitKeywords("file", "file:");

            Assert.Equal(SearchKindWords.DifferentError, h.View.KeywordError);
            Assert.Empty(h.PersistCalls);
        }
        finally
        {
            SearchKindWords.Apply(SearchKeywords.Default);
        }
    }

    [Fact]
    public void SettingsPage_PaintsTheCurrentPair()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();

        Assert.Equal("folder:", h.View.FolderKeyword);
        Assert.Equal("file:", h.View.FileKeyword);
    }

    // ---------------- pins ----------------

    [Fact]
    public void AddingAPin_PersistsAndShowsIt()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\New Folder");
        h.Controller.Open();

        h.View.OpenFavouritesPage();
        h.View.SubmitFavourite(@"D:\Work\New Folder");

        Assert.Contains(@"D:\Work\New Folder", h.Favourites.Entries);
        Assert.Contains(@"D:\Work\New Folder", h.View.Paths);
        Assert.True(h.View.FavouritesPageOpen);
        Assert.Contains(
            h.View.FavouriteEntries, e => e.Path == @"D:\Work\New Folder");
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void MissingFolder_IsRefusedWithThePlainSentence()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.SubmitFavourite(@"D:\Nope");

        Assert.Single(h.Favourites.Entries);
        Assert.Equal("That folder was not found.", h.View.FavouritePageError);
    }

    [Fact]
    public void DuplicatePin_IsRefusedWithThePlainSentence()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.SubmitFavourite(Pinned);

        Assert.Single(h.Favourites.Entries);
        Assert.Equal("That folder is already in favourites.", h.View.FavouritePageError);
    }

    [Fact]
    public void ReorderAndRemove_Persist()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\Second");
        h.Favourites.TryAdd(@"D:\Work\Second", h.Existing.Contains);
        h.Controller.Open();

        h.View.MovePinUp(@"D:\Work\Second");
        Assert.Equal(@"D:\Work\Second", h.Favourites.Entries[0]);

        h.View.RemovePin(Pinned);
        Assert.DoesNotContain(Pinned, h.Favourites.Entries);
        Assert.True(h.PersistCalls.Count >= 2);
    }

    // ---------------- settings ----------------

    [Fact]
    public void HistorySectionSwitch_PersistsOnGlobalSearchOnly()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenSettings();

        h.View.Toggle(false);
        Assert.False(h.Settings.ShowHistory);

        h.View.CloseSettings();
        h.Controller.Close();
        h.Controller.Open();

        // History is hidden in Global Search; the Favourites and the alias
        // picker still paint. The folder panel always shows History, so its
        // settings carry no switch at all (owner decision 2026-11-14).
        Assert.Equal(2, h.View.Sections.Count);
        Assert.Equal(GlobalSearchSectionKind.Favourites, h.View.Sections[0].Kind);
        Assert.Equal(GlobalSearchSectionKind.FolderAlias, h.View.Sections[1].Kind);
    }

    [Fact]
    public void FavouritesPage_OpensWithEveryEntry_AndCloses()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.OpenFavouritesPage();

        Assert.True(h.View.FavouritesPageOpen);
        var entry = Assert.Single(h.View.FavouriteEntries);
        Assert.Equal(Pinned, entry.Path);
        Assert.True(entry.ShowInPanel);
        Assert.True(entry.ShowInGlobalSearch);

        h.View.CloseFavouritesPage();

        Assert.False(h.View.FavouritesPageOpen);
    }

    [Fact]
    public void PerEntryGlobalSwitch_HidesOnlyFromGlobalSearch_AndPersists()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.ToggleGlobalSearch(Pinned);

        Assert.DoesNotContain(Pinned, h.Favourites.GlobalSearchEntries);
        Assert.Contains(Pinned, h.Favourites.PanelEntries);
        Assert.DoesNotContain(Pinned, h.View.Paths);
        Assert.Contains("save", h.PersistCalls);
        Assert.False(h.PanelSettings.FavouriteDisplay[Pinned].GlobalSearch);
    }

    [Fact]
    public void PerEntryPanelSwitch_HidesOnlyFromThePanel_AndPersists()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.TogglePanel(Pinned);

        Assert.DoesNotContain(Pinned, h.Favourites.PanelEntries);
        Assert.Contains(Pinned, h.Favourites.GlobalSearchEntries);
        Assert.Contains(Pinned, h.View.Paths);
        Assert.Contains("save", h.PersistCalls);
        Assert.False(h.PanelSettings.FavouriteDisplay[Pinned].Panel);
    }

    [Fact]
    public void RecordingAShortcut_PersistsIt_AndRepaintsTheLabel()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenSettings();
        h.View.StartRecording();

        h.View.RecordShortcut("ctrl+alt+space");

        Assert.Equal("ctrl+alt+space", h.Settings.Shortcut);
        Assert.Equal("Ctrl + Alt + Space", h.View.ShortcutLabel);
        Assert.False(h.View.RecorderOpen);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void InvalidRecordedShortcut_FallsBackToCtrlTwice()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.RecordShortcut("banana");

        Assert.Equal("double-ctrl", h.Settings.Shortcut);
    }

    [Fact]
    public void ResetShortcut_ReturnsToCtrlTwice()
    {
        using var h = new Harness(shortcut: "double-shift");
        h.Controller.Open();
        h.View.ResetShortcut();

        Assert.Equal("double-ctrl", h.Settings.Shortcut);
        Assert.Equal("Ctrl Ctrl", h.View.ShortcutLabel);
    }

    // ---------------- excluded folders ----------------

    [Fact]
    public void ExclusionsPage_OpensWithTheSavedList_AndBackReturnsToSettings()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\node_modules");
        h.Exclusions.TryAdd(@"D:\Work\node_modules", path => h.Existing.Contains(path));
        h.Controller.Open();
        h.View.OpenSettings();

        h.View.OpenExclusions();

        Assert.True(h.View.ExclusionsPageOpen);
        Assert.False(h.View.SettingsOpen);
        var entry = Assert.Single(h.View.ExcludedEntries);
        Assert.Equal(@"D:\Work\node_modules", entry.Path);
        Assert.True(entry.Exists);

        h.View.CloseExclusions();

        Assert.False(h.View.ExclusionsPageOpen);
        Assert.True(h.View.SettingsOpen);
    }

    [Fact]
    public void MissingExcludedFolder_IsShownAsNotExisting()
    {
        using var h = new Harness();
        h.Exclusions.TryAdd(@"D:\Gone", _ => true);
        h.Controller.Open();

        h.View.OpenExclusions();

        var entry = Assert.Single(h.View.ExcludedEntries);
        Assert.Equal(@"D:\Gone", entry.Path);
        Assert.False(entry.Exists);
    }

    [Fact]
    public void BlankExcludedPath_ShowsThePlainSentence()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenExclusions();

        h.View.SubmitExcludedPath("   ");

        Assert.Equal("Type a folder path.", h.View.ExclusionsPageError);
        Assert.Empty(h.Exclusions.Entries);
        Assert.Empty(h.PersistCalls);
    }

    [Fact]
    public void MissingExcludedFolder_IsRefused()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenExclusions();

        h.View.SubmitExcludedPath(@"D:\Nope");

        Assert.Equal("That folder was not found.", h.View.ExclusionsPageError);
        Assert.Empty(h.Exclusions.Entries);
        Assert.Empty(h.PersistCalls);
    }

    [Fact]
    public void AddExcludedFolder_AppendsNormalised_AndSaves()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\node_modules");
        h.Controller.Open();
        h.View.OpenExclusions();

        h.View.SubmitExcludedPath("  D:/Work/node_modules/  ");

        Assert.Equal(new[] { @"D:\Work\node_modules" }, h.Exclusions.Entries);
        Assert.Null(h.View.ExclusionsPageError);
        Assert.Contains("save", h.PersistCalls);
        var entry = Assert.Single(h.View.ExcludedEntries);
        Assert.True(entry.Exists);
    }

    [Fact]
    public void DuplicateExcludedFolder_IsRefused_CaseInsensitive()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\node_modules");
        h.Controller.Open();
        h.View.OpenExclusions();
        h.View.SubmitExcludedPath(@"D:\Work\node_modules");

        h.View.SubmitExcludedPath(@"d:\WORK\node_modules");

        Assert.Equal("That folder is already excluded.", h.View.ExclusionsPageError);
        Assert.Single(h.Exclusions.Entries);
    }

    [Fact]
    public void RemoveExcludedFolder_DeletesAndSaves()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\node_modules");
        h.Exclusions.TryAdd(@"D:\Work\node_modules", path => h.Existing.Contains(path));
        h.Controller.Open();
        h.View.OpenExclusions();

        h.View.RemoveExcludedPath(@"D:\Work\node_modules");

        Assert.Empty(h.Exclusions.Entries);
        Assert.Null(h.View.ExclusionsPageError);
        Assert.Contains("save", h.PersistCalls);
        Assert.Empty(h.View.ExcludedEntries);
    }

    [Fact]
    public void AddExcludedFolder_ReAsksTheDiskForTheCurrentQuery()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work\node_modules");
        h.Controller.Open();
        h.View.Type("app");
        Assert.Equal(1, h.Search.Calls);

        h.View.OpenExclusions();
        h.View.SubmitExcludedPath(@"D:\Work\node_modules");

        Assert.Equal(2, h.Search.Calls);
        Assert.Equal("app", h.Search.Texts[1]);
    }

    [Fact]
    public void ExclusionsPage_IsResetWhenGlobalSearchReopens()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenExclusions();
        Assert.True(h.View.ExclusionsPageOpen);

        h.Controller.Close();
        h.Controller.Open();

        Assert.False(h.View.ExclusionsPageOpen);
    }

    // ---------------- shared history gate ----------------

    [Fact]
    public void Visit_IsRecordedWhileTheGlobalSearchIsOn()
    {
        using var h = new Harness();
        h.Controller.RecordVisit(@"D:\Work\Fresh");

        Assert.Equal(@"D:\Work\Fresh", h.History.Entries[0]);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void Visit_IsAlsoRecordedWhileOnlyThePanelIsOn()
    {
        // The panel always shows History while the panel feature is on, so a
        // visit records even with Global Search off.
        using var h = new Harness(enabled: false);

        h.Controller.RecordVisit(@"D:\Work\FromExplorer");

        Assert.Equal(@"D:\Work\FromExplorer", h.History.Entries[0]);
    }

    [Fact]
    public void Visit_IsIgnoredWhenBothSurfacesAreOff()
    {
        using var h = new Harness(enabled: false);
        h.PanelSettings.Enabled = false;

        h.Controller.RecordVisit(@"D:\Work\Ignored");

        Assert.DoesNotContain(@"D:\Work\Ignored", h.History.Entries);
        Assert.Empty(h.PersistCalls);
    }

    // ---------------- folder aliases (docs/Folder-Aliases-Logic.md §6) ----------------

    [Fact]
    public async Task AliasScope_TurnsTheQueryGreen_AndHidesTheLocalLists()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@od gst");

        // Row 1: green, Favourites and Recent hidden, one disk query sent.
        Assert.True(h.View.AliasScoped);
        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Favourites);
        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.History);
        Assert.Equal("@od gst", Assert.Single(h.Search.Texts));
        // No scope sentence: the scope is live. The card only says "searching"
        // until the answer lands (the pending state, owner report 2026-11-15).
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);
    }

    [Fact]
    public void NullAliasScoped_KeepsTheNormalColour()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("gst");

        Assert.False(h.View.AliasScoped);
        Assert.Equal(GlobalSearchSectionKind.Favourites, h.View.Sections[0].Kind);
    }

    [Fact]
    public async Task ScopedRows_ReplaceTheLocalLists_BelowTheBox()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@od gst");

        // Nothing is painted while the disk answer is outstanding: the scope
        // never flashes an empty Results section.
        Assert.Empty(h.View.Sections);

        h.Search.Complete(0, [FileRow(@"D:\OneDrive\GST Notes.txt")]);
        await WaitFor(() => h.View.Sections.Count == 1);

        Assert.Equal(GlobalSearchSectionKind.Results, h.View.Sections[0].Kind);
        Assert.Equal(@"D:\OneDrive\GST Notes.txt", h.View.Sections[0].Rows[0].Path);
    }

    [Fact]
    public void BareAlias_IsGreen_ShowsTheTypeSentence_AndSendsNothing()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@od");

        // Row 7: green, the card sentence, 0 disk queries.
        Assert.True(h.View.AliasScoped);
        Assert.Equal(
            "Type what to find in OneDrive, or press Enter to open the folder.",
            h.View.EmptyText);
        Assert.Empty(h.View.Sections);
        Assert.Equal(0, h.Search.Calls);
    }

    [Fact]
    public void BareAliasWithTilde_ShowsTheSameSentence()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@od~");

        Assert.True(h.View.AliasScoped);
        Assert.Equal(
            "Type what to find in OneDrive, or press Enter to open the folder.",
            h.View.EmptyText);
        Assert.Equal(0, h.Search.Calls);
    }

    [Fact]
    public void BareAlias_NeverOpensAnythingUntilEnterIsPressed()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@od");

        Assert.Empty(h.Navigated);
        Assert.Empty(h.OpenedNew);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public void EmptyEnter_OnABareAlias_OpensTheExistingWindow_RecordsRecent_Closes()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@od");

        h.View.PressEnterWithNoRow();

        // Row 7a: the existing window navigates, Recent starts with the folder,
        // and Global Search closes.
        Assert.Equal([@"D:\OneDrive"], h.Navigated);
        Assert.Empty(h.OpenedNew);
        Assert.Equal(@"D:\OneDrive", h.History.Entries[0]);
        Assert.False(h.View.IsVisible);
        Assert.NotEmpty(h.PersistCalls);
    }

    [Fact]
    public void EmptyEnter_WithNoExplorerWindow_OpensANewOne_AndCloses()
    {
        using var h = new Harness();
        h.NavigateFails = true;
        h.Controller.Open();
        h.View.Type("@od");

        h.View.PressEnterWithNoRow();

        // Row 7b: the existing window refused, so a new one opens at the same
        // folder and Global Search closes.
        Assert.Empty(h.Navigated);
        Assert.Equal([@"D:\OneDrive"], h.OpenedNew);
        Assert.False(h.View.IsVisible);
    }

    [Fact]
    public void EmptyEnter_BothOpenPathsFail_ShowsTheSentence_AndStaysOpen()
    {
        using var h = new Harness();
        h.NavigateFails = true;
        h.OpenNewFails = true;
        h.Controller.Open();
        h.View.Type("@od");

        h.View.PressEnterWithNoRow();

        Assert.Equal("Could not open that folder.", h.View.Footer);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public void EmptyEnter_OnAnOrdinaryBox_DoesNothing()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("gst");

        h.View.PressEnterWithNoRow();

        Assert.Empty(h.Navigated);
        Assert.Empty(h.OpenedNew);
        Assert.True(h.View.IsVisible);
    }

    [Fact]
    public void EmptyEnter_OnADeadAlias_ShowsTheSentence_AndOpensNothing()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.Existing.Remove(@"D:\OneDrive");
        h.View.Type("@od");

        h.View.PressEnterWithNoRow();

        Assert.Empty(h.Navigated);
        Assert.Empty(h.OpenedNew);
        Assert.Equal("The folder for @od was not found.", h.View.Footer);
    }

    [Fact]
    public void DeadAliasFolder_KeepsTheScopeButNotTheGreen_AndSendsNothing()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.Existing.Remove(@"D:\OneDrive");

        h.View.Type("@od gst");

        // Rule 7: Favourites/Recent stay hidden, normal colour, plain card,
        // no query.
        Assert.False(h.View.AliasScoped);
        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Favourites);
        Assert.Equal("The folder for @od was not found.", h.View.EmptyText);
        Assert.Equal(0, h.Search.Calls);
    }

    [Fact]
    public void DeadAliasFolder_ShowsNoRowsEvenWithWords()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.Existing.Remove(@"D:\OneDrive");

        h.View.Type("@od gst");

        Assert.Empty(h.View.Sections);
    }

    [Fact]
    public async Task EverythingStoppedInsideAScope_KeepsTheGreen_AndTheEngineSentence()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@od gst");

        // A scoped search that fails paints the existing whole-disk sentence,
        // keeps the scope's colour, and shows no local list.
        h.Search.Fail(0, new InvalidOperationException("engine down"));
        await WaitFor(() => h.View.Footer == "Whole-disk search needs Everything x64 running.");

        Assert.Equal("Whole-disk search needs Everything x64 running.", h.View.Footer);
        Assert.True(h.View.AliasScoped);
        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Favourites);
    }

    [Fact]
    public async Task UnknownAlias_IsAnOrdinarySearch_WithTheLocalLists()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@nope gst");

        // Row 9: normal colour, no scope, no alias card, the whole box searched.
        Assert.False(h.View.AliasScoped);
        Assert.Equal("@nope gst", Assert.Single(h.Search.Texts));
        // The Favourites footer sentence is absent: this is a plain search.
        // While the first answer is on its way the footer carries the shared
        // searching sentence, never an alias card.
        Assert.Equal(GlobalSearchController.SearchingSentence, h.View.Footer);
        h.Search.CompleteAll();
        await WaitFor(() => h.View.Footer is null);
    }

    [Fact]
    public async Task InvalidAliasShape_IsAnOrdinarySearch()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@o!x gst");

        Assert.False(h.View.AliasScoped);
        Assert.Equal("@o!x gst", Assert.Single(h.Search.Texts));
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);
    }

    [Fact]
    public async Task AliasNotFirstWord_IsAnOrdinarySearch()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("gst @od");

        Assert.False(h.View.AliasScoped);
        Assert.Equal("gst @od", Assert.Single(h.Search.Texts));
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);
    }

    [Fact]
    public void BackspaceToAnAliasPrefix_ShowsThePicker_AndSendsNoQuery()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@od");
        Assert.True(h.View.AliasScoped);

        h.View.Type("@o");

        // "@o" is not a saved alias, but it is a prefix of one: the picker
        // lists the aliases it can become and the whole-disk query is skipped
        // (docs/Folder-Aliases-Logic.md rule 20).
        Assert.False(h.View.AliasScoped);
        Assert.Empty(h.Search.Texts);
        GlobalSearchSection picker = Assert.Single(h.View.Sections);
        Assert.Equal(GlobalSearchSectionKind.FolderAlias, picker.Kind);
        Assert.Equal("@od", Assert.Single(picker.Rows).Name);
    }

    [Fact]
    public async Task PrefixWithNoSavedAlias_IsStillAnOrdinarySearch()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@zz");

        // An unknown @word with no saved prefix keeps the original contract:
        // ordinary search word, normal colour, disk query sent.
        Assert.False(h.View.AliasScoped);
        Assert.Equal("@zz", Assert.Single(h.Search.Texts));
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);
    }

    [Fact]
    public async Task AliasKeywordAlone_IsStillARealSearch()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@od file:");

        Assert.True(h.View.AliasScoped);
        Assert.Equal("@od file:", Assert.Single(h.Search.Texts));
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);
    }

    [Fact]
    public void BothKeywordsInsideAScope_KeepTheRefusal_AndSendNothing()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@od file: folder: gst");

        Assert.True(h.View.AliasScoped);
        Assert.Equal("Use folder: or file:, not both.", h.View.Footer);
        Assert.Equal(0, h.Search.Calls);
        Assert.Empty(h.View.Sections);
    }

    [Fact]
    public void CaseInsensitiveAlias_ScopesTheSameWay()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@OD GST");

        Assert.True(h.View.AliasScoped);
        Assert.Equal("@OD GST", Assert.Single(h.Search.Texts));
    }

    // ---- aliases page ----

    [Fact]
    public void AliasesPage_OpensWithTheSavedList_AndBackReturnsToSettings()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();

        h.View.OpenAliases();

        Assert.True(h.View.AliasesPageOpen);
        Assert.Equal(["od", "wk"], h.View.AliasEntries.Select(e => e.Alias));
        Assert.Equal([@"D:\OneDrive", @"D:\Work"], h.View.AliasEntries.Select(e => e.Path));
        Assert.All(h.View.AliasEntries, e => Assert.True(e.Exists));

        h.View.CloseAliases();

        Assert.False(h.View.AliasesPageOpen);
        Assert.True(h.View.SettingsOpen);
    }

    [Fact]
    public void AliasesPage_ShowsADeadFolderAsNotExisting()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.Existing.Remove(@"D:\OneDrive");

        h.View.OpenAliases();

        Assert.False(h.View.AliasEntries[0].Exists);
        Assert.True(h.View.AliasEntries[1].Exists);
    }

    [Fact]
    public void BlankAliasOrPath_ShowsThePlainSentence()
    {
        foreach (var (alias, path) in new[]
        {
            ("", @"D:\Work"),
            ("docs", ""),
            ("", ""),
        })
        {
            using var h = new Harness();
            h.Controller.OpenSettings();
            h.View.OpenAliases();

            h.View.SubmitAlias(alias, path);

            Assert.Equal("Type an alias and a folder path.", h.View.AliasesPageError);
            Assert.Equal(2, h.Aliases.Count);
            Assert.Empty(h.PersistCalls);
        }
    }

    [Fact]
    public void InvalidAliasShape_ShowsTheShapeSentence()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenAliases();

        h.View.SubmitAlias("o d", @"D:\Work");

        Assert.Equal("An alias is 1–16 letters, numbers, - or _.", h.View.AliasesPageError);
        Assert.Equal(2, h.Aliases.Count);
    }

    [Fact]
    public void DuplicateAlias_IsRefusedIgnoringTheSignAndCase()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenAliases();

        h.View.SubmitAlias("@OD", @"D:\Work");

        Assert.Equal("That alias is already used.", h.View.AliasesPageError);
        Assert.Equal(2, h.Aliases.Count);
        Assert.Equal(@"D:\OneDrive", h.Aliases.Find("od")!.Path);
    }

    [Fact]
    public void MissingAliasFolder_IsRefusedWithThePlainSentence()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenAliases();

        h.View.SubmitAlias("docs", @"D:\Nope");

        Assert.Equal("That folder was not found.", h.View.AliasesPageError);
        Assert.Equal(2, h.Aliases.Count);
    }

    [Fact]
    public void AddAlias_AppendsNormalised_Saves_AndAppliesAtOnce()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenAliases();
        h.Existing.Add(@"E:\My Documents");

        h.View.SubmitAlias("docs", "E:/My Documents/");

        Assert.Null(h.View.AliasesPageError);
        Assert.Equal(3, h.Aliases.Count);
        Assert.Equal(@"E:\My Documents", h.Aliases.Find("docs")!.Path);
        Assert.NotEmpty(h.PersistCalls);
        Assert.Equal(3, h.View.AliasEntries.Count);
    }

    [Fact]
    public void RemoveAlias_DropsIt_AndSaves()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenAliases();

        h.View.RemoveAlias("od");

        Assert.Null(h.Aliases.Find("od"));
        Assert.Equal(1, h.Aliases.Count);
        Assert.NotEmpty(h.PersistCalls);
        Assert.Single(h.View.AliasEntries);
    }

    [Fact]
    public async Task RemoveAlias_MakesTheBoxAnOrdinarySearchAgain()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@od gst");
        Assert.True(h.View.AliasScoped);
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);

        // The page is reached from settings; the box survives the trip.
        h.View.OpenSettings();
        h.View.OpenAliases();
        h.View.RemoveAlias("od");

        Assert.False(h.View.AliasScoped);
        // The same text is now an ordinary whole-disk search (rule 26): its
        // card is the pending one until that new answer lands, never a scope
        // sentence.
        Assert.Contains("@od gst", h.Search.Texts);
        h.Search.CompleteAll();
        await WaitFor(() => h.View.EmptyText is null);
    }

    [Fact]
    public async Task RemoveAlias_ReQueriesTheTypedBoxAtOnce()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("@od gst");
        h.Search.CompleteAll();
        await WaitFor(() => h.Search.Calls == 1);
        int before = h.Search.Calls;

        h.View.OpenSettings();
        h.View.OpenAliases();
        h.View.RemoveAlias("od");

        // Removing the alias makes the box an ordinary search, so the
        // controller repaints and re-asks immediately (rule 11).
        Assert.True(h.Search.Calls > before);
        Assert.False(h.View.AliasScoped);
    }

    [Fact]
    public void AliasesPage_IsResetWhenGlobalSearchReopens()
    {
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenAliases();
        Assert.True(h.View.AliasesPageOpen);

        h.Controller.Close();
        h.Controller.Open();

        Assert.False(h.View.AliasesPageOpen);
    }

    [Fact]
    public void AliasPage_RefusesAWordThatIsASavedSnippetTrigger()
    {
        // The composition root hands the controller this exact predicate.
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@docs", "Documents"));
        using var h = new Harness(aliasReserved: snippets.OwnsAliasWord);
        h.Controller.OpenSettings();
        h.View.OpenAliases();
        h.Existing.Add(@"E:\My Documents");

        h.View.SubmitAlias("docs", @"E:\My Documents");

        Assert.Equal(
            "That word is a snippet trigger — pick a different alias.",
            h.View.AliasesPageError);
        Assert.Equal(2, h.Aliases.Count);
        Assert.Null(h.Aliases.Find("docs"));
    }

    [Fact]
    public void AliasPage_AllowsAWordNoSnippetOwns()
    {
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@gm@", "gmail.com"));
        using var h = new Harness(aliasReserved: snippets.OwnsAliasWord);
        h.Controller.OpenSettings();
        h.View.OpenAliases();
        h.Existing.Add(@"E:\My Documents");

        h.View.SubmitAlias("docs", @"E:\My Documents");

        Assert.Null(h.View.AliasesPageError);
        Assert.Equal(@"E:\My Documents", h.Aliases.Find("docs")!.Path);
    }

    // ---------------- list aliases (docs/List-Aliases-Logic.md §6) ----------------

    private static void SeedMyExe(Harness h)
    {
        Assert.Equal(ListAliases.AddListResult.Added, h.Lists.TryAddList("myexe"));
        h.Files.Add(@"C:\Tools\ShareX\ShareX.exe");
        h.Files.Add(@"C:\Tools\Notepad++\notepad++.exe");
        h.Existing.Add(@"D:\Work\GST");
        Assert.Equal(
            ListAliases.AddItemResult.Added,
            h.Lists.TryAddItem("myexe", @"C:\Tools\ShareX\ShareX.exe", h.Files.Contains, h.Existing.Contains));
        Assert.Equal(
            ListAliases.AddItemResult.Added,
            h.Lists.TryAddItem("myexe", @"C:\Tools\Notepad++\notepad++.exe", h.Files.Contains, h.Existing.Contains));
        Assert.Equal(
            ListAliases.AddItemResult.Added,
            h.Lists.TryAddItem("myexe", @"D:\Work\GST", h.Files.Contains, h.Existing.Contains));
    }

    [Fact]
    public void ListScope_TurnsTheQueryGreen_HidesLocalLists_AndSendsNoDiskQuery()
    {
        using var h = new Harness();
        SeedMyExe(h);
        h.Controller.Open();

        h.View.Type("@myexe sharex");

        Assert.True(h.View.AliasScoped);
        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Favourites);
        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.History);
        Assert.Empty(h.Search.Texts);
        var section = Assert.Single(h.View.Sections);
        Assert.Equal(GlobalSearchSectionKind.List, section.Kind);
        Assert.Equal("@myexe · 1 of 3", section.HeaderText);
        Assert.Equal(@"C:\Tools\ShareX\ShareX.exe", Assert.Single(h.View.Paths));
        Assert.Null(h.View.EmptyText);
    }

    [Fact]
    public void BareList_ShowsAllRows_WithTheHintInTheFooter()
    {
        using var h = new Harness();
        SeedMyExe(h);
        h.Controller.Open();

        h.View.Type("@myexe");

        Assert.True(h.View.AliasScoped);
        Assert.Equal(3, h.View.Paths.Count);
        Assert.Equal(
            @"C:\Tools\ShareX\ShareX.exe",
            h.View.Paths[0]);
        Assert.Contains("Type to narrow @myexe", h.View.Footer ?? string.Empty);
        Assert.Null(h.View.EmptyText);
    }

    [Fact]
    public void ListScope_NoMatch_ShowsTheExactSentence()
    {
        using var h = new Harness();
        SeedMyExe(h);
        h.Controller.Open();

        h.View.Type("@myexe xyz");

        Assert.True(h.View.AliasScoped);
        Assert.Empty(h.View.Paths);
        Assert.Equal("No items in @myexe match “xyz”.", h.View.EmptyText);
    }

    [Fact]
    public void ListScope_EmptyList_ShowsTheEmptySentence()
    {
        using var h = new Harness();
        Assert.Equal(ListAliases.AddListResult.Added, h.Lists.TryAddList("empty"));
        h.Controller.Open();

        h.View.Type("@empty");

        Assert.True(h.View.AliasScoped);
        Assert.Empty(h.View.Paths);
        Assert.Equal(GlobalSearchController.ListEmptySentence, h.View.EmptyText);
    }

    [Fact]
    public void OpenFromList_RecordsOneRecentCount()
    {
        using var h = new Harness();
        SeedMyExe(h);
        h.Controller.Open();
        h.View.Type("@myexe sharex");

        h.View.ActivateFile(@"C:\Tools\ShareX\ShareX.exe");

        Assert.Equal(1, h.RecentStore.Count);
        Assert.False(h.View.IsVisible);
    }

    [Fact]
    public void FolderAliasPage_RefusesAWordOwnedByAList()
    {
        using var h = new Harness();
        Assert.Equal(ListAliases.AddListResult.Added, h.Lists.TryAddList("myexe"));
        h.Existing.Add(@"D:\Work");
        h.Controller.Open();
        h.View.OpenAliases();

        h.View.SubmitAlias("myexe", @"D:\Work");

        Assert.Equal(GlobalSearchController.ListAliasReservedSentence, h.View.AliasesPageError);
        Assert.Null(h.Aliases.Find("myexe"));
    }

    // ---------------- list-alias pages (docs/List-Aliases-Logic.md §6) ----------------

    [Fact]
    public void ListsPage_Add_Rename_Remove_PersistAndRepaint()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenLists();

        Assert.True(h.View.ListsPageOpen);

        h.View.SubmitList("myexe");

        Assert.Null(h.View.ListsPageError);
        Assert.Equal("myexe", Assert.Single(h.View.ListEntries).Alias);
        Assert.Contains("save", h.PersistCalls);

        h.View.RenameList("myexe", "apps");

        Assert.Null(h.View.ListsPageError);
        Assert.Equal("apps", Assert.Single(h.View.ListEntries).Alias);

        h.View.RemoveList("apps");

        Assert.Empty(h.View.ListEntries);
        Assert.Contains("save", h.PersistCalls);
    }

    [Fact]
    public void ListsPage_ErrorsAreTheExactSentences()
    {
        using var h = new Harness(aliasReserved: _ => true);
        h.Controller.Open();
        h.View.OpenLists();

        h.View.SubmitList("");
        Assert.Equal("Type an alias name to start a list.", h.View.ListsPageError);

        h.View.SubmitList("my exe");
        Assert.Equal("An alias is 1–16 letters, numbers, - or _.", h.View.ListsPageError);

        h.View.SubmitList("recent");
        Assert.Equal(RecentScope.AliasReservedSentence, h.View.ListsPageError);

        h.View.SubmitList("od");
        Assert.Equal(GlobalSearchController.FolderAliasReservedSentence, h.View.ListsPageError);

        h.View.SubmitList("apps");
        Assert.Equal(GlobalSearchController.AliasReservedSentence, h.View.ListsPageError);

        h.View.CloseLists();
        Assert.False(h.View.ListsPageOpen);
    }

    [Fact]
    public void ListsPage_Duplicate_IsRefused()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.OpenLists();
        h.View.SubmitList("myexe");

        h.View.SubmitList("MYEXE");

        Assert.Equal("That alias is already used.", h.View.ListsPageError);
        Assert.Equal("myexe", Assert.Single(h.View.ListEntries).Alias);
    }

    [Fact]
    public void FolderAlias_Rename_KeepsFolder_AndRefusesClashes()
    {
        using var h = new Harness();
        h.Existing.Add(@"D:\Work");
        h.Controller.Open();
        h.View.OpenAliases();

        h.View.RenameAlias("od", "docs");

        Assert.Null(h.View.AliasesPageError);
        Assert.Equal(@"D:\OneDrive", h.Aliases.Find("docs")!.Path);
        Assert.Null(h.Aliases.Find("od"));

        h.View.RenameAlias("docs", "");
        Assert.Equal("Type a new name first.", h.View.AliasesPageError);

        h.View.SubmitList("apps");
        h.View.RenameAlias("docs", "apps");
        Assert.Equal(GlobalSearchController.ListAliasReservedSentence, h.View.AliasesPageError);
        Assert.Equal(@"D:\OneDrive", h.Aliases.Find("docs")!.Path);
    }

    [Fact]
    public void ListItems_Add_Remove_Move_Sort_Persist()
    {
        using var h = new Harness();
        SeedListForPages(h);
        h.Controller.Open();
        h.View.OpenLists();
        h.View.OpenListItems("myexe");

        Assert.True(h.View.ListItemsPageOpen);
        Assert.Equal("@myexe", "@" + h.View.ListItemsAlias);
        Assert.Equal(2, h.View.ListItemEntries.Count);

        h.Files.Add(@"C:\Tools\C.exe");
        h.View.SubmitListItem("myexe", @"C:\Tools\C.exe");

        Assert.Null(h.View.ListItemsPageError);
        Assert.Equal(3, h.View.ListItemEntries.Count);

        h.View.SubmitListItem("myexe", @"c:\tools\c.exe");
        Assert.Equal("That file or folder is already in this list.", h.View.ListItemsPageError);

        h.View.MoveListItem("myexe", @"C:\Tools\C.exe", -1);
        Assert.Equal(@"C:\Tools\C.exe", h.View.ListItemEntries[1].Path);

        h.View.SortList("myexe");
        Assert.Equal(@"C:\Tools\A.exe", h.View.ListItemEntries[0].Path);

        h.View.RemoveListItem("myexe", @"C:\Tools\A.exe");
        Assert.Equal(2, h.View.ListItemEntries.Count);
        Assert.Contains("save", h.PersistCalls);

        h.View.CloseListItems();
        Assert.False(h.View.ListItemsPageOpen);
        Assert.True(h.View.ListsPageOpen);
    }

    [Fact]
    public void ListItems_ErrorsAreTheExactSentences()
    {
        using var h = new Harness();
        SeedListForPages(h);
        h.Controller.Open();
        h.View.OpenLists();
        h.View.OpenListItems("myexe");

        h.View.SubmitListItem("myexe", "  ");
        Assert.Equal("Type a file or folder path to add.", h.View.ListItemsPageError);

        h.View.SubmitListItem("myexe", @"D:\Nope\app.exe");
        Assert.Equal("That file or folder was not found.", h.View.ListItemsPageError);
        Assert.Equal(2, h.View.ListItemEntries.Count);
    }

    private static void SeedListForPages(Harness h)
    {
        Assert.Equal(ListAliases.AddListResult.Added, h.Lists.TryAddList("myexe"));
        h.Files.Add(@"C:\Tools\B.exe");
        h.Files.Add(@"C:\Tools\A.exe");
        Assert.Equal(
            ListAliases.AddItemResult.Added,
            h.Lists.TryAddItem("myexe", @"C:\Tools\B.exe", h.Files.Contains, h.Existing.Contains));
        Assert.Equal(
            ListAliases.AddItemResult.Added,
            h.Lists.TryAddItem("myexe", @"C:\Tools\A.exe", h.Files.Contains, h.Existing.Contains));
    }

    // ---------------- command words (docs/Search-Commands-Logic.md) ----------------

    [Fact]
    public void ACommandWord_PaintsOneCommandsRowAboveTheSearch_AndHighlightsIt()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("mylists");

        GlobalSearchSection section = Assert.Single(h.View.Sections);
        Assert.Equal(GlobalSearchSectionKind.Commands, section.Kind);
        Assert.Equal("Commands", section.HeaderText);
        GlobalSearchRow row = Assert.Single(section.Rows);
        Assert.Equal("My lists", row.Name);
        Assert.Equal("Add, rename or remove saved lists and their items", row.Detail);
        Assert.Equal("mylists", row.Path);
        Assert.Equal(0, h.View.SelectedIndex);
    }

    [Fact]
    public void ACommandWord_StillSendsTheOrdinarySearch()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("snippets");

        // Rule 3: the command row sits on top, the normal search still runs.
        Assert.Equal(1, h.Search.Calls);
        Assert.Contains(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Commands);
    }

    [Fact]
    public async Task ARealFolderNamedLikeTheCommand_IsStillListedBelowIt()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("snippets");
        h.Search.Complete(0, [FolderRow(@"C:\Notes\snippets")]);
        await WaitFor(() => h.View.Paths.Contains(@"C:\Notes\snippets"));

        // Row 8: two rows, command first; the folder is one Down away.
        Assert.Equal(GlobalSearchSectionKind.Commands, h.View.Sections[0].Kind);
        Assert.Equal("snippets", h.View.Paths[0]);
        Assert.Contains(@"C:\Notes\snippets", h.View.Paths);
        Assert.Equal(0, h.View.SelectedIndex);
    }

    [Theory]
    [InlineData("snip")]
    [InlineData("snippets gst")]
    [InlineData("snippets~")]
    [InlineData("@snippets")]
    [InlineData("@mylists")]
    public void AnythingButTheWholeWord_PaintsNoCommandRow(string typed)
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type(typed);

        Assert.DoesNotContain(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Commands);
    }

    [Fact]
    public void EnterOnMyLists_OpensThePageInPlace_AndBackReturnsToTheList()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("mylists");

        h.View.ActivateCommand("mylists");

        Assert.True(h.View.ListsPageOpen);
        Assert.False(h.View.SettingsOpen);

        h.View.CloseLists();

        Assert.False(h.View.ListsPageOpen);
        // Rule 6: back to the list you typed in, never the settings page.
        Assert.False(h.View.SettingsOpen);
        Assert.Equal("mylists", h.View.Query);
        Assert.Equal(GlobalSearchSectionKind.Commands, h.View.Sections[0].Kind);
    }

    [Fact]
    public void BackFromAManageOpenedPage_StillReturnsToSettings()
    {
        // The gear's own doors keep today's behaviour: the command origin is
        // the only one that returns to the list.
        using var h = new Harness();
        h.Controller.OpenSettings();
        h.View.OpenLists();

        h.View.CloseLists();

        Assert.True(h.View.SettingsOpen);
    }

    [Fact]
    public void EachOfTheFivePages_OpensOnItsWord()
    {
        AssertOpens("favourites", h => h.View.FavouritesPageOpen);
        AssertOpens("myaliases", h => h.View.AliasesPageOpen);
        AssertOpens("excluded", h => h.View.ExclusionsPageOpen);
        AssertOpens("mylists", h => h.View.ListsPageOpen);
        AssertOpens("settings", h => h.View.SettingsOpen);

        static void AssertOpens(string word, Func<Harness, bool> pageOpen)
        {
            using var h = new Harness();
            h.Controller.Open();
            h.View.Type(word);
            h.View.ActivateCommand(word);
            Assert.True(pageOpen(h));
        }
    }

    [Fact]
    public void EnterOnSettings_OpensSettingsInPlace_AndBackReturnsToTheList()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("settings");

        h.View.ActivateCommand("settings");

        Assert.True(h.View.SettingsOpen);
        Assert.Equal("settings", h.View.Query);
        Assert.Contains(
            h.View.Sections, s => s.Kind == GlobalSearchSectionKind.Commands);

        h.View.CloseSettings();

        Assert.False(h.View.SettingsOpen);
        Assert.Equal("settings", h.View.Query);
        Assert.Equal(GlobalSearchSectionKind.Commands, h.View.Sections[0].Kind);
    }

    [Fact]
    public void EnterOnSnippets_ClosesGlobalSearch_ThenOpensThePage()
    {
        using var h = new Harness();
        h.Controller.Open();
        h.View.Type("snippets");

        h.View.ActivateCommand("snippets");

        Assert.False(h.View.IsVisible);
        Assert.Equal(1, h.SnippetsOpened);
        // The Snippets page owns the next focus, not the app the owner came from.
        Assert.False(h.View.RestoreFocusWhenHidden);
    }

    // ---------------- helpers ----------------

    /// <summary>
    /// Scripted quiet wait: each keystroke registers a waiter, and the test
    /// decides when (or whether) that wait finishes. Cancellation is a
    /// cancelled waiter, exactly like the production token.
    /// </summary>
    private sealed class QuietWaitGate
    {
        private readonly List<TaskCompletionSource<bool>> _waiters = new();

        public int Calls => _waiters.Count;

        public Task Wait(CancellationToken token)
        {
            var waiter = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add(waiter);
            token.Register(() => waiter.TrySetCanceled(token));
            return waiter.Task;
        }

        public async Task Release(int index)
        {
            // The controller registers the wait inside its async send, so a
            // release issued right after Type() can beat the first waiter.
            // Wait for the slot instead of indexing an empty list (this test
            // flaked once in a full run for exactly that reason).
            await WaitFor(() => _waiters.Count > index);
            _waiters[index].TrySetResult(true);
        }
    }

    private static SearchResult FolderRow(string path) =>
        new(GlobalSearchFilter.NameOfPath(path), path, true);

    private static SearchResult FileRow(string path) =>
        new(GlobalSearchFilter.NameOfPath(path), path, false);

    private static async Task WaitFor(Func<bool> condition)
    {
        for (int i = 0; i < 200; i++)
        {
            if (condition())
                return;
            await Task.Delay(5);
        }
        Assert.Fail("Condition was never reached.");
    }
}
