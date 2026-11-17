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
    /// Applies the persisted base height in DIPs at 100% (user-dragged, or
    /// the <c>FolderPanelHeight</c> theme token when never dragged). The view
    /// multiplies by the current scale like its constructor read. Never throws.
    /// </summary>
    void SetBaseHeight(double baseHeightDip);
    /// <summary>
    /// Raised when the user drags the top border: carries the new base height
    /// in DIPs at 100% (already normalized). The controller persists it.
    /// </summary>
    event Action<double>? PanelHeightChanged;
    /// <summary>
    /// Window handle, or zero before first show. Lets the controller
    /// recognise its own window on the foreground path (clicks/keys there
    /// belong to the panel, never hide it).
    /// </summary>
    IntPtr Handle { get; }
    /// <summary>Renders the panel query text (the view never edits it).</summary>
    void SetQueryText(string query);

    /// <summary>Places the drawn caret on the filter line. Never throws.</summary>
    void SetQueryCaret(int caret, int selectionStart, int selectionLength);
    /// <summary>
    /// Tells the view whether the filter line currently owns the keyboard.
    /// The drawn caret paints only while active (and the favourite prompt is
    /// closed); the prompt's own caret paints only while active and open.
    /// Never throws.
    /// </summary>
    void SetFilterActive(bool active);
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
    /// Raised when the lens options button in the search bar is clicked.
    /// Menu-only: never acquires the keyboard. The controller forwards to
    /// the shared lens menu (owned by the search popup).
    /// </summary>
    event EventHandler? OptionsClicked;
    /// <summary>
    /// Paints the lens button from the Everything host status (same
    /// green/red rule as the search popup's lens). Never throws.
    /// </summary>
    void SetOptionsStatus(EverythingHostStatus status);
    /// <summary>
    /// Raised when a folder row is clicked: the controller jumps the dialog
    /// (same navigation as Quick Switch). Carries the row's full path.
    /// </summary>
    event Action<string>? FolderRowActivated;
    /// <summary>
    /// Renders the Favourites page: every favourite with its two display
    /// switches. Closed restores the normal sections. Must run on the UI
    /// thread. Never throws.
    /// </summary>
    void SetFavouritesPage(bool open, IReadOnlyList<FavouriteEntry> entries);

    /// <summary>
    /// Renders the page's add line (open with current text and an optional
    /// plain error, or closed). Must run on the UI thread. Never throws.
    /// </summary>
    void SetFavouriteEditor(bool open, string text, string? error, int caret = -1, int selectionStart = 0, int selectionLength = 0);

    /// <summary>Raised when the Favourites header's manage button is clicked.</summary>
    event EventHandler? FavouritesManageRequested;

    /// <summary>Raised by the page's Back button or Esc on an empty add line.</summary>
    event EventHandler? FavouritesPageClosed;

    /// <summary>Raised by the page's Add button (Enter is the keyboard path).</summary>
    event EventHandler? FavouriteSubmitRequested;

    /// <summary>Raised by a page row's PANEL switch. Carries the row path.</summary>
    event Action<string>? FavouritePanelVisibilityRequested;

    /// <summary>Raised by a page row's SEARCH switch. Carries the row path.</summary>
    event Action<string>? FavouriteGlobalVisibilityRequested;

    /// <summary>Raised by a page row's ▲ button. Carries the row path.</summary>
    event Action<string>? FavouriteMoveUpRequested;
    /// <summary>Raised by a page row's ▼ button. Carries the row path.</summary>
    event Action<string>? FavouriteMoveDownRequested;
    /// <summary>Raised by a page row's × button. Carries the row path.</summary>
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

    /// <summary>
    /// True when the window in front is a dialog that is not a file picker
    /// yet but might become one (the address band is still being built).
    /// False for question boxes, finished pickers, and every other window.
    /// Never throws.
    /// </summary>
    bool MayStillBecomePicker(IntPtr foregroundHwnd);
}

/// <summary>
/// Which window the folder panel follows. The foreground root when that
/// root is itself an Open/Save window. Otherwise the enabled popup owned
/// by that root, when the popup passes the same picker gate — Alt+Tab back
/// to the program leaves the program in front while its modal file window
/// stays on screen. Zero means hide. Never throws.
/// </summary>
internal static class FolderPanelForeground
{
    public static IntPtr Resolve(
        IntPtr foregroundRoot,
        Func<IntPtr, bool>? isPicker,
        Func<IntPtr, IntPtr>? enabledPopup)
    {
        try
        {
            if (foregroundRoot == IntPtr.Zero || isPicker is null)
                return IntPtr.Zero;
            if (isPicker(foregroundRoot))
                return foregroundRoot;
            if (enabledPopup is null)
                return IntPtr.Zero;
            IntPtr popup = enabledPopup(foregroundRoot);
            if (popup == IntPtr.Zero || popup == foregroundRoot)
                return IntPtr.Zero;
            return isPicker(popup) ? popup : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Which window the next look should use. Alt+Tab reports the switcher
    /// while the program you released onto is already in front; judging the
    /// switcher would hide the panel and never see the file window. A live
    /// window wins. Zero live keeps the reported one. Never throws.
    /// </summary>
    public static IntPtr NextLook(IntPtr reportedHwnd, IntPtr liveForeground)
    {
        try
        {
            return liveForeground != IntPtr.Zero ? liveForeground : reportedHwnd;
        }
        catch
        {
            return reportedHwnd;
        }
    }
}

/// <summary>
/// Production <see cref="IFolderPanelProbe"/>: the window in front must
/// pass the shared picker gate <see cref="FilePickerEligibility.KindAllows"/>
/// — the same rule the file-list search uses, never a second kind rule: kind
/// from <see cref="FileDialogNavigator.ReadKind"/> plus the common-item
/// address band from <see cref="FileDialogNavigator.HasAddressBand"/>. The
/// window in front is the file window itself, or (<see cref="FolderPanelForeground"/>)
/// the program that owns it while that file window is still the enabled popup.
/// <see cref="MayStillBecomePicker"/> is the same window while its address
/// band is still being built (every app's Open/Save — not a program list).
/// "?" confirmations, unrecognized <c>#32770</c> boxes without a band (e.g.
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
            IntPtr picker = FolderPanelForeground.Resolve(root, IsPickerWindow, NativeMethods.GetEnabledPopup);
            if (picker == IntPtr.Zero)
                return null;
            root = picker;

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

    /// <inheritdoc />
    public bool MayStillBecomePicker(IntPtr foregroundHwnd)
    {
        try
        {
            IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
            if (root == IntPtr.Zero)
                return false;
            if (StillOpening(root))
                return true;
            IntPtr popup = NativeMethods.GetEnabledPopup(root);
            if (popup == IntPtr.Zero || popup == root)
                return false;
            return StillOpening(popup);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// A dialog whose address band is not here yet, and whose title is not
    /// a question box. The shared eligibility rule decides. Never throws.
    /// </summary>
    private static bool StillOpening(IntPtr hwnd)
    {
        try
        {
            bool dialog = ExplorerContextClassifier.IsDialogRootClass(
                ExplorerContextService.RootClassOf(hwnd));
            if (!dialog)
                return false;
            return FilePickerEligibility.MayStillBecomePicker(
                FileDialogNavigator.ReadKind(hwnd),
                FileDialogNavigator.HasAddressBand(hwnd),
                true);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The shared picker gate for one top-level window. Non-dialogs fail
    /// before any child walk. Never throws past the caller.
    /// </summary>
    internal static bool IsPickerWindow(IntPtr hwnd)
    {
        string rootClass = ExplorerContextService.RootClassOf(hwnd);
        if (!ExplorerContextClassifier.IsDialogRootClass(rootClass))
            return false;
        return FilePickerEligibility.KindAllows(
            FileDialogNavigator.ReadKind(hwnd),
            FileDialogNavigator.HasAddressBand(hwnd));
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
    /// <summary>
    /// How many times to look again while a file window is still opening.
    /// Some apps show the Open or Save window before the address band
    /// exists; one look at that instant would miss every such window.
    /// </summary>
    internal const int PickerSettleAttempts = 10;

    /// <summary>Gap between those looks, in milliseconds. Ten looks is about a second.</summary>
    internal const int PickerSettleDelayMs = 100;

    /// <summary>
    /// How many settle looks follow a dialog park (same 100ms cadence as
    /// <see cref="PickerSettleDelayMs"/> — about a second). Each look is one
    /// guarded <see cref="IDialogBesidePanel.Place"/> with reclaim on: the
    /// app's opening layout (back to the pre-park rect, or any other spot
    /// that is not a drag) is put beside the panel again. A later look still
    /// re-parks only a jump back to the pre-park rect, however late (owner
    /// decision 2026-10-11). Stops early when the panel hides, switches
    /// dialog, or is turned off, so a panel-off restore is never re-parked.
    /// </summary>
    internal const int DialogSettleHops = 10;

    /// <summary>Panel width in DIPs at 100% (mirrors the theme token).</summary>
    public const double PanelWidthDip = 448;

    /// <summary>Panel height in DIPs at 100% (mirrors the theme token).</summary>
    public const double PanelHeightDip = 473;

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
    private double? _panelHeightDip;
    private readonly Action<Action> _scheduleRecheck;
    private readonly Func<IntPtr> _liveForeground;
    private readonly Func<IntPtr, IntPtr> _ownerOf;
    private readonly IDialogBesidePanel _dialogs;
    private readonly SynchronizationContext? _ui;
    private int _watchGen;
    private int _watchAttempts;
    private IFolderPanelView? _view;
    private IntPtr _lastForeground;
    private IntPtr _lastDialog;
    // The window that owns _lastDialog, captured while it is alive. A picker
    // we open ourselves is owned by Global Search, so this handle names the
    // window that comes back when that picker closes (see ObserveOwnWindow).
    private IntPtr _lastDialogOwner;
    private List<string> _openFolders = new();
    private string? _selectedPath;
    private FolderPanelSectionKind? _selectedKind;
    private int _selectedIndex;
    private string? _pendingMessage;
    private int _refreshGen;
    private bool _wasVisible;
    private bool _parkPending;
    private double _shownLeft;
    private double _shownTop;
    private double _shownWidth;
    private double _shownHeight;
    private volatile bool _favouritesPageOpen;
    private TextLineEditor _editor = TextLineEditor.Empty;
    private string? _editorError;
    // Keyboard ownership + query text. Volatile: the hook thread reads both
    // (swallow predicate) while the dispatcher writes them; a stale read
    // only passes a key through (fail-open), never eats one.
    private volatile bool _ownsKeyboard;
    private volatile bool _hasQueryText;
    private TextLineEditor _filter = TextLineEditor.Empty;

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
        Action? persist = null,
        double? panelHeightDip = null,
        Action<Action>? scheduleRecheck = null,
        Func<IntPtr>? liveForeground = null,
        IDialogBesidePanel? dialogPlacement = null,
        Func<IntPtr, IntPtr>? ownerOf = null)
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
        _panelHeightDip = FolderPanelSettings.NormalizePanelHeight(panelHeightDip);
        _ui = SynchronizationContext.Current;
        _scheduleRecheck = scheduleRecheck ?? ScheduleRecheck;
        _liveForeground = liveForeground ?? (() => NativeMethods.GetForegroundWindow());
        _ownerOf = ownerOf ?? NativeMethods.GetOwner;
        _dialogs = dialogPlacement ?? new DialogBesidePanel();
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
                _view.OptionsClicked += (_, _) =>
                {
                    // The lens menu is about to take the keyboard.
                    ReleaseKeyboard();
                    try { OptionsClicked?.Invoke(this, EventArgs.Empty); } catch { }
                };
                _view.FolderRowActivated += path =>
                {
                    try { _ = JumpAsync(path); } catch { }
                };
                _view.FavouritesManageRequested += (_, _) => OpenFavouritesPage();
                _view.FavouritesPageClosed += (_, _) => CloseFavouritesPage();
                _view.FavouriteSubmitRequested += (_, _) => SubmitFavouriteEditor();
                _view.FavouritePanelVisibilityRequested += ToggleFavouritePanel;
                _view.FavouriteGlobalVisibilityRequested += ToggleFavouriteGlobalSearch;
                _view.FavouriteMoveUpRequested += path => MoveFavourite(path, up: true);
                _view.FavouriteMoveDownRequested += path => MoveFavourite(path, up: false);
                _view.FavouriteRemoveRequested += RemoveFavourite;
                _view.PanelHeightChanged += OnPanelHeightChanged;
                try { _view.SetBaseHeight(EffectivePanelHeightDip()); } catch { }
                try { _view.SetOptionsStatus(_optionsStatus); } catch { }
            }
            return _view;
        }
    }

    /// <summary>
    /// Effective base panel height in DIPs at 100%: the user-dragged value
    /// when one was persisted, else the <c>PanelHeightDip</c> factory default
    /// (mirrors the theme token). Single height-math owner with
    /// <see cref="SetPanelHeight"/>.
    /// </summary>
    public double EffectivePanelHeightDip() =>
        FolderPanelSettings.NormalizePanelHeight(_panelHeightDip) ?? PanelHeightDip;

    /// <summary>
    /// User-dragged base height (null while never dragged). The composition
    /// root copies this into settings on persist. Never throws.
    /// </summary>
    public double? PanelHeightSetting => _panelHeightDip;

    /// <summary>
    /// Applies a user-dragged base height: normalizes, stores, pushes to the
    /// live view, and persists through the shared funnel. No-op while
    /// disabled (and creates nothing). Never throws.
    /// </summary>
    public void SetPanelHeight(double baseHeightDip)
    {
        try
        {
            double? normalized = FolderPanelSettings.NormalizePanelHeight(baseHeightDip);
            if (normalized is null || !Enabled)
                return;
            _panelHeightDip = normalized;
            try { if (_view is not null) _view.SetBaseHeight(normalized.Value); } catch { }
            try { _persist?.Invoke(); } catch { }
        }
        catch { }
    }

    private void OnPanelHeightChanged(double baseHeightDip)
    {
        try { SetPanelHeight(baseHeightDip); } catch { }
    }

    /// <summary>True while the panel owns the keyboard (only after a search-bar click). Volatile-read by the hook thread.</summary>
    public bool OwnsKeyboard => _ownsKeyboard;

    /// <summary>True while the Favourites page is open (hook-thread read).</summary>
    public bool EditorOpen => _favouritesPageOpen;

    /// <summary>True while the panel query text is non-empty (hook-thread read).</summary>
    public bool HasQueryText => _hasQueryText;

    /// <summary>Current panel query text (dispatcher/tests).</summary>
    public string Query => _filter.Text;

    /// <summary>Feature switch, painted from settings by the controller.</summary>
    public bool Enabled { get; private set; }

    /// <summary>
    /// Raised when the panel's lens button is clicked. The view never opens
    /// a menu itself — AppController shows the shared lens menu. Never throws
    /// past the subscriber.
    /// </summary>
    public event EventHandler? OptionsClicked;

    /// <summary>
    /// Raised after a favourites-page action changed the shared list or a
    /// flag, so the composition root can repaint Global Search. Never throws
    /// past the subscriber.
    /// </summary>
    public event EventHandler? FavouritesChanged;

    private EverythingHostStatus _optionsStatus = EverythingHostStatus.NotInstalled;

    /// <summary>
    /// Paints the panel lens button from the Everything host status (same
    /// green/red rule as the search popup's lens). Stored for lazy-created
    /// views; no-op past the paint. Never throws.
    /// </summary>
    public void SetOptionsStatus(EverythingHostStatus status)
    {
        try
        {
            _optionsStatus = status;
            if (_view is not null)
                _view.SetOptionsStatus(status);
        }
        catch { }
    }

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
            {
                try { _dialogs.Restore(); } catch { }
                HidePanel();
            }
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
            SyncCaretActive();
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
            SyncCaretActive();
        }
        catch { }
    }

    private void SyncCaretActive()
    {
        try
        {
            var view = _view;
            if (view is not null)
                view.SetFilterActive(_ownsKeyboard);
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
            if (_favouritesPageOpen)
            {
                _editor = _editor.Insert(character);
                _editorError = null;
                RenderEditorOnly();
                return;
            }
            _filter = _filter.Insert(character);
            _hasQueryText = _filter.Text.Length != 0;
            _pendingMessage = null;
            PaintFilter();
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Deletes the last character of the panel filter. No-op when the
    /// filter is empty, when the favourite prompt is open, or when the
    /// panel does not own the keyboard. Never throws.
    /// </summary>
    public void BackspaceQuery()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || _favouritesPageOpen)
                return;
            var next = _filter.Backspace();
            if (next.Text == _filter.Text && next.Caret == _filter.Caret)
                return;
            _filter = next;
            _hasQueryText = _filter.Text.Length != 0;
            _pendingMessage = null;
            PaintFilter();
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
            _filter = TextLineEditor.Empty;
            _hasQueryText = false;
            _pendingMessage = null;
            if (_view is not null)
                PaintFilter();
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
            if (!Enabled || !_ownsKeyboard || _favouritesPageOpen)
                return;
            var result = CurrentFilter();
            if (result.FlatRows.Count == 0)
                return;
            int index = IndexOfSelected(result);
            index = Math.Clamp(index + delta, 0, result.FlatRows.Count - 1);
            _selectedIndex = index;
            _selectedPath = result.FlatRows[index].Path;
            _selectedKind = result.FlatRows[index].Kind;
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
            if (_favouritesPageOpen)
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
    /// Opens the Favourites page: empty add line, no error, and the keyboard
    /// (typing follows without a second click). No-op while disabled.
    /// Never throws.
    /// </summary>
    public void OpenFavouritesPage()
    {
        try
        {
            if (!Enabled)
                return;
            _favouritesPageOpen = true;
            _editor = TextLineEditor.Empty;
            _editorError = null;
            _ownsKeyboard = true;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Closes the Favourites page and returns to the filtered list. Keeps the
    /// keyboard and the query text. Never throws.
    /// </summary>
    public void CloseFavouritesPage()
    {
        try
        {
            if (!_favouritesPageOpen)
                return;
            _favouritesPageOpen = false;
            _editor = TextLineEditor.Empty;
            _editorError = null;
            Render();
        }
        catch { }
    }

    /// <summary>
    /// Esc while the Favourites page is open: clears the add line when it has
    /// text, else closes the page. Never throws.
    /// </summary>
    public void CancelFavouriteEditor()
    {
        try
        {
            if (!_favouritesPageOpen)
                return;
            if (_editor.Text.Length != 0 || !string.IsNullOrEmpty(_editorError))
            {
                _editor = TextLineEditor.Empty;
                _editorError = null;
                RenderEditorOnly();
                return;
            }
            CloseFavouritesPage();
        }
        catch { }
    }

    /// <summary>
    /// Deletes before the caret in the add-favourite prompt.
    /// No-op when the prompt is closed. Never throws.
    /// </summary>
    public void BackspaceFavouriteEditor()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || !_favouritesPageOpen)
                return;
            var next = _editor.Backspace();
            if (next.Text == _editor.Text && next.Caret == _editor.Caret)
                return;
            _editor = next;
            _editorError = null;
            RenderEditorOnly();
        }
        catch { }
    }

    private void PaintFilter()
    {
        try
        {
            View.SetQueryText(_filter.Text);
            View.SetQueryCaret(_filter.Caret, _filter.SelectionStart, _filter.SelectionLength);
        }
        catch { }
    }

    private void EditActive(Func<TextLineEditor, TextLineEditor> edit, bool refilter)
    {
        try
        {
            if (!Enabled || !_ownsKeyboard)
                return;
            if (_favouritesPageOpen)
            {
                var next = edit(_editor);
                if (next.Text == _editor.Text && next.Caret == _editor.Caret && next.Anchor == _editor.Anchor)
                    return;
                _editor = next;
                _editorError = null;
                RenderEditorOnly();
                return;
            }
            var filtered = edit(_filter);
            if (filtered.Text == _filter.Text && filtered.Caret == _filter.Caret && filtered.Anchor == _filter.Anchor)
                return;
            bool textChanged = filtered.Text != _filter.Text;
            _filter = filtered;
            _hasQueryText = _filter.Text.Length != 0;
            if (textChanged)
                _pendingMessage = null;
            PaintFilter();
            if (refilter || textChanged)
                Render();
        }
        catch { }
    }

    /// <summary>Edits the open line: the favourite prompt, or the filter.</summary>
    public void DeleteChar() => EditActive(line => line.Delete(), refilter: true);

    /// <summary>Moves the caret in the open line. Shift keeps the selection anchor.</summary>
    public void MoveCaret(TextCaretMove move, bool extend) =>
        EditActive(line => line.Move(move, extend), refilter: false);

    /// <summary>Selects the whole open line.</summary>
    public void SelectAll() => EditActive(line => line.SelectAll(), refilter: false);

    /// <summary>Deletes a word in the open line.</summary>
    public void DeleteWord(bool forward) =>
        EditActive(line => forward ? line.DeleteWordForward() : line.DeleteWordBackward(), refilter: true);

    /// <summary>
    /// Clears the add-favourite prompt (Delete while it is open; the drawn
    /// caret stays at the end, so Delete clears the whole line). No-op when the prompt is
    /// closed or already empty without an error. Never throws.
    /// </summary>
    public void ClearFavouriteEditor()
    {
        try
        {
            if (!Enabled || !_ownsKeyboard || !_favouritesPageOpen)
                return;
            if (_editor.Text.Length == 0 && string.IsNullOrEmpty(_editorError))
                return;
            _editor = TextLineEditor.Empty;
            _editorError = null;
            RenderEditorOnly();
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
            if (!Enabled || !_favouritesPageOpen)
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
            string typed = _editor.Text;
            switch (store.TryAdd(typed, exists))
            {
                case FolderPanelFavourites.AddResult.Added:
                    _editor = TextLineEditor.Empty;
                    _editorError = null;
                    _pendingMessage = "Added to favourites";
                    try { _persist?.Invoke(); } catch { }
                    Render();
                    RaiseFavouritesChanged();
                    break;
                case FolderPanelFavourites.AddResult.Duplicate:
                    _editorError = "That folder is already in favourites.";
                    Render();
                    break;
                default:
                    _editorError = typed.Trim().Length == 0
                        ? $"Enter a full folder path, e.g. C:{System.IO.Path.DirectorySeparatorChar}Users{System.IO.Path.DirectorySeparatorChar}You{System.IO.Path.DirectorySeparatorChar}Documents"
                        : "That folder was not found.";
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
            if (!Enabled || !_ownsKeyboard || !_favouritesPageOpen)
                return;
            string? text = null;
            try { text = _readClipboardText?.Invoke(); }
            catch { return; }
            if (string.IsNullOrEmpty(text))
                return;
            _editor = _editor.Insert(text);
            _editorError = null;
            RenderEditorOnly();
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
            RaiseFavouritesChanged();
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
            RaiseFavouritesChanged();
        }
        catch { }
    }

    /// <summary>
    /// Flips a favourite's folder-panel switch from the page, persists, and
    /// tells the other surface to repaint. No-op when missing. Never throws.
    /// </summary>
    public void ToggleFavouritePanel(string? path)
    {
        try
        {
            var store = _favourites;
            if (!Enabled || store is null || !store.TogglePanel(path))
                return;
            try { _persist?.Invoke(); } catch { }
            Render();
            RaiseFavouritesChanged();
        }
        catch { }
    }

    /// <summary>
    /// Flips a favourite's Global Search switch from the page, persists, and
    /// tells the other surface to repaint. No-op when missing. Never throws.
    /// </summary>
    public void ToggleFavouriteGlobalSearch(string? path)
    {
        try
        {
            var store = _favourites;
            if (!Enabled || store is null || !store.ToggleGlobalSearch(path))
                return;
            try { _persist?.Invoke(); } catch { }
            Render();
            RaiseFavouritesChanged();
        }
        catch { }
    }

    private void RaiseFavouritesChanged()
    {
        try { FavouritesChanged?.Invoke(this, EventArgs.Empty); } catch { }
    }

    /// <summary>
    /// Repaints the visible panel after the shared display settings changed
    /// elsewhere (for example the Global Search history switch). Never
    /// creates the view and never throws.
    /// </summary>
    public void RefreshDisplayOptions()
    {
        try
        {
            if (Enabled && _view is not null)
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
    /// monitor while a native Open/Save window is in front (the file window
    /// itself, or the program that owns it while that window stays up),
    /// hide otherwise.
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
            int gen = Interlocked.Increment(ref _watchGen);
            _watchAttempts = 0;
            ApplyWatch(foregroundHwnd, gen);
        }
        catch
        {
            try { if (_view is not null && _view.IsVisible) _view.Hide(); } catch { }
        }
    }

    /// <summary>
    /// Foreground look for a window this program owns. Our own chrome is
    /// never a search surface and never starts a panel — except one window:
    /// the file picker WE open (Browse on a Global Search settings or list
    /// page) is a real Open window, and the panel follows it exactly like
    /// any other program's, sitting above Global Search while the picker
    /// sits above the panel. When that picker closes, its owner (Global
    /// Search) comes back; the panel hides then instead of floating over it.
    /// Any other own window in front — the lens menu, the tray menu, the
    /// Features card, the Snippets page — leaves a panel that belongs to
    /// another program's picker exactly as it was. OFF stays inert and
    /// consults nothing. Never throws.
    /// </summary>
    public void ObserveOwnWindow(IntPtr foregroundHwnd)
    {
        try
        {
            if (!Enabled)
                return;
            // The probe answer is the picker gate itself: it resolves the
            // window in front, or the enabled popup that window owns, with
            // the same rule other programs' Open/Save windows use.
            FolderPanelPlacement? placement = null;
            try { placement = _probe.TryGetPlacement(foregroundHwnd); }
            catch { placement = null; }
            if (placement is not null)
            {
                Observe(foregroundHwnd);
                return;
            }
            // Our own picker can come front before its address band exists;
            // hand it to the same late-band recheck another program's picker
            // gets (audit 17/11/2026, E2). Only an unfinished dialog says yes,
            // so the lens menu, Features card and Snippets page never do.
            bool mayStillOpen = false;
            try { mayStillOpen = _probe.MayStillBecomePicker(foregroundHwnd); }
            catch { mayStillOpen = false; }
            if (mayStillOpen)
            {
                Observe(foregroundHwnd);
                return;
            }
            // Our own non-picker window (menu, Features card, Snippets page)
            // is not the panel's keyboard surface any more.
            if (_ownsKeyboard)
                ReleaseKeyboard();
            if (!_wasVisible || _lastDialog == IntPtr.Zero)
                return;
            IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
            if (root == IntPtr.Zero)
                return;
            // Only the picker's own owner ends the panel. A menu or another
            // surface of ours that comes front while the picker is still up
            // must never hide it (and so put the picker back).
            if (_lastDialogOwner != IntPtr.Zero && root == _lastDialogOwner)
                HidePanel();
        }
        catch { }
    }

    /// <summary>
    /// One look at the window actually in front. The foreground notice can
    /// name the Alt+Tab switcher after the file window is already there;
    /// judging that notice would hide the panel and show it again a moment
    /// later. A file window that is still opening (no address band yet) is
    /// looked at again, on the UI thread, until it becomes a picker or the
    /// short wait ends. A newer foreground cancels the older wait. A window
    /// that is not a file window hides immediately. The same file window
    /// already showing in the same place is left alone. Never throws.
    /// </summary>
    private void ApplyWatch(IntPtr foregroundHwnd, int gen)
    {
        try
        {
            if (gen != Volatile.Read(ref _watchGen))
                return;
            if (IsPanelForeground(foregroundHwnd))
                return;
            if (!Enabled)
            {
                HidePanel();
                return;
            }

            IntPtr look = LiveLook(foregroundHwnd);
            if (look != foregroundHwnd && IsPanelForeground(look))
                return;

            FolderPanelPlacement? placement = _probe.TryGetPlacement(look);
            // Folder-Panel-Spec: a foreground change to anything that is not
            // this picker (or the program that owns it) releases the keyboard.
            // Keeping it would append the owner's typing to the panel filter
            // and still let Enter/Esc reach the dialog.
            if (_ownsKeyboard && (placement is null || placement.Value.DialogHwnd != _lastDialog))
                ReleaseKeyboard();
            if (placement is null)
            {
                HidePanel();
                // One miss is not the end. The switcher can still be the
                // window in front, and a file window can appear before its
                // address band exists. Only a dialog that can still BECOME a
                // picker is looked at again — a finished question box or any
                // other window is never re-examined.
                bool mayStillOpen = false;
                // The live window, not the reported one: a late Alt+Tab
                // notice can name the switcher while the picker's band is
                // still being built. Every look uses the window in front.
                try { mayStillOpen = _probe.MayStillBecomePicker(look); }
                catch { mayStillOpen = false; }
                if (mayStillOpen && _watchAttempts < PickerSettleAttempts)
                {
                    _watchAttempts++;
                    int attemptGen = gen;
                    IntPtr live = look;
                    _scheduleRecheck(() => ApplyWatch(live, attemptGen));
                }
                return;
            }

            _watchAttempts = 0;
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
            double dipH = EffectivePanelHeightDip() * scale;
            var (left, top, width, height) = PopupPlacement.ComputeTaskbarBottomLeft(
                dipW, dipH,
                placement.Value.WorkLeftPx, placement.Value.WorkTopPx,
                placement.Value.WorkRightPx, placement.Value.WorkBottomPx,
                monitorScale);
            IntPtr dialog = placement.Value.DialogHwnd;
            // Already on screen for this file window: leave the pixels alone
            // (no re-render) — except one guarded Place: it re-parks an
            // app-undone move (however late) and otherwise no-ops silently,
            // so a foreground flicker can still correct a jump-back while a
            // user drag is never touched.
            if (_wasVisible && _view is not null && _view.IsVisible
                && dialog == _lastDialog
                && _shownLeft == left && _shownTop == top
                && _shownWidth == width && _shownHeight == height)
            {
                bool parked = true;
                try
                {
                    parked = _dialogs.Place(
                        dialog,
                        left + width,
                        placement.Value.WorkLeftPx, placement.Value.WorkTopPx,
                        placement.Value.WorkRightPx, placement.Value.WorkBottomPx,
                        monitorScale);
                }
                catch { parked = true; }
                if (!parked)
                    HidePanel();
                else
                    RaiseFileWindow(dialog);
                return;
            }

            _lastDialog = dialog;
            try { _lastDialogOwner = _ownerOf(dialog); } catch { _lastDialogOwner = IntPtr.Zero; }
            _shownLeft = left;
            _shownTop = top;
            _shownWidth = width;
            _shownHeight = height;
            bool firstParked = true;
            try
            {
                firstParked = _dialogs.Place(
                    dialog,
                    left + width,
                    placement.Value.WorkLeftPx, placement.Value.WorkTopPx,
                    placement.Value.WorkRightPx, placement.Value.WorkBottomPx,
                    monitorScale);
            }
            catch { firstParked = true; }
            if (!firstParked)
            {
                _wasVisible = false;
                _parkPending = true;
                try { if (_view is not null && _view.IsVisible) _view.Hide(); } catch { }
                SettleDialog(
                    dialog,
                    left + width,
                    placement.Value.WorkLeftPx, placement.Value.WorkTopPx,
                    placement.Value.WorkRightPx, placement.Value.WorkBottomPx,
                    monitorScale,
                    DialogSettleHops);
                return;
            }
            View.ShowAt(left, top, width, height, monitorScale);
            // The panel is topmost. Show() lands it above the file window,
            // so the raise has to happen after the show or the dialog opens
            // behind the panel (ZCode Select Folder 2026-11-10).
            RaiseFileWindow(dialog);
            // Visible from here on (Render re-confirms from the view): the
            // settle ticks below — synchronous under test schedulers — must
            // see the shown state, not the pre-show one. Appearance is
            // decided from the pre-show state above.
            bool appeared = !_wasVisible;
            _wasVisible = true;
            _parkPending = false;
            try
            {
                // Some apps reposition their own dialog just after it shows
                // — or much later (centering/restore racing the foreground
                // notice — the move above reports success yet the window
                // sits at its old spot). The settle schedule puts an opening
                // layout back beside the panel (any spot, unless the user is
                // dragging). A later look re-parks only a jump back to the
                // pre-park rect, so a drag always wins after the opening.
                SettleDialog(
                    dialog,
                    left + width,
                    placement.Value.WorkLeftPx, placement.Value.WorkTopPx,
                    placement.Value.WorkRightPx, placement.Value.WorkBottomPx,
                    monitorScale,
                    DialogSettleHops);
            }
            catch { }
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
    /// Settle schedule after a dialog park: one guarded re-assert per hop
    /// through the recheck seam (100ms cadence). Each tick bails unless the
    /// panel is still on, still showing, and still on the same dialog — so a
    /// panel-off restore or a newer dialog is never fought. Never throws.
    /// </summary>
    private void SettleDialog(
        IntPtr dialog,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        int hopsLeft)
    {
        if (hopsLeft <= 0)
            return;
        int rest = hopsLeft - 1;
        try
        {
            _scheduleRecheck(() => SettleDialogTick(
                dialog, panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale, rest));
        }
        catch { }
    }

    private void SettleDialogTick(
        IntPtr dialog,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        int hopsLeft)
    {
        try
        {
            if (Enabled && dialog == _lastDialog)
            {
                if (_wasVisible)
                {
                    bool parked = true;
                    try
                    {
                        parked = _dialogs.Place(
                            dialog, panelRightPx,
                            workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                            reclaimOffTarget: true);
                    }
                    catch { parked = true; }
                    if (!parked)
                    {
                        HidePanel();
                        return;
                    }
                    RaiseFileWindow(dialog);
                }
                else if (_parkPending)
                {
                    bool parked = false;
                    try
                    {
                        parked = _dialogs.Place(
                            dialog, panelRightPx,
                            workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                            reclaimOffTarget: true);
                    }
                    catch { parked = false; }
                    if (parked)
                    {
                        try { View.ShowAt(_shownLeft, _shownTop, _shownWidth, _shownHeight, monitorScale); }
                        catch { return; }
                        RaiseFileWindow(dialog);
                        _wasVisible = true;
                        _parkPending = false;
                        try { Render(); } catch { }
                        _ = RefreshExplorerAsync(appeared: true);
                    }
                }
            }
        }
        catch { }
        finally
        {
            SettleDialog(
                dialog, panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale, hopsLeft);
        }
    }

    /// <summary>
    /// Production recheck: wait off the UI thread, then run the look on the
    /// UI context captured at construction (the WPF dispatcher). Tests pass
    /// their own scheduler and never reach here. Never throws.
    /// </summary>
    private void ScheduleRecheck(Action action)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(PickerSettleDelayMs).ConfigureAwait(false);
                if (_ui is not null)
                    _ui.Post(_ => RunRecheck(action), null);
                else
                    RunRecheck(action);
            }
            catch { }
        });
    }

    private static void RunRecheck(Action action)
    {
        try { action(); } catch { }
    }

    /// <summary>The window in front for a later look. Falls back to the event. Never throws.</summary>
    private IntPtr LiveLook(IntPtr reportedHwnd)
    {
        IntPtr live = IntPtr.Zero;
        try { live = _liveForeground(); } catch { }
        return FolderPanelForeground.NextLook(reportedHwnd, live);
    }

    /// <summary>
    /// Puts the file window above the topmost panel. One call site for every
    /// show and settle path. Never throws.
    /// </summary>
    private void RaiseFileWindow(IntPtr dialog)
    {
        try { _dialogs.KeepInFront(dialog); } catch { }
    }

    /// <summary>
    /// Hides the panel (if ever shown), releases the keyboard, drops the
    /// transient footer sentence, and drops the file window back out of the
    /// topmost band. Never throws.
    /// </summary>
    private void HidePanel()
    {
        try
        {
            try { _dialogs.ReleaseFront(); } catch { }
            _ownsKeyboard = false;
            _favouritesPageOpen = false;
            _editor = TextLineEditor.Empty;
            _editorError = null;
            _pendingMessage = null;
            _wasVisible = false;
            _parkPending = false;
            SyncCaretActive();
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
            try { favourites = _favourites?.PanelEntries ?? Array.Empty<string>(); }
            catch { favourites = Array.Empty<string>(); }
            IReadOnlyList<string> history = Array.Empty<string>();
            try { history = _history?.Entries ?? Array.Empty<string>(); }
            catch { history = Array.Empty<string>(); }
            return FolderPanelFilter.Apply(_openFolders, favourites, history, _filter.Text, _folderExists);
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
            if (result.FlatRows.Count == 0)
                return 0;
            // The same folder path appears in every section it qualifies
            // for (no cross-section dedupe, on purpose), so a path-only
            // lookup snaps a move onto a duplicate straight back to its
            // first occurrence — Up/Down look dead. Keep the exact
            // occurrence: the stored index wins when it still points at
            // the same path AND section (a re-render with an unchanged
            // list), else the first path+section match, else the first
            // path match, else the first row. The section check also keeps
            // the cursor on the owner's row when a missing History row
            // above it disappears and the same path sits in Favourites.
            if (_selectedPath is not null
                && _selectedIndex >= 0
                && _selectedIndex < result.FlatRows.Count
                && (!_selectedKind.HasValue
                    || result.FlatRows[_selectedIndex].Kind == _selectedKind.Value)
                && string.Equals(result.FlatRows[_selectedIndex].Path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                return _selectedIndex;
            if (_selectedPath is not null && _selectedKind.HasValue)
            {
                for (int i = 0; i < result.FlatRows.Count; i++)
                {
                    if (result.FlatRows[i].Kind == _selectedKind.Value
                        && string.Equals(result.FlatRows[i].Path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }
            if (_selectedPath is not null)
            {
                for (int i = 0; i < result.FlatRows.Count; i++)
                {
                    if (string.Equals(result.FlatRows[i].Path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                        return i;
                }
            }
            return 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Repaints only the add-favourite prompt (per-keystroke path). The
    /// filter text did not change, so the section list is untouched — this
    /// avoids rebuilding every row + icon + layout on each letter, which
    /// was the typing lag. Full <see cref="Render"/> stays for open/close/
    /// submit/filter changes. No-op before first show. Never throws.
    /// </summary>
    private void RenderEditorOnly()
    {
        try
        {
            var view = _view;
            if (view is null)
                return;
            try
            {
                view.SetFavouriteEditor(
                    _favouritesPageOpen, _editor.Text, _editorError, _editor.Caret, _editor.SelectionStart, _editor.SelectionLength);
            }
            catch { }
            try { view.SetFilterActive(_ownsKeyboard); } catch { }
            try { _wasVisible = view.IsVisible; } catch { }
        }
        catch { }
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
                _selectedIndex = index;
                _selectedPath = result.FlatRows[index].Path;
                _selectedKind = result.FlatRows[index].Kind;
            }
            else
            {
                _selectedIndex = 0;
                _selectedPath = null;
                _selectedKind = null;
            }
            IReadOnlyList<FavouriteEntry> pageEntries = Array.Empty<FavouriteEntry>();
            try { pageEntries = _favourites?.DisplayEntries ?? Array.Empty<FavouriteEntry>(); }
            catch { pageEntries = Array.Empty<FavouriteEntry>(); }
            try { view.SetFavouritesPage(_favouritesPageOpen, pageEntries); } catch { }
            if (!_favouritesPageOpen)
            {
                try
                {
                    view.RenderSections(
                        result.Sections, index, _pendingMessage, _filter.Text, result.VisibleCount);
                }
                catch { }
            }
            try
            {
                view.SetFavouriteEditor(
                    _favouritesPageOpen, _editor.Text, _editorError, _editor.Caret, _editor.SelectionStart, _editor.SelectionLength);
            }
            catch { }
            try { view.SetFilterActive(_ownsKeyboard); } catch { }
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
            // A favourite whose folder vanished is flagged "Folder not found"
            // and must never be opened (docs/Favourites-Logic.md §2). The
            // exists check is injected, so it stays testable without disk.
            var exists = _folderExists;
            if (exists is not null)
            {
                bool present = false;
                try { present = exists(target); } catch { present = false; }
                if (!present)
                    return;
            }
            bool ok = false;
            try { ok = await Task.Run(() => navigator.TryNavigate(dialog, target)); }
            catch { ok = false; }
            if (!Enabled)
                return;
            try { AppLogger.PanelJumped(ok); } catch { }
            if (!ok)
            {
                // A failed steer must say so: silently doing nothing looks like
                // a missed keypress (docs/Folder-Panel-Spec.md — every jump
                // ends in a footer sentence).
                _pendingMessage = "Could not switch to that folder.";
                Render();
                return;
            }
            try { _history?.RecordVisit(target); } catch { }
            try { _persist?.Invoke(); } catch { }
            _favouritesPageOpen = false;
            _editor = TextLineEditor.Empty;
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
