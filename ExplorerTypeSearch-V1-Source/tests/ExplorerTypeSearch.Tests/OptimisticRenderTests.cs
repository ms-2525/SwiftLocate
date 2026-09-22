using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Optimistic instant-render contract (perf: keystroke→result-text latency).
/// When a keystroke strictly EXTENDS the last authoritative query in the same
/// folder, the orchestrator re-shapes the last rendered rows with the same
/// ground-truth predicate SYNCHRONOUSLY — text moves with the keypress while
/// the engine fetch (~100ms) is still in flight, then the authoritative
/// result replaces it under the usual guards. Deletions, replacements, empty
/// optimistic sets, and folder changes keep the old rows (never a false
/// empty card). The Explorer selection mirror posts AFTER the paint (post,
/// below render priority), so Shell COM can never hold pixels hostage.
/// Determinism: a gated fake search holds the engine fetch open while the
/// test asserts the synchronous paint — no timing assumptions.
/// </summary>
[Collection("LoggerSerial")]
public sealed class OptimisticRenderTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0x0C77);
    private const string Folder = @"C:\Optimistic";

    private sealed class GatedSearch : ISearchService
    {
        private readonly object _gate = new();
        private readonly List<TaskCompletionSource<IReadOnlyList<SearchResult>>> _gates = new();

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            var gate = new TaskCompletionSource<IReadOnlyList<SearchResult>>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate) { _gates.Add(gate); }
            return gate.Task;
        }

        public int Count { get { lock (_gate) { return _gates.Count; } } }

        public void Complete(int index, IReadOnlyList<SearchResult> results) =>
            _gates[index].TrySetResult(results);

        /// <summary>Completes every still-open gate (OR fan-out opens one
        /// gate per word — awaiting a request needs ALL of them released;
        /// already-completed gates are a no-op).</summary>
        public void CompleteAll(IReadOnlyList<SearchResult> results)
        {
            List<TaskCompletionSource<IReadOnlyList<SearchResult>>> snapshot;
            lock (_gate) { snapshot = new List<TaskCompletionSource<IReadOnlyList<SearchResult>>>(_gates); }
            foreach (var gate in snapshot)
                gate.TrySetResult(results);
        }
    }

    private sealed class RecordingPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public IReadOnlyList<SearchResult> CurrentResults = Array.Empty<SearchResult>();
        public string LastQuery = string.Empty;
        public readonly List<string> PaintedQueries = new();
        public int SelectedIndex = -1;

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0)
        {
            Visible = true;
            CurrentResults = Array.Empty<SearchResult>();
            SelectedIndex = -1;
        }
        public void SetQuery(string query) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
        {
            CurrentResults = results;
            LastQuery = query;
            PaintedQueries.Add(query);
            SelectedIndex = results.Count > 0 ? 0 : -1;
        }
        public void SetError(string message) { }
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult =>
            SelectedIndex >= 0 && SelectedIndex < CurrentResults.Count
                ? CurrentResults[SelectedIndex]
                : null;
        public bool ContainsScreenPoint(int x, int y) => false;
        public void SetQuerySelection(bool selected) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
    }

    private sealed class RecordingSync : ISelectionSync
    {
        public int Calls;
        public bool TrySelect(IntPtr hwnd, string fullPath)
        {
            Calls++;
            return true;
        }
    }

    /// <summary>
    /// Distinguishes the render hop from the post-paint post: records the
    /// exact callback order so the test proves the mirror runs after the
    /// render callback COMPLETED (paint first), not inside it.
    /// </summary>
    private sealed class OrderingInvoker : IUiInvoker
    {
        public readonly List<string> Order = new();
        public Task<bool> InvokeAsync(Func<bool> render)
        {
            Order.Add("render-start");
            bool rendered = render();
            Order.Add("render-end");
            return Task.FromResult(rendered);
        }
        public void Post(Action work)
        {
            Order.Add("post");
            work();
        }
    }

    public void Dispose() => TestTeardown.DrainLogger();

    private static IReadOnlyList<SearchResult> Rows(params (string Name, string Path)[] rows)
    {
        var list = new List<SearchResult>(rows.Length);
        foreach (var (name, path) in rows)
            list.Add(new SearchResult(name, path, false));
        return list;
    }

    private static List<string> Names(IReadOnlyList<SearchResult> rows)
    {
        var names = new List<string>(rows.Count);
        foreach (var r in rows)
            names.Add(r.Name);
        return names;
    }

    [Fact]
    public async Task ExtendingQuery_PaintsNarrowedRowsBeforeEngineCompletes()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        Assert.Equal(1, search.Count);
        search.Complete(0, Rows(("apple.txt", Folder + "\\apple.txt"), ("avocado.txt", Folder + "\\avocado.txt"), ("banana.txt", Folder + "\\banana.txt")));
        await first;
        Assert.Equal(3, popup.CurrentResults.Count);

        // Engine fetch for "ap" is still gated open: the narrowed rows must
        // ALREADY be painted, synchronously with the keystroke.
        Task second = orch.AppendQueryAsync('p');
        Assert.Equal(2, search.Count);
        Assert.Equal("ap", popup.LastQuery);
        Assert.Equal(new[] { "apple.txt" }, Names(popup.CurrentResults));

        // Authoritative completion replaces the optimistic paint.
        search.Complete(1, Rows(("apple.txt", Folder + "\\apple.txt"), ("grapple.txt", Folder + "\\grapple.txt")));
        await second;
        Assert.Equal(new[] { "apple.txt", "grapple.txt" }, Names(popup.CurrentResults));
    }

    [Fact]
    public async Task ExtendingIntoWildcard_DoesNotLocallyDropContainsHits_EngineIsTheFilter()
    {
        // inv → invoice + my-invoice (contains). Typing * must NOT invent a
        // local glob that drops my-invoice; Everything's reply is the filter.
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t0 = orch.StartSessionAsync(Hwnd, Folder, 'i');
        search.Complete(0, Rows(
            ("invoice.pdf", Folder + "\\invoice.pdf"),
            ("my-invoice.txt", Folder + "\\my-invoice.txt")));
        await t0;
        Task t1 = orch.AppendQueryAsync('n');
        search.Complete(1, Rows(
            ("invoice.pdf", Folder + "\\invoice.pdf"),
            ("my-invoice.txt", Folder + "\\my-invoice.txt")));
        await t1;
        Task t2 = orch.AppendQueryAsync('v');
        search.Complete(2, Rows(
            ("invoice.pdf", Folder + "\\invoice.pdf"),
            ("my-invoice.txt", Folder + "\\my-invoice.txt")));
        await t2;
        Assert.Equal("inv", popup.LastQuery);
        Assert.Equal(2, popup.CurrentResults.Count);

        Task t3 = orch.AppendQueryAsync('*');
        // No optimistic SetResults: the contains rows stay until Everything
        // answers (LastQuery on this fake is only updated in SetResults).
        Assert.Equal("inv", popup.LastQuery);
        Assert.Equal(2, popup.CurrentResults.Count);

        search.Complete(3, Rows(("invoice.pdf", Folder + "\\invoice.pdf")));
        await t3;
        Assert.Equal("inv*", popup.LastQuery);
        Assert.Equal(new[] { "invoice.pdf" }, Names(popup.CurrentResults));
    }

    [Fact]
    public async Task ExtendingQuery_WithNoMatch_KeepsOldRows_NoFalseEmptyCard()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        search.Complete(0, Rows(("apple.txt", Folder + "\\apple.txt")));
        await first;
        int paints = popup.PaintedQueries.Count;

        // "az" matches nothing in the base: no optimistic paint (the old row
        // stays, no "No match" flash) until the engine answers.
        Task second = orch.AppendQueryAsync('z');
        Assert.Equal(paints, popup.PaintedQueries.Count);
        Assert.Single(popup.CurrentResults);

        search.Complete(1, Array.Empty<SearchResult>());
        await second;
        Assert.Empty(popup.CurrentResults);
    }

    [Fact]
    public async Task Deletion_KeepsOldRowsUntilAuthoritative()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        search.Complete(0, Rows(("apple.txt", Folder + "\\apple.txt"), ("apricot.txt", Folder + "\\apricot.txt")));
        await first;
        Task second = orch.AppendQueryAsync('p');
        search.Complete(1, Rows(("apple.txt", Folder + "\\apple.txt")));
        await second;
        Assert.Single(popup.CurrentResults);

        // Backspace shortens ("ap" -> "a"): no optimistic paint — the "ap"
        // row stays visible until the engine re-widens.
        Task third = orch.BackspaceAsync();
        Assert.Equal("ap", popup.LastQuery);
        Assert.Single(popup.CurrentResults);

        search.Complete(2, Rows(("apple.txt", Folder + "\\apple.txt"), ("avocado.txt", Folder + "\\avocado.txt")));
        await third;
        Assert.Equal(2, popup.CurrentResults.Count);
    }

    [Fact]
    public async Task OrMode_ExtendingQuery_KeepsAllStillMatchingRows()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MatchMode = SearchMatchMode.Or });

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        search.Complete(0, Rows(("alpha.txt", Folder + "\\alpha.txt"), ("beta.txt", Folder + "\\beta.txt")));
        await first;

        // OR extension ("a " then "a b"): every previous row still matches,
        // so the full base repaints instantly — re-tiered ("beta" holds both
        // letters, "alpha" only the first).
        Task second = orch.AppendQueryAsync(' ');
        Task third = orch.AppendQueryAsync('b');
        Assert.Equal(new[] { "beta.txt", "alpha.txt" }, Names(popup.CurrentResults));

        search.Complete(1, Rows(("alpha.txt", Folder + "\\alpha.txt")));
        await second;
        // Fan-out ("a b" = one gate per word): release ALL open gates —
        // completing only one leaves the request task open forever and the
        // await below hangs the suite (caught by the 30s blame-hang failsafe).
        search.CompleteAll(Rows(("alpha.txt", Folder + "\\alpha.txt"), ("beta.txt", Folder + "\\beta.txt")));
        await third;
        // Authoritative fan-out result is ranked like the optimistic paint:
        // "beta" holds both letters, "alpha" only the first.
        Assert.Equal(new[] { "beta.txt", "alpha.txt" }, Names(popup.CurrentResults));
    }

    /// <summary>
    /// Non-extension guard: when the new query is longer than the last
    /// authoritative query but does NOT extend it (user backspaced then typed
    /// a different letter), no optimistic paint may happen — the old rows
    /// stay until the engine answers. Editing keys must never paint guesses.
    /// </summary>
    [Fact]
    public async Task NonExtendingEdit_SkipsOptimisticPaint_KeepsOldRows()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        search.Complete(0, Rows(("apple.txt", Folder + "\\apple.txt"), ("apricot.txt", Folder + "\\apricot.txt")));
        await first;
        Task base2 = orch.AppendQueryAsync('b');
        search.Complete(1, Rows(("abacus.txt", Folder + "\\abacus.txt")));
        await base2;
        Assert.Equal("ab", popup.LastQuery);

        // Backspace ("ab" -> "a"), then a DIFFERENT letter ("ax") and one
        // more ("axy"): "axy" is longer than the "ab" base but extends
        // nothing — the "ab" rows must stay, synchronously.
        Task tBack = orch.BackspaceAsync();
        Task tX = orch.AppendQueryAsync('x');
        Task tY = orch.AppendQueryAsync('y');
        Assert.Equal(5, search.Count);
        Assert.Equal("ab", popup.LastQuery);
        Assert.Equal(new[] { "abacus.txt" }, Names(popup.CurrentResults));

        // Late completions converge on the latest query only.
        search.Complete(2, Rows(("apple.txt", Folder + "\\apple.txt")));
        await tBack;
        search.Complete(3, Array.Empty<SearchResult>());
        await tX;
        search.Complete(4, Rows(("axolotl.txt", Folder + "\\axolotl.txt")));
        await tY;
        Assert.Equal(new[] { "axolotl.txt" }, Names(popup.CurrentResults));
    }

    [Fact]
    public async Task Render_MirrorRunsAfterRenderCallbackCompletes()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        var ui = new OrderingInvoker();
        using var orch = new SearchOrchestrator(search, popup, ui, sync);

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        search.Complete(0, Rows(("apple.txt", Folder + "\\apple.txt")));
        await first;

        // Paint first (render callback fully returned), mirror after.
        Assert.Equal(new[] { "render-start", "render-end", "post" }, ui.Order);
        Assert.Equal(1, sync.Calls);
        Assert.Equal(Folder + "\\apple.txt", popup.SelectedResult?.FullPath);
    }
}
