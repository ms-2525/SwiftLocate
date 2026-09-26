using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// A file-picker search uses the same popup and the same direct-child
/// query. Enter hands the choice to the popup while the session is still
/// a file picker. Delete does not remove a file. Include subfolders
/// does not add deeper rows.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FilePickerSessionTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xF11E);

    public void Dispose() => TestTeardown.DrainLogger();

    private sealed class RecordingPopup : ISearchPopup
    {
        public int Activations;
        public IntPtr ShownHwnd;
        public bool TaskbarPlacement;
        public bool Visible { get; private set; }
        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0)
        {
            TaskbarPlacement = false;
            ShownHwnd = explorerHwnd;
            Visible = true;
        }

        public void ShowForFilePicker(IntPtr dialogHwnd, string folder, long hookTimestamp = 0, long sessionId = 0)
        {
            TaskbarPlacement = true;
            ShownHwnd = dialogHwnd;
            Visible = true;
        }
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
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
        public void ActivateSelected() => Activations++;
        public SearchResult? SelectedResult => new("a.txt", @"C:\Work\a.txt", false);
        public bool ContainsScreenPoint(int x, int y) => false;
    }

    private sealed class DepthSearch : ISearchService
    {
        public int Direct;
        public int Deeper;
        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Direct++;
            return Task.FromResult<IReadOnlyList<SearchResult>>(
                new[] { new SearchResult("a.txt", folder + "\\a.txt", false) });
        }

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            Deeper++;
            return Task.FromResult<IReadOnlyList<SearchResult>>(new[]
            {
                new SearchResult("b.txt", @"C:\Work\sub\b.txt", false) { RelativeDir = @"sub\" },
            });
        }
    }

    private sealed class RecordingDeleter : IFileDeleter
    {
        public int Calls;
        public FileDeletionOutcome Delete(IntPtr ownerHwnd, string fullPath, bool permanent)
        {
            Calls++;
            return FileDeletionOutcome.Deleted;
        }
    }

    [Fact]
    public async Task FilePicker_ShowForUsesTheDialogWindow()
    {
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(@"C:\Work", "a.txt"), popup, new InlineInvoker());
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker, dialogFingerprint: "abc");
        Assert.Equal(Hwnd, popup.ShownHwnd);
        Assert.True(popup.TaskbarPlacement);
        Assert.Equal(SearchSessionKind.FilePicker, orch.SessionKind);
        Assert.Equal("abc", orch.DialogFingerprint);
    }

    [Fact]
    public async Task FilePicker_EnterReachesThePopupWhileTheSessionIsStillAPicker()
    {
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(@"C:\Work", "a.txt"), popup, new InlineInvoker());
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);
        orch.ActivateSelected();
        // The popup delivers the choice to the controller. Ending the session
        // first would clear the picker kind and the file would open.
        Assert.Equal(1, popup.Activations);
        Assert.True(orch.IsSessionActive);
        Assert.Equal(SearchSessionKind.FilePicker, orch.SessionKind);
    }

    [Fact]
    public async Task Explorer_EnterStillActivates()
    {
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(@"C:\Work", "a.txt"), popup, new InlineInvoker());
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a');
        orch.ActivateSelected();
        Assert.Equal(1, popup.Activations);
        Assert.False(popup.TaskbarPlacement);
        Assert.True(orch.IsSessionActive);
    }

    [Fact]
    public async Task FilePicker_DeleteDoesNotCallTheDeleter()
    {
        var deleter = new RecordingDeleter();
        using var orch = new SearchOrchestrator(
            new InstantSearch(@"C:\Work", "a.txt"), new RecordingPopup(), new InlineInvoker(), deleter: deleter);
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);
        await orch.DeleteSelectedAsync(permanent: true);
        Assert.Equal(0, deleter.Calls);
        Assert.True(orch.IsSessionActive);
    }

    [Fact]
    public async Task FilePicker_IgnoresIncludeSubfolders()
    {
        var inner = new DepthSearch();
        var settings = new SearchSettings();
        settings.Subfolders.IncludeSubfolders = true;
        var search = new SubfolderSearchDecorator(inner, settings.Subfolders);
        using var orch = new SearchOrchestrator(search, new RecordingPopup(), new InlineInvoker(), settings: settings);
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);
        Assert.True(inner.Direct > 0);
        Assert.Equal(0, inner.Deeper);
    }

    [Fact]
    public async Task Explorer_IncludeSubfoldersStillAsksForDeeperRows()
    {
        var inner = new DepthSearch();
        var settings = new SearchSettings();
        settings.Subfolders.IncludeSubfolders = true;
        var search = new SubfolderSearchDecorator(inner, settings.Subfolders);
        using var orch = new SearchOrchestrator(search, new RecordingPopup(), new InlineInvoker(), settings: settings);
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a');
        Assert.True(inner.Deeper > 0);
    }
}
