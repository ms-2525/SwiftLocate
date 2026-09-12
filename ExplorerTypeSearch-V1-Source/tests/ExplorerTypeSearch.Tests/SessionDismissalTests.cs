using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Session-dismissal intents at the production boundary: the EXACT
/// <see cref="SearchOrchestrator"/> methods the controller calls on
/// foreground moves (<c>ForegroundLost</c>) and outside clicks
/// (<c>OutsideClick</c>) end the session, hide the popup, and log the
/// distinguishing reason — and stay silent when idle (both watchers fire
/// into these on every system event, so idle noise would spam the log).
/// Fakes are minimal and local (self-contained fixture per xUnit practice):
/// an instantly-completing search (so sessions render synchronously),
/// an inline invoker, a visibility-tracking popup, and the memory sink.
/// </summary>
[Collection("LoggerSerial")]
public sealed class SessionDismissalTests : IDisposable
{
    private static readonly IntPtr HwndSession = new(0x5E55);
    private const string Folder = @"C:\Dismissal";

    private sealed class InstantSearch : ISearchService
    {
        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>(
                new[] { new SearchResult("alpha.txt", Folder + "\\alpha.txt", false) });
    }

    private sealed class InlineInvoker : IUiInvoker
    {
        public Task<bool> InvokeAsync(Func<bool> render) => Task.FromResult(render());
    }

    private sealed class DismissalPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public bool InsideNextHitTest = true;

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder) => Visible = true;
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public bool QuerySelectionShown;
        public void SetQuerySelection(bool selected) => QuerySelectionShown = selected;
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false) { }
        public void SetError(string message) { }
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => null;
        public bool ContainsScreenPoint(int x, int y) => Visible && InsideNextHitTest;
    }

    private sealed class MemorySink : IAppLogSink
    {
        private readonly object _gate = new();
        private readonly List<AppLogEvent> _events = new();
        public void Emit(AppLogEvent e) { lock (_gate) { _events.Add(e); } }
        public List<AppLogEvent> Snapshot() { lock (_gate) { return new List<AppLogEvent>(_events); } }
        public int Count { get { lock (_gate) { return _events.Count; } } }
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

    private static SearchOrchestrator StartSession(DismissalPopup popup)
    {
        var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());
        // Instant search + inline invoker render synchronously, so the
        // session is populated before this returns — no awaits, no races.
        orch.StartSessionAsync(HwndSession, Folder, 'a');
        return orch;
    }

    private static string? SessionEndReason(MemorySink sink) =>
        sink.Snapshot().Find(e => e.Event == AppLogEvents.SessionEnd)?.Detail;

    [Fact]
    public void ForegroundLost_EndsActiveSession_LogsForeground()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new DismissalPopup();
        using var orch = StartSession(popup);
        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);

        orch.ForegroundLost();

        Assert.False(orch.IsSessionActive);
        Assert.False(popup.Visible);
        Assert.True(WaitForCount(sink, 6));
        Assert.Contains(SessionEndReasons.ForegroundLost, SessionEndReason(sink) ?? string.Empty);
    }

    [Fact]
    public void ForegroundLost_WhenIdle_Silent()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new DismissalPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());

        orch.ForegroundLost();

        Assert.False(popup.Visible);
        Assert.DoesNotContain(sink.Snapshot(), e => e.Event == AppLogEvents.SessionEnd);
    }

    [Fact]
    public void OutsideClick_EndsActiveSession_LogsOutsideClick()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new DismissalPopup();
        using var orch = StartSession(popup);

        orch.OutsideClick();

        Assert.False(orch.IsSessionActive);
        Assert.False(popup.Visible);
        Assert.True(WaitForCount(sink, 6));
        Assert.Contains(SessionEndReasons.OutsideClick, SessionEndReason(sink) ?? string.Empty);
    }

    [Fact]
    public void OutsideClick_WhenIdle_Silent()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new DismissalPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());

        orch.OutsideClick();

        Assert.False(popup.Visible);
        Assert.DoesNotContain(sink.Snapshot(), e => e.Event == AppLogEvents.SessionEnd);
    }
}
