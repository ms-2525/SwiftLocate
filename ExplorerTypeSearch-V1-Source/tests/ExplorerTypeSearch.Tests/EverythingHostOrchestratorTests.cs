using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Orchestrator + host: typed search starts at most via the host, and a
/// missing/failed engine paints the need-x64 sentence instead of
/// "Search error". Existing stale-ordering tests keep AlwaysReady.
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

    private sealed class InlineInvoker : IUiInvoker
    {
        public Task<bool> InvokeAsync(Func<bool> render) => Task.FromResult(render());
    }

    private sealed class RecordingPopup : ISearchPopup
    {
        public bool Visible;
        public bool EngineUnavailable;
        public EverythingHostStatus? LastStatus;
        public readonly List<string> Errors = new();
        public IReadOnlyList<SearchResult> Results = Array.Empty<SearchResult>();

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder) => Visible = true;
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
        var search = new CountingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.NotInstalled };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');

        Assert.Equal(0, search.Calls);
        Assert.True(popup.EngineUnavailable);
        Assert.Empty(popup.Errors);
        Assert.Equal(EverythingHostStatus.NotInstalled, popup.LastStatus);
        Assert.Equal(EverythingStartTrigger.Search, Assert.Single(host.Triggers));
    }

    [Fact]
    public async Task StartFailure_PaintsNeedX64_NotSearchError()
    {
        var search = new CountingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.InstalledStopped };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'z');

        Assert.Equal(0, search.Calls);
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
    public async Task KeystrokeBurst_CallsEnsureRunningEachDispatch_HostOwnsStartOnce()
    {
        var search = new CountingSearch();
        var popup = new RecordingPopup();
        var host = new FakeHost { Status = EverythingHostStatus.NotInstalled };
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), host: host);

        await orch.StartSessionAsync(Hwnd, Folder, 'a');
        await orch.AppendQueryAsync('b');
        await orch.AppendQueryAsync('c');

        Assert.Equal(3, host.EnsureCalls);
        Assert.Equal(0, search.Calls);
        Assert.True(popup.EngineUnavailable);
    }
}
