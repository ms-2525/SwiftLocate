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
}
