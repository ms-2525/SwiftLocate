using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Shared folder-panel test doubles (one owner): a recording panel view and
/// a scripted probe. Used by the controller, keyboard and routing suites so
/// the seam is faked once, never forked per file.
/// </summary>
internal sealed class FakeFolderPanelView : IFolderPanelView
{
    public bool Visible { get; private set; }
    public List<(double Left, double Top, double Width, double Height, double MonitorScale)> Shown { get; } = new();
    public int HideCalls { get; private set; }
    public List<double> Scales { get; } = new();
    public IntPtr Handle { get; set; } = IntPtr.Zero;
    public List<string> QueryTexts { get; } = new();
    public Func<int, int, bool> HitTest { get; set; } = (_, _) => false;
    public List<FolderPanelRender> Renders { get; } = new();
    public List<FolderPanelEditorState> Editors { get; } = new();

    public event EventHandler? SearchBoxClicked;
    public event Action<string>? FolderRowActivated;
    public event EventHandler? FavouriteAddRequested;
    public event Action<string>? FavouriteMoveUpRequested;
    public event Action<string>? FavouriteMoveDownRequested;
    public event Action<string>? FavouriteRemoveRequested;

    bool IFolderPanelView.IsVisible => Visible;

    void IFolderPanelView.ShowAt(double left, double top, double width, double height, double monitorScale)
    {
        Visible = true;
        Shown.Add((left, top, width, height, monitorScale));
    }

    void IFolderPanelView.Hide()
    {
        Visible = false;
        HideCalls++;
    }

    void IFolderPanelView.SetScale(double scale) => Scales.Add(scale);

    IntPtr IFolderPanelView.Handle => Handle;

    void IFolderPanelView.SetQueryText(string query) => QueryTexts.Add(query);

    void IFolderPanelView.RenderSections(
        IReadOnlyList<FolderPanelSection> sections,
        int selectedFlatIndex,
        string? footerMessage,
        string query,
        int visibleCount) =>
        Renders.Add(new FolderPanelRender(
            sections, selectedFlatIndex, footerMessage, query, visibleCount));

    bool IFolderPanelView.ContainsPhysicalPoint(int x, int y) => HitTest(x, y);

    void IFolderPanelView.SetFavouriteEditor(bool open, string text, string? error) =>
        Editors.Add(new FolderPanelEditorState(open, text, error));

    public void RaiseSearchBoxClicked() => SearchBoxClicked?.Invoke(this, EventArgs.Empty);

    public void RaiseFolderRowActivated(string path) => FolderRowActivated?.Invoke(path);

    public void RaiseFavouriteAddRequested() => FavouriteAddRequested?.Invoke(this, EventArgs.Empty);

    public void RaiseFavouriteMoveUpRequested(string path) => FavouriteMoveUpRequested?.Invoke(path);

    public void RaiseFavouriteMoveDownRequested(string path) => FavouriteMoveDownRequested?.Invoke(path);

    public void RaiseFavouriteRemoveRequested(string path) => FavouriteRemoveRequested?.Invoke(path);
}

/// <summary>One recorded panel render (sections + highlight + footer).</summary>
internal sealed record FolderPanelRender(
    IReadOnlyList<FolderPanelSection> Sections,
    int SelectedFlatIndex,
    string? FooterMessage,
    string Query,
    int VisibleCount);

/// <summary>One recorded favourite-editor paint.</summary>
internal sealed record FolderPanelEditorState(bool Open, string Text, string? Error);

/// <summary>Scripted dialog navigator (jump target proof).</summary>
internal sealed class FakeFileDialogNavigator : IFileDialogNavigator
{
    public List<(IntPtr Dialog, string Folder)> Navigations { get; } = new();
    public Func<IntPtr, string, bool> OnNavigate { get; set; } = (_, _) => true;

    public bool TryNavigate(IntPtr dialogHwnd, string folder)
    {
        Navigations.Add((dialogHwnd, folder));
        return OnNavigate(dialogHwnd, folder);
    }

    public string ReadAddressFingerprint(IntPtr dialogHwnd) => "none";
}

/// <summary>Scripted panel probe with a call counter (off-mode proof).</summary>
internal sealed class FakeFolderPanelProbe : IFolderPanelProbe
{
    public int Calls { get; private set; }
    public Func<IntPtr, FolderPanelPlacement?> OnProbe { get; set; } =
        _ => new FolderPanelPlacement(new IntPtr(0xD1A0), 0, 0, 1920, 1080, 1.0);

    public FolderPanelPlacement? TryGetPlacement(IntPtr foregroundHwnd)
    {
        Calls++;
        return OnProbe(foregroundHwnd);
    }
}

/// <summary>
/// Real temp folder on disk (the one visit rule existence-gates).
/// Shared by the visit-contract and composition-root suites.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(), "ets-visit-" + Guid.NewGuid().ToString("N"));

    public string Normalized =>
        Path.Length > 3 ? Path.TrimEnd(System.IO.Path.DirectorySeparatorChar) : Path;

    public TempFolder() => System.IO.Directory.CreateDirectory(Path);

    public void Dispose()
    {
        try { System.IO.Directory.Delete(Path, recursive: true); } catch { }
    }
}
