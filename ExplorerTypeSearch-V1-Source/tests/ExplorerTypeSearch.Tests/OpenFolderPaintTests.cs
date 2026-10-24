using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// A name in the open folder is painted while Everything is still working,
/// including a folder created a moment ago. A late folder read must not
/// cover the list Everything already returned.
/// </summary>
[Collection("LoggerSerial")]
public sealed class OpenFolderPaintTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0x0F01);
    private const string Folder = @"C:\Work";

    public void Dispose() => TestTeardown.DrainLogger();

    [Fact]
    public async Task NewFolder_PaintsBeforeEverythingAnswers()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        var created = new SearchResult("Tax 2026", @"C:\Work\Tax 2026", true);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            openFolder: (_, _, _, _) => new[] { created });

        var pending = orch.StartSessionAsync(Hwnd, Folder, 't');
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal("Tax 2026", Assert.Single(popup.CurrentResults).Name);
        search.Release(new[] { created });
        await pending;
        Assert.Equal("Tax 2026", Assert.Single(popup.CurrentResults).Name);
    }

    [Fact]
    public async Task SameFolder_DoesNotAskEverything()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            openFolder: (_, _, _, _) => new[]
            {
                new SearchResult("Tax 2024.xlsx", @"C:\Work\Tax 2024.xlsx", false),
                new SearchResult("invoice.pdf", @"C:\Work\invoice.pdf", false),
            });

        await orch.StartSessionAsync(Hwnd, Folder, 't');

        Assert.Equal(0, search.Count);
        Assert.Equal("Tax 2024.xlsx", Assert.Single(popup.CurrentResults).Name);
    }

    [Fact]
    public async Task EverythingAnswer_ReplacesTheFolderRead()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        var settings = new SearchSettings();
        settings.Subfolders.IncludeSubfolders = true;
        var created = new SearchResult("Tax 2026", @"C:\Work\Tax 2026", true);
        var indexed = new SearchResult("tax.pdf", @"C:\Work\tax.pdf", false);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), settings: settings,
            openFolder: (_, _, _, _) => new[] { created });

        var pending = orch.StartSessionAsync(Hwnd, Folder, 't');
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));
        search.Release(new[] { indexed, created });
        await pending;

        Assert.Contains(popup.CurrentResults, row => row.Name == "tax.pdf");
    }

    [Fact]
    public async Task EmptyFolder_DoesNotClearTheList()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            openFolder: (_, _, _, _) => Array.Empty<SearchResult>());

        var pending = orch.StartSessionAsync(Hwnd, Folder, 'z');
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(popup.CurrentResults);
        search.Release(Array.Empty<SearchResult>());
        await pending;
    }

    [Fact]
    public async Task Wildcard_DoesNotReadTheFolder()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        int reads = 0;
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            openFolder: (_, _, _, _) =>
            {
                Interlocked.Increment(ref reads);
                return new[] { new SearchResult("a.txt", @"C:\Work\a.txt", false) };
            });

        var pending = orch.StartSessionAsync(Hwnd, Folder, '*');
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));
        search.Release(Array.Empty<SearchResult>());
        await pending;
        Assert.Equal(0, reads);
    }

    [Fact]
    public async Task LateFolderRead_DoesNotCoverEverything()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        var settings = new SearchSettings();
        settings.Subfolders.IncludeSubfolders = true;
        var releaseRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var indexed = new SearchResult("tax.pdf", @"C:\Work\tax.pdf", false);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), settings: settings,
            openFolder: (_, _, _, _) =>
            {
                releaseRead.Task.Wait(TimeSpan.FromSeconds(2));
                return new[] { new SearchResult("Late", @"C:\Work\Late", true) };
            });

        var pending = orch.StartSessionAsync(Hwnd, Folder, 't');
        search.Release(new[] { indexed });
        await pending;
        releaseRead.SetResult();
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal("tax.pdf", Assert.Single(popup.CurrentResults).Name);
    }

    [Fact]
    public async Task OrMode_IsPassedToTheFolderRead()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        var settings = new SearchSettings { MatchMode = SearchMatchMode.Or };
        SearchMatchMode seen = SearchMatchMode.And;
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), settings: settings,
            openFolder: (_, _, _, mode) =>
            {
                seen = mode;
                return new[] { new SearchResult("a.txt", @"C:\Work\a.txt", false) };
            });

        var pending = orch.StartSessionAsync(Hwnd, Folder, 'a');
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));
        search.Release(new[] { new SearchResult("a.txt", @"C:\Work\a.txt", false) });
        await pending;

        Assert.Equal(SearchMatchMode.Or, seen);
    }

    [Fact]
    public async Task FolderPick_PassesFoldersOnly()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        DialogFileTypeFilter? seen = null;
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            fileTypeFilter: _ => DialogFileTypeFilter.FoldersOnly,
            openFolder: (_, _, type, _) =>
            {
                seen = type;
                return new[] { new SearchResult("Clients", @"C:\Work\Clients", true) };
            });

        var pending = orch.StartSessionAsync(
            Hwnd, Folder, 'c', kind: SearchSessionKind.FilePicker);
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Same(DialogFileTypeFilter.FoldersOnly, seen);
        Assert.Equal("Clients", Assert.Single(popup.CurrentResults).Name);
        search.Release(new[] { new SearchResult("Clients", @"C:\Work\Clients", true) });
        await pending;
    }

    [Fact]
    public async Task SubfoldersOn_EverythingStopped_KeepsTheOpenFolderNames()
    {
        var search = new GatedSearch();
        var popup = new RecordingPopup();
        var settings = new SearchSettings();
        settings.Subfolders.IncludeSubfolders = true;
        var tax = new SearchResult("Tax 2024.xlsx", @"C:\Work\Tax 2024.xlsx", false);
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), settings: settings, host: new StoppedHost(),
            openFolder: (_, _, _, _) => new[] { tax });

        var pending = orch.StartSessionAsync(Hwnd, Folder, 't');
        await orch.OpenFolderPaint.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("Tax 2024.xlsx", Assert.Single(popup.CurrentResults).Name);

        search.Fail(new EverythingQueryException(2));
        await pending;

        Assert.Equal("Tax 2024.xlsx", Assert.Single(popup.CurrentResults).Name);
        Assert.False(popup.EngineUnavailable);
        Assert.Equal(1, search.Count);
    }

    private sealed class StoppedHost : IEverythingHost
    {
        public EverythingHostStatus Probe() => EverythingHostStatus.InstalledStopped;

        public Task<EverythingHostStatus> EnsureRunningAsync(
            EverythingStartTrigger trigger, CancellationToken cancellationToken) =>
            Task.FromResult(EverythingHostStatus.InstalledStopped);

        public Task<bool> RestartAsync() => Task.FromResult(false);
    }

    private sealed class GatedSearch : ISearchService
    {
        private readonly TaskCompletionSource<IReadOnlyList<SearchResult>> _gate =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Count { get; private set; }

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Count++;
            return _gate.Task;
        }

        public void Release(IReadOnlyList<SearchResult> results) => _gate.TrySetResult(results);

        public void Fail(Exception error) => _gate.TrySetException(error);
    }

    private sealed class RecordingPopup : ISearchPopup
    {
        public readonly TaskCompletionSource Painted =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Visible { get; private set; }
        public bool EngineUnavailable { get; private set; }
        public IReadOnlyList<SearchResult> CurrentResults = Array.Empty<SearchResult>();

        bool ISearchPopup.IsVisible => Visible;

        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
            Visible = true;

        public void SetQuery(string query) { }

        public void SetSearching(bool searching) { }

        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
        {
            CurrentResults = results;
            if (results.Count > 0)
                Painted.TrySetResult();
        }

        public void SetError(string message) { }
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => CurrentResults.Count > 0 ? CurrentResults[0] : null;
        public bool ContainsScreenPoint(int x, int y) => false;
        public void SetQuerySelection(bool selected) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable()
        {
            EngineUnavailable = true;
            CurrentResults = Array.Empty<SearchResult>();
        }
        public void SetEverythingStatus(EverythingHostStatus status) { }
    }
}
