using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Orchestrator + host (owner policy: checked at app startup + on proven
/// query failure only — never per keystroke while healthy). A missing/failed
/// engine paints the need-x64 sentence instead of "Search error". Existing
/// stale-ordering tests keep AlwaysReady.
/// </summary>
[Collection("LoggerSerial")]
public sealed class EverythingHostOrchestratorTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xE64);
    private const string Folder = @"C:\EverythingHost";

    private sealed class CountingSearch : ISearchService
    {
        public int Calls;

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<SearchResult>>(
                new[] { new SearchResult("hit.txt", Folder + "\\hit.txt", false) });
        }
    }

    /// <summary>
    /// Simulates a dead engine: the SDK query fails with the IPC error, which
    /// is the ONLY signal that makes the orchestrator check the host (owner
    /// policy: checked at startup + on proven failure, never per keystroke).
    /// </summary>
    private sealed class ThrowingSearch : ISearchService
    {
        public int Calls;

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Calls++;
            throw new EverythingQueryException(2);
        }
    }

    private sealed class RecordingPopup : ISearchPopup
    {
        public bool Visible;
        public bool EngineUnavailable;
        public EverythingHostStatus? LastStatus;
        public readonly List<string> Errors = new();
        public IReadOnlyList<SearchResult> Results = Array.Empty<SearchResult>();

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) => Visible = true;
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() => EngineUnavailable = true;
        public void SetEverythingStatus(EverythingHostStatus status) => LastStatus = status;
        public void SetQuerySelection(bool selected) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
        {
            Results = results;
            EngineUnavailable = false;
        }
        public void SetError(string message) => Errors.Add(message);
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => Results.Count > 0 ? Results[0] : null;
        public bool ContainsScreenPoint(int x, int y) => false;
    }

    private sealed class FakeHost : IEverythingHost
    {
        public EverythingHostStatus Status = EverythingHostStatus.Running;
        public int EnsureCalls;
        public readonly List<EverythingStartTrigger> Triggers = new();

        public EverythingHostStatus Probe() => Status;

        public Task<EverythingHostStatus> EnsureRunningAsync(
            EverythingStartTrigger trigger, CancellationToken cancellationToken)
        {
            EnsureCalls++;
            Triggers.Add(trigger);
            return Task.FromResult(Status);
        }

        // Never used by the search pipeline — the restart row lives on the
        // controller, tested in EverythingHostTests/AppControllerTests.
        public Task<bool> RestartAsync() => Task.FromResult(false);
    }

    /// <summary>
    /// Gated host: holds each Ensure call open until the test releases it,
    /// so a newer keystroke can supersede a request mid-recovery.
    /// </summary>
    private sealed class GatedHost : IEverythingHost
    {
        private readonly object _gate = new();
        private readonly List<TaskCompletionSource<EverythingHostStatus>> _gates = new();
        public int EnsureCalls { get { lock (_gate) { return _gates.Count; } } }

        public EverythingHostStatus Probe() => EverythingHostStatus.InstalledStopped;

        public Task<EverythingHostStatus> EnsureRunningAsync(
            EverythingStartTrigger trigger, CancellationToken cancellationToken)
        {
            var gate = new TaskCompletionSource<EverythingHostStatus>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate) { _gates.Add(gate); }
            return gate.Task;
        }

        public void Complete(int index, EverythingHostStatus status)
        {
            TaskCompletionSource<EverythingHostStatus> gate;
            lock (_gate) { gate = _gates[index]; }
            gate.TrySetResult(status);
        }

        // Never used by the search pipeline (see FakeHost).
        public Task<bool> RestartAsync() => Task.FromResult(false);
    }

    /// <summary>
    /// Fails the first <c>failures</c> fetches with the IPC error, then
    /// answers — mimics Everything coming back after a restart.
    /// </summary>
    private sealed class FlakySearch : ISearchService
    {
        private int _failures;
        public int Calls;

        public FlakySearch(int failures) => _failures = failures;

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Calls++;
            if (_failures > 0)
            {
                _failures--;
                throw new EverythingQueryException(2);
            }
            return Task.FromResult<IReadOnlyList<SearchResult>>(
                new[] { new SearchResult("hit.txt", Folder + "\\hit.txt", false) });
        }
    }

    public void Dispose()
    {
        try
        {
            AppLogger.Configure(null, AppLogLevel.Information);
            AppLogger.ResetCounters();
        }
        catch { }
    }

    [Fact]
    public async Task NotInstalled_PaintsNeedX64_AndDoesNotSearch()
    {
        // Proven-failure path: the fetch throws IPC-down, the single recovery
        // Ensure confirms NotInstalled, the need-x64 card paints (never
        // "Search error"). The host is checked only because the fetch failed.
        var search = new ThrowingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.NotInstalled };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');

        Assert.Equal(1, search.Calls);
        Assert.True(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);
        Assert.Equal(EverythingHostStatus.NotInstalled, popup.LastStatus);
        Assert.Equal(EverythingStartTrigger.Search, Assert.Single(host.Triggers));
    }

    [Fact]
    public async Task StartFailure_PaintsNeedX64_NotSearchError()
    {
        var search = new ThrowingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.InstalledStopped };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'z');

        Assert.Equal(1, search.Calls);
        Assert.True(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);
        Assert.Equal(EverythingHostStatus.InstalledStopped, popup.LastStatus);
    }

    [Fact]
    public async Task Running_SearchesAsToday()
    {
        var search = new CountingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.Running };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');

        Assert.Equal(1, search.Calls);
        Assert.False(popup.EngineUnavailable);
        Assert.NotEmpty(popup.Results);
        Assert.Equal(EverythingHostStatus.Running, popup.LastStatus);
    }

    [Fact]
    public async Task HealthySearch_NeverTouchesHost_NoPerKeystrokeCheck()
    {
        // Owner policy pin: while the engine answers, no Probe/Ensure runs —
        // not on session start, not per keystroke, not on refresh.
        var search = new CountingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.Running };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');
        await orch.AppendQueryAsync('b');
        await orch.RefreshAsync();

        Assert.Equal(3, search.Calls);
        Assert.Equal(0, host.EnsureCalls);
        Assert.NotEmpty(popup.Results);
    }

    [Fact]
    public async Task KeystrokeBurst_WhileDown_RetriesEnsureWithoutSearchingBlind()
    {
        // Down latch: the first dispatch proves the failure (one fetch + one
        // Ensure); later keystrokes retry Ensure only — no blind searches.
        var search = new ThrowingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.NotInstalled };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');
        await orch.AppendQueryAsync('b');
        await orch.AppendQueryAsync('c');

        Assert.Equal(3, host.EnsureCalls);
        Assert.Equal(1, search.Calls);
        Assert.True(popup.EngineUnavailable);
    }

    [Fact]
    public async Task RetryEnsure_SupersededMidRetry_DiscardsWithoutPaint()
    {
        // Down latch is set by the first failure; the second request enters
        // the retry-Ensure path and is superseded while the Ensure is still
        // open — its late completion must vanish (cancelled), never paint.
        var search = new ThrowingSearch();
        var popup = new RecordingPopup();
        var host = new GatedHost();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        Assert.Equal(1, host.EnsureCalls);
        host.Complete(0, EverythingHostStatus.NotInstalled);
        await first;
        // Give the first request a tick to latch down + paint unavailable.
        for (int i = 0; i < 100 && !popup.EngineUnavailable; i++)
            await Task.Delay(10);
        Assert.True(popup.EngineUnavailable);

        Task second = orch.AppendQueryAsync('b');
        Task third = orch.AppendQueryAsync('c');
        Assert.Equal(3, host.EnsureCalls);

        // The superseded retry completes first: discarded, no paint, no error.
        host.Complete(1, EverythingHostStatus.Running);
        await second;
        Assert.True(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);

        // The current request paints the need-x64 card as usual.
        host.Complete(2, EverythingHostStatus.NotInstalled);
        await third;
        Assert.True(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);
        Assert.Equal(EverythingHostStatus.NotInstalled, popup.LastStatus);
    }

    [Fact]
    public async Task RetryEnsure_RecoveredEngine_RetriesFetchAndRenders()
    {
        // Down latch set by the first failure; by the next keystroke the
        // engine is back — the orchestrator retries the fetch once and the
        // authoritative rows render (no stuck "unavailable" card).
        var search = new FlakySearch(failures: 1);
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.NotInstalled };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');
        Assert.True(popup.EngineUnavailable);

        host.Status = EverythingHostStatus.Running;
        await orch.AppendQueryAsync('b');

        Assert.Equal(2, search.Calls);
        Assert.Equal(2, host.EnsureCalls);
        Assert.False(popup.EngineUnavailable);
        Assert.NotEmpty(popup.Results);
        Assert.Empty(popup.Errors);
    }

    [Fact]
    public async Task RecoveryEnsure_SupersededBeforeCompletion_DiscardsUnavailableCard()
    {
        // Both requests fail their fetch and wait on recovery; the OLDER
        // recovery completes after supersede — its "unavailable" card must be
        // discarded, and only the current request paints.
        var search = new ThrowingSearch();
        var popup = new RecordingPopup();
        var host = new GatedHost();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        Task first = orch.StartSessionAsync(Hwnd, Folder, 'a');
        Task second = orch.AppendQueryAsync('b');
        Assert.Equal(2, host.EnsureCalls);

        host.Complete(0, EverythingHostStatus.InstalledStopped);
        await first;
        Assert.False(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);

        host.Complete(1, EverythingHostStatus.InstalledStopped);
        await second;
        Assert.True(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);
        Assert.Equal(EverythingHostStatus.InstalledStopped, popup.LastStatus);
    }
}
