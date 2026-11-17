using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Delete-key contract (owner requirement): unmodified Delete recycles the
/// popup's highlighted result, Shift+Delete permanently deletes it,
/// Ctrl+Delete never touches the query. The target is ALWAYS the popup's own
/// <c>SelectedResult</c> — never Explorer's possibly-stale native focus.
/// Delete ENDS the session first (popup hides) so the Shell confirm dialog
/// takes focus; query text is never altered.
/// Uses the shared instant-search + inline-invoker fakes (see TestFakes)
/// plus local selectable-popup and recording-deleter fakes.
/// </summary>
[Collection("LoggerSerial")]
public sealed class DeleteSelectedTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xDE1);

    private readonly List<string> _tempDirs = new();

    private sealed class SelectablePopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public string CurrentQuery = string.Empty;
        public bool QuerySelectionShown;
        public SearchResult? Highlight;

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) => Visible = true;
        public void SetQuery(string query) => CurrentQuery = query;
        public void ShowEmptyQuery() { }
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
        public SearchResult? SelectedResult => Highlight;
        public bool ContainsScreenPoint(int x, int y) => false;
    }

    private sealed class RecordingDeleter : IFileDeleter
    {
        public readonly List<(string Path, bool Permanent)> Calls = new();
        public FileDeletionOutcome Outcome = FileDeletionOutcome.Deleted;
        public FileDeletionOutcome Delete(IntPtr ownerHwnd, string fullPath, bool permanent)
        {
            Calls.Add((fullPath, permanent));
            return Outcome;
        }
    }

    private sealed class CountingSearch : ISearchService
    {
        private readonly IReadOnlyList<SearchResult> _results;
        public int Calls;
        public CountingSearch(IReadOnlyList<SearchResult> results) => _results = results;
        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_results);
        }
    }

    public void Dispose()
    {
        foreach (string dir in _tempDirs)
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
        TestTeardown.DrainLogger();
    }

    /// <summary>
    /// Real scratch dir + real file: DeleteSelectedAsync probes existence
    /// (ghost-row guard), so the highlight must exist on disk. Each test gets
    /// its own dir; Dispose removes them.
    /// </summary>
    private (string Folder, SearchResult Highlight) MakeRealFile(string fileName = "alpha.txt")
    {
        string dir = Directory.CreateTempSubdirectory("SwiftLocateDelete").FullName;
        _tempDirs.Add(dir);
        string full = Path.Combine(dir, fileName);
        File.WriteAllText(full, "scratch");
        return (dir, new SearchResult(fileName, full, false));
    }

    private (SearchOrchestrator Orch, SelectablePopup Popup, RecordingDeleter Deleter, CountingSearch Search)
        StartSession(SearchResult highlight, string folder, bool querySelected = false)
    {
        var popup = new SelectablePopup { Highlight = highlight };
        var deleter = new RecordingDeleter();
        var target = new[] { highlight };
        var search = new CountingSearch(target);
        var orch = new SearchOrchestrator(search, popup, new InlineInvoker(), deleter: deleter);
        orch.StartSessionAsync(Hwnd, folder, 'a');
        search.Calls = 0; // Ignore the start-session dispatch; count refreshes only.
        if (querySelected)
            orch.SelectQuery();
        return (orch, popup, deleter, search);
    }

    [Fact]
    public async Task Delete_DeletesHighlightedPath_Recycle_ClosesSessionForDialog()
    {
        var (folder, highlight) = MakeRealFile();
        var (orch, popup, deleter, search) = StartSession(highlight, folder);
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            var call = Assert.Single(deleter.Calls);
            Assert.Equal(highlight.FullPath, call.Path);
            Assert.False(call.Permanent);
            // Session closed FIRST so the Shell confirm dialog takes focus:
            // no re-query, popup hidden, query text never altered.
            Assert.False(orch.IsSessionActive);
            Assert.False(popup.Visible);
            Assert.Equal(0, search.Calls);
        }
    }

    [Fact]
    public async Task ShiftDelete_PassesPermanentFlag_ClosesSession()
    {
        var (folder, highlight) = MakeRealFile();
        var (orch, popup, deleter, _) = StartSession(highlight, folder);
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: true);

            var call = Assert.Single(deleter.Calls);
            Assert.True(call.Permanent);
            Assert.False(orch.IsSessionActive);
            Assert.False(popup.Visible);
        }
    }

    [Fact]
    public async Task Delete_WithQueryHighlight_StillFileDelete_ClosesSession()
    {
        var (folder, highlight) = MakeRealFile();
        var (orch, popup, deleter, _) = StartSession(highlight, folder, querySelected: true);
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            Assert.Single(deleter.Calls); // still a FILE delete, not a text edit
            Assert.False(orch.IsSessionActive);
            Assert.False(popup.Visible);
        }
    }

    [Fact]
    public async Task Delete_EmptyList_SilentNoOp_SessionStays()
    {
        var (folder, _) = MakeRealFile();
        var popup = new SelectablePopup { Highlight = null };
        var deleter = new RecordingDeleter();
        using var orch = new SearchOrchestrator(
            new InstantSearch(folder, "alpha.txt"), popup, new InlineInvoker(), deleter: deleter);
        await orch.StartSessionAsync(Hwnd, folder, 'a');

        await orch.DeleteSelectedAsync(permanent: false);

        Assert.Empty(deleter.Calls);
        Assert.True(orch.IsSessionActive);
    }

    [Fact]
    public async Task Delete_WhenIdle_SilentNoOp_NeverTouchesDeleter()
    {
        var (folder, _) = MakeRealFile();
        var deleter = new RecordingDeleter();
        using var orch = new SearchOrchestrator(
            new InstantSearch(folder, "alpha.txt"), new SelectablePopup(), new InlineInvoker(), deleter: deleter);

        await orch.DeleteSelectedAsync(permanent: false);
        await orch.DeleteSelectedAsync(permanent: true);

        Assert.Empty(deleter.Calls);
        Assert.False(orch.IsSessionActive);
    }

    [Fact]
    public async Task Delete_StaleTargetOutsideFolder_NeverDeletes_Refreshes()
    {
        // Belt-and-braces over the render guards: a highlight that EXISTS
        // but is no longer a direct child of the bound folder must never be
        // deleted.
        var (_, highlight) = MakeRealFile("other.txt");
        string otherDir = Directory.CreateTempSubdirectory("SwiftLocateBound").FullName;
        _tempDirs.Add(otherDir);
        var (orch, _, deleter, search) = StartSession(highlight, otherDir);
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            Assert.Empty(deleter.Calls);
            Assert.True(orch.IsSessionActive);
            Assert.Equal(1, search.Calls); // ghost re-queried away
        }
    }

    [Fact]
    public async Task Delete_DeeperSubfolderRow_DeletesThatRow()
    {
        // Audit 17/11/2026 (F3): with Include subfolders on, a deeper row is
        // inside the bound folder and must be deleted like a direct child —
        // never refused silently (the refusal jumped the highlight to row 0).
        var (folder, _) = MakeRealFile();
        string deeper = Path.Combine(folder, "2025", "Q1");
        Directory.CreateDirectory(deeper);
        string full = Path.Combine(deeper, "deep.txt");
        File.WriteAllText(full, "scratch");
        var (orch, _, deleter, _) = StartSession(new SearchResult("deep.txt", full, false), folder);
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            Assert.Equal(full, Assert.Single(deleter.Calls).Path);
        }
    }

    [Fact]
    public async Task Delete_SiblingFolderSharingThePrefix_IsStillRefused()
    {
        // "inside" means under the folder plus a separator: D:\Work2 is not
        // inside D:\Work.
        var (folder, _) = MakeRealFile();
        string sibling = folder + "2";
        Directory.CreateDirectory(sibling);
        _tempDirs.Add(sibling);
        string full = Path.Combine(sibling, "near.txt");
        File.WriteAllText(full, "scratch");
        var (orch, _, deleter, _) = StartSession(new SearchResult("near.txt", full, false), folder);
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            Assert.Empty(deleter.Calls);
        }
    }

    [Fact]
    public async Task Delete_UserCancelled_SessionAlreadyClosed_NoRefresh()
    {
        // The session closes BEFORE the Shell dialog shows (so the dialog
        // takes focus); a cancel therefore cannot "keep" anything.
        var (folder, highlight) = MakeRealFile();
        var (orch, popup, deleter, search) = StartSession(highlight, folder);
        deleter.Outcome = FileDeletionOutcome.Cancelled;
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            Assert.Single(deleter.Calls);
            Assert.False(orch.IsSessionActive);
            Assert.False(popup.Visible);
            Assert.Equal(0, search.Calls);
        }
    }

    [Fact]
    public async Task Delete_ShellFailed_SessionAlreadyClosed_NoRefresh()
    {
        var (folder, highlight) = MakeRealFile();
        var (orch, popup, deleter, search) = StartSession(highlight, folder);
        deleter.Outcome = FileDeletionOutcome.Failed;
        using (orch)
        {
            await orch.DeleteSelectedAsync(permanent: false);

            Assert.Single(deleter.Calls);
            Assert.False(orch.IsSessionActive);
            Assert.False(popup.Visible);
            Assert.Equal(0, search.Calls);
        }
    }
}
