using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// OR-mode fan-out contract: several words dispatch one single-word SDK
/// call each (no OR-query syntax is ever emitted), merged distinct by path
/// and ranked globally — under the SAME stale/render guards as the
/// single-call path. AND multi-word stays on one call with the full text.
/// Shared fakes (see TestFakes) cover instant search + inline dispatch;
/// scenario fakes stay local and minimal; timing-sensitive scenarios use
/// manually completed tasks so no test depends on thread scheduling.
/// </summary>
public sealed class OrFanOutTests
{
    private static SearchResult File(string name) =>
        new(name, @"C:\Top\" + name, IsFolder: false);

    private sealed class MapSearch : ISearchService
    {
        private readonly Dictionary<string, IReadOnlyList<SearchResult>> _byWord;
        public readonly List<string> SeenTexts = new();

        public MapSearch(Dictionary<string, IReadOnlyList<SearchResult>> byWord) =>
            _byWord = byWord;

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            SeenTexts.Add(text);
            return Task.FromResult(_byWord.TryGetValue(text, out var results)
                ? results
                : Array.Empty<SearchResult>());
        }
    }

    private sealed class GateSearch : ISearchService
    {
        private readonly Queue<TaskCompletionSource<IReadOnlyList<SearchResult>>> _gates = new();
        public readonly List<string> SeenTexts = new();

        public void Enqueue(TaskCompletionSource<IReadOnlyList<SearchResult>> gate)
        {
            lock (_gates) { _gates.Enqueue(gate); }
        }

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            SeenTexts.Add(text);
            lock (_gates) { return _gates.Dequeue().Task; }
        }
    }

    private sealed class RecordingPopup : ISearchPopup
    {
        public readonly List<(int Count, string Query, string[] Names)> Renders = new();
        private IReadOnlyList<SearchResult> _current = Array.Empty<SearchResult>();

        public bool IsVisible { get; private set; }
        public SearchResult? SelectedResult => _current.Count > 0 ? _current[0] : null;

        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) => IsVisible = true;
        public void SetQuery(string query) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
        {
            _current = results;
            Renders.Add((results.Count, query, results.Select(r => r.Name).ToArray()));
        }
        public string? Error { get; private set; }
        public void SetError(string message) => Error = message;
        public void Hide() => IsVisible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public bool ContainsScreenPoint(int x, int y) => false;
        public void SetQuerySelection(bool selected) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
    }

    private static async Task TypeWordAsync(SearchOrchestrator sessions, string text)
    {
        foreach (char ch in text)
            await sessions.AppendQueryAsync(ch);
    }

    [Fact]
    public async Task OrMode_FansOutPerWord_AndRendersMergedRank()
    {
        var shared = File("annual report.pdf");
        var search = new MapSearch(new Dictionary<string, IReadOnlyList<SearchResult>>
        {
            ["annual"] = new[] { File("annual summary.pdf"), shared },
            ["report"] = new[] { File("expense report.pdf"), shared },
        });
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(
            search, popup, new InlineInvoker(), settings: new SearchSettings { MatchMode = SearchMatchMode.Or });

        await sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'a');
        await TypeWordAsync(sessions, "nnual report");

        // Each word reached the engine as its own single-word call.
        Assert.Contains("annual", search.SeenTexts);
        Assert.Contains("report", search.SeenTexts);
        // Merged distinct (shared file once), ranked phrase-first.
        var last = popup.Renders[^1];
        Assert.Equal(
            ["annual report.pdf", "annual summary.pdf", "expense report.pdf"],
            last.Names);
    }

    [Fact]
    public async Task OrMode_SupersededFanOutNeverRenders()
    {
        var gate = new GateSearch();
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(
            gate, popup, new InlineInvoker(), settings: new SearchSettings { MatchMode = SearchMatchMode.Or });

        // "a" (1 call) then "a " (1 call) then "a b" (fan-out: 2 calls).
        var t1 = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        var t2 = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        var t3 = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        var t4 = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        gate.Enqueue(t1);
        gate.Enqueue(t2);
        gate.Enqueue(t3);
        gate.Enqueue(t4);
        var d1 = sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'a');
        var d2 = sessions.AppendQueryAsync(' ');
        var d3 = sessions.AppendQueryAsync('b');
        // Newer request before the old fan-out completes: 2 more calls.
        var t5 = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        var t6 = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        gate.Enqueue(t5);
        gate.Enqueue(t6);
        var d4 = sessions.AppendQueryAsync('c');

        // The ENTIRE old world completes late (including the old fan-out):
        // nothing from it may render.
        t1.SetResult([File("stale-a.txt")]);
        t2.SetResult([File("stale-a-space.txt")]);
        t3.SetResult([File("stale-b1.txt")]);
        t4.SetResult([File("stale-b2.txt")]);
        await Task.WhenAll(d1, d2, d3);
        Assert.Empty(popup.Renders);

        // The current fan-out renders merged (words are "a" and "bc"):
        // "abc.txt" holds both in order, "alpha.txt" only the first.
        t5.SetResult([File("alpha.txt")]);
        t6.SetResult([File("abc.txt"), File("alpha.txt")]);
        await d4;
        var last = Assert.Single(popup.Renders);
        Assert.Equal(["abc.txt", "alpha.txt"], last.Names);
    }

    [Fact]
    public async Task AndMode_MultiWord_StaysSingleCall()
    {
        var search = new MapSearch(new Dictionary<string, IReadOnlyList<SearchResult>>());
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(search, popup, new InlineInvoker());

        await sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'a');
        await TypeWordAsync(sessions, "nnual report");

        // Default AND: every dispatch carries the FULL progressive query as
        // ONE call — the second word is never searched standalone.
        Assert.Equal("annual report", search.SeenTexts[^1]);
        // xUnit's signature is StartsWith(expectedStart, actual): this asserts
        // every dispatch IS a prefix of the full query (progressive typing),
        // never a standalone second word.
        Assert.All(search.SeenTexts, t => Assert.StartsWith(t, "annual report"));
        Assert.DoesNotContain("report", search.SeenTexts);
    }

    [Fact]
    public async Task OrMode_KindWord_StaysOnEachWord_AndDropsTheOtherKind()
    {
        string annual = SearchKindWords.Scope(SearchKind.Files, "annual");
        string report = SearchKindWords.Scope(SearchKind.Files, "report");
        var search = new MapSearch(new Dictionary<string, IReadOnlyList<SearchResult>>
        {
            [annual] = new[]
            {
                File("annual.pdf"),
                new SearchResult("annual-notes", @"C:\Top\annual-notes", true),
            },
            [report] = new[] { File("report.pdf") },
        });
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MatchMode = SearchMatchMode.Or });

        await sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'f');
        await TypeWordAsync(sessions, "ile: annual report");

        Assert.Contains(annual, search.SeenTexts);
        Assert.Contains(report, search.SeenTexts);
        var last = popup.Renders[^1];
        Assert.Contains("annual.pdf", last.Names);
        Assert.Contains("report.pdf", last.Names);
        Assert.DoesNotContain("annual-notes", last.Names);
        Assert.Null(popup.Error);
    }

    [Fact]
    public async Task BothKindWords_ListNothing_AndDoNotSearch()
    {
        string conflict = SearchKindWords.Folder + " " + SearchKindWords.File;
        var search = new MapSearch(new Dictionary<string, IReadOnlyList<SearchResult>>
        {
            [conflict] = new[] { File("should-not-show.pdf") },
        });
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(search, popup, new InlineInvoker());

        await sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'f');
        await TypeWordAsync(sessions, "older: file:");

        Assert.DoesNotContain(conflict, search.SeenTexts);
        Assert.Empty(popup.Renders[^1].Names);
        Assert.Null(popup.Error);
    }

    [Fact]
    public async Task OrMode_WildcardWord_RanksByEngineListNotVacuousMatch()
    {
        var both = File("Invoice 2026.pdf");
        var search = new MapSearch(new Dictionary<string, IReadOnlyList<SearchResult>>
        {
            ["Inv*"] = new[] { File("Invoice.pdf"), both },
            ["2026"] = new[] { File("report-2026.pdf"), both },
        });
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MatchMode = SearchMatchMode.Or });

        await sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'I');
        await TypeWordAsync(sessions, "nv* 2026");

        Assert.Contains("Inv*", search.SeenTexts);
        Assert.Contains("2026", search.SeenTexts);
        var last = popup.Renders[^1];
        Assert.Equal(
            ["Invoice 2026.pdf", "Invoice.pdf", "report-2026.pdf"],
            last.Names);
    }

    [Fact]
    public async Task RefreshAsync_RedispatchesLiveQuery_IdleIsSilent()
    {
        var search = new MapSearch(new Dictionary<string, IReadOnlyList<SearchResult>>());
        var popup = new RecordingPopup();
        var sessions = new SearchOrchestrator(search, popup, new InlineInvoker());

        await sessions.RefreshAsync();
        Assert.Empty(search.SeenTexts);

        await sessions.StartSessionAsync(new IntPtr(1), @"C:\Top\", 'a');
        await sessions.AppendQueryAsync('b');
        int calls = search.SeenTexts.Count;
        await sessions.RefreshAsync();
        Assert.Equal(calls + 1, search.SeenTexts.Count);
        Assert.Equal("ab", search.SeenTexts[^1]);
    }
}
