using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the whole-disk boundary for files, keywords, and the <c>~</c> path
/// marker (docs/Global-Search-Files-Logic.md §6):
/// no keyword returns both kinds, each keyword keeps only its kind, both
/// keywords send nothing, and the marker never reaches Everything.
/// </summary>
public sealed class EverythingGlobalSearchSourceTests
{
    private sealed class RecordingSearch : ISearchService
    {
        public List<(string Query, int Limit, bool MatchPath)> Calls { get; } = new();
        public IReadOnlyList<SearchResult> Rows { get; set; } = Array.Empty<SearchResult>();

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            Calls.Add((preparedQuery, fetchLimit, matchPath));
            return Task.FromResult(Rows);
        }
    }

    private static async Task<IReadOnlyList<string>> RunAsync(RecordingSearch search, string text)
    {
        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(search)
            .SearchAsync(text, 20, CancellationToken.None);
        return rows.Select(r => r.FullPath).ToList();
    }

    private static async Task<IReadOnlyList<string>> RunScopedAsync(
        RecordingSearch search, FolderAliases aliases, string text)
    {
        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(search, aliases)
            .SearchAsync(text, 20, CancellationToken.None);
        return rows.Select(r => r.FullPath).ToList();
    }

    /// <summary>The Section 6 fixture: <c>od</c> → OneDrive, <c>wk</c> → Work.</summary>
    private static FolderAliases Section6Aliases() => new(
    [
        new FolderAliasEntry("od", @"D:\OneDrive"),
        new FolderAliasEntry("wk", @"D:\Work"),
    ]);

    private static SearchResult Folder(string name, string path) => new(name, path, true);

    private static SearchResult File(string name, string path) => new(name, path, false);

    [Fact]
    public async Task WithoutMarker_QueriesNamesOnly_BothKinds()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("GST Returns", @"D:\Work\GST Returns"),
                File("gst-notes.txt", @"D:\Work\GST\gst-notes.txt"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"gst\"", call.Query);
        Assert.False(call.MatchPath);
        Assert.Equal([@"D:\Work\GST Returns", @"D:\Work\GST\gst-notes.txt"], paths);
    }

    [Fact]
    public async Task Marker_TurnsMatchPathOn_AndIsNotSentToEverything()
    {
        var search = new RecordingSearch();
        await RunAsync(search, "~gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"gst\"", call.Query);
        Assert.True(call.MatchPath);
    }

    [Fact]
    public async Task MarkerAlone_SendsNothing()
    {
        var search = new RecordingSearch();
        IReadOnlyList<string> paths = await RunAsync(search, "~");

        Assert.Empty(search.Calls);
        Assert.Empty(paths);
    }

    [Fact]
    public async Task MarkerInsideWord_IsStrippedBeforeTheQuery()
    {
        var search = new RecordingSearch();
        await RunAsync(search, "gst~2025");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"gst2025\"", call.Query);
        Assert.True(call.MatchPath);
    }

    [Fact]
    public async Task PathMode_KeepsPathOnlyRows_NameMatchesFirst()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("Notices 2026", @"D:\Work\GST Returns\Notices 2026"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
                File("summary.docx", @"D:\Work\GST Returns\summary.docx"),
                Folder("Photos", @"D:\Pictures"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "~gst");

        Assert.Equal(
            [
                @"E:\Compliance\GST Reconciliation",
                @"D:\Work\GST Returns\Notices 2026",
                @"D:\Work\GST Returns\summary.docx",
            ],
            paths);
    }

    [Fact]
    public async Task WithoutMarker_PathOnlyRowStaysOut()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("Notices 2026", @"D:\Work\GST Returns\Notices 2026"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "gst");

        Assert.Equal([@"E:\Compliance\GST Reconciliation"], paths);
    }

    [Fact]
    public async Task FileKeyword_QueriesFileMacro_AndKeepsOnlyFiles()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                File("gst-notes.txt", @"D:\Work\GST\gst-notes.txt"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "file:gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"gst\" file:", call.Query);
        Assert.Equal([@"D:\Work\GST\gst-notes.txt"], paths);
    }

    [Fact]
    public async Task FolderKeyword_QueriesFolderMacro_AndKeepsOnlyFolders()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                File("gst-notes.txt", @"D:\Work\GST\gst-notes.txt"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "folder:gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"gst\" folder:", call.Query);
        Assert.Equal([@"E:\Compliance\GST Reconciliation"], paths);
    }

    [Fact]
    public async Task KeywordAlone_ListsThatWholeKind()
    {
        var fileSearch = new RecordingSearch
        {
            Rows =
            [
                File("gst-notes.txt", @"D:\Work\GST\gst-notes.txt"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
            ],
        };
        IReadOnlyList<string> files = await RunAsync(fileSearch, "file:");
        Assert.Equal("file:", Assert.Single(fileSearch.Calls).Query);
        Assert.Equal([@"D:\Work\GST\gst-notes.txt"], files);

        var folderSearch = new RecordingSearch
        {
            Rows =
            [
                File("gst-notes.txt", @"D:\Work\GST\gst-notes.txt"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
            ],
        };
        IReadOnlyList<string> folders = await RunAsync(folderSearch, "folder:");
        Assert.Equal("folder:", Assert.Single(folderSearch.Calls).Query);
        Assert.Equal([@"E:\Compliance\GST Reconciliation"], folders);
    }

    [Fact]
    public async Task BothKeywords_SendNothing()
    {
        var search = new RecordingSearch();
        IReadOnlyList<string> paths = await RunAsync(search, "file: folder: gst");

        Assert.Empty(search.Calls);
        Assert.Empty(paths);
    }

    [Fact]
    public async Task MixedRows_RankTogether_PrefixFirstThenAlphabetical()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
                File("GST Return 2026-27.xlsx", @"D:\Work\GST\GST Return 2026-27.xlsx"),
                File("GST Audit 2025-26.docx", @"D:\Work\Clients\GST Audit 2025-26.docx"),
                File("gst-notes.txt", @"D:\Work\GST\gst-notes.txt"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "gst");

        Assert.Equal(
            [
                @"D:\Work\Clients\GST Audit 2025-26.docx",
                @"E:\Compliance\GST Reconciliation",
                @"D:\Work\GST\GST Return 2026-27.xlsx",
                @"D:\Work\GST\gst-notes.txt",
            ],
            paths);
    }

    // ---- folder aliases (docs/Folder-Aliases-Logic.md §6) ----

    [Fact]
    public async Task Alias_Recursive_UsesTheSubfolderScope_NeverAHandBuiltPath()
    {
        var search = new RecordingSearch();

        await RunScopedAsync(search, Section6Aliases(), "@od gst");

        var call = Assert.Single(search.Calls);
        // The recursive builder owns the scope: path: under the alias folder.
        Assert.Equal(SubfolderQueryBuilder.Build(@"D:\OneDrive", "gst"), call.Query);
        Assert.Contains("path:\"" + @"D:\OneDrive\" + "*gst*\"", call.Query);
        Assert.DoesNotContain("parent:", call.Query);
        Assert.False(call.MatchPath);
    }

    [Fact]
    public async Task Alias_DirectOnly_UsesTheParentScope()
    {
        var search = new RecordingSearch();

        await RunScopedAsync(search, Section6Aliases(), "@od~ gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal(EverythingQueryBuilder.Build(@"D:\OneDrive", "gst"), call.Query);
        // A plain word stays bare; only the scope is quoted. Pinned as a
        // literal so a builder change cannot quietly move the alias scope.
        Assert.Equal("parent:\"" + @"D:\OneDrive\" + "\" gst", call.Query);
    }

    [Fact]
    public async Task Alias_KeepsTheTypedKind_InsideTheScope()
    {
        var search = new RecordingSearch();

        await RunScopedAsync(search, Section6Aliases(), "@od file:gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal(
            SubfolderQueryBuilder.Build(@"D:\OneDrive", "file:gst"), call.Query);
        Assert.Contains("file:", call.Query);
    }

    [Fact]
    public async Task Alias_KeywordAlone_AsksTheDeeperBuilderWithNoNameWord()
    {
        var search = new RecordingSearch
        {
            Rows = [File("gst-notes.txt", @"D:\OneDrive\Reports\gst-notes.txt")],
        };

        IReadOnlyList<string> paths = await RunScopedAsync(
            search, Section6Aliases(), "@od~ file:");

        var call = Assert.Single(search.Calls);
        Assert.Equal("parent:\"" + @"D:\OneDrive\" + "\" file:", call.Query);
        Assert.Equal([@"D:\OneDrive\Reports\gst-notes.txt"], paths);
    }

    [Fact]
    public async Task UnknownAlias_UsesTodaysWholeDiskQuery()
    {
        var search = new RecordingSearch();

        await RunScopedAsync(search, Section6Aliases(), "@nope gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"@nope\" \"gst\"", call.Query);
        Assert.DoesNotContain("parent:", call.Query);
        Assert.DoesNotContain("path:", call.Query);
    }

    [Fact]
    public async Task BareAlias_SendsNoQuery()
    {
        var search = new RecordingSearch();

        IReadOnlyList<string> paths = await RunScopedAsync(search, Section6Aliases(), "@od");

        Assert.Empty(search.Calls);
        Assert.Empty(paths);

        IReadOnlyList<string> direct = await RunScopedAsync(search, Section6Aliases(), "@od~");
        Assert.Empty(search.Calls);
        Assert.Empty(direct);
    }

    [Fact]
    public async Task BothKeywordsAfterAnAlias_SendNothing()
    {
        var search = new RecordingSearch();

        IReadOnlyList<string> paths =
            await RunScopedAsync(search, Section6Aliases(), "@od file: folder: gst");

        Assert.Empty(search.Calls);
        Assert.Empty(paths);
    }

    [Fact]
    public async Task AliasWithThePathMarker_TurnsMatchPathOn_AndStillScopes()
    {
        var search = new RecordingSearch();

        await RunScopedAsync(search, Section6Aliases(), "@od ~gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal(SubfolderQueryBuilder.Build(@"D:\OneDrive", "~gst"), call.Query);
        Assert.True(call.MatchPath);
    }

    [Fact]
    public async Task ScopedRows_AreRanked_NamePrefixFirst_ThenAlphabetical()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("summary.docx", @"D:\OneDrive\GST Folder\summary.docx"),
                File("gst-todo.md", @"D:\OneDrive\Personal\gst-todo.md"),
                File("GST Notes.txt", @"D:\OneDrive\GST Notes.txt"),
            ],
        };

        IReadOnlyList<string> paths = await RunScopedAsync(search, Section6Aliases(), "@od gst");

        Assert.Equal(
            [
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\Personal\gst-todo.md",
            ],
            paths);
    }

    [Fact]
    public async Task AliasPath_WithAQuote_SendsNoQueryInsteadOfACorruptOne()
    {
        // A folder name cannot contain a quote on Windows, so this can only
        // arrive from a hand-edited settings file: the builder refuses and the
        // source returns no rows rather than emitting a broken query.
        var aliases = new FolderAliases([new FolderAliasEntry("bad", "D:\\O\"neDrive")]);
        var search = new RecordingSearch();

        IReadOnlyList<string> paths = await RunScopedAsync(search, aliases, "@bad gst");

        Assert.Empty(search.Calls);
        Assert.Empty(paths);
    }

    [Fact]
    public async Task NoAliasesStore_KeepsTodaysBehaviour()
    {
        // The Explorer popup and every pre-alias caller pass no store.
        var search = new RecordingSearch();

        await RunAsync(search, "@od gst");

        Assert.Equal("\"@od\" \"gst\"", Assert.Single(search.Calls).Query);
    }
}
