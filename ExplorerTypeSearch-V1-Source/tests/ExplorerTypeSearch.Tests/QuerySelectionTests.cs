using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Query-text selection contract (BRD FR-021): exact Ctrl+A while a session
/// is active selects the typed query (hook-swallowed, so Explorer never
/// mass-selects files); typing then REPLACES it, Backspace clears it into
/// the parked empty state (session stays parked, P1-01). Idle Ctrl+A is NOT owned anywhere here —
/// routing/ownership suites pin that it passes through natively.
/// Uses the same instant-search + inline-invoker + visibility-popup fixture
/// shape as the dismissal suite (self-contained per xUnit practice).
/// </summary>
[Collection("LoggerSerial")]
public sealed class QuerySelectionTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0x51E1);
    private const string Folder = @"C:\QuerySelect";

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

    private sealed class SelectionPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public string CurrentQuery = string.Empty;
        public bool QuerySelectionShown;

        bool ISearchPopup.IsVisible => Visible;
        // Mirrors the real popup: ShowFor starts every session visually
        // clean (selection highlight cleared).
        public void ShowFor(IntPtr explorerHwnd, string folder)
        {
            Visible = true;
            QuerySelectionShown = false;
        }
        public void SetQuery(string query) => CurrentQuery = query;
        public bool EmptyQueryShown;
        public void ShowEmptyQuery() => EmptyQueryShown = true;
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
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
        public bool ContainsScreenPoint(int x, int y) => false;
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

    private static SearchOrchestrator StartSession(SelectionPopup popup)
    {
        var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());
        // Instant search + inline invoker render synchronously: the session
        // is populated before this returns — no awaits, no races.
        orch.StartSessionAsync(Hwnd, Folder, 'a');
        return orch;
    }

    [Fact]
    public void SelectQuery_HighlightsQueryText()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);

        orch.SelectQuery();

        Assert.True(popup.QuerySelectionShown);
    }

    [Fact]
    public void SelectQuery_WhenIdle_Silent()
    {
        var popup = new SelectionPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());

        orch.SelectQuery();

        Assert.False(popup.QuerySelectionShown);
        Assert.False(orch.IsSessionActive);
    }

    [Fact]
    public void AppendWhileSelected_ReplacesQuery_ClearsHighlight()
    {
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);
        orch.SelectQuery();

        orch.AppendQueryAsync('z');

        Assert.False(popup.QuerySelectionShown);
        Assert.Equal("z", popup.CurrentQuery);
        Assert.True(orch.IsSessionActive);
    }

    [Fact]
    public void AppendWhileUnselected_ExtendsQuery()
    {
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);

        orch.AppendQueryAsync('b');

        Assert.Equal("ab", popup.CurrentQuery);
        Assert.False(popup.QuerySelectionShown);
    }

    [Fact]
    public void BackspaceWhileSelected_ClearsQuery_ParksSession()
    {
        // FR-011 airtight rule: even selection-clearing Backspace never ends
        // the session — the emptied query parks in "Type to search".
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);
        orch.SelectQuery();

        orch.BackspaceAsync();

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);
        Assert.Equal(string.Empty, popup.CurrentQuery);
        Assert.True(popup.EmptyQueryShown);
        Assert.False(popup.QuerySelectionShown);
    }

    [Fact]
    public void BackspaceToEmpty_ParksSession_TypingResumes()
    {
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);

        orch.BackspaceAsync(); // "a" → "" : parked, alive

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.EmptyQueryShown);
        orch.AppendQueryAsync('q');

        Assert.True(orch.IsSessionActive);
        Assert.Equal("q", popup.CurrentQuery);
    }

    [Fact]
    public void BackspaceOnParkedEmpty_IsSilentNoOp()
    {
        // Hammering Backspace on the parked state can never dismiss: the
        // airtight core of FR-011.
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);
        orch.BackspaceAsync();

        orch.BackspaceAsync();
        orch.BackspaceAsync();

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);
        Assert.Equal(string.Empty, popup.CurrentQuery);
    }

    [Fact]
    public void ClearQuerySelection_CollapsesHighlight_KeepsTextAndSession()
    {
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);
        orch.SelectQuery();

        orch.ClearQuerySelection();

        Assert.True(orch.IsSessionActive);
        Assert.False(popup.QuerySelectionShown);
        Assert.Equal("a", popup.CurrentQuery);
    }

    [Fact]
    public void ClearQuerySelection_WhenUnselectedOrIdle_SilentNoOp()
    {
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);

        orch.ClearQuerySelection(); // unselected: no-op

        Assert.True(orch.IsSessionActive);
        Assert.Equal("a", popup.CurrentQuery);

        using var idle = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());
        idle.ClearQuerySelection(); // idle: never throws, touches nothing
        Assert.False(idle.IsSessionActive);
    }

    [Fact]
    public void NewSession_StartsUnselected()
    {
        var popup = new SelectionPopup();
        using var orch = StartSession(popup);
        orch.SelectQuery();
        orch.Escape();

        orch.StartSessionAsync(Hwnd, Folder, 'q');

        Assert.False(popup.QuerySelectionShown);
        Assert.Equal("q", popup.CurrentQuery);
    }

    private sealed class MemorySink : IAppLogSink
    {
        private readonly object _gate = new();
        private readonly List<AppLogEvent> _events = new();
        public void Emit(AppLogEvent e) { lock (_gate) { _events.Add(e); } }
        public List<AppLogEvent> Snapshot() { lock (_gate) { return new List<AppLogEvent>(_events); } }
    }
}
