using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins Global Search's visible-list contract using the walkthrough rows from
/// docs/Global-Search-Spec.md. Section order, counts, the ★-preserving
/// empty Favourites header, and "no folder ever appears twice" are the rules
/// that the screen depends on.
/// </summary>
public sealed class GlobalSearchFilterTests
{
    private static readonly string[] Pins =
    [
        @"D:\Work\Clients",
        @"D:\Work\GST Returns",
        @"D:\Work\Invoices 2026-27",
    ];

    private static readonly string[] HistoryEntries =
    [
        @"D:\Work\Audit FY25-26",
        @"D:\Work\GST Audit 2025-26",
        @"E:\Compliance\GST Notices",
        @"D:\Work\Clients",
        @"F:\Archive\GST Returns 2025",
    ];

    private static GlobalSearchResult Apply(
        string? query, SearchResult[]? disk = null, bool showFav = true, bool showHist = true,
        SearchKind kind = SearchKind.Any) =>
        // The controller passes only entries whose per-entry Global Search
        // switch is ON; showFav here simulates that surface filter.
        GlobalSearchFilter.Apply(
            showFav ? Pins : Array.Empty<string>(), HistoryEntries, disk, query, showHist, kind);

    private static SearchResult Folder(string path) =>
        new(GlobalSearchFilter.NameOfPath(path), path, true);

    private static SearchResult File(string path) =>
        new(GlobalSearchFilter.NameOfPath(path), path, false);

    // ---- empty box ----

    [Fact]
    public void EmptyQuery_ShowsFavouritesThenHistory_NoDiskSection()
    {
        GlobalSearchResult result = Apply("");

        Assert.Equal(2, result.Sections.Count);
        Assert.Equal(GlobalSearchSectionKind.Favourites, result.Sections[0].Kind);
        Assert.Equal("Favourites · 3", result.Sections[0].HeaderText);
        Assert.Equal(GlobalSearchSectionKind.History, result.Sections[1].Kind);
        Assert.Equal("History · 5", result.Sections[1].HeaderText);
        Assert.Equal(8, result.VisibleCount);
        Assert.Null(result.Notice);
    }

    [Fact]
    public void EmptyQuery_KeepsTheFavouritesHeader_SoTheManageButtonStaysReachable()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Array.Empty<string>(), Array.Empty<string>(), null, "");

        Assert.Single(result.Sections);
        Assert.Equal("Favourites · 0", result.Sections[0].HeaderText);
        Assert.Empty(result.Sections[0].Rows);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void FilteringWithNoMatch_HidesEverySection()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Array.Empty<string>(), Array.Empty<string>(), null, "zzz");

        Assert.Empty(result.Sections);
        Assert.Equal(0, result.VisibleCount);
    }

    // ---- spec walkthrough row 4: type "gst" ----

    [Fact]
    public void TypingGst_ProducesTheSpecRows()
    {
        SearchResult[] disk = [Folder(@"E:\Compliance\GST Reconciliation")];
        GlobalSearchResult result = Apply("gst", disk);

        Assert.Equal(3, result.Sections.Count);

        Assert.Equal("Favourites · 1 of 3", result.Sections[0].HeaderText);
        Assert.Single(result.Sections[0].Rows);
        Assert.Equal(@"D:\Work\GST Returns", result.Sections[0].Rows[0].Path);

        Assert.Equal("History · 3 of 5", result.Sections[1].HeaderText);
        Assert.Equal(
            [@"D:\Work\GST Audit 2025-26", @"E:\Compliance\GST Notices", @"F:\Archive\GST Returns 2025"],
            result.Sections[1].Rows.Select(r => r.Path).ToArray());

        Assert.Equal("Search results · 1", result.Sections[2].HeaderText);
        Assert.Equal(@"E:\Compliance\GST Reconciliation", result.Sections[2].Rows[0].Path);

        Assert.Equal(5, result.VisibleCount);
    }

    [Fact]
    public void FullPathIsMatched_NotJustTheFolderName()
    {
        // "compliance" appears only in the path, never in a folder name:
        // one History row matches, and no Favourites section survives.
        GlobalSearchResult result = Apply("compliance");
        Assert.Single(result.Sections);
        Assert.Equal("History · 1 of 5", result.Sections[0].HeaderText);
        Assert.Equal(@"E:\Compliance\GST Notices", result.Sections[0].Rows[0].Path);
    }

    [Fact]
    public void TildeMarker_IsIgnoredByTheLocalFilter()
    {
        // Pinned/History already match the full path; the marker is stripped
        // so it can never become a literal character here.
        GlobalSearchResult result = Apply("~gst");

        Assert.Equal(2, result.Sections.Count);
        Assert.Equal("Favourites · 1 of 3", result.Sections[0].HeaderText);
        Assert.Equal(@"D:\Work\GST Returns", result.Sections[0].Rows[0].Path);
        Assert.Equal("History · 3 of 5", result.Sections[1].HeaderText);
    }

    [Fact]
    public void TildeAlone_BehavesLikeTheEmptyBox()
    {
        GlobalSearchResult result = Apply("~");

        Assert.Equal(2, result.Sections.Count);
        Assert.Equal("Favourites · 3", result.Sections[0].HeaderText);
        Assert.Equal("History · 5", result.Sections[1].HeaderText);
        Assert.Equal(8, result.VisibleCount);
    }

    [Fact]
    public void MatchingIsCaseInsensitive()
    {
        GlobalSearchResult upper = Apply("GST");
        GlobalSearchResult lower = Apply("gst");
        Assert.Equal(
            upper.FlatRows.Select(r => r.Path),
            lower.FlatRows.Select(r => r.Path));
    }

    // ---- dedupe ----

    [Fact]
    public void DiskRow_AlreadyShownAbove_IsNotRepeated()
    {
        // Both of the first two disk rows are already visible above (one as a
        // pin, one as a recent), so only the new folder survives.
        SearchResult[] disk = [Folder(@"D:\Work\GST Returns"), Folder(@"F:\Archive\GST Returns 2025"), Folder(@"E:\Elsewhere\GST")];
        GlobalSearchResult result = Apply("gst", disk);

        Assert.Single(result.Sections[2].Rows);
        Assert.Equal(@"E:\Elsewhere\GST", result.Sections[2].Rows[0].Path);
    }

    [Fact]
    public void DuplicateAcrossPins_IsShownInEachSectionOnce()
    {
        // Clients is both pinned and recent: the spec shows it in both
        // sections (no cross-section dedupe), but never twice within one.
        GlobalSearchResult result = Apply("");
        Assert.Equal(3, result.Sections[0].Rows.Count);
        Assert.Equal(5, result.Sections[1].Rows.Count);
        Assert.Equal(@"D:\Work\Clients", result.Sections[0].Rows[0].Path);
        Assert.Equal(@"D:\Work\Clients", result.Sections[1].Rows[3].Path);
    }

    [Fact]
    public void DuplicateInsideOneList_IsCollapsed()
    {
        var result = GlobalSearchFilter.Apply(
            [@"D:\Work\Clients", @"d:\work\clients", @"D:\Work\Clients"],
            null, null, "");

        Assert.Single(result.Sections[0].Rows);
        Assert.Equal("Favourites · 1", result.Sections[0].HeaderText);
    }

    // ---- switches ----

    [Fact]
    public void AllFavouritesHidden_ShowsTheHeaderPlusHistory()
    {
        // The header stays (with the manage button) even when every entry is
        // hidden for this surface.
        GlobalSearchResult result = Apply("", showFav: false);
        Assert.Equal(2, result.Sections.Count);
        Assert.Equal(GlobalSearchSectionKind.Favourites, result.Sections[0].Kind);
        Assert.Equal("Favourites · 0", result.Sections[0].HeaderText);
        Assert.Empty(result.Sections[0].Rows);
        Assert.Equal(GlobalSearchSectionKind.History, result.Sections[1].Kind);
        Assert.Equal(5, result.VisibleCount);
    }

    [Fact]
    public void HistoryHidden_ShowsOnlyPins()
    {
        GlobalSearchResult result = Apply("", showHist: false);
        Assert.Single(result.Sections);
        Assert.Equal(GlobalSearchSectionKind.Favourites, result.Sections[0].Kind);
        Assert.Equal(3, result.VisibleCount);
    }

    [Fact]
    public void BothHidden_WithQuery_StillShowsDiskResults()
    {
        GlobalSearchResult result = Apply("gst", [Folder(@"E:\Elsewhere\GST")], showFav: false, showHist: false);
        Assert.Single(result.Sections);
        Assert.Equal(GlobalSearchSectionKind.Results, result.Sections[0].Kind);
        Assert.Equal(1, result.VisibleCount);
    }

    // ---- disk section shape ----

    [Fact]
    public void EmptyDiskAnswer_ShowsAnEmptyResultsSection()
    {
        // The controller paints "everything searched" copy in that gap.
        GlobalSearchResult result = Apply("gst", Array.Empty<SearchResult>());
        Assert.Equal(3, result.Sections.Count);
        Assert.Equal("Search results · 0", result.Sections[2].HeaderText);
        Assert.Empty(result.Sections[2].Rows);
    }

    [Fact]
    public void NullDiskAnswer_OmitsTheResultsSection()
    {
        // Nothing has come back yet: the section must not flash as empty.
        GlobalSearchResult result = Apply("gst", disk: null);
        Assert.Equal(2, result.Sections.Count);
    }

    [Fact]
    public void PathTail_PaintsUnderItsOwnDivider_AfterEveryNameRow()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries,
            [Folder(@"E:\Compliance\GST Reconciliation")],
            "gst", showHistory: true,
            pathTail: [Folder(@"D:\Work\GST\2025-26")]);

        List<GlobalSearchSection> results = result.Sections
            .Where(s => s.Kind == GlobalSearchSectionKind.Results)
            .ToList();
        Assert.Equal(2, results.Count);
        Assert.Equal("Search results · 1", results[0].HeaderText);
        Assert.Equal("Also matching folder paths · 1", results[1].HeaderText);
        Assert.Equal(@"E:\Compliance\GST Reconciliation", results[0].Rows[0].Path);
        Assert.Equal(@"D:\Work\GST\2025-26", results[1].Rows[0].Path);

        // Stage 1's rows never move below the divider in the flat order.
        int nameAt = result.FlatRows.ToList().FindIndex(
            r => r.Path == @"E:\Compliance\GST Reconciliation");
        int pathAt = result.FlatRows.ToList().FindIndex(
            r => r.Path == @"D:\Work\GST\2025-26");
        Assert.True(nameAt < pathAt);
    }

    [Fact]
    public void PathTail_DropsAPathAlreadyShownAbove()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries,
            [Folder(@"E:\Compliance\GST Reconciliation")],
            "gst", showHistory: true,
            pathTail:
            [
                Folder(@"D:\Work\GST Returns"),          // already a Favourites row
                Folder(@"D:\Work\GST\2025-26"),          // new path row
            ]);

        GlobalSearchSection tail = result.Sections
            .Last(s => s.Kind == GlobalSearchSectionKind.Results);
        Assert.Equal("Also matching folder paths · 1", tail.HeaderText);
        Assert.Single(tail.Rows);
        Assert.Equal(@"D:\Work\GST\2025-26", tail.Rows[0].Path);
        // No path appears twice across the whole screen.
        Assert.Equal(
            result.FlatRows.Count,
            result.FlatRows.Select(r => r.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    // ---- dead pin notice ----

    [Fact]
    public void DeadPin_ProducesThePlainNotice()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            [@"D:\Gone\Folder", @"D:\Work\Clients"], null, null, "",
            exists: path => !path.Contains("Gone", StringComparison.OrdinalIgnoreCase));

        Assert.Equal("A pinned folder was not found.", result.Notice);
        Assert.Equal(2, result.VisibleCount);
    }

    [Fact]
    public void AllPinsPresent_ProducesNoNotice()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, null, null, "", exists: _ => true);
        Assert.Null(result.Notice);
    }

    [Fact]
    public void DeadPin_IsFlaggedOnItsOwnRow_LikeTheFolderPanel()
    {
        // docs/Favourites-Logic.md rule 5: the dead row itself carries the
        // flag (the view paints "Folder not found"), and its live sibling does
        // not — the panel's own list behaves exactly this way.
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            [@"D:\Gone\Folder", @"D:\Work\Clients"], null, null, "",
            exists: path => !path.Contains("Gone", StringComparison.OrdinalIgnoreCase));

        GlobalSearchRow gone = result.FlatRows.First(r => r.Path == @"D:\Gone\Folder");
        GlobalSearchRow live = result.FlatRows.First(r => r.Path == @"D:\Work\Clients");
        Assert.False(gone.Exists);
        Assert.True(live.Exists);
    }

    [Fact]
    public void NoExistsPredicate_LeavesEveryPinLive()
    {
        // The view-only path (no disk answer) must never paint a false alarm.
        GlobalSearchResult result = GlobalSearchFilter.Apply(Pins, null, null, "");
        Assert.All(result.FlatRows, row => Assert.True(row.Exists));
        Assert.Null(result.Notice);
    }

    // ---- missing History folders (owner decision 2026-11-14) ----

    [Fact]
    public void MissingHistoryFolder_IsHidden_NotFlagged()
    {
        // History is not a pin: a gone folder is simply absent from the list,
        // while a dead favourite stays flagged so it can be removed.
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            null,
            [@"D:\Gone\Recent", @"E:\Work\Recent"],
            null,
            "",
            exists: path => !path.Contains("Gone", StringComparison.OrdinalIgnoreCase));

        GlobalSearchSection recent = result.Sections.Single(
            s => s.Kind == GlobalSearchSectionKind.History);
        GlobalSearchRow row = Assert.Single(recent.Rows);
        Assert.Equal(@"E:\Work\Recent", row.Path);
        Assert.Equal("History · 1", recent.HeaderText);
        Assert.Null(result.Notice);
    }

    [Fact]
    public void HistoryExistenceFailure_KeepsTheRow_NoFalseHide()
    {
        // A throwing check (transient I/O, unavailable path) must not erase a
        // History folder the owner may still be able to open.
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            null,
            [@"Z:\Maybe\Recent"],
            null,
            "",
            exists: _ => throw new InvalidOperationException("disk"));

        GlobalSearchSection recent = result.Sections.Single(
            s => s.Kind == GlobalSearchSectionKind.History);
        Assert.Single(recent.Rows);
        Assert.Equal("History · 1", recent.HeaderText);
    }

    // ---- search keywords (docs/Global-Search-Files-Logic.md) ----

    [Fact]
    public void FileKeyword_HidesBothFolderLists()
    {
        SearchResult[] disk =
            [File(@"D:\Work\GST\gst-notes.txt"), Folder(@"E:\Compliance\GST Reconciliation")];

        GlobalSearchResult result = Apply("file:gst", disk, kind: SearchKind.Files);

        Assert.Single(result.Sections);
        Assert.Equal(GlobalSearchSectionKind.Results, result.Sections[0].Kind);
        Assert.Equal("Search results · 1", result.Sections[0].HeaderText);
        Assert.Equal(@"D:\Work\GST\gst-notes.txt", result.Sections[0].Rows[0].Path);
        Assert.False(result.Sections[0].Rows[0].IsFolder);
    }

    [Fact]
    public void DiskRow_CarriesTheHiddenFlagFromTheSource()
    {
        // Owner request 2026-11-23: the source already knows which shortlist
        // rows are Hidden (it read the attributes while filtering), so the row
        // must carry that answer to the view. The filter is the only step in
        // between and must never drop it.
        SearchResult[] disk =
        [
            new(@"C:\Users\me\AppData\Local", @"C:\Users\me\AppData\Local", true) { IsHidden = true },
            Folder(@"E:\Compliance\GST Reconciliation"),
        ];

        GlobalSearchResult result = Apply("appd", disk, kind: SearchKind.Folders);

        Assert.Equal(2, result.Sections[0].Rows.Count);
        Assert.True(result.Sections[0].Rows[0].IsHidden);
        Assert.False(result.Sections[0].Rows[1].IsHidden);
    }

    [Fact]
    public void FolderKeyword_KeepsBothFolderLists_AndOnlyFolders()
    {
        SearchResult[] disk =
            [Folder(@"E:\Compliance\GST Reconciliation"), File(@"D:\Work\GST\gst-notes.txt")];

        GlobalSearchResult result = Apply("folder:gst", disk, kind: SearchKind.Folders);

        Assert.Equal(3, result.Sections.Count);
        Assert.Equal("Favourites · 1 of 3", result.Sections[0].HeaderText);
        Assert.Equal("History · 3 of 5", result.Sections[1].HeaderText);
        Assert.Equal("Search results · 1", result.Sections[2].HeaderText);
        Assert.Equal(@"E:\Compliance\GST Reconciliation", result.Sections[2].Rows[0].Path);
        Assert.True(result.Sections[2].Rows[0].IsFolder);
    }

    [Fact]
    public void KeywordAlone_ShowsTheDiskSection_WithoutFilteringTheFolderLists()
    {
        SearchResult[] disk =
            [Folder(@"E:\Compliance\GST Reconciliation"), Folder(@"D:\Elsewhere\GST Returns")];

        GlobalSearchResult result = Apply("folder:", disk, kind: SearchKind.Folders);

        Assert.Equal(3, result.Sections.Count);
        Assert.Equal("Favourites · 3", result.Sections[0].HeaderText);
        Assert.Equal("History · 5", result.Sections[1].HeaderText);
        Assert.Equal("Search results · 2", result.Sections[2].HeaderText);
    }

    [Fact]
    public void FileKeywordAlone_HidesTheFolderLists_AndShowsFiles()
    {
        SearchResult[] disk =
            [File(@"D:\Work\GST\gst-notes.txt"), File(@"D:\Work\GST\GST Return 2026-27.xlsx")];

        GlobalSearchResult result = Apply("file:", disk, kind: SearchKind.Files);

        Assert.Single(result.Sections);
        Assert.Equal("Search results · 2", result.Sections[0].HeaderText);
    }

    [Fact]
    public void BothKeywords_ListNothing()
    {
        GlobalSearchResult result = Apply(
            "file: folder: gst", [File(@"D:\Work\GST\gst-notes.txt")], kind: SearchKind.Conflict);

        Assert.Empty(result.Sections);
        Assert.Empty(result.FlatRows);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void MixedDiskRows_KeepTheirKind()
    {
        GlobalSearchResult result = Apply(
            "gst",
            [Folder(@"E:\Compliance\GST Reconciliation"), File(@"D:\Work\GST\gst-notes.txt")]);

        Assert.True(result.Sections[2].Rows[0].IsFolder);
        Assert.False(result.Sections[2].Rows[1].IsFolder);
    }

    // ---- names ----

    [Fact]
    public void NameOfPath_ReturnsTheLastSegment()
    {
        Assert.Equal("GST Returns", GlobalSearchFilter.NameOfPath(@"D:\Work\GST Returns"));
        Assert.Equal("GST Returns", GlobalSearchFilter.NameOfPath(@"D:\Work\GST Returns\"));
        Assert.Equal(@"C:\", GlobalSearchFilter.NameOfPath(@"C:\"));
        Assert.Equal("", GlobalSearchFilter.NameOfPath("   "));
    }

    // ---- alias scope (docs/Folder-Aliases-Logic.md) ----

    [Fact]
    public void Scoped_HidesFavouritesAndHistory_EvenWhenTheQueryMatchesThem()
    {
        // Row 1: "@od gst" shows four disk rows and nothing from the local lists.
        SearchResult[] disk = [Folder(@"D:\OneDrive\GST Notes.txt")];

        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, disk, "@od gst", scoped: true);

        Assert.Single(result.Sections);
        Assert.Equal(GlobalSearchSectionKind.Results, result.Sections[0].Kind);
        Assert.Equal("Search results · 1", result.Sections[0].HeaderText);
        Assert.Equal(@"D:\OneDrive\GST Notes.txt", result.FlatRows[0].Path);
    }

    [Fact]
    public void Scoped_HidesTheFavouritesHeaderItself()
    {
        // The manage header is part of the Favourites section: a live scope
        // skips it too, so no local chrome survives the scope.
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, Array.Empty<SearchResult>(), "@od", scoped: true);

        Assert.DoesNotContain(
            result.Sections, s => s.Kind == GlobalSearchSectionKind.Favourites);
        Assert.DoesNotContain(
            result.Sections, s => s.Kind == GlobalSearchSectionKind.History);
    }

    [Fact]
    public void Scoped_StillShowsAnEmptyResultsSection_SoZeroIsVisible()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, Array.Empty<SearchResult>(), "@od gst", scoped: true);

        Assert.Single(result.Sections);
        Assert.Equal("Search results · 0", result.Sections[0].HeaderText);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void Scoped_WithNoDiskAnswerYet_ShowsNothing()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, null, "@od gst", scoped: true);

        Assert.Empty(result.Sections);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void Scoped_KeepsTheNameOnlyMarkerRulesIntact()
    {
        SearchResult[] disk = [Folder(@"D:\OneDrive\Reports\GST Return 2026-27.xlsx")];

        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, disk, "@od ~gst", scoped: true);

        Assert.Single(result.Sections);
        Assert.Equal(@"D:\OneDrive\Reports\GST Return 2026-27.xlsx", result.FlatRows[0].Path);
    }

    [Fact]
    public void Scoped_WithBothKeywords_ListsNothing()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, [Folder(@"D:\OneDrive\GST")], "@od file: folder: gst",
            kind: SearchKind.Conflict, scoped: true);

        Assert.Empty(result.Sections);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void Unscoped_KeepsTodaysSections()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, [Folder(@"E:\Compliance\GST Reconciliation")], "gst");

        Assert.Equal(3, result.Sections.Count);
        Assert.Equal(GlobalSearchSectionKind.Favourites, result.Sections[0].Kind);
        Assert.Equal(GlobalSearchSectionKind.History, result.Sections[1].Kind);
        Assert.Equal(GlobalSearchSectionKind.Results, result.Sections[2].Kind);
    }

    // ---- @recent mode (docs/Recent-Logic.md) ----

    private static readonly RecentItem[] RecentSetup =
    [
        new(@"C:\Work\GST\Notice.pdf", IsFolder: false, Opens: 3, LastOpenedMs: 1_600_003_000),
        new(@"D:\OneDrive\GST", IsFolder: true, Opens: 3, LastOpenedMs: 1_600_002_000),
        new(@"C:\Work\GST", IsFolder: true, Opens: 2, LastOpenedMs: 1_600_001_000),
        new(@"C:\Work\Returns", IsFolder: true, Opens: 1, LastOpenedMs: 1_600_004_000),
    ];

    [Fact]
    public void ApplyRecent_NoFilter_KeepsTheRankedOrderAndHeader()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(RecentSetup, "");

        GlobalSearchSection section = Assert.Single(result.Sections);
        Assert.Equal(GlobalSearchSectionKind.Recent, section.Kind);
        Assert.Equal("Recent", section.Title);
        Assert.Equal("Recent · 4", section.HeaderText);
        Assert.Equal(
            [@"C:\Work\GST\Notice.pdf", @"D:\OneDrive\GST", @"C:\Work\GST", @"C:\Work\Returns"],
            section.Rows.Select(row => row.Path).ToArray());
        Assert.Equal(4, result.VisibleCount);
    }

    [Fact]
    public void ApplyRecent_WordsMatchEveryWordInTheFullPath()
    {
        GlobalSearchResult oneWord = GlobalSearchFilter.ApplyRecent(RecentSetup, "gst");
        Assert.Equal("Recent · 3 of 4", oneWord.Sections[0].HeaderText);
        Assert.Equal(3, oneWord.Sections[0].Rows.Count);

        GlobalSearchResult twoWords = GlobalSearchFilter.ApplyRecent(RecentSetup, "work gst");
        Assert.Equal("Recent · 2 of 4", twoWords.Sections[0].HeaderText);
        Assert.Equal(
            [@"C:\Work\GST\Notice.pdf", @"C:\Work\GST"],
            twoWords.Sections[0].Rows.Select(row => row.Path).ToArray());

        GlobalSearchResult pathOnly = GlobalSearchFilter.ApplyRecent(RecentSetup, "onedrive");
        Assert.Equal(@"D:\OneDrive\GST", Assert.Single(pathOnly.FlatRows).Path);
    }

    [Fact]
    public void ApplyRecent_TypeKeywordsKeepOneKind()
    {
        GlobalSearchResult files = GlobalSearchFilter.ApplyRecent(
            RecentSetup, "file:", SearchKind.Files);
        Assert.Equal("Recent · 1 of 4", files.Sections[0].HeaderText);
        GlobalSearchRow file = Assert.Single(files.FlatRows);
        Assert.Equal(@"C:\Work\GST\Notice.pdf", file.Path);
        Assert.False(file.IsFolder);

        GlobalSearchResult folders = GlobalSearchFilter.ApplyRecent(
            RecentSetup, "folder:", SearchKind.Folders);
        Assert.Equal("Recent · 3 of 4", folders.Sections[0].HeaderText);
        Assert.Equal(
            [@"D:\OneDrive\GST", @"C:\Work\GST", @"C:\Work\Returns"],
            folders.FlatRows.Select(row => row.Path).ToArray());
    }

    [Fact]
    public void ApplyRecent_MissingRowsAreHidden_AndMCountsLiveItems()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(
            RecentSetup,
            "gst",
            SearchKind.Any,
            (path, _) => !path.Contains("OneDrive", StringComparison.OrdinalIgnoreCase));

        Assert.Equal("Recent · 2 of 3", result.Sections[0].HeaderText);
        Assert.Equal(
            [@"C:\Work\GST\Notice.pdf", @"C:\Work\GST"],
            result.FlatRows.Select(row => row.Path).ToArray());
    }

    [Fact]
    public void ApplyRecent_ExistenceFailureKeepsTheRow()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(
            RecentSetup,
            "",
            SearchKind.Any,
            (_, _) => throw new InvalidOperationException("disk"));

        Assert.Equal(4, result.VisibleCount);
    }

    [Fact]
    public void ApplyRecent_ConflictListsNothing()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(
            RecentSetup, "file: folder: gst", SearchKind.Conflict);

        Assert.Empty(result.Sections);
        Assert.Empty(result.FlatRows);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void ApplyRecent_WithNoRows_OmitsTheSectionSoNoHeaderAppears()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(RecentSetup, "xyz");

        Assert.Empty(result.Sections);
        Assert.Empty(result.FlatRows);
    }

    [Fact]
    public void ApplyRecent_EmptyList_ReturnsNothing()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(
            Array.Empty<RecentItem>(), "");

        Assert.Empty(result.Sections);
    }

    // ---- ordering belongs to the source, never to this filter ----

    [Fact]
    public void SearchResults_KeepTheRankedSourceOrder()
    {
        // The ranker (and its usage tiebreak) owns the order; the filter must
        // never re-sort a list it was handed.
        SearchResult[] disk =
        [
            Folder(@"D:\Work\GST Returns"),
            Folder(@"E:\Compliance\GST Reconciliation"),
            Folder(@"C:\Work\GST"),
        ];

        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Array.Empty<string>(), Array.Empty<string>(), disk, "gst");

        Assert.Equal(
            [@"D:\Work\GST Returns", @"E:\Compliance\GST Reconciliation", @"C:\Work\GST"],
            result.Sections[^1].Rows.Select(row => row.Path).ToArray());
    }

    // ---- run count carried for the badge (docs/Run-Count-Badge-Logic.md) ----

    [Fact]
    public void Apply_CarriesTheRunCount_ForFavouritesHistoryAndDiskRows()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            [@"D:\Work\GST Returns"] = 2,
            [@"E:\Compliance\GST Notices"] = 5,
            [@"D:\Work\GST\GST Return 2026-27.xlsx"] = 3,
        };

        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, [File(@"D:\Work\GST\GST Return 2026-27.xlsx")],
            "gst", runCount: path => counts.TryGetValue(path, out int opens) ? opens : 0);

        Assert.Equal(2, result.FlatRows.Single(row => row.Path == @"D:\Work\GST Returns").Opens);
        Assert.Equal(
            5,
            result.FlatRows.Single(row => row.Path == @"E:\Compliance\GST Notices").Opens);
        Assert.Equal(
            3,
            result.FlatRows.Single(
                row => row.Path == @"D:\Work\GST\GST Return 2026-27.xlsx").Opens);
        // A matching row the owner never opened stays at zero (no badge).
        Assert.Equal(
            0,
            result.FlatRows.Single(row => row.Path == @"D:\Work\GST Audit 2025-26").Opens);
    }

    [Fact]
    public void Apply_NoRunCountLookup_LeavesEveryRowAtZero()
    {
        GlobalSearchResult result = Apply("gst");

        Assert.All(result.FlatRows, row => Assert.Equal(0, row.Opens));
    }

    [Fact]
    public void Apply_ThrowingRunCountLookup_LeavesTheRowAtZero()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, null, "gst",
            runCount: _ => throw new InvalidOperationException("unreadable"));

        Assert.All(result.FlatRows, row => Assert.Equal(0, row.Opens));
    }

    [Fact]
    public void Apply_DeadPinKeepsItsSavedCount_SoTheBadgeRuleCanHideIt()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            [@"D:\Gone"], Array.Empty<string>(), null, string.Empty,
            exists: _ => false, runCount: _ => 2);

        GlobalSearchRow row = Assert.Single(result.FlatRows);
        Assert.False(row.Exists);
        Assert.Equal(2, row.Opens);
        Assert.False(RunCountBadge.Shows(row.Opens, row.Exists));
    }

    [Fact]
    public void ApplyRecent_CarriesEachSavedCount()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyRecent(RecentSetup, string.Empty);

        Assert.Equal([3, 3, 2, 1], result.FlatRows.Select(row => row.Opens).ToArray());
    }

    [Fact]
    public void ApplyList_CarriesTheRunCount()
    {
        GlobalSearchResult result = GlobalSearchFilter.ApplyList(
            [new ListAliasItem(@"C:\Tools\MonitorManager.exe", IsFolder: false)],
            "myexe",
            string.Empty,
            runCount: path => path == @"C:\Tools\MonitorManager.exe" ? 4 : 0);

        Assert.Equal(4, Assert.Single(result.FlatRows).Opens);
    }

    // ---- folder-alias picker (owner decision 2026-11-17) ----

    private static readonly FolderAliasEntry[] AliasFixture =
    [
        new("od", @"D:\OneDrive"),
        new("one", @"D:\OneDrive Work"),
        new("wk", @"D:\Work"),
    ];

    [Fact]
    public void EmptyBox_ShowsFolderAliasesAfterHistory_WithTheAliasName()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, null, "", aliases: AliasFixture);

        Assert.Equal(3, result.Sections.Count);
        Assert.Equal(GlobalSearchSectionKind.Favourites, result.Sections[0].Kind);
        Assert.Equal(GlobalSearchSectionKind.History, result.Sections[1].Kind);
        Assert.Equal(GlobalSearchSectionKind.FolderAlias, result.Sections[2].Kind);
        Assert.Equal("Folder aliases · 3", result.Sections[2].HeaderText);
        Assert.Equal(["@od", "@one", "@wk"],
            result.Sections[2].Rows.Select(r => r.Name ?? string.Empty).ToArray());
        Assert.Equal([@"D:\OneDrive", @"D:\OneDrive Work", @"D:\Work"],
            result.Sections[2].Rows.Select(r => r.Path).ToArray());
    }

    [Fact]
    public void AliasPrefix_ShowsOnlyTheMatchingAliases_AndCountsNofM()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, null, "@o", aliases: AliasFixture);

        GlobalSearchSection picker = Assert.Single(result.Sections);
        Assert.Equal(GlobalSearchSectionKind.FolderAlias, picker.Kind);
        Assert.Equal("Folder aliases · 2 of 3", picker.HeaderText);
        Assert.Equal(["@od", "@one"],
            picker.Rows.Select(r => r.Name ?? string.Empty).ToArray());
    }

    [Fact]
    public void ExactAlias_IsAScope_SoThePickerIsNotPainted()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, null, "@od", scoped: true, aliases: AliasFixture);

        Assert.Empty(result.Sections);
        Assert.Empty(result.FlatRows);
    }

    [Fact]
    public void FileKeyword_HidesTheAliasPicker_LikeEveryFolderList()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Pins, HistoryEntries, null, "file:", kind: SearchKind.Files, aliases: AliasFixture);

        Assert.DoesNotContain(result.Sections, s => s.Kind == GlobalSearchSectionKind.FolderAlias);
    }

    [Fact]
    public void DeadAlias_StaysInThePicker_FlaggedForItsRow()
    {
        GlobalSearchResult result = GlobalSearchFilter.Apply(
            Array.Empty<string>(), Array.Empty<string>(), null, "",
            exists: path => path != @"D:\OneDrive", aliases: AliasFixture);

        GlobalSearchRow dead = result.FlatRows.Single(row => row.Name == "@od");
        Assert.False(dead.Exists);
        Assert.True(result.FlatRows.Single(row => row.Name == "@wk").Exists);
    }

    [Fact]
    public void IsAliasPicker_OnlyForEmptyBoxOrASavedAliasPrefix()
    {
        Assert.True(GlobalSearchFilter.IsAliasPicker(AliasFixture, ""));
        Assert.True(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@"));
        Assert.True(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@o"));
        Assert.True(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@O"));
        Assert.True(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@o~"));
        // An exact alias is the scope, never the picker.
        Assert.False(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@od"));
        Assert.False(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@od~"));
        // A word after the prefix is an ordinary search again.
        Assert.False(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@o gst"));
        // No saved prefix = the original ordinary-search contract.
        Assert.False(GlobalSearchFilter.IsAliasPicker(AliasFixture, "@zz"));
        Assert.False(GlobalSearchFilter.IsAliasPicker(AliasFixture, "gst"));
        Assert.False(GlobalSearchFilter.IsAliasPicker(Array.Empty<FolderAliasEntry>(), ""));
    }
}
