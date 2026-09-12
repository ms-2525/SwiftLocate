using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Word-wise deletion contract (BRD FR-011 word chords): exact
/// Ctrl+Backspace eats the word left of the query end, exact Ctrl+Delete
/// eats the word right of the query start (no caret model exists, so the
/// two chords consume from opposite ends). Like Backspace, word deletion
/// NEVER ends the session — an emptied query parks in "Type to search" and
/// typing resumes. Idle chords are NOT owned anywhere here —
/// routing/ownership suites pin that they pass through natively.
/// Uses the same instant-search + inline-invoker + visibility-popup fixture
/// shape as the query-selection suite (self-contained per xUnit practice).
/// </summary>
[Collection("LoggerSerial")]
public sealed class WordDeletionTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xD31);
    private const string Folder = @"C:\WordDelete";

    private sealed class InstantSearch : ISearchService
    {
        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>(
                new[] { new SearchResult("annual report.docx", Folder + "\\annual report.docx", false) });
    }

    private sealed class InlineInvoker : IUiInvoker
    {
        public Task<bool> InvokeAsync(Func<bool> render) => Task.FromResult(render());
    }

    private sealed class WordPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public string CurrentQuery = string.Empty;
        public bool EmptyQueryShown;

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder) => Visible = true;
        public void SetQuery(string query) => CurrentQuery = query;
        public void ShowEmptyQuery() => EmptyQueryShown = true;
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public void SetQuerySelection(bool selected) { }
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

    private sealed class MemorySink : IAppLogSink
    {
        private readonly object _gate = new();
        private readonly List<AppLogEvent> _events = new();
        public void Emit(AppLogEvent e) { lock (_gate) { _events.Add(e); } }
        public List<AppLogEvent> Snapshot() { lock (_gate) { return new List<AppLogEvent>(_events); } }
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

    private static SearchOrchestrator StartMultiWordSession(WordPopup popup)
    {
        var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());
        // Instant search + inline invoker render synchronously: the session
        // is populated before this returns — no awaits, no races.
        orch.StartSessionAsync(Hwnd, Folder, 'a');
        foreach (char ch in "nnual report")
            orch.AppendQueryAsync(ch);
        return orch;
    }

    private static void DrainLogger()
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (AppLogger.PendingCount > 0 && DateTime.UtcNow < deadline)
            Thread.Sleep(20);
    }

    [Fact]
    public async Task CtrlBackspace_DeletesLastWord_KeepsSession()
    {
        var popup = new WordPopup();
        using var orch = StartMultiWordSession(popup);

        await orch.DeleteWordAsync(-1);

        Assert.True(orch.IsSessionActive);
        Assert.Equal("annual ", popup.CurrentQuery);
        Assert.False(popup.EmptyQueryShown);
    }

    [Fact]
    public async Task CtrlBackspace_Repeated_ClearsToParked_ThenResumes()
    {
        var popup = new WordPopup();
        using var orch = StartMultiWordSession(popup);
        await orch.DeleteWordAsync(-1); // "annual "

        await orch.DeleteWordAsync(-1); // "" → parked, session alive

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);
        Assert.Equal(string.Empty, popup.CurrentQuery);
        Assert.True(popup.EmptyQueryShown);

        await orch.AppendQueryAsync('b');

        Assert.True(orch.IsSessionActive);
        Assert.Equal("b", popup.CurrentQuery);
    }

    [Fact]
    public async Task CtrlDelete_DeletesFirstWord_KeepsSession()
    {
        var popup = new WordPopup();
        using var orch = StartMultiWordSession(popup);

        await orch.DeleteWordAsync(1);

        Assert.True(orch.IsSessionActive);
        Assert.Equal("report", popup.CurrentQuery);
        Assert.False(popup.EmptyQueryShown);
    }

    [Fact]
    public async Task CtrlDelete_SingleWord_ClearsToParked()
    {
        var popup = new WordPopup();
        using var orch = StartMultiWordSession(popup);
        await orch.DeleteWordAsync(1); // "report"

        await orch.DeleteWordAsync(1); // "" → parked, session alive

        Assert.True(orch.IsSessionActive);
        Assert.Equal(string.Empty, popup.CurrentQuery);
        Assert.True(popup.EmptyQueryShown);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task SelectedQuery_WordChord_ClearsAll_Parks(int direction)
    {
        // A fully-selected query + word chord clears the whole text
        // (standard behavior) into the parked state — the session stays.
        var popup = new WordPopup();
        using var orch = StartMultiWordSession(popup);
        orch.SelectQuery();

        await orch.DeleteWordAsync(direction);

        Assert.True(orch.IsSessionActive);
        Assert.Equal(string.Empty, popup.CurrentQuery);
        Assert.True(popup.EmptyQueryShown);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task EmptyQuery_WordChord_SilentNoOp_NeverEndsSession(int direction)
    {
        // Parked query + word chord: nothing to delete, and editing keys
        // never dismiss — only Esc/Enter/attention-loss end a session.
        var popup = new WordPopup();
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        using var orch = StartMultiWordSession(popup);
        await orch.DeleteWordAsync(direction); // park it first if needed
        await orch.DeleteWordAsync(-1);
        await orch.DeleteWordAsync(-1);
        await orch.DeleteWordAsync(1);
        await orch.DeleteWordAsync(1);

        Assert.True(orch.IsSessionActive);
        Assert.True(popup.Visible);
        Assert.Equal(string.Empty, popup.CurrentQuery);
        // No session.end may follow: drain every pending emit first (a
        // wrongful end would have been enqueued synchronously above, so an
        // empty drain proves absence deterministically — no sleep-then-hope).
        DrainLogger();
        Assert.Empty(sink.Snapshot().FindAll(e => e.Event == AppLogEvents.SessionEnd));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task Idle_WordChord_Silent(int direction)
    {
        var popup = new WordPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());

        await orch.DeleteWordAsync(direction);

        Assert.False(orch.IsSessionActive);
        Assert.False(popup.Visible);
        Assert.False(popup.EmptyQueryShown);
    }
}
