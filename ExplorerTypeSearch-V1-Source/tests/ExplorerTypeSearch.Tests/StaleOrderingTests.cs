using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

// One serial lane for every test that touches process-shared statics:
// AppLogger's sink/level, the single WPF Application + its resource
// dictionary, and the WPF windows built from it. ResourceDictionary is not
// thread-safe, so two collections looking up tokens at the same time corrupt
// it ("Operations that change non-concurrent collections must have exclusive
// access"), after which every later WPF test fails with XamlParseException.
// DisableParallelization keeps this lane from overlapping any other
// collection; classes that use WPF or assert log output must join it.
[CollectionDefinition("LoggerSerial", DisableParallelization = true)]
public sealed class LoggerSerialCollection;

/// <summary>
/// Stale-ordering contract: an older query/request/folder context can NEVER
/// replace the currently active one, regardless of completion order.
///
/// Determinism strategy (no timing assumptions, no production sleeps): the
/// production <see cref="SearchOrchestrator"/> is driven with a gated fake
/// search service whose completions the test releases in adversarial order
/// (B completes first, A completes later). The orchestrator code under test
/// is the EXACT code production runs — same guards, same tracker, same logs.
/// What the real Everything engine cannot deterministically prove (forcing a
/// live race on demand) is stated in the report; the race contract itself is
/// proven here at the production boundary.
/// </summary>
[Collection("LoggerSerial")]
public sealed class StaleOrderingTests : IDisposable
{
    private static readonly IntPtr HwndA = new(0xA001);
    private static readonly IntPtr HwndB = new(0xB002);
    private const string FolderA = @"C:\StaleOrdering-A";
    private const string FolderB = @"C:\StaleOrdering-B";

    // ---- fakes (test-only; production wires Everything + WPF + dispatcher) ----

    private sealed class GatedFakeSearch : ISearchService
    {
        public sealed class Pending
        {
            public string Folder = string.Empty;
            public string Text = string.Empty;
            public CancellationToken Token;
            public readonly TaskCompletionSource<IReadOnlyList<SearchResult>> Gate =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private readonly object _gate = new();
        private readonly List<Pending> _pendings = new();

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            var p = new Pending { Folder = folder, Text = text, Token = cancellationToken };
            lock (_gate) { _pendings.Add(p); }
            return p.Gate.Task;
        }

        public int Count { get { lock (_gate) { return _pendings.Count; } } }

        public Pending At(int index) { lock (_gate) { return _pendings[index]; } }

        /// <summary>Mimics the real service aborting on a cancelled gate wait.</summary>
        public void CompleteWithCancel(int index) => At(index).Gate.TrySetCanceled();

        /// <summary>
        /// Fails the gated fetch — mimics a late Everything IPC/query error
        /// on a superseded request. The orchestrator's error path must apply
        /// the same currency guard as the success path.
        /// </summary>
        public void CompleteWithError(int index, Exception error) =>
            At(index).Gate.TrySetException(error);

        /// <summary>
        /// Delivers results even if the token was cancelled — mimics the real
        /// in-flight native query completing after cancellation. The
        /// orchestrator's post-await token check must still reject it.
        /// </summary>
        public void CompleteWithResults(int index, IReadOnlyList<SearchResult> results) =>
            At(index).Gate.TrySetResult(results);
    }

    private sealed class RecordingPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public string CurrentQuery = string.Empty;
        public IReadOnlyList<SearchResult> CurrentResults = Array.Empty<SearchResult>();
        public readonly List<IReadOnlyList<SearchResult>> DeliveredLists = new();
        public string LastQuery = string.Empty;
        public readonly List<string> Errors = new();
        public bool ActivatePressed;

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0)
        {
            Visible = true;
            CurrentQuery = string.Empty;
            CurrentResults = Array.Empty<SearchResult>();
            SelectedIndex = -1;
        }
        public void SetQuery(string query) => CurrentQuery = query;
        public bool EmptyQueryShown;
        public void ShowEmptyQuery() => EmptyQueryShown = true;
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public bool QuerySelectionShown;
        public void SetQuerySelection(bool selected) => QuerySelectionShown = selected;
        public void SetSearching(bool searching) { }
        public bool LastTruncated;
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
        {
            CurrentResults = results;
            DeliveredLists.Add(results);
            LastQuery = query;
            LastTruncated = truncated;
            // Mirrors the real popup: first row highlighted when non-empty.
            SelectedIndex = results.Count > 0 ? 0 : -1;
        }
        public void SetError(string message) => Errors.Add(message);
        public void Hide() => Visible = false;
        public int MoveCalls;
        public int LastMoveDelta;
        public int SelectedIndex = -1;
        public void MoveSelection(int delta)
        {
            MoveCalls++;
            LastMoveDelta = delta;
            // Mirrors the real popup's wrap-around over the current list.
            if (CurrentResults.Count == 0) return;
            int index = SelectedIndex + delta;
            if (index < 0) index = CurrentResults.Count - 1;
            if (index >= CurrentResults.Count) index = 0;
            SelectedIndex = index;
        }
        public int EdgeCalls;
        public void SelectFirst()
        {
            EdgeCalls++;
            // Mirrors the real popup: first row, silent on empty.
            if (CurrentResults.Count == 0) return;
            SelectedIndex = 0;
        }
        public void SelectLast()
        {
            EdgeCalls++;
            // Mirrors the real popup: last row, silent on empty.
            if (CurrentResults.Count == 0) return;
            SelectedIndex = CurrentResults.Count - 1;
        }
        public SearchResult? SelectedResult =>
            SelectedIndex >= 0 && SelectedIndex < CurrentResults.Count
                ? CurrentResults[SelectedIndex]
                : null;
        // Outside-click dismissal is not exercised by the stale-ordering
        // contract; report outside (fail-safe default) if ever asked.
        public bool ContainsScreenPoint(int x, int y) => false;
        public void ActivateSelected() => ActivatePressed = true;
    }

    /// <summary>
    /// Holds render callbacks until the test releases them, so session state
    /// can be advanced BETWEEN search completion and render — the only
    /// deterministic way to reach the render-guard stale path. Tests using
    /// this invoker must release every captured callback.
    /// </summary>
    private sealed class CapturingInvoker : IUiInvoker
    {
        private readonly object _gate = new();
        private readonly Queue<(Func<bool> Render, TaskCompletionSource<bool> Done)> _queue = new();

        public Task<bool> InvokeAsync(Func<bool> render)
        {
            var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate) { _queue.Enqueue((render, done)); }
            return done.Task;
        }

        public int PendingCount { get { lock (_gate) { return _queue.Count; } } }

        /// <summary>Post-paint posts run inline (the stale-ordering contract
        /// only gates renders; nothing under test holds a Post).</summary>
        public void Post(Action work) => work();

        public bool ReleaseNext()
        {
            (Func<bool> Render, TaskCompletionSource<bool> Done) next;
            lock (_gate) { next = _queue.Dequeue(); }
            bool rendered = next.Render();
            next.Done.TrySetResult(rendered);
            return rendered;
        }
    }

    public void Dispose()
    {
        try
        {
            AppLogger.Configure(null, AppLogLevel.Information);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (AppLogger.PendingCount > 0 && DateTime.UtcNow < deadline)
                Thread.Sleep(20);
            AppLogger.ResetCounters();
        }
        catch { }
    }

    private static bool WaitForCount(MemorySink sink, int count, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (sink.Count >= count) return true;
            Thread.Sleep(25);
        }
        return sink.Count >= count;
    }

    /// <summary>
    /// Waits until the sink holds at least one event of this kind. A total
    /// event count is NOT a safe gate for a specific-event assertion: the
    /// drain thread may deliver a different event as the Nth one, so
    /// <c>WaitForCount(n)</c> followed by <c>Assert.Single(EventsFor(kind))</c>
    /// can fail spuriously. Wait on what you assert.
    /// </summary>
    private static bool WaitForEvent(MemorySink sink, string eventName, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (EventsFor(sink, eventName).Count > 0) return true;
            Thread.Sleep(25);
        }
        return EventsFor(sink, eventName).Count > 0;
    }

    /// <summary>
    /// Waits until the sink holds at least <paramref name="count"/> events of
    /// this kind. Same rule as <see cref="WaitForEvent"/>: wait on what the
    /// test asserts, never on the total event count.
    /// </summary>
    private static bool WaitForEventCount(
        MemorySink sink, string eventName, int count, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (EventsFor(sink, eventName).Count >= count) return true;
            Thread.Sleep(25);
        }
        return EventsFor(sink, eventName).Count >= count;
    }

    private static async Task<bool> WaitForPendingAsync(CapturingInvoker invoker, int count, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (invoker.PendingCount >= count) return true;
            await Task.Delay(10);
        }
        return invoker.PendingCount >= count;
    }

    private static IReadOnlyList<SearchResult> Results(params (string Name, string Path)[] items) =>
        items.Select(i => new SearchResult(i.Name, i.Path, IsFolder: false)).ToList();

    private static List<AppLogEvent> EventsFor(MemorySink sink, string @event) =>
        sink.Snapshot().FindAll(e => e.Event == @event);

    // ---- the contract ----

    /// <summary>
    /// Core race (same session, rapid type-ahead): A issued, B issued (which
    /// cancels A's token + supersedes its ID), B completes first and renders,
    /// A completes later and is rejected at the post-await guard. Production
    /// truth: every tracker advance cancels all prior tokens first, so a
    /// same-session supersession ALWAYS rejects via the cancellation branch
    /// (<c>query.cancelled</c>), never via <c>superseded</c> — the latter is
    /// defense-in-depth for a live-token-but-stale state no current path can
    /// produce (every Next() is preceded by cancelling all prior tokens).
    /// </summary>
    [Fact]
    public async Task OlderCompletingAfterNewer_IsRejectedAtPostAwaitGuard_NewerRenders()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        // Request A issued, then request B (rapid type-ahead: "x" -> "xy").
        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Task tB = orch.AppendQueryAsync('y');
        Assert.Equal(2, search.Count);

        // Adversarial order: B completes FIRST and must render...
        var resultsB = Results(("stale-y-1.txt", FolderA + @"\stale-y-1.txt"));
        search.CompleteWithResults(1, resultsB);
        await tB;
        Assert.Same(resultsB, popup.CurrentResults);

        // ...then A completes LATER and must be rejected (superseded).
        var resultsA = Results(("stale-x-1.txt", FolderA + @"\stale-x-1.txt"));
        search.CompleteWithResults(0, resultsA);
        await tA;

        // A stale result cannot mutate the popup: B stays, A never delivered.
        Assert.Same(resultsB, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);
        Assert.DoesNotContain(resultsA, popup.DeliveredLists);

        // Correlation: one session, strictly monotonic request IDs, exact stages.
        // A rejects via the cancellation branch (its token died when B
        // dispatched); B completes and renders. No superseded/render-guard.
        Assert.True(WaitForEvent(sink, AppLogEvents.QueryComplete), "the newer request must log a completion");
        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Equal(2, dispatches.Count);
        Assert.True(dispatches[1].RequestId > dispatches[0].RequestId);
        Assert.Equal(dispatches[0].SessionId, dispatches[1].SessionId);
        long session = dispatches[0].SessionId!.Value;
        long reqA = dispatches[0].RequestId!.Value, reqB = dispatches[1].RequestId!.Value;

        var complete = Assert.Single(EventsFor(sink, AppLogEvents.QueryComplete));
        Assert.Equal(session, complete.SessionId);
        Assert.Equal(reqB, complete.RequestId);
        Assert.Contains("results=1", complete.Detail);

        Assert.True(WaitForEvent(sink, AppLogEvents.QueryCancelled), "the superseded request must log a cancellation");
        var stale = Assert.Single(EventsFor(sink, AppLogEvents.QueryCancelled));
        Assert.Equal(session, stale.SessionId);
        Assert.Equal(reqA, stale.RequestId);

        Assert.Empty(EventsFor(sink, AppLogEvents.ResultStale));
    }

    /// <summary>
    /// Stale-ERROR contract (F-001): request A is superseded by B; B renders;
    /// A then FAILS late. The failure must be discarded at the same currency
    /// guard — the popup keeps B's list and shows no "Search error".
    /// </summary>
    [Fact]
    public async Task SupersededFailingRequest_NeverPaintsError_NewerRenders()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Task tB = orch.AppendQueryAsync('y');
        Assert.Equal(2, search.Count);

        // Newer request completes first and renders.
        var resultsB = Results(("fresh-y-1.txt", FolderA + @"\fresh-y-1.txt"));
        search.CompleteWithResults(1, resultsB);
        await tB;
        Assert.Same(resultsB, popup.CurrentResults);

        // Superseded request fails late: no error may reach the popup.
        search.CompleteWithError(0, new EverythingQueryException(1));
        await tA;

        Assert.Same(resultsB, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);
        Assert.Empty(popup.Errors);

        // The log drain is a background thread: wait on each event the test
        // asserts (a total count can deliver a different event as the Nth one).
        Assert.True(WaitForEventCount(sink, AppLogEvents.QueryDispatch, 2),
            "both dispatches must drain");
        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Equal(2, dispatches.Count);
        Assert.True(WaitForEventCount(sink, AppLogEvents.ResultStale, 1),
            "the stale render guard must drain");
        var stale = Assert.Single(EventsFor(sink, AppLogEvents.ResultStale));
        Assert.Equal(dispatches[0].RequestId, stale.RequestId);
        Assert.Contains("stage=render-guard", stale.Detail);
        Assert.True(WaitForEventCount(sink, AppLogEvents.QueryComplete, 1),
            "the fresh completion must drain");
        Assert.Single(EventsFor(sink, AppLogEvents.QueryComplete));
    }

    /// <summary>
    /// Generic-error twin of <see
    /// cref="SupersededFailingRequest_NeverPaintsError_NewerRenders"/>: a
    /// superseded request that fails with an UNEXPECTED (non-SDK) exception
    /// must be discarded by the same currency guard — the popup keeps B's
    /// list and shows no error. Covers the generic-catch stale-error rule.
    /// </summary>
    [Fact]
    public async Task SupersededUnexpectedFailure_NeverPaintsError_NewerRenders()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Task tB = orch.AppendQueryAsync('y');
        Assert.Equal(2, search.Count);

        // Newer request completes first and renders.
        var resultsB = Results(("fresh-y-1.txt", FolderA + @"\fresh-y-1.txt"));
        search.CompleteWithResults(1, resultsB);
        await tB;
        Assert.Same(resultsB, popup.CurrentResults);

        // Superseded request fails late with a non-SDK error: discarded.
        search.CompleteWithError(0, new InvalidOperationException("boom"));
        await tA;

        Assert.Same(resultsB, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);
        Assert.Empty(popup.Errors);

        // The log drain is a background thread: wait on each event the test
        // asserts (a total count can deliver a different event as the Nth one).
        Assert.True(WaitForEventCount(sink, AppLogEvents.QueryDispatch, 2),
            "both dispatches must drain");
        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Equal(2, dispatches.Count);
        Assert.True(WaitForEventCount(sink, AppLogEvents.ResultStale, 1),
            "the stale render guard must drain");
        var stale = Assert.Single(EventsFor(sink, AppLogEvents.ResultStale));
        Assert.Equal(dispatches[0].RequestId, stale.RequestId);
        Assert.Contains("stage=render-guard", stale.Detail);
        Assert.True(WaitForEventCount(sink, AppLogEvents.QueryComplete, 1),
            "the fresh completion must drain");
        Assert.Single(EventsFor(sink, AppLogEvents.QueryComplete));
    }

    /// <summary>
    /// Park contract (F-002): Backspace-to-empty cancels/invalidates the
    /// in-flight request; its late completion never renders and the popup
    /// stays parked in "Type to search".
    /// </summary>
    [Fact]
    public async Task ParkEmptyQuery_CancelsInFlight_LateCompletionNeverRenders()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Assert.Equal(1, search.Count);

        // Backspace empties the query: parks (never dispatches, never ends).
        await orch.BackspaceAsync();
        Assert.True(popup.EmptyQueryShown);
        Assert.True(orch.IsSessionActive);
        Assert.True(search.At(0).Token.IsCancellationRequested);

        // The orphaned fetch finishes late: rejected, popup stays parked.
        search.CompleteWithResults(0, Results(("late.txt", FolderA + @"\late.txt")));
        await tA;
        Assert.Empty(popup.DeliveredLists);
        Assert.Empty(popup.Errors);
        Assert.Empty(popup.CurrentResults);

        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Single(dispatches);
        var cancelled = Assert.Single(EventsFor(sink, AppLogEvents.QueryCancelled));
        Assert.Equal(dispatches[0].RequestId, cancelled.RequestId);
    }

    /// <summary>
    /// Idle-guard contract (F-003): Home/End with no session never touch the
    /// hidden popup — same boundary rule as <c>MoveSelection</c>.
    /// </summary>
    [Fact]
    public void SelectFirst_SelectLast_Idle_NeverTouchPopup()
    {
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(new GatedFakeSearch(), popup, new InlineInvoker());

        orch.SelectFirst();
        orch.SelectLast();

        Assert.Equal(0, popup.EdgeCalls);
        Assert.Equal(-1, popup.SelectedIndex);
        Assert.Empty(popup.DeliveredLists);
    }

    [Fact]
    public async Task RequestStaleBetweenCompletionAndRender_IsRejectedAtRenderGuard()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var capturing = new CapturingInvoker();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, capturing);

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Task tB = orch.AppendQueryAsync('y');

        // B's search completes while still current: post-await guard passes,
        // render callback is captured (not yet run).
        var resultsB = Results(("stale-y-1.txt", FolderA + @"\stale-y-1.txt"));
        search.CompleteWithResults(1, resultsB);
        Assert.True(await WaitForPendingAsync(capturing, 1), "B's render must be captured");

        // Session advances BEFORE B renders: a third keystroke supersedes B.
        Task tC = orch.AppendQueryAsync('z');

        // Releasing B's render now must reject it at the render guard.
        Assert.False(capturing.ReleaseNext());
        await tB;

        // C completes and renders normally (its render is captured too).
        var resultsC = Results(("stale-yz-1.txt", FolderA + @"\stale-yz-1.txt"));
        search.CompleteWithResults(2, resultsC);
        Assert.True(await WaitForPendingAsync(capturing, 1), "C's render must be captured");
        Assert.True(capturing.ReleaseNext());
        await tC;

        Assert.Same(resultsC, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);
        Assert.DoesNotContain(resultsB, popup.DeliveredLists);

        Assert.True(WaitForCount(sink, 7),
            "start+show+3 dispatches+B render-guard+C complete must arrive");
        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Equal(3, dispatches.Count);
        Assert.True(dispatches[0].RequestId < dispatches[1].RequestId);
        Assert.True(dispatches[1].RequestId < dispatches[2].RequestId);

        var stale = Assert.Single(EventsFor(sink, AppLogEvents.ResultStale));
        Assert.Equal(dispatches[1].RequestId, stale.RequestId);
        Assert.Contains("stage=render-guard", stale.Detail);

        var complete = Assert.Single(EventsFor(sink, AppLogEvents.QueryComplete));
        Assert.Equal(dispatches[2].RequestId, complete.RequestId);
        Assert.Contains("results=1", complete.Detail);

        // A is still gated and intentionally never completed: nothing about
        // request 1 may appear in the log or the popup.
        Assert.DoesNotContain(sink.Snapshot(),
            e => e.RequestId == dispatches[0].RequestId &&
                 (e.Event == AppLogEvents.QueryComplete || e.Event == AppLogEvents.ResultStale));
        _ = tA;
    }

    [Fact]
    public void SessionBinding_DistinguishesSameVsChangedContext()
    {
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(new GatedFakeSearch(), popup, new InlineInvoker());

        Assert.False(orch.IsBoundTo(HwndA, FolderA)); // idle binds nothing

        _ = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Assert.True(orch.IsSessionActive);
        Assert.True(orch.IsBoundTo(HwndA, FolderA));
        Assert.True(orch.IsBoundTo(HwndA, FolderA.ToLowerInvariant())); // path compare is case-insensitive
        Assert.False(orch.IsBoundTo(new IntPtr(0xDEAD), FolderA));      // HWND changed
        Assert.False(orch.IsBoundTo(HwndA, FolderB));                   // folder changed

        orch.ContextLost();
        Assert.False(orch.IsSessionActive);
        Assert.False(orch.IsBoundTo(HwndA, FolderA));
    }

    [Fact]
    public async Task CancelSession_InvalidatesInflightRequest_NothingRenders()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        orch.Escape(); // tracker bump + CTS cancel + hide
        Assert.False(popup.Visible);

        // Fake aborts like the real gate-wait on a cancelled token.
        search.CompleteWithCancel(0);
        await tA;

        Assert.False(popup.Visible);
        Assert.Empty(popup.DeliveredLists);

        Assert.True(WaitForCount(sink, 6), "start+show+dispatch+end+hide+cancelled must arrive");
        Assert.Single(EventsFor(sink, AppLogEvents.QueryCancelled));
        Assert.Empty(EventsFor(sink, AppLogEvents.QueryComplete));
        Assert.Empty(EventsFor(sink, AppLogEvents.ResultStale));
        var end = Assert.Single(EventsFor(sink, AppLogEvents.SessionEnd));
        Assert.Contains("reason=esc", end.Detail);
    }

    [Fact]
    public async Task CancelledRequestReturningResultsAnyway_IsRejectedByPostAwaitTokenCheck()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        orch.Escape();

        // Mimics the real in-flight native query finishing AFTER cancellation:
        // results exist but the token is dead — must log cancelled, not render.
        search.CompleteWithResults(0, Results(("late.txt", FolderA + @"\late.txt")));
        await tA;

        Assert.Empty(popup.DeliveredLists);
        Assert.True(WaitForCount(sink, 6), "start+show+dispatch+end+hide+cancelled must arrive");
        Assert.Single(EventsFor(sink, AppLogEvents.QueryCancelled));
        Assert.Empty(EventsFor(sink, AppLogEvents.QueryComplete));
        Assert.Empty(EventsFor(sink, AppLogEvents.ResultStale));
    }

    [Fact]
    public async Task FolderRebind_OldFolderResultsNeverRenderInNewSession()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        // Session 1 in folder A, request inflight.
        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');

        // Controller rebind glue (the exact production sequence for a
        // HWND/folder change mid-session): not bound -> end old, start new.
        Assert.False(orch.IsBoundTo(HwndB, FolderB));
        orch.ContextLost();
        Task tB = orch.StartSessionAsync(HwndB, FolderB, 'y');

        var resultsB = Results(("rebind-b-1.txt", FolderB + @"\rebind-b-1.txt"));
        search.CompleteWithResults(1, resultsB);
        await tB;
        Assert.Same(resultsB, popup.CurrentResults);

        // Folder A's late completion must not touch folder B's session.
        search.CompleteWithResults(0, Results(("rebind-a-1.txt", FolderA + @"\rebind-a-1.txt")));
        await tA;
        Assert.Same(resultsB, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);

        Assert.True(WaitForCount(sink, 10), "two full session chains must arrive");
        var completes = EventsFor(sink, AppLogEvents.QueryComplete);
        var complete = Assert.Single(completes);
        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Equal(2, dispatches.Count);
        // The render belongs to session 2 / request 2; session 1 has no complete.
        Assert.Equal(dispatches[1].SessionId, complete.SessionId);
        Assert.Equal(dispatches[1].RequestId, complete.RequestId);
        Assert.NotEqual(dispatches[0].SessionId, complete.SessionId);
        var ends = EventsFor(sink, AppLogEvents.SessionEnd);
        Assert.Contains(ends, e => e.Detail.Contains("reason=context"));
    }

    [Fact]
    public async Task RapidTyping_ConvergesOnLatestQuery_WithMonotonicIds()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t1 = orch.StartSessionAsync(HwndA, FolderA, 'a');
        Task t2 = orch.AppendQueryAsync('b');
        Task t3 = orch.AppendQueryAsync('c');
        Assert.Equal(3, search.Count);

        // Complete out of order: oldest first, newest last (adversarial).
        search.CompleteWithResults(0, Results(("a.txt", FolderA + @"\a.txt")));
        await t1;
        search.CompleteWithResults(1, Results(("ab.txt", FolderA + @"\ab.txt")));
        await t2;
        Assert.Empty(popup.DeliveredLists); // nothing current has completed yet

        var resultsC = Results(("abc.txt", FolderA + @"\abc.txt"));
        search.CompleteWithResults(2, resultsC);
        await t3;

        Assert.Same(resultsC, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);
        Assert.Equal("abc", popup.CurrentQuery);

        Assert.True(WaitForCount(sink, 8), "start+show+3 dispatches+2 cancelled+complete must arrive");
        var dispatches = EventsFor(sink, AppLogEvents.QueryDispatch);
        Assert.Equal(3, dispatches.Count);
        Assert.True(dispatches[0].RequestId < dispatches[1].RequestId);
        Assert.True(dispatches[1].RequestId < dispatches[2].RequestId);
        Assert.All(dispatches, d => Assert.Equal(dispatches[0].SessionId, d.SessionId));
        // Both superseded requests reject via the cancellation branch (each
        // newer dispatch cancels the prior token — see core-race note above).
        var cancelled = EventsFor(sink, AppLogEvents.QueryCancelled);
        Assert.Equal(2, cancelled.Count);
        Assert.Equal(dispatches[0].RequestId, cancelled[0].RequestId);
        Assert.Equal(dispatches[1].RequestId, cancelled[1].RequestId);
        Assert.Empty(EventsFor(sink, AppLogEvents.ResultStale));
        var complete = Assert.Single(EventsFor(sink, AppLogEvents.QueryComplete));
        Assert.Equal(dispatches[2].RequestId, complete.RequestId);
    }

    [Fact]
    public async Task ActivationActsOnlyOnCurrentlyRenderedResults()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Task tB = orch.AppendQueryAsync('y');
        var resultsB = Results(("current.txt", FolderA + @"\current.txt"));
        search.CompleteWithResults(1, resultsB);
        await tB;
        search.CompleteWithResults(0, Results(("stale.txt", FolderA + @"\stale.txt")));
        await tA;

        // Enter now can only see B: the popup model holds exactly B's list.
        orch.ActivateSelected();
        Assert.True(popup.ActivatePressed);
        Assert.Same(resultsB, popup.CurrentResults);
        Assert.Single(popup.DeliveredLists);
    }

    // ---- session lifecycle edges (same fakes, same collection) ----

    [Fact]
    public async Task Backspace_TrimsQueryAndRedispatces()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t1 = orch.StartSessionAsync(HwndA, FolderA, 'a');
        Task t2 = orch.AppendQueryAsync('b');
        search.CompleteWithResults(0, Results(("a.txt", FolderA + @"\a.txt")));
        await t1;
        search.CompleteWithResults(1, Results(("ab.txt", FolderA + @"\ab.txt")));
        await t2;
        Assert.Equal("ab", popup.CurrentQuery);

        Task t3 = orch.BackspaceAsync();
        Assert.Equal(3, search.Count);
        search.CompleteWithResults(2, Results(("a2.txt", FolderA + @"\a2.txt")));
        await t3;

        Assert.Equal("a", popup.CurrentQuery);
        Assert.True(orch.IsSessionActive);
    }

    [Fact]
    public async Task Backspace_EmptyQuery_StaysSilentIdle()
    {
        // Idle Backspace is a fully silent no-op: no session, no search, no
        // popup touch (the key passes natively; editing keys never dismiss
        // because there is nothing to dismiss).
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        await orch.BackspaceAsync();

        Assert.False(orch.IsSessionActive);
        Assert.False(popup.Visible);
        Assert.False(popup.EmptyQueryShown);
        Assert.Equal(0, search.Count);
    }

    [Fact]
    public async Task Backspace_ToEmptyQuery_ParksSessionWithoutRedispatch()
    {
        // FR-011 airtight rule: Backspace NEVER ends a session — not even at
        // empty. The emptied query parks the popup in its "Type to search"
        // idle state (no new search dispatched, no session.end logged), and
        // the next printable resumes from the parked session.
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t1 = orch.StartSessionAsync(HwndA, FolderA, 'a');
        search.CompleteWithResults(0, Results(("a.txt", FolderA + @"\a.txt")));
        await t1;

        await orch.BackspaceAsync(); // query "" → parked, session alive

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);
        Assert.Equal(string.Empty, popup.CurrentQuery);
        Assert.True(popup.EmptyQueryShown);
        Assert.Equal(1, search.Count);
        Assert.True(WaitForCount(sink, 5), "start+show+dispatch+complete+keyowned must arrive");
        // No session.end may follow: drain every pending emit first (a
        // wrongful end would have been enqueued synchronously above, so an
        // empty drain proves absence deterministically — no sleep-then-hope).
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (AppLogger.PendingCount > 0 && DateTime.UtcNow < deadline)
            Thread.Sleep(20);
        Assert.Empty(EventsFor(sink, AppLogEvents.SessionEnd));

        // Typing resumes the parked session (no rebind, same HWND/folder).
        Task t2 = orch.AppendQueryAsync('b');
        Assert.Equal(2, search.Count);
        search.CompleteWithResults(1, Results(("b.txt", FolderA + @"\b.txt")));
        await t2;

        Assert.True(orch.IsSessionActive);
        Assert.Equal("b", popup.CurrentQuery);
    }

    [Fact]
    public void Escape_EndsActiveSession_AndIsSilentWhenIdle()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        orch.Escape(); // idle: silent no-op, never throws
        Assert.False(orch.IsSessionActive);

        _ = orch.StartSessionAsync(HwndA, FolderA, 'q');
        Assert.True(orch.IsSessionActive);
        orch.Escape();
        Assert.False(orch.IsSessionActive);
        Assert.False(popup.Visible);

        Assert.True(WaitForCount(sink, 5), "start+show+dispatch+end+hide must arrive");
        var ends = EventsFor(sink, AppLogEvents.SessionEnd);
        Assert.Single(ends); // only the real session end is logged
        Assert.Contains("reason=esc", ends[0].Detail);
    }

    [Fact]
    public void ContextLost_EndsActiveSession_AndIsSilentWhenIdle()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        orch.ContextLost();
        Assert.False(orch.IsSessionActive);

        _ = orch.StartSessionAsync(HwndA, FolderA, 'q');
        orch.ContextLost();
        Assert.False(orch.IsSessionActive);
        Assert.False(popup.Visible);
    }

    [Fact]
    public void MoveSelection_ForwardsDeltaToPopup()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        _ = orch.StartSessionAsync(HwndA, FolderA, 'q');

        orch.MoveSelection(1);
        orch.MoveSelection(-1);

        Assert.Equal(2, popup.MoveCalls);
        Assert.Equal(-1, popup.LastMoveDelta);
    }

    [Fact]
    public void MoveSelection_WhenIdle_SilentNoOp()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        orch.MoveSelection(1);

        Assert.Equal(0, popup.MoveCalls);
    }

    [Fact]
    public void ActivateSelected_ForwardsToPopup()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        _ = orch.StartSessionAsync(HwndA, FolderA, 'q');

        orch.ActivateSelected();

        Assert.True(popup.ActivatePressed);
    }

    [Fact]
    public void ActivateSelected_WhenIdle_SilentNoOp()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        orch.ActivateSelected();

        Assert.False(popup.ActivatePressed);
    }

    [Fact]
    public void SessionIdentity_ExposedWhileActive_ClearedOnEnd()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Assert.Equal(IntPtr.Zero, orch.SessionHwnd);
        Assert.Equal(0, orch.ActiveSessionId);

        _ = orch.StartSessionAsync(HwndA, FolderA, 'q');
        Assert.Equal(HwndA, orch.SessionHwnd);
        Assert.NotEqual(0, orch.ActiveSessionId);

        orch.CancelSession(SessionEndReasons.Esc);
        Assert.Equal(IntPtr.Zero, orch.SessionHwnd);
        Assert.Equal(0, orch.ActiveSessionId);
        Assert.False(orch.IsSessionActive);
    }

    [Fact]
    public void StartSession_SpaceFirstChar_ShowsPopupWithoutDispatch()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        _ = orch.StartSessionAsync(HwndA, FolderA, ' ');

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);
        Assert.Equal(0, search.Count); // whitespace query: guarded, never searched
    }

    // ---- data-layer error mapping (your-side handling) ----

    [Fact]
    public async Task DispatchError_EverythingFailure_ReportsOnPopupAndLog()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.At(0).Gate.TrySetException(new EverythingQueryException(5));
        // Recovery path: the default host reports Running, so the
        // orchestrator retries the fetch once under the same guards — fault
        // the retry too so the error surfaces on the popup (a pending retry
        // would hang await t forever). State-based wait, bounded 1s.
        for (int i = 0; i < 100 && search.Count < 2; i++)
            await Task.Delay(10);
        Assert.Equal(2, search.Count);
        search.At(1).Gate.TrySetException(new EverythingQueryException(5));
        await t;
        // The paint hops to the UI seam; a state-based wait keeps this from
        // reading the list one continuation too early on a loaded machine.
        for (int i = 0; i < 200 && popup.Errors.Count == 0; i++)
            await Task.Delay(10);

        var error = Assert.Single(popup.Errors);
        Assert.Contains("5", error);
        var logged = Assert.Single(EventsFor(sink, AppLogEvents.EverythingError));
        Assert.Contains("code=5", logged.Detail);
    }

    [Fact]
    public async Task DispatchError_UnexpectedFailure_ReportsOnPopupAndLog()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.At(0).Gate.TrySetException(new InvalidOperationException("boom"));
        await t;

        var error = Assert.Single(popup.Errors);
        Assert.Contains("boom", error);
        var logged = Assert.Single(EventsFor(sink, AppLogEvents.Unexpected));
        Assert.Contains("where=search", logged.Detail);
    }

    [Fact]
    public async Task DispatchError_CancelledGate_LogsCancelledWithoutError()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithCancel(0);
        await t;

        Assert.Empty(popup.Errors);
        Assert.Single(EventsFor(sink, AppLogEvents.QueryCancelled));
        Assert.Empty(EventsFor(sink, AppLogEvents.EverythingError));
    }

    // ---- fast-path window binding ----

    private static readonly SessionWindowBinding BindingA =
        new(HwndA, "StaleOrdering-A", "UIItem");

    [Fact]
    public void WindowBinding_CapturedAtStart_ClearedOnCancel()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        Assert.False(orch.IsBoundToWindow(BindingA)); // idle binds nothing
        Assert.Null(orch.FolderBinding);

        _ = orch.StartSessionAsync(HwndA, FolderA, 'x', BindingA);
        Assert.True(orch.IsBoundToWindow(BindingA));
        Assert.Equal(FolderA, orch.FolderBinding);

        // Triple mismatch → fast path must not fire.
        Assert.False(orch.IsBoundToWindow(new SessionWindowBinding(HwndA, "Other", "UIItem")));
        Assert.False(orch.IsBoundToWindow(new SessionWindowBinding(HwndA, "StaleOrdering-A", "Edit")));
        Assert.False(orch.IsBoundToWindow(new SessionWindowBinding(HwndB, "StaleOrdering-A", "UIItem")));
        Assert.False(orch.IsBoundToWindow(default));

        orch.CancelSession("test");
        Assert.False(orch.IsBoundToWindow(BindingA));
        Assert.Null(orch.FolderBinding);
    }

    [Fact]
    public void WindowBinding_DefaultWhenStartOmitsIt_OldCallersStaySlowButCorrect()
    {
        // The binding parameter is optional so existing call sites keep
        // compiling; omitting it only disables the fast path (fail-safe).
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(search, popup, new InlineInvoker());

        _ = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Assert.False(orch.IsBoundToWindow(BindingA));
        Assert.Equal(FolderA, orch.FolderBinding); // slow path still works
    }

    // ---- selection mirroring (popup selection = Explorer selection) ----

    private sealed class RecordingSync : ISelectionSync
    {
        public readonly List<(IntPtr Hwnd, string Path)> Calls = new();
        public bool Result = true;
        public bool Throw;
        public bool TrySelect(IntPtr hwnd, string fullPath)
        {
            if (Throw) throw new InvalidOperationException("sync boom");
            Calls.Add((hwnd, fullPath));
            return Result;
        }
    }

    private static SearchOrchestrator OrchWithSync(
        GatedFakeSearch search, RecordingPopup popup, RecordingSync sync) =>
        new(search, popup, new InlineInvoker(), sync);

    [Fact]
    public async Task Render_MirrorsTopSelectionIntoExplorer()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Results(("b.txt", @"C:\StaleOrdering-A\b.txt"), ("a.txt", @"C:\StaleOrdering-A\a.txt")));
        await t;

        var call = Assert.Single(sync.Calls);
        Assert.Equal(HwndA, call.Hwnd);
        Assert.Equal(@"C:\StaleOrdering-A\b.txt", call.Path);
        // Log drain is a background thread: wait for start+show+dispatch+
        // complete+synced instead of asserting the log line immediately.
        Assert.True(WaitForCount(sink, 5), "session log chain must drain");
        Assert.Contains(EventsFor(sink, AppLogEvents.SelectionSynced),
            e => e.Detail.Contains("ok=True"));
    }

    [Fact]
    public async Task SupersededRenderMirror_NeverPaintsIntoTheOldWindow()
    {
        // The post-paint mirror captures HWND+session; a queued mirror from a
        // superseded render must not push a highlight into a window this
        // session no longer owns (TDD §6 rebind).
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        orch.ContextLost();
        Task tB = orch.StartSessionAsync(HwndB, FolderB, 'y');
        search.CompleteWithResults(1, Results(("b.txt", FolderB + @"\b.txt")));
        await tB;
        search.CompleteWithResults(0, Results(("a.txt", FolderA + @"\a.txt")));
        await tA;

        // Every mirrored call targets the CURRENT session window only.
        Assert.All(sync.Calls, call => Assert.Equal(HwndB, call.Hwnd));
        Assert.Contains(sync.Calls, call => call.Path == FolderB + @"\b.txt");
    }

    [Fact]
    public async Task MoveSelection_MirrorsNewHighlight_FollowsWrap()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Results(("b.txt", @"C:\StaleOrdering-A\b.txt"), ("a.txt", @"C:\StaleOrdering-A\a.txt")));
        await t;
        Assert.Single(sync.Calls); // render mirrored top row

        orch.MoveSelection(1); // highlight a.txt
        Assert.Equal(2, sync.Calls.Count);
        Assert.Equal(@"C:\StaleOrdering-A\a.txt", sync.Calls[1].Path);

        orch.MoveSelection(1); // wrap to b.txt
        Assert.Equal(3, sync.Calls.Count);
        Assert.Equal(@"C:\StaleOrdering-A\b.txt", sync.Calls[2].Path);
    }

    [Fact]
    public async Task MoveSelection_DeeperRow_HighlightsTheFirstSubfolder()
    {
        // Open folder Project, file DOC\Final-DOC\BRD: Explorer stays in
        // Project and selects DOC, the first folder under it. A file that
        // sits directly in DOC does the same. A direct child stays itself.
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        var direct = new SearchResult("notes.txt", FolderA + @"\notes.txt", false);
        var inDoc = new SearchResult("BRD.docx", FolderA + @"\DOC\BRD.docx", false)
        {
            RelativeDir = @"DOC\"
        };
        var nested = new SearchResult(
            "BRD.docx", FolderA + @"\DOC\Final-DOC\BRD.docx", false)
        {
            RelativeDir = @"DOC\Final-DOC\"
        };

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'b');
        search.CompleteWithResults(0, new[] { direct, inDoc, nested });
        await t;

        Assert.Equal(FolderA + @"\notes.txt", sync.Calls[0].Path);

        orch.MoveSelection(1);
        Assert.Equal(FolderA + @"\DOC", sync.Calls[1].Path);

        orch.MoveSelection(1);
        Assert.Equal(FolderA + @"\DOC", sync.Calls[2].Path);
    }

    [Fact]
    public async Task SelectFirst_JumpsToFirstResult_Mirrors()
    {
        // Home (owner requirement 2026-09-10): OUR first row highlights and
        // Explorer's native selection follows it — native Home would have
        // slammed focus to the first FILE instead.
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Results(
            ("b.txt", @"C:\StaleOrdering-A\b.txt"),
            ("m.txt", @"C:\StaleOrdering-A\m.txt"),
            ("a.txt", @"C:\StaleOrdering-A\a.txt")));
        await t;
        orch.MoveSelection(1);
        orch.MoveSelection(1); // park on the last row first
        Assert.Equal("a.txt", popup.SelectedResult?.Name);

        orch.SelectFirst();

        Assert.Equal("b.txt", popup.SelectedResult?.Name);
        Assert.Equal(1, popup.EdgeCalls);
        var last = sync.Calls[^1];
        Assert.Equal(@"C:\StaleOrdering-A\b.txt", last.Path);
    }

    [Fact]
    public async Task SelectLast_JumpsToLastResult_Mirrors()
    {
        // End (owner requirement 2026-09-10): OUR last row highlights and
        // Explorer's native selection follows it.
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Results(
            ("b.txt", @"C:\StaleOrdering-A\b.txt"),
            ("m.txt", @"C:\StaleOrdering-A\m.txt"),
            ("a.txt", @"C:\StaleOrdering-A\a.txt")));
        await t;
        int callsAfterRender = sync.Calls.Count;

        orch.SelectLast();

        Assert.Equal("a.txt", popup.SelectedResult?.Name);
        Assert.Equal(1, popup.EdgeCalls);
        Assert.Equal(callsAfterRender + 1, sync.Calls.Count);
        Assert.Equal(@"C:\StaleOrdering-A\a.txt", sync.Calls[^1].Path);
    }

    [Fact]
    public async Task SelectEdge_EmptyList_SilentNoOp()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Array.Empty<SearchResult>());
        await t;

        orch.SelectFirst();
        orch.SelectLast();

        Assert.Null(popup.SelectedResult);
        Assert.Empty(sync.Calls); // nothing highlighted → nothing to mirror
        Assert.True(orch.IsSessionActive);
    }

    [Fact]
    public void SelectEdge_WhenIdle_Silent()
    {
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(new GatedFakeSearch(), popup, sync);

        orch.SelectFirst();
        orch.SelectLast();

        Assert.False(orch.IsSessionActive);
        Assert.Empty(sync.Calls);
    }

    [Fact]
    public async Task SetResults_CarriesRenderingQuery_ForHighlighting()
    {
        // The render carries its own query explicitly (never re-read from
        // popup state) so rows highlight the matched text of the query that
        // actually produced them — a superseded list can never be tinted
        // against the wrong query.
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        using var orch = OrchWithSync(search, popup, new RecordingSync());

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Results(("xray.txt", FolderA + @"\xray.txt")));
        await t;

        Assert.Equal("x", popup.LastQuery);
    }

    [Fact]
    public async Task RenderEmpty_NoMirror_PopupShowsNoMatchFound()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Array.Empty<SearchResult>());
        await t;

        Assert.Empty(sync.Calls); // nothing highlighted → nothing to mirror
        Assert.Null(popup.SelectedResult);
        Assert.Empty(popup.CurrentResults);
        Assert.Equal("x", popup.LastQuery);
        Assert.False(popup.EmptyQueryShown);
    }

    [Fact]
    public async Task StaleRender_NoMirror_SupersededListNeverEscapes()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync();
        using var orch = OrchWithSync(search, popup, sync);

        Task tA = orch.StartSessionAsync(HwndA, FolderA, 'x');
        Task tB = orch.AppendQueryAsync('y'); // supersedes A
        search.CompleteWithResults(1, Results(("new.txt", @"C:\StaleOrdering-A\new.txt")));
        await tB;
        search.CompleteWithResults(0, Results(("old.txt", @"C:\StaleOrdering-A\old.txt")));
        await tA;

        // Exactly one mirror: the current list's top row. The stale list
        // must never reach Explorer's selection either.
        var call = Assert.Single(sync.Calls);
        Assert.Equal(@"C:\StaleOrdering-A\new.txt", call.Path);
    }

    [Fact]
    public async Task SyncFailure_SessionSurvives_PopupStaysAuthoritative()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        var sync = new RecordingSync { Throw = true };
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = OrchWithSync(search, popup, sync);

        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, Results(("b.txt", @"C:\StaleOrdering-A\b.txt")));
        await t; // must not throw

        Assert.True(orch.IsSessionActive);
        Assert.Equal("b.txt", popup.SelectedResult?.Name);
        Assert.True(WaitForCount(sink, 5), "session log chain must drain");
        Assert.Contains(EventsFor(sink, AppLogEvents.SelectionSynced),
            e => e.Detail.Contains("ok=False"));
    }

    [Fact]
    public async Task MoreThanVisibleCap_DeliversCap_AndFlagsTruncated()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        AppLogger.Configure(new MemorySink(), AppLogLevel.Information);
        // Ceiling intent: pin the setting AT the ceiling so this test proves
        // the absolute cap, whatever the factory default is.
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MaxResults = SearchResultRanker.VisibleCap });

        var many = Enumerable.Range(0, SearchResultRanker.VisibleCap + 1)
            .Select(i => new SearchResult($"x{i:00}.txt", FolderA + $@"\x{i:00}.txt", false))
            .ToList();
        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, many);
        await t;

        Assert.Equal(SearchResultRanker.VisibleCap, popup.CurrentResults.Count);
        Assert.True(popup.LastTruncated);
        Assert.Equal("x00.txt", popup.CurrentResults[0].Name);
        Assert.Equal($"x{SearchResultRanker.VisibleCap - 1:00}.txt",
            popup.CurrentResults[SearchResultRanker.VisibleCap - 1].Name);
    }

    [Fact]
    public async Task ExactVisibleCap_KeepsListIdentity_AndDoesNotFlagTruncated()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        AppLogger.Configure(new MemorySink(), AppLogLevel.Information);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MaxResults = SearchResultRanker.VisibleCap });

        var exact = Enumerable.Range(0, SearchResultRanker.VisibleCap)
            .Select(i => new SearchResult($"y{i:00}.txt", FolderA + $@"\y{i:00}.txt", false))
            .ToList();
        Task t = orch.StartSessionAsync(HwndA, FolderA, 'y');
        search.CompleteWithResults(0, exact);
        await t;

        Assert.Same(exact, popup.CurrentResults);
        Assert.False(popup.LastTruncated);
    }

    [Fact]
    public async Task CustomMaxResults_DeliversLimit_AndFlagsTruncated()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        AppLogger.Configure(new MemorySink(), AppLogLevel.Information);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MaxResults = 7 });

        Assert.Equal(7, orch.EffectiveMaxResults);
        var many = Enumerable.Range(0, 8)
            .Select(i => new SearchResult($"x{i:00}.txt", FolderA + $@"\x{i:00}.txt", false))
            .ToList();
        Task t = orch.StartSessionAsync(HwndA, FolderA, 'x');
        search.CompleteWithResults(0, many);
        await t;

        Assert.Equal(7, popup.CurrentResults.Count);
        Assert.True(popup.LastTruncated);
        Assert.Equal("x00.txt", popup.CurrentResults[0].Name);
        Assert.Equal("x06.txt", popup.CurrentResults[6].Name);
    }

    [Fact]
    public async Task ExactCustomMaxResults_KeepsListIdentity_AndDoesNotFlagTruncated()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        AppLogger.Configure(new MemorySink(), AppLogLevel.Information);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MaxResults = 7 });

        var exact = Enumerable.Range(0, 7)
            .Select(i => new SearchResult($"y{i:00}.txt", FolderA + $@"\y{i:00}.txt", false))
            .ToList();
        Task t = orch.StartSessionAsync(HwndA, FolderA, 'y');
        search.CompleteWithResults(0, exact);
        await t;

        Assert.Same(exact, popup.CurrentResults);
        Assert.False(popup.LastTruncated);
    }

    [Fact]
    public async Task OutOfRangeMaxResults_ClampsToCeiling_EndToEnd()
    {
        var search = new GatedFakeSearch();
        var popup = new RecordingPopup();
        AppLogger.Configure(new MemorySink(), AppLogLevel.Information);
        // The setter already clamps, so even a 500 behaves as the ceiling.
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            settings: new SearchSettings { MaxResults = 500 });

        Assert.Equal(SearchResultRanker.VisibleCap, orch.EffectiveMaxResults);
        var many = Enumerable.Range(0, SearchResultRanker.VisibleCap + 1)
            .Select(i => new SearchResult($"z{i:00}.txt", FolderA + $@"\z{i:00}.txt", false))
            .ToList();
        Task t = orch.StartSessionAsync(HwndA, FolderA, 'z');
        search.CompleteWithResults(0, many);
        await t;

        Assert.Equal(SearchResultRanker.VisibleCap, popup.CurrentResults.Count);
        Assert.True(popup.LastTruncated);
    }
}
