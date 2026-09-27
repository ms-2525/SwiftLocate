using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Panel-view seam. Production is <c>UI.FolderPanelWindow</c>; tests
/// substitute a recording fake so show/hide policy stays deterministic
/// without a live Open/Save window. Coordinates are physical pixels.
/// </summary>
public interface IFolderPanelView
{
    bool IsVisible { get; }
    /// <summary>
    /// Shows the panel at this PHYSICAL screen rect, fitting its content to
    /// the rect. <paramref name="monitorScale"/> is the picker monitor's DPI
    /// scale (physical px per DIP) the placement was computed with, so a
    /// clamped rect reflows instead of clipping.
    /// </summary>
    void ShowAt(double left, double top, double width, double height, double monitorScale);
    void Hide();
    /// <summary>Applies the shared popup-size scale (65–100%).</summary>
    void SetScale(double scale);
    /// <summary>
    /// Window handle, or zero before first show. Lets the controller
    /// recognise its own window on the foreground path (clicks/keys there
    /// belong to the panel, never hide it).
    /// </summary>
    IntPtr Handle { get; }
    /// <summary>Renders the panel query text (the view never edits it).</summary>
    void SetQueryText(string query);
    /// <summary>
    /// Renders the filtered sections: headers with counts, rows with full
    /// paths, the flat highlight index (-1 when empty), an optional footer
    /// sentence (null restores the count line), the current query (empty
    /// state), and the visible count. Pure render; selection and filtering
    /// live in the controller. Must run on the UI thread. Never throws.
    /// </summary>
    void RenderSections(
        IReadOnlyList<FolderPanelSection> sections,
        int selectedFlatIndex,
        string? footerMessage,
        string query,
        int visibleCount);
    /// <summary>
    /// Physical-pixel hit test for the outside-click release rule. False
    /// while hidden or on unresolvable geometry (fail-safe toward release).
    /// </summary>
    bool ContainsPhysicalPoint(int x, int y);
    /// <summary>
    /// Raised when the search bar is clicked: the ONLY way the panel takes
    /// the keyboard. The controller decides (acquire).
    /// </summary>
    event EventHandler? SearchBoxClicked;
    /// <summary>
    /// Raised when a folder row is clicked: the controller jumps the dialog
    /// (same navigation as Quick Switch). Carries the row's full path.
    /// </summary>
    event Action<string>? FolderRowActivated;
    /// <summary>
    /// Renders the add-favourite prompt (open with current text and an
    /// optional plain error, or closed). Must run on the UI thread.
    /// Never throws.
    /// </summary>
    void SetFavouriteEditor(bool open, string text, string? error);
    /// <summary>Raised when the ★ in the Favourites header is clicked.</summary>
    event EventHandler? FavouriteAddRequested;
    /// <summary>Raised by a favourite row's ▲ button. Carries the row path.</summary>
    event Action<string>? FavouriteMoveUpRequested;
    /// <summary>Raised by a favourite row's ▼ button. Carries the row path.</summary>
    event Action<string>? FavouriteMoveDownRequested;
    /// <summary>Raised by a favourite row's × button. Carries the row path.</summary>
    event Action<string>? FavouriteRemoveRequested;
}

/// <summary>
/// Where the panel should appear, or null when it should hide. The work
/// area is the picker's monitor work area (physical pixels); the monitor
/// scale is that monitor's DPI scale (physical px per DIP).
/// </summary>
public readonly record struct FolderPanelPlacement(
    IntPtr DialogHwnd,
    double WorkLeftPx,
    double WorkTopPx,
    double WorkRightPx,
    double WorkBottomPx,
    double MonitorScale);

/// <summary>
/// Window-probe seam for the folder panel. Production is
/// <see cref="LiveFolderPanelProbe"/> (same Win32 reads the controller used
/// inline). Tests substitute a fake so show/hide policy stays deterministic.
/// Never throws past the inner fail-soft (null = hide).
/// </summary>
public interface IFolderPanelProbe
{
    FolderPanelPlacement? TryGetPlacement(IntPtr foregroundHwnd);
}

/// <summary>
/// Production <see cref="IFolderPanelProbe"/>: the foreground window must
/// pass the shared picker gate <see cref="FilePickerEligibility.KindAllows"/>
/// — the same rule the file-list search uses, never a second kind rule: kind
/// from <see cref="FileDialogNavigator.ReadKind"/> plus the common-item
/// address band from <see cref="FileDialogNavigator.HasAddressBand"/>. "?"
/// confirmations, unrecognized <c>#32770</c> boxes without a band (e.g.
/// Excel's Refresh Report), Properties, and normal Explorer windows resolve
/// to hide. The work area + DPI come from that dialog's monitor. Never throws.
/// </summary>
public sealed class LiveFolderPanelProbe : IFolderPanelProbe
{
    public static LiveFolderPanelProbe Instance { get; } = new();

    public FolderPanelPlacement? TryGetPlacement(IntPtr foregroundHwnd)
    {
        try
        {
            IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
            if (root == IntPtr.Zero)
                return null;
            string rootClass = ExplorerContextService.RootClassOf(root);
            if (!ExplorerContextClassifier.IsDialogRootClass(rootClass))
                return null;
            FileDialogKind kind = FileDialogNavigator.ReadKind(root);
            if (!FilePickerEligibility.KindAllows(kind, FileDialogNavigator.HasAddressBand(root)))
                return null;

            IntPtr monitor = NativeMethods.MonitorFromWindow(root, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                monitor = NativeMethods.MonitorFromWindow(IntPtr.Zero, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
            if (monitor == IntPtr.Zero)
                return null;
            var info = new NativeMethods.MONITORINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>(),
            };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info))
                return null;

            double scale = 1.0;
            try
            {
                uint dpi = NativeMethods.GetDpiForWindow(root);
                if (dpi >= 48)
                    scale = dpi / 96.0;
            }
            catch { }

            return new FolderPanelPlacement(
                root,
                info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom,
                scale);
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// Single lifecycle owner for the folder panel: show/hide with the picker
/// window, keyboard ownership, selection, jump and history. OFF is inert:
/// the panel window is not even created, the probe is never consulted, no
/// window is shown, no Explorer visit is recorded and nothing is written —
/// no Explorer reading, no timers, no keyboard changes. The rect comes from
/// <see cref="PopupPlacement.ComputeTaskbarBottomLeft"/> (the one placement
/// owner); this controller only forwards the dialog monitor's work area and
/// the shared popup-size scale. Never throws.
/// </summary>
public sealed class FolderPanelController
{
    /// <summary>Panel width in DIPs at 100% (mirrors the theme token).</summary>
    public const double PanelWidthDip = 448;

    /// <summary>Panel height in DIPs at 100% (mirrors the theme token).</summary>
    public const double PanelHeightDip = 315;

    private readonly Func<IFolderPanelView> _viewFactory;
    private readonly IFolderPanelProbe _probe;
    private readonly Func<double> _getScale;
    private readonly Func<Task<IReadOnlyList<string>>>? _readExplorerFolders;
    private readonly IFileDialogNavigator? _navigator;
    private readonly FolderPanelHistory? _history;
    private readonly FolderPanelFavourites? _favourites;
    private readonly Func<string?>? _readClipboardText;
    private readonly Func<string, bool>? _folderExists;
    private readonly Action? _persist;
    private IFolderPanelView? _view;
    private IntPtr _lastForeground;
    private IntPtr _lastDialog;
    private List<string> _openFolders = new();
    private string? _selectedPath;
    private string? _pendingMessage;
    private int _refreshGen;
    private bool _wasVisible;
    private volatile bool _editorOpen;
    private string _editorText = string.Empty;
    private string? _editorError;
    // Keyboard ownership + query text. Volatile: the hook thread reads both
    // (swallow predicate) while the dispatcher writes them; a stale read
    // only passes a key through (fail-open), never eats one.
    private volatile bool _ownsKeyboard;
    private volatile bool _hasQueryText;
    private string _query = string.Empty;

    public FolderPanelController(
        Func<IFolderPanelView> viewFactory,
        IFolderPanelProbe probe,
        Func<double>? getScale = null,
        Func<Task<IReadOnlyList<string>>>? readExplorerFolders = null,
        IFileDialogNavigator? navigator = null,
        FolderPanelHistory? history = null,
        FolderPanelFavourites? favourites = null,
        Func<string?>? readClipboardText = null,
        Func<string, bool>? folderExists = null,
        Action? persist = null)
    {
        _viewFactory = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _getScale = getScale ?? (() => SearchSettings.DefaultPopupScale);
        _readExplorerFolders = readExplorerFolders;
        _navigator = navigator;
        _history = history;
        _favourites = favourites;
        _readClipboardText = readClipboardText;
        _folderExists = folderExists;
        _persist = persist;
    }

    /// <summary>
    /// The live view, created on first show only — never while disabled.
    /// </summary>
    private IFolderPanelView View
    {
        get
        {
            if (_view is null)
            {
                _view = _viewFactory();
                if (_view is null)
                    throw new InvalidOperationException("Folder panel view factory returned null.");
                _view.SearchBoxClicked += (_, _) => AcquireKeyboard();
                _view.FolderRowActivated += path =>
                {
                    try { _ = JumpAsync(path); } catch { }
                };
                _view.FavouriteAddRequested += (_, _) => OpenFavouriteEditor();
                _view.FavouriteMoveUpRequested += path => MoveFavourite(path, up: true);
                _view.FavouriteMoveDownRequested += path => MoveFavourite(path, up: false);
                _view.FavouriteRemoveRequested += RemoveFavourite;
            }
            return _view;
        }
    }

    /// <summary>True while the panel owns the keyboard (only after a search-bar click). Volatile-read by the hook thread.</summary>
    public bool OwnsKeyboard => _ownsKeyboard;

    /// <summary>True while the add-favourite prompt is open (hook-thread read).</summary>
    public bool EditorOpen => _editorOpen;

    /// <summary>True while the panel query text is non-empty (hook-thread read).</summary>
    public bool HasQueryText => _hasQueryText;

    /// <summary>Current panel query text (dispatcher/tests).</summary>
    public string Query => _query;

    /// <summary>Feature switch, painted from settings by the controller.</summary>
    public bool Enabled { get; private set; }

    /// <summary>
    /// Flips the switch. Turning off hides a visible panel immediately
    /// (a never-shown panel needs no call) and releases the keyboard.
    /// Never throws.
    /// </summary>
    public void SetEnabled(bool enabled)
    {
        try
        {
            Enabled = enabled;
            if (!enabled)
                HidePanel();
        }
        catch { }
    }

    /// <summary>
    /// The search bar was clicked: the ONLY way the panel takes the
    /// keyboard. No-op while disabled. Never throws.
    /// </summary>
    public void AcquireKeyboard()
    {
        try
        {
            if (Enabled)
                _ownsKeyboard = true;
        }
        catch { }
    }

    /// <summary>
    /// Hands the keyboard back to the dialog. Never throws.
    /// </summary>
    public void ReleaseKeyboard()
    {
        try
        {
            _ownsKeyboard = false;
        }
        catch { }
    }

    /// <summary>
    /// Appends a typed character: to the add-favourite prompt while it is
    /// open, else to the panel query (dispatcher path only, after the key
    /// policy consumed it). Repaints and re-filters. Never throws.
    /// </summary>
    public void AppendChar(char character)
    {
        try
        {
            if (!Enabled || !_ownsKeyboard)
                return;
            if (_editorOpen)
            {
                _editorText += character;
                _editorError = null;
                Render();
                return;
            }
            _query += character;
            _hasQueryText = _query.Length != 0;
            _pendingMessage = null;
            try { View.SetQueryText(_query); } catch { }
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Clears the typed text (first Esc); keeps the keyboard. Never throws.
    /// </summary>
    public void ClearQuery()
    {
        try
        {
            _query = string.Empty;
            _hasQueryText = false;
            _pendingMessage = null;
            if (_view is not null)
            {
                try { _view.SetQueryText(_query); } catch { }
            }
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Moves the panel highlight through the visible rows (clamped, no
    /// wrap). Keeps the keyboard. Never throws.
    /// </summary>
    public void MoveHighlight(int delta)
    {
        try
        {
            if (!Enabled || !_ownsKeyboard)
                return;
            var result = CurrentFilter();
            if (result.FlatRows.Count == 0)
                return;
            int index = IndexOfSelected(result);
            index = Math.Clamp(index + delta, 0, result.FlatRows.Count - 1);
            _selectedPath = result.FlatRows[index].Path;
            _pendingMessage = null;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Acts on the highlight: submits the add-favourite prompt while it is
    /// open, else jumps the dialog (same navigation as Quick Switch). No-op
    /// when nothing is highlighted. Never throws.
    /// </summary>
    public void ConfirmSelection()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard)
                return;
            if (_editorOpen)
            {
                SubmitFavouriteEditor();
                return;
            }
            var result = CurrentFilter();
            if (result.FlatRows.Count == 0)
                return;
            int index = IndexOfSelected(result);
            _ = JumpAsync(result.FlatRows[index].Path);
        }
        catch { }
    }

    /// <summary>
    /// Opens the add-favourite prompt (★): empty text, no error, and the
    /// keyboard (typing follows without a second click). No-op while
    /// disabled. Never throws.
    /// </summary>
    public void OpenFavouriteEditor()
    {
        try
        {
            if (!Enabled)
                return;
            _editorOpen = true;
            _editorText = string.Empty;
            _editorError = null;
            _ownsKeyboard = true;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Cancels the add-favourite prompt (Esc): closes without adding. Keeps
    /// the keyboard and the query text. Never throws.
    /// </summary>
    public void CancelFavouriteEditor()
    {
        try
        {
            if (!_editorOpen)
                return;
            _editorOpen = false;
            _editorText = string.Empty;
            _editorError = null;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Deletes the last character of the add-favourite prompt (unmodified
    /// Backspace while it is open; no caret, so edit-from-the-end only).
    /// No-op when the prompt is closed or already empty. Never throws.
    /// </summary>
    public void BackspaceFavouriteEditor()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || !_editorOpen)
                return;
            if (_editorText.Length == 0)
                return;
            _editorText = _editorText.Substring(0, _editorText.Length - 1);
            _editorError = null;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Clears the add-favourite prompt (Delete while it is open; there is no
    /// caret, so Delete clears the whole line). No-op when the prompt is
    /// closed or already empty without an error. Never throws.
    /// </summary>
    public void ClearFavouriteEditor()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || !_editorOpen)
                return;
            if (_editorText.Length == 0 && string.IsNullOrEmpty(_editorError))
                return;
            _editorText = string.Empty;
            _editorError = null;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Submits the add-favourite prompt (Enter): existing folders append at
    /// the end and persist immediately; a wrong path shows a plain message
    /// and stays open; a duplicate adds nothing and says so. Never throws.
    /// </summary>
    public void SubmitFavouriteEditor()
    {
        try
        {
            if (!Enabled || !_editorOpen)
                return;
            var store = _favourites;
            if (store is null)
            {
                _editorError = "Favourites are unavailable right now.";
                Render();
                return;
            }
            Func<string, bool> exists = path =>
            {
                try
                {
                    if (_folderExists is not null)
                        return _folderExists(path);
                    return System.IO.Directory.Exists(path);
                }
                catch
                {
                    return false;
                }
            };
            switch (store.TryAdd(_editorText, exists))
            {
                case FolderPanelFavourites.AddResult.Added:
                    _editorOpen = false;
                    _editorText = string.Empty;
                    _editorError = null;
                    try { _persist?.Invoke(); } catch { }
                    _pendingMessage = "Added to favourites";
                    Render();
                    break;
                case FolderPanelFavourites.AddResult.Duplicate:
                    _editorOpen = false;
                    _editorText = string.Empty;
                    _editorError = null;
                    _pendingMessage = "Already in favourites";
                    Render();
                    break;
                default:
                    _editorError = $"Enter a full folder path, e.g. C:{System.IO.Path.DirectorySeparatorChar}Users{System.IO.Path.DirectorySeparatorChar}You{System.IO.Path.DirectorySeparatorChar}Documents";
                    Render();
                    break;
            }
        }
        catch { }
    }

    /// <summary>
    /// Pastes the clipboard text into the add-favourite prompt (exact Ctrl+V
    /// while it is open). Fail-soft: unreadable or empty clipboard changes
    /// nothing. Never throws.
    /// </summary>
    public void PasteClipboardIntoEditor()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || !_editorOpen)
                return;
            string? text = null;
            try { text = _readClipboardText?.Invoke(); }
            catch { return; }
            if (string.IsNullOrEmpty(text))
                return;
            _editorText += text;
            _editorError = null;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Reorders a favourite one position (▲/▼) and persists immediately.
    /// No-op at the ends or when missing. Never throws.
    /// </summary>
    public void MoveFavourite(string? path, bool up)
    {
        try
        {
            var store = _favourites;
            if (!Enabled || store is null)
                return;
            bool moved = up ? store.MoveUp(path) : store.MoveDown(path);
            if (!moved)
                return;
            try { _persist?.Invoke(); } catch { }
            _pendingMessage = up ? "Moved up" : "Moved down";
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Removes a favourite (×) and persists immediately. No-op when missing.
    /// Never throws.
    /// </summary>
    public void RemoveFavourite(string? path)
    {
        try
        {
            var store = _favourites;
            if (!Enabled || store is null)
                return;
            if (!store.Remove(path))
                return;
            try { _persist?.Invoke(); } catch { }
            _pendingMessage = $"Removed from favourites: {(path ?? string.Empty).Trim()}";
            Render();
        }
        catch { }
    }

    /// <summary>
    /// True when the point lands on the panel (outside-click release rule).
    /// Never throws; unknown geometry reads outside (fail-safe toward
    /// release).
    /// </summary>
    public bool ContainsPoint(int x, int y)
    {
        try
        {
            var view = _view;
            return view is not null && view.ContainsPhysicalPoint(x, y);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when <paramref name="foregroundRoot"/> is the picker's dialog
    /// the panel is showing for, or the panel window itself (hook-thread
    /// swallow gate). Never throws.
    /// </summary>
    public bool IsPanelContext(IntPtr foregroundRoot)
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || foregroundRoot == IntPtr.Zero)
                return false;
            if (foregroundRoot == _lastDialog)
                return true;
            var view = _view;
            return view is not null && view.Handle != IntPtr.Zero && foregroundRoot == view.Handle;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Foreground changed: show the panel bottom-left of the picker's
    /// monitor while a native Open/Save window is in front, hide otherwise.
    /// Interacting with the panel window itself keeps everything (never
    /// hides, never releases the keyboard). Hiding always releases the
    /// keyboard. Disabled: the view is never created and the probe is never
    /// consulted. Never throws.
    /// </summary>
    public void Observe(IntPtr foregroundHwnd)
    {
        try
        {
            _lastForeground = foregroundHwnd;
            if (IsPanelForeground(foregroundHwnd))
                return;
            if (!Enabled)
            {
                HidePanel();
                return;
            }

            FolderPanelPlacement? placement = _probe.TryGetPlacement(foregroundHwnd);
            if (placement is null)
            {
                HidePanel();
                return;
            }

            _lastDialog = placement.Value.DialogHwnd;
            double scale;
            try { scale = SearchSettings.NormalizePopupScale(_getScale()); }
            catch { scale = SearchSettings.DefaultPopupScale; }
            double monitorScale = placement.Value.MonitorScale;
            if (!double.IsFinite(monitorScale) || monitorScale <= 0)
                monitorScale = 1.0;
            // Shared popup-size scale is DIP-side (like the search popup's
            // configured size); the monitor scale is physical-side (inside
            // the placement call) — same split as PositionOnTaskbar.
            double dipW = PanelWidthDip * scale;
            double dipH = PanelHeightDip * scale;
            var (left, top, width, height) = PopupPlacement.ComputeTaskbarBottomLeft(
                dipW, dipH,
                placement.Value.WorkLeftPx, placement.Value.WorkTopPx,
                placement.Value.WorkRightPx, placement.Value.WorkBottomPx,
                monitorScale);
            View.ShowAt(left, top, width, height, monitorScale);
            bool appeared = !_wasVisible;
            Render();
            // Fresh Explorer read on appearance (and after jumps, via
            // JumpAsync): a visible panel keeps its data, never re-reads.
            if (appeared)
                _ = RefreshExplorerAsync(appeared: true);
        }
        catch
        {
            try { if (_view is not null && _view.IsVisible) _view.Hide(); } catch { }
        }
    }

    /// <summary>
    /// Hides the panel (if ever shown), releases the keyboard, drops the
    /// transient footer sentence. Never throws.
    /// </summary>
    private void HidePanel()
    {
        try
        {
            _ownsKeyboard = false;
            _editorOpen = false;
            _editorText = string.Empty;
            _editorError = null;
            _pendingMessage = null;
            _wasVisible = false;
            if (_view is not null && _view.IsVisible)
                _view.Hide();
        }
        catch { }
    }

    /// <summary>
    /// An Explorer visit was recorded by the single visit rule: while the
    /// feature is ON, moves the folder to the top of History, persists
    /// immediately and repaints while visible. While OFF this is a no-op —
    /// the OFF contract (with the panel off the app is today's app) includes
    /// recording nothing and writing nothing. Never throws.
    /// </summary>
    public void OnExplorerVisit(string? folder)
    {
        try
        {
            if (!Enabled)
                return;
            var history = _history;
            if (history is null || !history.RecordVisit(folder))
                return;
            try { _persist?.Invoke(); } catch { }
            if (_view is not null && _view.IsVisible)
                Render();
        }
        catch { }
    }

    /// <summary>
    /// Current filtered state (no render). Single funnel for selection and
    /// rendering so both always agree. Never throws.
    /// </summary>
    private FolderPanelFilterResult CurrentFilter()
    {
        try
        {
            IReadOnlyList<string> favourites = Array.Empty<string>();
            try { favourites = _favourites?.Entries ?? Array.Empty<string>(); }
            catch { favourites = Array.Empty<string>(); }
            IReadOnlyList<string> history = Array.Empty<string>();
            try { history = _history?.Entries ?? Array.Empty<string>(); }
            catch { history = Array.Empty<string>(); }
            return FolderPanelFilter.Apply(_openFolders, favourites, history, _query);
        }
        catch
        {
            return new FolderPanelFilterResult(
                Array.Empty<FolderPanelSection>(),
                Array.Empty<FolderPanelRow>(), 0);
        }
    }

    private int IndexOfSelected(FolderPanelFilterResult result)
    {
        try
        {
            if (_selectedPath is null)
                return 0;
            for (int i = 0; i < result.FlatRows.Count; i++)
            {
                if (string.Equals(result.FlatRows[i].Path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Paints the view from the current state (no data read). Keeps the
    /// highlight on the selected path when still visible, else the first
    /// row. Tracks visibility for the show-transition log (the log itself
    /// fires from <see cref="RefreshExplorerAsync"/> with fresh counts).
    /// No-op before first show (never creates the view to render).
    /// Never throws.
    /// </summary>
    private void Render()
    {
        try
        {
            var view = _view;
            if (view is null)
                return;
            var result = CurrentFilter();
            int index = -1;
            if (result.FlatRows.Count > 0)
            {
                index = IndexOfSelected(result);
                if (index < 0 || index >= result.FlatRows.Count)
                    index = 0;
                _selectedPath = result.FlatRows[index].Path;
            }
            else
            {
                _selectedPath = null;
            }
            try
            {
                view.RenderSections(
                    result.Sections, index, _pendingMessage, _query, result.VisibleCount);
            }
            catch { }
            try { view.SetFavouriteEditor(_editorOpen, _editorText, _editorError); }
            catch { }
            try { _wasVisible = view.IsVisible; } catch { }
        }
        catch { }
    }

    /// <summary>
    /// Re-reads the Explorer folders off the calling thread, then repaints.
    /// Stale refreshes (a newer one started) are dropped. <paramref
    /// name="appeared"/> marks the hidden→shown transition (decided by
    /// <see cref="Observe"/>, which alone knows it): the transition logs the
    /// fresh counts (counts only, never paths). Callers run on the UI thread
    /// and continuations marshal back there (no ConfigureAwait), so the view
    /// is always touched on its own thread. Never throws.
    /// </summary>
    private async Task RefreshExplorerAsync(bool appeared)
    {
        int gen = Interlocked.Increment(ref _refreshGen);
        IReadOnlyList<string> folders = Array.Empty<string>();
        try
        {
            if (_readExplorerFolders is not null)
                folders = await _readExplorerFolders() ?? Array.Empty<string>();
        }
        catch
        {
            folders = Array.Empty<string>();
        }
        try
        {
            if (gen != Volatile.Read(ref _refreshGen))
                return;
            if (!Enabled)
                return;
            _openFolders = folders.ToList();
            Render();
            if (appeared)
            {
                try { AppLogger.PanelShown(_openFolders.Count, CurrentFilter().VisibleCount); }
                catch { }
            }
        }
        catch { }
    }

    /// <summary>
    /// Jumps the dialog to <paramref name="path"/> through the ONE existing
    /// navigation entry point (the same address-bar steering Quick Switch
    /// uses — never Open/Save, never a launch). The blocking steer runs off
    /// the UI thread; post-steps marshal back. On success the dialog shows
    /// the folder (verified inside the steer), the panel stays, the query
    /// clears, the keyboard returns to the dialog, history moves the folder
    /// to the top, and the footer says what happened. Failures are silent:
    /// the dialog keeps working and the panel is unchanged. Never throws.
    /// </summary>
    private async Task JumpAsync(string? path)
    {
        string target = (path ?? string.Empty).Trim();
        try
        {
            if (!Enabled || target.Length == 0)
                return;
            IntPtr dialog = _lastDialog;
            var navigator = _navigator;
            if (dialog == IntPtr.Zero || navigator is null)
                return;
            bool ok = false;
            try { ok = await Task.Run(() => navigator.TryNavigate(dialog, target)); }
            catch { ok = false; }
            if (!Enabled)
                return;
            try { AppLogger.PanelJumped(ok); } catch { }
            if (!ok)
                return;
            try { _history?.RecordVisit(target); } catch { }
            try { _persist?.Invoke(); } catch { }
            _editorOpen = false;
            _editorText = string.Empty;
            _editorError = null;
            ClearQuery();
            ReleaseKeyboard();
            _pendingMessage = $"Switched to {FolderPanelFilter.NameOfPath(target)}";
            Render();
            _ = RefreshExplorerAsync(appeared: false);
        }
        catch { }
    }

    /// <summary>
    /// True when <paramref name="foregroundHwnd"/> resolves to the panel
    /// window itself (our own NOACTIVATE chrome). False while the view was
    /// never created — zero extra work while disabled. Never throws.
    /// </summary>
    private bool IsPanelForeground(IntPtr foregroundHwnd)
    {
        try
        {
            var view = _view;
            if (view is null || foregroundHwnd == IntPtr.Zero)
                return false;
            IntPtr handle = view.Handle;
            if (handle == IntPtr.Zero)
                return false;
            return ExplorerContextService.GetForegroundRoot(foregroundHwnd) == handle;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The shared popup-size slider moved: repaint the panel scale and
    /// re-anchor a visible panel with the same rule. No-op while disabled
    /// (and creates nothing). Never throws.
    /// </summary>
    public void OnScaleChanged()
    {
        try
        {
            if (!Enabled)
                return;
            double scale;
            try { scale = SearchSettings.NormalizePopupScale(_getScale()); }
            catch { scale = SearchSettings.DefaultPopupScale; }
            try { if (_view is not null) _view.SetScale(scale); } catch { }
            if (_lastForeground != IntPtr.Zero)
                Observe(_lastForeground);
        }
        catch { }
    }
}
