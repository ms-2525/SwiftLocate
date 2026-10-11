using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// A file-picker search follows what the dialog accepts: the file-type
/// box for Open and Save, folders only for a folder pick. Explorer search
/// does not.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FilePickerTypeSearchTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xF17E);

    public void Dispose() => TestTeardown.DrainLogger();

    private sealed class ListingPopup : ISearchPopup
    {
        public List<string> Names = new();
        public bool Visible { get; private set; }
        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
            Visible = true;
        public void ShowForFilePicker(IntPtr dialogHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
            Visible = true;
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public void SetQuerySelection(bool selected) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false) =>
            Names = results.Select(row => row.Name).ToList();
        public void SetError(string message) { }
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => null;
        public bool ContainsScreenPoint(int x, int y) => false;
    }

    private sealed class MixedSearch : ISearchService
    {
        public int Plain;
        public int Typed;
        public string? Group;
        private static readonly SearchResult[] Rows =
        {
            new("alpha.pdf", @"C:\Work\alpha.pdf", false),
            new("alpha.txt", @"C:\Work\alpha.txt", false),
            new("papers", @"C:\Work\papers", true),
        };

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            Plain++;
            return Task.FromResult<IReadOnlyList<SearchResult>>(Rows);
        }

        public Task<IReadOnlyList<SearchResult>> SearchInFolderAsync(
            string folder, string text, int maxResults, string fileTypeGroup, CancellationToken cancellationToken)
        {
            Typed++;
            Group = fileTypeGroup;
            return Task.FromResult<IReadOnlyList<SearchResult>>(Rows);
        }
    }

    [Fact]
    public async Task FilePicker_PdfBox_ListsThePdfAndTheFolderOnly()
    {
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            fileTypeFilter: _ => DialogFileTypeFilter.Parse("PDF files (*.pdf)"));
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);

        Assert.Equal("<ext:pdf|folder:>", search.Group);
        Assert.Equal(1, search.Typed);
        Assert.Equal(0, search.Plain);
        Assert.Equal(new[] { "alpha.pdf", "papers" }, popup.Names);
    }

    [Fact]
    public async Task FolderPicker_ListsFoldersOnly()
    {
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), fileTypeFilter: _ => DialogFileTypeFilter.FoldersOnly);
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'p', kind: SearchSessionKind.FilePicker);

        Assert.Equal("folder:", search.Group);
        Assert.Equal(1, search.Typed);
        Assert.Equal(0, search.Plain);
        Assert.Equal(new[] { "papers" }, popup.Names);
    }

    [Fact]
    public async Task FolderPicker_TypedFileWord_ListsNothing()
    {
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), fileTypeFilter: _ => DialogFileTypeFilter.FoldersOnly);
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'f', kind: SearchSessionKind.FilePicker);
        foreach (char ch in "ile:")
            await orch.AppendQueryAsync(ch);

        Assert.Equal("folder:", search.Group);
        Assert.Empty(popup.Names);
    }

    [Fact]
    public async Task FilePicker_AllFiles_ListsEveryFile()
    {
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            fileTypeFilter: _ => DialogFileTypeFilter.Parse("All files (*.*)"));
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);

        Assert.Null(search.Group);
        Assert.Equal(0, search.Typed);
        Assert.Equal(new[] { "alpha.pdf", "alpha.txt", "papers" }, popup.Names);
    }

    [Fact]
    public async Task FilePicker_ChangingTheBox_ShowsTheOtherFiles()
    {
        DialogFileTypeFilter filter = DialogFileTypeFilter.Parse("PDF files (*.pdf)");
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), fileTypeFilter: _ => filter);
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);
        int typed = search.Typed;

        await orch.RefreshFileTypeAsync();
        Assert.Equal(typed, search.Typed);
        Assert.Equal(new[] { "alpha.pdf", "papers" }, popup.Names);

        filter = DialogFileTypeFilter.Parse("All files (*.*)");
        await orch.RefreshFileTypeAsync();
        Assert.Equal(new[] { "alpha.pdf", "alpha.txt", "papers" }, popup.Names);
    }

    [Fact]
    public async Task FilePicker_UnreadableFilter_ShowsEveryFile()
    {
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(), fileTypeFilter: _ => throw new InvalidOperationException("gone"));
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker);
        Assert.Equal(new[] { "alpha.pdf", "alpha.txt", "papers" }, popup.Names);
    }

    [Fact]
    public async Task TypedDirectSearch_AsksTheInnerServiceForThatType()
    {
        var inner = new MixedSearch();
        var search = new SubfolderSearchDecorator(inner, new SubfolderSearchOptions());
        await search.SearchDirectTypedAsync(
            @"C:\Work", "a", 20, "<ext:pdf|folder:>", CancellationToken.None);
        Assert.Equal(1, inner.Typed);
        Assert.Equal(0, inner.Plain);
        Assert.Equal("<ext:pdf|folder:>", inner.Group);
    }

    [Fact]
    public async Task Explorer_IgnoresTheFileTypeBox()
    {
        var search = new MixedSearch();
        var popup = new ListingPopup();
        using var orch = new SearchOrchestrator(
            search, popup, new InlineInvoker(),
            fileTypeFilter: _ => DialogFileTypeFilter.Parse("PDF files (*.pdf)"));
        await orch.StartSessionAsync(Hwnd, @"C:\Work", 'a');
        Assert.Equal(0, search.Typed);
        Assert.Equal(new[] { "alpha.pdf", "alpha.txt", "papers" }, popup.Names);
        await orch.RefreshFileTypeAsync();
        Assert.Equal(1, search.Plain);
    }
}
