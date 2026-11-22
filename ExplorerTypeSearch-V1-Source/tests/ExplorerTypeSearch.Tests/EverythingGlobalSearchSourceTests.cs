using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the whole-disk boundary for files, keywords, and the <c>~</c>
/// name-only marker (docs/Global-Search-Files-Logic.md §6): no keyword returns
/// both kinds, each keyword keeps only its kind, both keywords send nothing,
/// the marker never reaches Everything, and path matching is the default.
/// </summary>
public sealed class EverythingGlobalSearchSourceTests
{
    private sealed class RecordingSearch : ISearchService
    {
        public List<(string Query, int Limit, bool MatchPath)> Calls { get; } = new();
        public IReadOnlyList<SearchResult> Rows { get; set; } = Array.Empty<SearchResult>();

        /// <summary>
        /// Per-call answer (query, matchPath). Every real search now asks for
        /// the NAME band first and the path band second, so a fake that can
        /// only answer one way cannot prove which band a row came from.
        /// </summary>
        public Func<string, bool, IReadOnlyList<SearchResult>>? Responder { get; set; }

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            Calls.Add((preparedQuery, fetchLimit, matchPath));
            return Task.FromResult(Responder is null ? Rows : Responder(preparedQuery, matchPath));
        }
    }

    /// <summary>
    /// Name band answers at once; the path band waits on a task the test owns,
    /// so "the early rows painted while the tail was still running" is
    /// deterministic instead of a race with the wall clock.
    /// </summary>
    private sealed class GatedSearch : ISearchService
    {
        public IReadOnlyList<SearchResult> NameRows { get; set; } = Array.Empty<SearchResult>();
        public Task<IReadOnlyList<SearchResult>> PathRows { get; set; } =
            Task.FromResult<IReadOnlyList<SearchResult>>(Array.Empty<SearchResult>());
        public int NameCalls { get; private set; }
        public int PathCalls { get; private set; }

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            if (matchPath)
            {
                PathCalls++;
                return PathRows;
            }
            NameCalls++;
            return Task.FromResult(NameRows);
        }
    }

    /// <summary>
    /// The engine stand-in for the truncation rule: Everything answers a name /
    /// path query sorted by NAME and stops at the asked limit, so a late-named
    /// row can be cut before the ranker ever sees it.
    /// </summary>
    private sealed class TruncatingSearch : ISearchService
    {
        public List<(string Query, int Limit, bool MatchPath)> Calls { get; } = new();
        public IReadOnlyList<SearchResult> PathAnswer { get; set; } = Array.Empty<SearchResult>();
        public IReadOnlyList<SearchResult> NameAnswer { get; set; } = Array.Empty<SearchResult>();

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            Calls.Add((preparedQuery, fetchLimit, matchPath));
            IReadOnlyList<SearchResult> rows = (matchPath ? PathAnswer : NameAnswer)
                .Take(fetchLimit)
                .ToList();
            return Task.FromResult(rows);
        }
    }

    /// <summary>No wall clock: the settle window is a production concern.</summary>
    private static Task NoSettle(CancellationToken _) => Task.CompletedTask;

    private static async Task<IReadOnlyList<string>> RunAsync(RecordingSearch search, string text)
    {
        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(
                search, pathBandSettle: NoSettle)
            .SearchAsync(text, 20, CancellationToken.None);
        return rows.Select(r => r.FullPath).ToList();
    }

    private static async Task<IReadOnlyList<string>> RunScopedAsync(
        RecordingSearch search, FolderAliases aliases, string text)
    {
        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(
                search, aliases, pathBandSettle: NoSettle)
            .SearchAsync(text, 20, CancellationToken.None);
        return rows.Select(r => r.FullPath).ToList();
    }

    /// <summary>Same source with the owner's Recent store wired (usage tiebreak).</summary>
    private static async Task<IReadOnlyList<string>> RunWithUsageAsync(
        RecordingSearch search, GlobalSearchRecent usage, string text)
    {
        IReadOnlyList<SearchResult> rows =
            await new EverythingGlobalSearchSource(
                    search, aliases: null, usage: usage, pathBandSettle: NoSettle)
                .SearchAsync(text, 20, CancellationToken.None);
        return rows.Select(r => r.FullPath).ToList();
    }

    /// <summary>The Section 6 fixture: <c>od</c> → OneDrive, <c>wk</c> → Work.</summary>
    private static FolderAliases Section6Aliases() => new(
    [
        new FolderAliasEntry("od", @"D:\OneDrive"),
        new FolderAliasEntry("wk", @"D:\Work"),
    ]);

    /// <summary>
    /// The source as the program wires it: the Recent store plus the "is it
    /// still on disk?" check. <paramref name="alive"/> decides that answer, so
    /// a test never needs a real file.
    /// </summary>
    private static async Task<IReadOnlyList<string>> RunWithKnownPathsAsync(
        RecordingSearch search, GlobalSearchRecent usage, string text,
        Func<string, bool, bool>? alive = null)
    {
        IReadOnlyList<SearchResult> rows =
            await new EverythingGlobalSearchSource(
                    search, aliases: null, usage: usage, exists: alive ?? ((_, _) => true),
                    pathBandSettle: NoSettle)
                .SearchAsync(text, 20, CancellationToken.None);
        return rows.Select(r => r.FullPath).ToList();
    }

    private static SearchResult Folder(string name, string path) => new(name, path, true);

    private static SearchResult File(string name, string path) => new(name, path, false);

    [Fact]
    public async Task Usage_DoesNotLiftAPathOnlyRowAboveANameMatch()
    {
        // Strict AND: the name row holds both words in its name, so it stays
        // in the name band. A used path-only row leads its own band but never
        // rises above it.
        var usage = new GlobalSearchRecent();
        usage.Record(@"D:\ShareX\Screenshots\2026-03", true, 3000);
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("2026-03", @"D:\ShareX\Screenshots\2026-03"),
                Folder("ShareX Screenshots", @"D:\ShareX\ShareX Screenshots"),
            ],
        };

        IReadOnlyList<string> paths = await RunWithUsageAsync(search, usage, "screenshot sharex");

        Assert.Equal(
            [@"D:\ShareX\ShareX Screenshots", @"D:\ShareX\Screenshots\2026-03"],
            paths);
    }

    [Fact]
    public async Task Usage_BeatsAnUnusedNameMatchInTheSameTier()
    {
        var usage = new GlobalSearchRecent();
        usage.Record(@"D:\Work\GST Returns", true, 3000);
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
                Folder("GST Returns", @"D:\Work\GST Returns"),
            ],
        };

        IReadOnlyList<string> paths = await RunWithUsageAsync(search, usage, "gst");

        Assert.Equal(
            [@"D:\Work\GST Returns", @"E:\Compliance\GST Reconciliation"],
            paths);
    }

    [Fact]
    public async Task PathBand_MostOpenedFirst_ThenNewestOpen_ThenTheRest()
    {
        // Owner rule 2026-11-15: "after the names end, show the path matches
        // that are opened the most, then recently opened, then the other
        // sorting." The Recent list already ranks by count -> newest -> path,
        // and it is the FIRST key inside the band, so an opened path row beats
        // an unopened one even when the unopened row matches the phrase better
        // (tier 9 here against tier 11). That is the pin: swap the two keys and
        // this order flips.
        var usage = new GlobalSearchRecent();
        usage.Record(@"D:\Work\2025\GST\hot.txt", false, 1000);   // opened twice
        usage.Record(@"D:\Work\2025\GST\hot.txt", false, 2000);
        usage.Record(@"D:\Work\2025\GST\new.txt", false, 5000);   // once, newest
        var search = new RecordingSearch
        {
            Rows =
            [
                // Out of order: matches both words, worst path tier (11).
                File("hot.txt", @"D:\Work\2025\GST\hot.txt"),
                File("new.txt", @"D:\Work\2025\GST\new.txt"),
                File("plain.txt", @"D:\Work\2025\GST\plain.txt"),
                // The whole phrase in the path: best path tier (9), never opened.
                File("old.txt", @"D:\Work\GST 2025\old.txt"),
            ],
        };

        IReadOnlyList<string> paths = await RunWithUsageAsync(search, usage, "gst 2025");

        Assert.Equal(
            [
                @"D:\Work\2025\GST\hot.txt",
                @"D:\Work\2025\GST\new.txt",
                @"D:\Work\GST 2025\old.txt",
                @"D:\Work\2025\GST\plain.txt",
            ],
            paths);
    }

    [Fact]
    public async Task NameBand_EqualOpenCounts_ShowTheMostRecentlyOpenedFirst()
    {
        // Owner rule 2026-11-15: "if I have 3 files which I opened 3 times
        // each, the one I opened most recently should show first". The count
        // tie is broken by last-open, and only then by path A->Z — the Recent
        // list's own order, so both bands behave identically.
        var usage = new GlobalSearchRecent();
        RecordTimes(usage, @"D:\Work\GST\gst-old.xlsx", 1000, 1001, 1002);
        RecordTimes(usage, @"D:\Work\GST\gst-mid.xlsx", 2000, 2001, 2002);
        RecordTimes(usage, @"D:\Work\GST\gst-new.xlsx", 3000, 3001, 3002);
        RecordTimes(usage, @"D:\Work\GST\gst-z.xlsx", 500);
        RecordTimes(usage, @"D:\Work\GST\gst-a.xlsx", 500);
        var search = new RecordingSearch
        {
            Rows =
            [
                File("gst-old.xlsx", @"D:\Work\GST\gst-old.xlsx"),
                File("gst-mid.xlsx", @"D:\Work\GST\gst-mid.xlsx"),
                File("gst-new.xlsx", @"D:\Work\GST\gst-new.xlsx"),
                File("gst-z.xlsx", @"D:\Work\GST\gst-z.xlsx"),
                File("gst-a.xlsx", @"D:\Work\GST\gst-a.xlsx"),
            ],
        };

        IReadOnlyList<string> paths = await RunWithUsageAsync(search, usage, "gst");

        Assert.Equal(
            [
                @"D:\Work\GST\gst-new.xlsx",
                @"D:\Work\GST\gst-mid.xlsx",
                @"D:\Work\GST\gst-old.xlsx",
                @"D:\Work\GST\gst-a.xlsx",
                @"D:\Work\GST\gst-z.xlsx",
            ],
            paths);
    }

    /// <summary>Records one path once per timestamp, so the count is the number of times.</summary>
    private static void RecordTimes(GlobalSearchRecent usage, string path, params long[] times)
    {
        foreach (long at in times)
            usage.Record(path, false, at);
    }

    [Fact]
    public async Task NoUsageStore_KeepsThePureRankerOrder()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
                Folder("GST Returns", @"D:\Work\GST Returns"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "gst");

        Assert.Equal(
            [@"E:\Compliance\GST Reconciliation", @"D:\Work\GST Returns"],
            paths);
    }

    [Fact]
    public async Task WithoutMarker_MatchesPaths_AndAsksBothKinds()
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

        // The two bands, in this order: NAMES first (a name match can never be
        // crowded out by the engine's alphabetical cut of path-only rows),
        // then path-only rows, and only to fill the tail.
        Assert.Equal(2, search.Calls.Count);
        Assert.Equal("\"gst\"", search.Calls[0].Query);
        Assert.False(search.Calls[0].MatchPath);
        Assert.Equal(EverythingSearchService.MaxPreparedFetch, search.Calls[0].Limit);
        Assert.Equal("\"gst\"", search.Calls[1].Query);
        Assert.True(search.Calls[1].MatchPath);
        Assert.Equal([@"D:\Work\GST Returns", @"D:\Work\GST\gst-notes.txt"], paths);
    }

    [Fact]
    public async Task Marker_TurnsMatchPathOff_AndIsNotSentToEverything()
    {
        var search = new RecordingSearch();
        await RunAsync(search, "~gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal("\"gst\"", call.Query);
        Assert.False(call.MatchPath);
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
        Assert.False(call.MatchPath);
    }

    [Fact]
    public async Task PathMatching_KeepsPathOnlyRows_NameMatchesFirst()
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

        IReadOnlyList<string> paths = await RunAsync(search, "gst");

        Assert.Equal(
            [
                @"E:\Compliance\GST Reconciliation",
                @"D:\Work\GST Returns\Notices 2026",
                @"D:\Work\GST Returns\summary.docx",
            ],
            paths);
    }

    [Fact]
    public async Task Marker_KeepsTheDiskQueryNameOnly()
    {
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("Notices 2026", @"D:\Work\GST Returns\Notices 2026"),
                Folder("GST Reconciliation", @"E:\Compliance\GST Reconciliation"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "~gst");

        Assert.Equal([@"E:\Compliance\GST Reconciliation"], paths);
    }

    [Fact]
    public async Task PathMatching_FolderNamedAfterAWord_BeatsItsOwnSubfolders()
    {
        // Owner screenshot 2026-11-15: "screenshot folder: sharex" listed the
        // folder called "Screenshots" LAST, under every month subfolder that
        // only matched through the path.
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("2026-03", @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-03"),
                Folder("2026-11", @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-11"),
                Folder("Screenshots", @"C:\Users\mayan\Documents\ShareX\Screenshots"),
            ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "screenshot folder: sharex");

        Assert.Equal(
            [
                @"C:\Users\mayan\Documents\ShareX\Screenshots",
                @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-03",
                @"C:\Users\mayan\Documents\ShareX\Screenshots\2026-11",
            ],
            paths);
    }

    [Fact]
    public async Task PathFlood_CannotHideANameMatch_ThatTheAlphabeticalCutWouldSkip()
    {
        // Owner report 2026-11-15: typing "publish" listed folders only, and
        // the owner's own publish.cmd was missing entirely. Measured against
        // the live engine: 240 path rows for "publish" held NOT ONE row whose
        // own name matched — Everything sorts by name and stops at the limit,
        // so files inside every "…\publish\…" folder crowded the name matches
        // out. The name band is therefore asked for on its own, first.
        var search = new RecordingSearch
        {
            Responder = (_, matchPath) => matchPath
                ?
                [
                    File("-abstract-publish-to-maven", @"C:\gradle\docs\-abstract-publish-to-maven"),
                    File("electron-publish", @"C:\app\node_modules\electron-publish"),
                ]
                :
                [
                    File("publish.cmd", @"C:\Work\Visual Studio\publish.cmd"),
                    Folder("Publishing", @"C:\Program Files\Publishing"),
                ],
        };

        IReadOnlyList<string> paths = await RunAsync(search, "publish");

        Assert.False(search.Calls[0].MatchPath);
        Assert.True(search.Calls[1].MatchPath);
        Assert.Equal(@"C:\Work\Visual Studio\publish.cmd", paths[0]);
    }

    [Fact]
    public async Task PathBand_AsksForTheWholeAnswer_SoALateNamedFolderLeads()
    {
        // Owner report 2026-11-17: typing "vsr papa office" never listed the
        // VSR folder itself. Everything answers a path query sorted by NAME
        // and truncates at the asked limit; 4 × the visible list filled up
        // with its descendants (01…, .git, 2025-26), so VSR — the row nearest
        // the match — never reached the ranker at all. The path band must ask
        // for the boundary's whole-answer ceiling, exactly like the name band.
        const string root = @"C:\Users\mayan\Documents\Papa Office\mayank work\VSR";
        var answer = Enumerable.Range(0, 400)
            .Select(i => Folder($"01{i:0000}", $@"{root}\2025-26\FinancialStatementsApp\{i:0000}"))
            .Append(Folder("VSR", root))
            .ToList();
        var search = new TruncatingSearch { PathAnswer = answer };

        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(
                search, pathBandSettle: NoSettle)
            .SearchAsync("vsr papa office", 20, CancellationToken.None);

        // The folder itself is in the answer, and the ranker's nearest-to-name
        // tiebreak puts it first — above every descendant whose name sorts
        // before it and matches none of the typed words.
        Assert.Equal(root, rows[0].FullPath);
        Assert.Equal(EverythingSearchService.MaxPreparedFetch, search.Calls[^1].Limit);
    }

    [Fact]
    public async Task NameOnlyQuery_AsksForTheWholeNameAnswer_SoALateNamedRowIsNotCut()
    {
        // A `~` box has no path band, so its one engine call IS the name band.
        // It must ask for the whole answer too: the same alphabetical cut and
        // the same failure (a late-named exact folder never reaches the ranker).
        const string root = @"C:\Users\mayan\Documents\Papa Office\mayank work\VSR";
        var answer = Enumerable.Range(0, 400)
            .Select(i => Folder($"a-{i:0000}", $@"D:\Work\a-{i:0000}"))
            .Append(Folder("VSR", root))
            .ToList();
        var search = new TruncatingSearch { NameAnswer = answer };

        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(
                search, pathBandSettle: NoSettle)
            .SearchAsync("~vsr", 20, CancellationToken.None);

        Assert.Single(search.Calls);
        Assert.Equal(EverythingSearchService.MaxPreparedFetch, search.Calls[0].Limit);
        Assert.Equal(root, rows[0].FullPath);
    }

    [Fact]
    public async Task AFullNameBand_NeverAsksForPathRows()
    {
        // Path-only rows rank below every name row, so once the name band can
        // fill the visible list a second query buys nothing. This is what
        // keeps a common word at one engine call.
        var rows = Enumerable.Range(1, 20)
            .Select(i => File($"gst-{i}.txt", $@"D:\Work\gst-{i}.txt"))
            .ToArray();
        var search = new RecordingSearch { Rows = rows };

        await RunAsync(search, "gst");

        var call = Assert.Single(search.Calls);
        Assert.False(call.MatchPath);
    }

    [Fact]
    public async Task TheNameBandWindow_IsTheBoundaryCeiling_NotAMultipleOfTheVisibleList()
    {
        // Owner question 2026-11-15: "why is it limited to 240 rows?!" — the
        // ranking must see the engine's whole name answer, not 4x the visible
        // rows. The ceiling is the boundary's guard, and it must stay above
        // the path-band headroom (a clamp below the request would silently
        // shrink it back — `QueryCandidatesAsync` clamps to MaxPreparedFetch).
        var search = new RecordingSearch();

        await RunAsync(search, "gst");

        Assert.Equal(EverythingSearchService.MaxPreparedFetch, search.Calls[0].Limit);
        Assert.True(
            EverythingSearchService.MaxPreparedFetch > EverythingSearchService.PreparedFetchLimit,
            "The name band must be able to ask for more rows than the path band.");
    }

    [Fact]
    public async Task OneCharacter_AsksForASmallNameWindow()
    {
        // A single letter matches millions of names; ranking the full 50,000
        // window is not meaningful and the owner is still typing.
        var search = new RecordingSearch();

        await RunAsync(search, "e");

        Assert.Equal(5000, search.Calls[0].Limit);
    }

    [Fact]
    public async Task TwoCharacters_AskForTheMiddleWindow()
    {
        var search = new RecordingSearch();

        await RunAsync(search, "gs");

        Assert.Equal(20000, search.Calls[0].Limit);
    }

    [Fact]
    public async Task MultiWordPhrases_AlwaysAskForTheWholeNameAnswer()
    {
        // The phrase itself is the narrowing; never shrink a multi-word query.
        var search = new RecordingSearch();

        await RunAsync(search, "gst return");

        Assert.Equal(EverythingSearchService.MaxPreparedFetch, search.Calls[0].Limit);
    }

    [Fact]
    public async Task AHiddenMatch_NeverTakesAVisibleSlot()
    {
        // The wide window is fetched without the engine's attribute load, so
        // the hidden rule is applied to the ranked shortlist. A hidden row must
        // be dropped there — not painted, and not counted against the limit.
        string root = Path.Combine(
            Path.GetTempPath(), "ets-hidden-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string hidden = Path.Combine(root, "gst-hidden.txt");
        string visible = Path.Combine(root, "gst-visible.txt");
        System.IO.File.WriteAllText(hidden, "h");
        System.IO.File.WriteAllText(visible, "v");
        System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Hidden | System.IO.FileAttributes.Archive);
        try
        {
            var search = new RecordingSearch
            {
                Rows =
                [
                    File("gst-hidden.txt", hidden),
                    File("gst-visible.txt", visible),
                ],
            };

            IReadOnlyList<string> paths = await RunAsync(search, "gst");

            Assert.Equal([visible], paths);
        }
        finally
        {
            try
            {
                System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Normal);
                Directory.Delete(root, recursive: true);
            }
            catch { }
        }
    }

    [Fact]
    public async Task HiddenNameRows_DoNotFillTheStageOneLimit_SoThePathBandStillRuns()
    {
        // Rule 5 skips Stage 2 when the PAINTED name list fills the visible
        // limit. Twenty hidden name matches are not a full list: the owner
        // would see an empty screen while path matches existed (audit
        // 17/11/2026). The skip must measure the ranked, visible rows.
        string root = Path.Combine(
            Path.GetTempPath(), "ets-stage-skip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var hiddenFiles = new List<string>();
        var hiddenRows = new List<SearchResult>();
        for (int i = 0; i < 20; i++)
        {
            string folder = Path.Combine(root, $"h{i}");
            Directory.CreateDirectory(folder);
            string hidden = Path.Combine(folder, "gst.txt");
            System.IO.File.WriteAllText(hidden, "h");
            System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Hidden);
            hiddenFiles.Add(hidden);
            hiddenRows.Add(File("gst.txt", hidden));
        }
        var search = new RecordingSearch
        {
            Responder = (_, matchPath) => matchPath
                ? [File("notes.txt", @"D:\GST Work\notes.txt")]
                : hiddenRows,
        };
        try
        {
            var source = new EverythingGlobalSearchSource(
                search, aliases: null, pathBandSettle: NoSettle);

            IReadOnlyList<SearchResult> answer = await source.SearchAsync(
                "gst", 20, CancellationToken.None);

            Assert.Contains(search.Calls, call => call.MatchPath);
            Assert.Contains(answer, row => row.FullPath == @"D:\GST Work\notes.txt");
            Assert.DoesNotContain(answer, row => hiddenFiles.Contains(row.FullPath));
        }
        finally
        {
            try
            {
                foreach (string hidden in hiddenFiles)
                    System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Normal);
                Directory.Delete(root, recursive: true);
            }
            catch { }
        }
    }

    [Fact]
    public async Task HiddenRowsRankedFirst_StillLeaveAFullListOfVisibleRows()
    {
        // Audit 17/11/2026 (A2): the ranker used to cap at Max results BEFORE
        // the hidden rows were dropped, so three hidden exact matches left 17
        // rows on screen although 23 visible matches existed.
        string root = Path.Combine(
            Path.GetTempPath(), "ets-hidden-cap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var rows = new List<SearchResult>();
        var hiddenFiles = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            string folder = Path.Combine(root, $"h{i}");
            Directory.CreateDirectory(folder);
            string hidden = Path.Combine(folder, "gst.txt");
            System.IO.File.WriteAllText(hidden, "h");
            System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Hidden);
            hiddenFiles.Add(hidden);
            rows.Add(File("gst.txt", hidden)); // exact-name matches rank first
        }
        for (int i = 0; i < 23; i++)
            rows.Add(File($"gst_visible_{i:00}.txt", Path.Combine(root, $"gst_visible_{i:00}.txt")));
        try
        {
            IReadOnlyList<string> paths = await RunAsync(new RecordingSearch { Rows = rows }, "gst");

            Assert.Equal(20, paths.Count);
            Assert.DoesNotContain(paths, p => hiddenFiles.Contains(p));
        }
        finally
        {
            try
            {
                foreach (string hidden in hiddenFiles)
                    System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Normal);
                Directory.Delete(root, recursive: true);
            }
            catch { }
        }
    }

    [Fact]
    public async Task EveryVisibleSlotHidden_StillPaintsTheVisibleRowsBehindThem()
    {
        // Owner review 2026-11-22: if the cap ran BEFORE hidden rows were
        // dropped, a pool whose first Max results rows are all hidden would
        // paint ZERO rows although visible matches exist behind them. The
        // pipeline ranks the whole pool, then filters, then caps — so the
        // visible tail must survive. A regression here is a blank list.
        string root = Path.Combine(
            Path.GetTempPath(), "ets-hidden-cap-all-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var rows = new List<SearchResult>();
        var hiddenFiles = new List<string>();
        // Twenty exact-name matches (they rank first) that the owner never sees.
        for (int i = 0; i < 20; i++)
        {
            string folder = Path.Combine(root, $"h{i:00}");
            Directory.CreateDirectory(folder);
            string hidden = Path.Combine(folder, "gst.txt");
            System.IO.File.WriteAllText(hidden, "h");
            System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Hidden);
            hiddenFiles.Add(hidden);
            rows.Add(File("gst.txt", hidden));
        }
        // Five visible contains-matches that rank below all twenty.
        for (int i = 0; i < 5; i++)
        {
            string visible = Path.Combine(root, $"my-gst-{i:00}.txt");
            System.IO.File.WriteAllText(visible, "v");
            rows.Add(File($"my-gst-{i:00}.txt", visible));
        }
        try
        {
            IReadOnlyList<string> paths = await RunAsync(new RecordingSearch { Rows = rows }, "gst");

            Assert.Equal(5, paths.Count);
            Assert.DoesNotContain(paths, p => hiddenFiles.Contains(p));
        }
        finally
        {
            try
            {
                foreach (string hidden in hiddenFiles)
                    System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Normal);
                Directory.Delete(root, recursive: true);
            }
            catch { }
        }
    }

    [Fact]
    public async Task ShowHidden_KeepsTheHiddenRowsThatRankedFirst()
    {
        // The same fixture with Global Search's Show hidden switch ON: the
        // twenty exact-name matches are now the answer, so the switch has to
        // reach the shortlist filter (owner requirement 2026-11-22).
        string root = Path.Combine(
            Path.GetTempPath(), "ets-shown-hidden-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var rows = new List<SearchResult>();
        var hiddenFiles = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            string folder = Path.Combine(root, $"h{i:00}");
            Directory.CreateDirectory(folder);
            string hidden = Path.Combine(folder, "gst.txt");
            System.IO.File.WriteAllText(hidden, "h");
            System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Hidden);
            hiddenFiles.Add(hidden);
            rows.Add(File("gst.txt", hidden));
        }
        try
        {
            var search = new RecordingSearch { Rows = rows };
            var source = new EverythingGlobalSearchSource(
                search, pathBandSettle: NoSettle, showHidden: () => true);

            IReadOnlyList<SearchResult> answer = await source.SearchAsync(
                "gst", 20, CancellationToken.None);

            Assert.Equal(3, answer.Count);
            Assert.All(answer, row => Assert.Contains(row.FullPath, hiddenFiles));
        }
        finally
        {
            try
            {
                foreach (string hidden in hiddenFiles)
                    System.IO.File.SetAttributes(hidden, System.IO.FileAttributes.Normal);
                Directory.Delete(root, recursive: true);
            }
            catch { }
        }
    }

    [Fact]
    public async Task AFullRecentList_DoesNotSkipThePathBand()
    {
        // Audit 17/11/2026: every live Recent path joins the pool whether or
        // not it matches, and the "name band already fills the list" check
        // counted them — so with 20+ Recent items a folder-path match never
        // showed. Only the name matches may decide that the path band is waste.
        var usage = new GlobalSearchRecent();
        for (int i = 0; i < 25; i++)
            usage.Record($@"D:\Other\unrelated-{i:00}.txt", false, 1000 + i);
        var search = new RecordingSearch
        {
            Responder = (_, matchPath) => matchPath
                ? [File("notes.txt", @"D:\GST Work\notes.txt")]
                : [File("gst.txt", @"D:\A\gst.txt")],
        };

        IReadOnlyList<string> paths = await RunWithKnownPathsAsync(search, usage, "gst");

        Assert.Contains(search.Calls, c => c.MatchPath);
        Assert.Equal([@"D:\A\gst.txt", @"D:\GST Work\notes.txt"], paths);
    }

    [Fact]
    public async Task AFileTheOwnerOpened_IsACandidate_EvenWhenTheEngineNeverReturnsIt()
    {
        // The engine's alphabetical window is finite: the live engine needed
        // 1,000 name rows before the owner's publish.cmd appeared at all. The
        // paths they already opened from Global Search are merged into the
        // pool, so the thing they use always comes back — and their own opens
        // lead the name band.
        var usage = new GlobalSearchRecent();
        usage.Record(@"C:\Work\Visual Studio\publish.cmd", false, 3000);
        usage.Record(@"C:\gradle\docs\publish", true, 2000);
        var search = new RecordingSearch
        {
            Rows =
            [
                Folder("publish", @"C:\gradle\docs\publish"),
                File("-abstract-publish-to-maven", @"C:\gradle\docs\-abstract-publish-to-maven"),
            ],
        };

        IReadOnlyList<string> paths = await RunWithKnownPathsAsync(search, usage, "publish");

        Assert.Equal(
            [
                @"C:\Work\Visual Studio\publish.cmd",
                @"C:\gradle\docs\publish",
                @"C:\gradle\docs\-abstract-publish-to-maven",
            ],
            paths);
    }

    [Fact]
    public async Task AliasScope_NeverPushesARecentPathFromOutsideTheFolder()
    {
        // @od is a closed scope: every hit must live under D:\OneDrive. The
        // Recent working set is cross-folder, so it must not leak in - and
        // because usage ranks before tier it would otherwise lead the list.
        var usage = new GlobalSearchRecent();
        usage.Record(@"C:\Elsewhere\gst-notes.txt", false, 3000);
        var search = new RecordingSearch
        {
            Rows = [File("gst-notes.txt", @"D:\OneDrive\Reports\gst-notes.txt")],
        };

        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(
                search, Section6Aliases(), usage: usage, exists: (_, _) => true,
                pathBandSettle: NoSettle)
            .SearchAsync("@od gst", 20, CancellationToken.None);

        Assert.Equal(
            [@"D:\OneDrive\Reports\gst-notes.txt"],
            rows.Select(r => r.FullPath));
    }

    [Fact]
    public async Task DirectOnlyAliasScope_NeverPushesARecentPathFromOutsideTheFolder()
    {
        // @od~ is the folder's own children, read from disk - the same
        // closed-scope rule applies to that branch.
        var usage = new GlobalSearchRecent();
        usage.Record(@"C:\Elsewhere\gst-notes.txt", false, 3000);
        var read = new DirectFolderListing.FolderRead(
            [File("gst-notes.txt", @"D:\OneDrive\Reports\gst-notes.txt")], true);
        var search = new RecordingSearch();

        IReadOnlyList<SearchResult> rows = await new EverythingGlobalSearchSource(
                search, Section6Aliases(), usage: usage, exists: (_, _) => true,
                folderRead: (_, _) => read, pathBandSettle: NoSettle)
            .SearchAsync("@od~ gst", 20, CancellationToken.None);

        Assert.Equal(
            [@"D:\OneDrive\Reports\gst-notes.txt"],
            rows.Select(r => r.FullPath));
        Assert.Empty(search.Calls);
    }

    [Fact]
    public async Task ADeadRememberedPath_IsNotPushedIntoTheResults()
    {
        // Same rule the Recent list paints by: a path that is gone is dropped,
        // and a check that cannot answer keeps the row.
        var usage = new GlobalSearchRecent();
        usage.Record(@"C:\Gone\publish.cmd", false, 3000);
        var search = new RecordingSearch
        {
            Rows = [Folder("publish", @"C:\gradle\docs\publish")],
        };

        IReadOnlyList<string> paths = await RunWithKnownPathsAsync(
            search, usage, "publish", (_, _) => false);

        Assert.Equal([@"C:\gradle\docs\publish"], paths);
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

        Assert.Equal(2, search.Calls.Count);
        Assert.Equal("\"gst\" file:", search.Calls[0].Query);
        Assert.False(search.Calls[0].MatchPath);
        Assert.Equal("\"gst\" file:", search.Calls[1].Query);
        Assert.True(search.Calls[1].MatchPath);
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

        Assert.Equal(2, search.Calls.Count);
        Assert.Equal("\"gst\" folder:", search.Calls[0].Query);
        Assert.False(search.Calls[0].MatchPath);
        Assert.Equal("\"gst\" folder:", search.Calls[1].Query);
        Assert.True(search.Calls[1].MatchPath);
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

        IReadOnlyList<string> paths = await RunScopedAsync(search, Section6Aliases(), "@nope gst");

        // An unknown @word is an ordinary search word, so this is a normal
        // whole-disk query: the name band first, then path-only rows.
        Assert.Equal(2, search.Calls.Count);
        Assert.Equal("\"@nope\" \"gst\"", search.Calls[0].Query);
        Assert.False(search.Calls[0].MatchPath);
        Assert.DoesNotContain("parent:", search.Calls[0].Query);
        Assert.DoesNotContain("path:", search.Calls[0].Query);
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
    public async Task AliasWithTheNameOnlyMarker_StillScopes_AndAsksNamesOnly()
    {
        var search = new RecordingSearch();

        await RunScopedAsync(search, Section6Aliases(), "@od ~gst");

        var call = Assert.Single(search.Calls);
        Assert.Equal(SubfolderQueryBuilder.Build(@"D:\OneDrive", "~gst", pathSearch: false), call.Query);
        // The builder owns the recursive scope, so the engine stays name-only.
        Assert.False(call.MatchPath);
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

        // Path matching is the default, and inside a recursive alias scope a
        // folder-name match is a real hit (name matches first).
        Assert.Equal(
            [
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\Personal\gst-todo.md",
                @"D:\OneDrive\GST Folder\summary.docx",
            ],
            paths);
    }

    [Fact]
    public async Task ScopedNameOnlyMarker_DropsThePathOnlyRow()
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

        IReadOnlyList<string> paths = await RunScopedAsync(search, Section6Aliases(), "@od ~gst");

        Assert.Equal(
            [@"D:\OneDrive\GST Notes.txt", @"D:\OneDrive\Personal\gst-todo.md"],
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

        // `@od` is just a word without a store: the same two-band whole-disk
        // query any other text gets.
        Assert.Equal(2, search.Calls.Count);
        Assert.Equal("\"@od\" \"gst\"", search.Calls[0].Query);
        Assert.False(search.Calls[0].MatchPath);
    }

    [Fact]
    public async Task Partial_ReportsTheNameBandBeforeThePathBandAnswers()
    {
        var pathGate = new TaskCompletionSource<IReadOnlyList<SearchResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var search = new GatedSearch
        {
            NameRows = [Folder("publish", @"C:\Tools\publish")],
            PathRows = pathGate.Task,
        };
        var source = new EverythingGlobalSearchSource(search, pathBandSettle: NoSettle);
        var partial = new TaskCompletionSource<IReadOnlyList<string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Task<IReadOnlyList<SearchResult>> finalTask = source.SearchAsync(
            "publish", 20, CancellationToken.None,
            rows => partial.TrySetResult(rows.Select(r => r.FullPath).ToList()));

        IReadOnlyList<string> early = await partial.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal([@"C:\Tools\publish"], early);
        Assert.False(finalTask.IsCompleted);
        Assert.Equal(1, search.PathCalls);

        pathGate.SetResult([Folder("publish", @"C:\Tools\publish\old")]);
        IReadOnlyList<SearchResult> final = await finalTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, final.Count);
        Assert.Contains(final, row => row.FullPath == @"C:\Tools\publish\old");
    }

    [Fact]
    public async Task Partial_IsNameMatchesOnly_EvenWhenARememberedPathOnlyRowMatchesTheFolderPath()
    {
        // Owner rule 2026-11-15 keeps every opened path in the pool. The
        // phased-loading sheet makes Stage 1 the NAME matches only: a
        // remembered row whose own name lacks a word is a folder-path row and
        // must not paint above the divider (audit 2026-11-17).
        var pathGate = new TaskCompletionSource<IReadOnlyList<SearchResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var search = new GatedSearch
        {
            NameRows = [Folder("publish", @"C:\Tools\publish")],
            PathRows = pathGate.Task,
        };
        var usage = new GlobalSearchRecent();
        usage.Record(@"D:\Work\publish\notes.txt", false, 3000);
        var source = new EverythingGlobalSearchSource(
            search, aliases: null, usage: usage, exists: (_, _) => true,
            pathBandSettle: NoSettle);
        var partial = new TaskCompletionSource<IReadOnlyList<string>>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Task<IReadOnlyList<SearchResult>> finalTask = source.SearchAsync(
            "publish", 20, CancellationToken.None,
            rows => partial.TrySetResult(rows.Select(r => r.FullPath).ToList()));

        IReadOnlyList<string> early = await partial.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal([@"C:\Tools\publish"], early);
        Assert.False(finalTask.IsCompleted);

        pathGate.SetResult([File("notes.txt", @"D:\Work\publish\notes.txt")]);
        IReadOnlyList<SearchResult> final = await finalTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Contains(final, row => row.FullPath == @"D:\Work\publish\notes.txt");
    }

    [Fact]
    public async Task RememberedNameMatches_FillStageOne_SoThePathBandIsNotSent()
    {
        // The Stage-2 skip is about the rows the owner can SEE, including a
        // remembered name match the engine's window missed. Twenty of them
        // fill a twenty-row list, so the expensive path scan is pure waste
        // (sheet rule 5).
        var usage = new GlobalSearchRecent();
        for (int i = 0; i < 20; i++)
            usage.Record($@"D:\Other\publish-{i:00}", true, 1000 + i);
        var search = new RecordingSearch
        {
            Responder = (_, matchPath) => matchPath
                ? [Folder("publish", @"D:\Other\publish-tail")]
                : Array.Empty<SearchResult>(),
        };
        var source = new EverythingGlobalSearchSource(
            search, aliases: null, usage: usage, exists: (_, _) => true,
            pathBandSettle: NoSettle);

        IReadOnlyList<SearchResult> rows = await source.SearchAsync(
            "publish", 20, CancellationToken.None);

        Assert.Equal(20, rows.Count);
        Assert.DoesNotContain(search.Calls, call => call.MatchPath);
    }

    [Fact]
    public async Task PathBandFailure_KeepsTheNameRows()
    {
        // The name band already answers the query; a failed path tail must not
        // wipe the rows the owner can already use.
        var search = new GatedSearch
        {
            NameRows = [Folder("publish", @"C:\Tools\publish")],
            PathRows = Task.FromException<IReadOnlyList<SearchResult>>(
                new EverythingQueryException(8)),
        };
        var source = new EverythingGlobalSearchSource(search, pathBandSettle: NoSettle);

        IReadOnlyList<SearchResult> final = await source.SearchAsync(
            "publish", 20, CancellationToken.None);

        SearchResult row = Assert.Single(final);
        Assert.Equal(@"C:\Tools\publish", row.FullPath);
    }

    [Fact]
    public async Task PathBandFailure_Propagates_WhenTheNameBandIsEmpty()
    {
        // Nothing to keep: the caller must see the engine failure, so it can
        // paint the "needs Everything" sentence instead of a false no-match.
        var search = new GatedSearch
        {
            NameRows = Array.Empty<SearchResult>(),
            PathRows = Task.FromException<IReadOnlyList<SearchResult>>(
                new EverythingQueryException(8)),
        };
        var source = new EverythingGlobalSearchSource(search, pathBandSettle: NoSettle);

        await Assert.ThrowsAsync<EverythingQueryException>(() =>
            source.SearchAsync("publish", 20, CancellationToken.None));
    }

    [Fact]
    public async Task PartialCallbackFailure_DoesNotBreakTheFinalAnswer()
    {
        var search = new GatedSearch
        {
            NameRows = [Folder("publish", @"C:\Tools\publish")],
        };
        var source = new EverythingGlobalSearchSource(search, pathBandSettle: NoSettle);

        IReadOnlyList<SearchResult> final = await source.SearchAsync(
            "publish", 20, CancellationToken.None,
            _ => throw new InvalidOperationException("caller callback failed"));

        SearchResult row = Assert.Single(final);
        Assert.Equal(@"C:\Tools\publish", row.FullPath);
    }

    // ---- 2026-11-16: no parent: scan for `@od~`, no scan mid-burst, one stat per path ----

    [Fact]
    public async Task DirectAlias_IsAnsweredFromTheFolder_WithoutAskingTheEngine()
    {
        // `@od~ gst` is that folder's own children: the folder read IS the
        // answer, so the 250-500 ms parent: scan must never be sent.
        var search = new RecordingSearch
        {
            Rows = [Folder("elsewhere", @"D:\Elsewhere\gst-elsewhere")],
        };
        var read = new DirectFolderListing.FolderRead(
            [Folder("gst returns", @"D:\OneDrive\gst returns")], Complete: true);
        var source = new EverythingGlobalSearchSource(
            search, Section6Aliases(),
            folderRead: (_, _) => read,
            pathBandSettle: NoSettle);

        IReadOnlyList<SearchResult> rows = await source.SearchAsync(
            "@od~ gst", 20, CancellationToken.None);

        SearchResult row = Assert.Single(rows);
        Assert.Equal(@"D:\OneDrive\gst returns", row.FullPath);
        Assert.Empty(search.Calls);
    }

    [Fact]
    public async Task DirectAlias_FallsBackToTheEngine_WhenTheFolderReadIsNotTheWholeAnswer()
    {
        // An unreadable folder (Complete = false) must keep the engine as the
        // fail-soft second source, exactly as before the folder answer existed.
        var search = new RecordingSearch
        {
            Rows = [Folder("gst", @"D:\OneDrive\gst")],
        };
        var source = new EverythingGlobalSearchSource(
            search, Section6Aliases(),
            folderRead: (_, _) => new DirectFolderListing.FolderRead(
                Array.Empty<SearchResult>(), Complete: false),
            pathBandSettle: NoSettle);

        IReadOnlyList<SearchResult> rows = await source.SearchAsync(
            "@od~ gst", 20, CancellationToken.None);

        Assert.Single(rows);
        (string Query, int _, bool _) = Assert.Single(search.Calls);
        Assert.Equal(@"parent:""D:\OneDrive\"" gst", Query);
    }

    [Fact]
    public async Task DirectAlias_WildcardWord_StillAsksTheEngine()
    {
        // Everything owns glob; the folder read adds nothing for `gst*`.
        var search = new RecordingSearch
        {
            Rows = [Folder("gst", @"D:\OneDrive\gst")],
        };
        var source = new EverythingGlobalSearchSource(
            search, Section6Aliases(),
            folderRead: (_, _) => new DirectFolderListing.FolderRead(
                [Folder("gst", @"D:\OneDrive\gst")], Complete: true),
            pathBandSettle: NoSettle);

        await source.SearchAsync("@od~ gst*", 20, CancellationToken.None);

        Assert.Single(search.Calls);
    }

    [Fact]
    public async Task PathBand_IsNotSent_WhenTheKeystrokeArrivesDuringTheSettle()
    {
        // The scan cannot be aborted once Everything has it, so a keystroke
        // inside the settle window must cancel it BEFORE it is sent.
        var search = new GatedSearch
        {
            NameRows = [Folder("publish", @"C:\Tools\publish")],
        };
        using var cts = new CancellationTokenSource();
        var source = new EverythingGlobalSearchSource(
            search,
            pathBandSettle: async token =>
            {
                await cts.CancelAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
            });

        // A cancelled request is thrown, never painted: the controller's
        // OperationCanceledException path owns it.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            source.SearchAsync("publish", 20, cts.Token));

        Assert.Equal(1, search.NameCalls);
        Assert.Equal(0, search.PathCalls);
    }

    [Fact]
    public async Task KnownPaths_AskTheDiskOncePerPathPerBurst()
    {
        var usage = new GlobalSearchRecent();
        usage.Record(@"D:\Work\gst", true, 3000);
        usage.Record(@"D:\Work\gst-2025", true, 2000);
        int asked = 0;
        var search = new RecordingSearch();
        var source = new EverythingGlobalSearchSource(
            search, aliases: null, usage: usage,
            exists: (_, _) => { asked++; return true; },
            pathBandSettle: NoSettle);

        await source.SearchAsync("gst", 20, CancellationToken.None);
        await source.SearchAsync("gst", 20, CancellationToken.None);
        await source.SearchAsync("gst", 20, CancellationToken.None);

        // Two remembered paths, one answer each: the memo serves the rest.
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task KnownPaths_DeadAnswer_IsRemembered_ForTheBurstOnly()
    {
        var usage = new GlobalSearchRecent();
        usage.Record(@"D:\Work\gst", true, 3000);
        int asked = 0;
        var search = new RecordingSearch
        {
            // The engine never returns it — so a row could only come from the
            // Recent store, which is exactly what the dead answer must stop.
            Responder = (_, _) => [],
        };
        var source = new EverythingGlobalSearchSource(
            search, aliases: null, usage: usage,
            exists: (_, _) => { asked++; return false; },
            pathBandSettle: NoSettle);

        IReadOnlyList<SearchResult> rows = await source.SearchAsync(
            "gst", 20, CancellationToken.None);

        // The dead path is dropped, and the memo stops a second stat.
        Assert.DoesNotContain(rows, r => r.FullPath == @"D:\Work\gst");
        Assert.Equal(1, asked);
    }
}
