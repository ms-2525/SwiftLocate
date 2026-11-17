using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The docs/Recent-Logic.md §7 walkthrough table copied literally: the Setup S
/// fixture, the exact headers and row order, the four empty sentences, the
/// crossing rules (count, last-open, path A→Z), the cap, the missing-path
/// behaviour, the reserved word, and Clear. Controller-level because every row
/// describes the screen the owner sees.
/// </summary>
[Collection("Search keyword pair")]
public sealed class RecentWalkthroughTests
{
    private const string Notice = @"C:\Work\GST\Notice.pdf";
    private const string OneDrive = @"D:\OneDrive\GST";
    private const string Gst = @"C:\Work\GST";
    private const string Returns = @"C:\Work\Returns";
    private const string Visited = @"E:\Visited";

    // Setup S: 14/11/2026 10:05, 09:10, 08:00, 11:00. The absolute date is
    // never shown; only the relative order matters.
    private static readonly RecentItem[] SetupS =
    [
        new(Notice, IsFolder: false, Opens: 3, LastOpenedMs: 1_600_003_000),
        new(OneDrive, IsFolder: true, Opens: 3, LastOpenedMs: 1_600_002_000),
        new(Gst, IsFolder: true, Opens: 2, LastOpenedMs: 1_600_001_000),
        new(Returns, IsFolder: true, Opens: 1, LastOpenedMs: 1_600_004_000),
    ];

    private sealed class Harness : IDisposable
    {
        public FakeGlobalSearchView View { get; } = new();
        public FakeGlobalSearchSource Search { get; } = new();
        public HashSet<string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Navigated { get; } = new();
        public List<string> PersistCalls { get; } = new();
        public SearchSettings Root { get; } = new();
        public GlobalSearchSettings Settings { get; }
        public FolderPanelSettings PanelSettings { get; } = new() { Enabled = true };
        public FolderPanelHistory History { get; }
        public FolderPanelFavourites Favourites { get; } = new();
        public GlobalSearchRecent Recent { get; }
        public FolderAliases Aliases { get; } = new();
        public GlobalSearchController Controller { get; }
        /// <summary>The list as a successful save left it (simulates the file).</summary>
        public List<RecentItem> SavedOnDisk { get; private set; } = new();
        public bool SaveFails { get; set; }

        public Harness(
            bool enabled = true,
            IEnumerable<RecentItem>? recent = null,
            params string[] history)
        {
            Settings = new GlobalSearchSettings { Enabled = enabled };
            History = new FolderPanelHistory(history);
            var seed = (recent ?? Array.Empty<RecentItem>()).ToList();
            Recent = new GlobalSearchRecent(seed);
            SavedOnDisk = Recent.ToSaved().ToList();
            foreach (RecentItem item in seed)
            {
                if (item.IsFolder)
                    Folders.Add(item.Path);
                else
                    Files.Add(item.Path);
            }
            foreach (string folder in history)
                Folders.Add(folder);
            Folders.Add(@"D:\OneDrive");
            Controller = new GlobalSearchController(
                () => View,
                () => new GlobalSearchPlacement(0, 0, 1920, 1080, 1.0),
                Search,
                History,
                Favourites,
                new ExcludedPaths(),
                Settings,
                PanelSettings,
                Root,
                () =>
                {
                    PersistCalls.Add("save");
                    if (!SaveFails)
                        SavedOnDisk = Recent.ToSaved().ToList();
                },
                path => Folders.Contains(path),
                path => Files.Contains(path),
                path => Files.Contains(path),
                _ => true,
                _ => true,
                _ => true,
                path =>
                {
                    Navigated.Add(path);
                    return true;
                },
                path =>
                {
                    Navigated.Add(path);
                    return true;
                },
                Aliases,
                null,
                Recent,
                // These walkthrough rows assert send-on-key behaviour, which
                // is not their contract: the controller's 150 ms quiet wait
                // has its own literal tests (GlobalSearchControllerTests
                // QuietWait_*). A completed wait keeps every other row's
                // timing deterministic.
                quietWait: _ => Task.CompletedTask);
        }

        public void Dispose() => Controller.Dispose();
    }

    private static string[] Paths(FakeGlobalSearchView view) =>
        view.Sections.SelectMany(section => section.Rows)
            .Select(row => row.Path)
            .ToArray();

    private static GlobalSearchSection OnlySection(FakeGlobalSearchView view) =>
        Assert.Single(view.Sections);

    // ---------------- row 1 ----------------

    [Fact]
    public void Row1_NoStoredItems_TypingRecentShowsTheExactEmptySentence()
    {
        using var h = new Harness();
        h.Controller.Open();

        h.View.Type("@recent");

        Assert.True(h.View.AliasScoped);
        Assert.Empty(h.View.Sections);
        Assert.Equal("Nothing has been opened from Global Search yet.", h.View.EmptyText);
        Assert.Null(h.View.Footer);
        Assert.Equal(0, h.Search.Calls);
    }

    // ---------------- row 2 ----------------

    [Fact]
    public void Row2_SetupS_ShowsTheRankedListExactly()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent");

        GlobalSearchSection section = OnlySection(h.View);
        Assert.Equal(GlobalSearchSectionKind.Recent, section.Kind);
        Assert.Equal("Recent · 4", section.HeaderText);
        Assert.Equal([Notice, OneDrive, Gst, Returns], section.Rows.Select(r => r.Path).ToArray());
        Assert.False(section.Rows[0].IsFolder);
        Assert.True(section.Rows[1].IsFolder);
        Assert.True(h.View.AliasScoped);
        Assert.Null(h.View.EmptyText);
        Assert.Null(h.View.Footer);
    }

    // ---------------- row 3 ----------------

    [Fact]
    public void Row3_SetupS_TypingGst_NarrowsWithoutReordering()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent gst");

        GlobalSearchSection section = OnlySection(h.View);
        Assert.Equal("Recent · 3 of 4", section.HeaderText);
        Assert.Equal([Notice, OneDrive, Gst], section.Rows.Select(r => r.Path).ToArray());
        Assert.DoesNotContain(Returns, section.Rows.Select(r => r.Path));
    }

    // ---------------- rows 4 and 5 ----------------

    [Fact]
    public void Row4_FileKeyword_KeepsOnlyTheFile()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent file:");

        GlobalSearchSection section = OnlySection(h.View);
        Assert.Equal("Recent · 1 of 4", section.HeaderText);
        GlobalSearchRow row = Assert.Single(section.Rows);
        Assert.Equal(Notice, row.Path);
        Assert.False(row.IsFolder);
    }

    [Fact]
    public void Row5_FolderKeyword_KeepsOnlyFolders()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent folder:");

        GlobalSearchSection section = OnlySection(h.View);
        Assert.Equal("Recent · 3 of 4", section.HeaderText);
        Assert.Equal([OneDrive, Gst, Returns], section.Rows.Select(r => r.Path).ToArray());
    }

    // ---------------- row 6 ----------------

    [Fact]
    public void Row6_NoWordMatch_ShowsTheExactSentence_AndNoHeader()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent xyz");

        Assert.Empty(h.View.Sections);
        Assert.Equal("No recent items match “xyz”.", h.View.EmptyText);
    }

    // ---------------- row 7 ----------------

    [Fact]
    public void Row7_SuccessfulOpen_AddsOneCount_AndRanksAboveTheOlderTie()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();
        h.View.Activate(Returns);

        h.View.Type("@recent");

        Assert.Equal(
            [Notice, OneDrive, Returns, Gst],
            Paths(h.View));
        RecentItem item = h.Recent.Entries.Single(entry => entry.Path == Returns);
        Assert.Equal(2, item.Opens);
        Assert.True(item.LastOpenedMs > 1_600_004_000);
        Assert.Contains("save", h.PersistCalls);
    }

    // ---------------- rows 8 and 9 ----------------

    [Fact]
    public void Row8_CopyingThePath_NeverAddsACount()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.CopyPath, Gst);

        Assert.Equal(
            SetupS.OrderByDescending(i => i.Opens)
                .ThenByDescending(i => i.LastOpenedMs)
                .ThenBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
                .Select(i => (i.Path, i.Opens)),
            h.Recent.Entries.Select(i => (i.Path, i.Opens)));
    }

    [Fact]
    public void Row9_RevealingInExplorer_NeverAddsACount()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Choose(GlobalSearchAction.OpenContainingFolder, Notice, isFolder: false);

        Assert.Equal(
            SetupS.OrderByDescending(i => i.Opens)
                .ThenByDescending(i => i.LastOpenedMs)
                .ThenBy(i => i.Path, StringComparer.OrdinalIgnoreCase)
                .Select(i => (i.Path, i.Opens)),
            h.Recent.Entries.Select(i => (i.Path, i.Opens)));
    }

    // ---------------- rows 10 and 11 ----------------

    [Fact]
    public void Row10_MissingPath_IsHidden_ButKeepsItsCount()
    {
        using var h = new Harness(recent: SetupS);
        h.Folders.Remove(OneDrive);
        h.Controller.Open();

        h.View.Type("@recent");

        GlobalSearchSection section = OnlySection(h.View);
        Assert.Equal("Recent · 3", section.HeaderText);
        Assert.Equal([Notice, Gst, Returns], section.Rows.Select(r => r.Path).ToArray());
        Assert.Equal(3, h.Recent.Entries.Single(entry => entry.Path == OneDrive).Opens);
    }

    [Fact]
    public void Row11_MissingPath_WithAWordFilter_CountsOnlyLiveItemsAsM()
    {
        using var h = new Harness(recent: SetupS);
        h.Folders.Remove(OneDrive);
        h.Controller.Open();

        h.View.Type("@recent gst");

        GlobalSearchSection section = OnlySection(h.View);
        Assert.Equal("Recent · 2 of 3", section.HeaderText);
        Assert.Equal([Notice, Gst], section.Rows.Select(r => r.Path).ToArray());
    }

    // ---------------- row 12 ----------------

    [Fact]
    public void Row12_Cap50_NewOpenEnters_AndTheLowestRankedOldEntryLeaves()
    {
        var saved = new List<RecentItem>();
        for (int i = 0; i < 49; i++)
            saved.Add(new RecentItem($@"E:\Kept\{i:00}", true, 2 + i % 9, 1_600_000_000 + i));
        saved.Add(new RecentItem(@"F:\Old", true, 1, 1_500_000_000));
        using var h = new Harness(recent: saved);
        h.Files.Add(@"E:\New\File.txt");
        h.Controller.Open();

        h.View.ActivateFile(@"E:\New\File.txt");
        h.View.Type("@recent");

        Assert.Equal(50, Paths(h.View).Length);
        Assert.Contains(@"E:\New\File.txt", Paths(h.View));
        Assert.DoesNotContain(@"F:\Old", Paths(h.View));
        Assert.Equal(@"E:\New\File.txt", Paths(h.View)[^1]);
    }

    // ---------------- row 13 ----------------

    [Fact]
    public void Row13_EverythingStopped_TheListStillWorks_WithNoSearchSentence()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent");

        Assert.Equal([Notice, OneDrive, Gst, Returns], Paths(h.View));
        Assert.Equal(0, h.Search.Calls);
        Assert.Null(h.View.Footer);
        Assert.DoesNotContain(
            "Everything",
            h.View.Footer ?? string.Empty,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Recent_CancelsTheInFlightDiskAnswer_SoResultsNeverAppear()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();
        h.View.Type("gst");
        Assert.Equal(1, h.Search.Calls);

        h.View.Type("@recent");
        h.Search.Complete(0, [new SearchResult("Late", @"E:\Late\GST", true)]);
        await Task.Delay(20);

        Assert.DoesNotContain(
            h.View.Sections, section => section.Kind == GlobalSearchSectionKind.Results);
        Assert.Equal(GlobalSearchSectionKind.Recent, Assert.Single(h.View.Sections).Kind);
    }

    // ---------------- rows 14 and 15 ----------------

    [Fact]
    public void Row14_RecentAfterAnotherWord_IsAnOrdinarySearch()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("gst @recent");

        Assert.False(h.View.AliasScoped);
        Assert.DoesNotContain(
            h.View.Sections, section => section.Kind == GlobalSearchSectionKind.Recent);
        Assert.True(h.Search.Calls > 0);
    }

    [Fact]
    public void Row15_RecentWithTilde_IsAnOrdinarySearch()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Type("@recent~");

        Assert.False(h.View.AliasScoped);
        Assert.DoesNotContain(
            h.View.Sections, section => section.Kind == GlobalSearchSectionKind.Recent);
        Assert.True(h.Search.Calls > 0);
    }

    // ---------------- row 16 ----------------

    [Fact]
    public void Row16_AliasRecent_IsRefused_WithTheExactSentence()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.OpenSettings();
        h.View.OpenAliases();

        h.View.SubmitAlias("recent", OneDrive);

        Assert.Equal(RecentScope.AliasReservedSentence, h.View.AliasesPageError);
        Assert.Equal(0, h.Aliases.Count);
    }

    [Fact]
    public void DoubleActivation_AfterTheWindowClosed_AddsOnlyOneCount()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.Activate(Returns);
        h.View.Activate(Returns);

        Assert.Equal(2, h.Recent.Entries.Single(entry => entry.Path == Returns).Opens);
        Assert.Single(h.Navigated);
    }

    [Fact]
    public void MasterSwitchOff_KeepsTheSavedList()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();

        h.View.SetEnabled(false);
        Assert.Equal(4, h.Recent.Count);

        h.View.SetEnabled(true);
        h.Controller.Open();
        h.View.Type("@recent");

        Assert.Equal([Notice, OneDrive, Gst, Returns], Paths(h.View));
    }

    // ---------------- row 18 ----------------

    [Fact]
    public void Row18_FailedSave_KeepsTheNewCountForTheSession_OldListAfterRestart()
    {
        using var h = new Harness(recent: SetupS);
        h.SaveFails = true;
        h.Controller.Open();

        h.View.Activate(Returns);
        h.View.Type("@recent");

        Assert.Equal(2, h.Recent.Entries.Single(entry => entry.Path == Returns).Opens);
        Assert.Equal(2, h.Root.RecentItems.Single(entry => entry.Path == Returns).Opens);
        Assert.Equal(
            1,
            h.SavedOnDisk.Single(entry => entry.Path == Returns).Opens);
        Assert.Equal(
            1,
            new GlobalSearchRecent(h.SavedOnDisk)
                .Entries.Single(entry => entry.Path == Returns).Opens);
    }

    // ---------------- row 19 ----------------

    [Fact]
    public void Row19_EmptyBox_ShowsHistory_NotTheRecentMode()
    {
        using var h = new Harness(history: Visited);
        h.Controller.Open();

        h.View.Type(string.Empty);

        GlobalSearchSection history = h.View.Sections.Single(
            section => section.Kind == GlobalSearchSectionKind.History);
        Assert.Equal("History · 1", history.HeaderText);
        Assert.Equal(Visited, Assert.Single(history.Rows).Path);
        Assert.DoesNotContain(
            h.View.Sections, section => section.Kind == GlobalSearchSectionKind.Recent);
    }

    // ---------------- rows 20 and 21 ----------------

    [Fact]
    public void Row20_ClearRecent_EmptiesOnlyRecent_AndDisablesTheButton()
    {
        using var h = new Harness(recent: SetupS, history: Visited);
        h.Controller.OpenSettings();
        Assert.True(h.View.HasRecentItems);

        h.View.RequestClearRecent();

        Assert.Equal(0, h.Recent.Count);
        Assert.Empty(h.Root.RecentItems);
        Assert.False(h.View.HasRecentItems);
        Assert.Contains(Visited, h.History.Entries);
        h.View.Type("@recent");
        Assert.Equal(GlobalSearchController.RecentNothingOpenedSentence, h.View.EmptyText);
        Assert.Empty(h.View.Sections);
    }

    [Fact]
    public void Row21_ClearOnAnEmptyList_ChangesNothing()
    {
        using var h = new Harness(history: Visited);
        h.Controller.OpenSettings();
        Assert.False(h.View.HasRecentItems);
        int saves = h.PersistCalls.Count;

        h.View.RequestClearRecent();

        Assert.Equal(0, h.Recent.Count);
        Assert.Contains(Visited, h.History.Entries);
        Assert.False(h.View.HasRecentItems);
        // Still saved through the one funnel; emptying an empty list is a
        // harmless no-op rather than a silent special case.
        Assert.Equal(saves + 1, h.PersistCalls.Count);
    }

    // ---------------- row 22 ----------------

    [Fact]
    public void Row22_ClearWorksWhileGlobalSearchIsOff()
    {
        using var h = new Harness(enabled: false, recent: SetupS, history: Visited);
        h.Controller.OpenSettings();
        h.View.RequestClearRecent();

        h.View.SetEnabled(true);
        h.Controller.Open();
        h.View.Type("@recent");

        Assert.Equal(GlobalSearchController.RecentNothingOpenedSentence, h.View.EmptyText);
        Assert.Contains(Visited, h.History.Entries);
    }

    // ---------------- row 23 ----------------

    [Fact]
    public void Row23_FailedSaveAfterClear_EmptyForTheSession_OldListAfterRestart()
    {
        using var h = new Harness(recent: SetupS);
        h.SaveFails = true;
        h.Controller.OpenSettings();

        h.View.RequestClearRecent();

        Assert.Equal(0, h.Recent.Count);
        Assert.Equal(4, h.SavedOnDisk.Count);
        Assert.Equal(4, new GlobalSearchRecent(h.SavedOnDisk).Count);
    }

    // ---------------- per-item × (owner request 2026-11-15) ----------------

    [Fact]
    public void RemoveOne_ForgetsOnlyThatPath_AndKeepsTheRestRanked()
    {
        using var h = new Harness(recent: SetupS, history: Visited);
        h.Controller.Open();
        h.View.Type("@recent");
        int saves = h.PersistCalls.Count;

        h.View.RemoveRecent(OneDrive);

        Assert.Equal(3, h.Recent.Count);
        Assert.DoesNotContain(OneDrive, h.Recent.Entries.Select(i => i.Path));
        Assert.Equal([Notice, Gst, Returns], h.Recent.Entries.Select(i => i.Path).ToArray());
        Assert.Equal([Notice, Gst, Returns], Paths(h.View));
        Assert.Equal("Recent · 3", OnlySection(h.View).HeaderText);
        Assert.Equal(saves + 1, h.PersistCalls.Count);
        Assert.DoesNotContain(OneDrive, h.Root.RecentItems.Select(i => i.Path));
        Assert.Contains(Visited, h.History.Entries);
        Assert.True(h.View.HasRecentItems);
    }

    [Fact]
    public void RemoveOne_IgnoresCase_AndUnknownPathsChangeNothing()
    {
        using var h = new Harness(recent: SetupS);
        h.Controller.Open();
        h.View.Type("@recent");
        int saves = h.PersistCalls.Count;

        h.View.RemoveRecent(@"c:\work\gst");

        Assert.Equal(3, h.Recent.Count);
        Assert.DoesNotContain(Gst, h.Recent.Entries.Select(i => i.Path));

        h.View.RemoveRecent(@"C:\Work\Does-Not-Exist");

        Assert.Equal(3, h.Recent.Count);
        Assert.Equal(saves + 1, h.PersistCalls.Count);
    }

    [Fact]
    public void RemoveLast_EmptiesTheList_AndShowsTheEmptySentence()
    {
        using var h = new Harness(recent: new[] { SetupS[3] });
        h.Controller.Open();
        h.View.Type("@recent");

        h.View.RemoveRecent(Returns);

        Assert.Equal(0, h.Recent.Count);
        Assert.Empty(h.View.Sections);
        Assert.Equal(GlobalSearchController.RecentNothingOpenedSentence, h.View.EmptyText);
        Assert.False(h.View.HasRecentItems);
    }
}
