using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI;

public partial class SearchPopup : Window, ISearchPopupChrome
{
    public event EventHandler<SearchResult>? ResultActivated;

    /// <summary>
    /// Raised when the user picks a match mode in the lens settings menu.
    /// The controller persists it and re-runs the live session, if any.
    /// </summary>
    public event EventHandler<SearchMatchMode>? MatchModeChanged;

    /// <summary>
    /// Raised when the user picks a visible result limit in the lens
    /// settings menu. The controller persists it and re-runs the live
    /// session, if any. Carries the clamped limit (always inside the
    /// <see cref="SearchSettings"/> range).
    /// </summary>
    public event EventHandler<int>? MaxResultsChanged;

    /// <summary>
    /// Raised when the user picks a popup size in the lens settings menu.
    /// The controller persists it; the popup already painted it. Carries the
    /// normalized scale (always inside <see cref="SearchSettings"/>).
    /// Pure view change — no re-search, unlike mode/limit picks.
    /// </summary>
    public event EventHandler<double>? PopupSizeChanged;

    /// <summary>
    /// Raised once when the user finishes a top-border drag. The controller
    /// persists it; the popup already painted it. Carries the normalized
    /// base height in DIPs at 100% (always inside
    /// <see cref="SearchSettings"/>). Pure view change — no re-search.
    /// </summary>
    public event EventHandler<double>? PopupHeightChanged;

    /// <summary>
    /// Raised when the lens menu is about to show. The controller re-reads
    /// the Startup-folder shortcut (the file is the source of truth) so a
    /// hand-deleted <c>SwiftLocate.lnk</c> cannot leave the ON pill lying.
    /// </summary>
    public event EventHandler? StartOnLoginMenuOpening;

    /// <summary>
    /// Raised when the user clicks Start on login. The popup only
    /// dispatches; the controller toggles the shortcut and calls
    /// <see cref="SetStartOnLogin"/> with the file's real state.
    /// </summary>
    public event EventHandler? StartOnLoginClicked;

    /// <summary>
    /// Include-subfolders row. The popup only paints and raises the click.
    /// The controller flips the saved choice and searches again.
    /// </summary>
    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    public event EventHandler? SubfoldersToggled;
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>
    /// Folder-panel row. The popup only paints and raises the click.
    /// The controller flips the saved choice and shows/hides the panel.
    /// </summary>
    public event EventHandler? FolderPanelToggled;

    /// <summary>
    /// Diagnostics row. The popup only paints and raises the click.
    /// The controller flips the live log level and repaints the pill.
    /// </summary>
    public event EventHandler? DiagnosticsToggled;

    /// <summary>
    /// Global Search row. Pure dispatch: the controller opens Global Search's
    /// own settings page (the master switch lives there, not in this menu).
    /// </summary>
    public event EventHandler? GlobalSearchClicked;

    /// <summary>
    /// Raised when the user clicks the Everything row (owner decision
    /// 2026-09-15: the row is the fast repair action; 2026-09-16: a stopped
    /// engine also starts from this click). The popup only dispatches; the
    /// controller probes the host, then restarts a running engine or starts
    /// a stopped one, painting <see cref="ShowEngineRestarting"/> /
    /// <see cref="ShowEngineStarting"/>.
    /// </summary>
    public event EventHandler? EverythingRestartClicked;

    private SearchMatchMode _mode = SearchMatchMode.And;
    private int _maxResults = SearchSettings.DefaultMaxResults;
    // True while SetMaxResults moves the slider programmatically: the
    // slider's ValueChanged must not echo back as a user pick (same guard
    // shape as the mode toggle's same-value early return).
    private bool _suppressMaxResultsEcho;
    // True while SetPopupScale moves the size slider programmatically: the
    // slider's ValueChanged must not echo back as a user pick (same guard
    // shape as the max-results slider above).
    private bool _suppressPopupSizeEcho;
    private bool _startOnLogin;
    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    private bool _includeSubfolders;
    private double _subfolderShare = SubfolderSearchOptions.DefaultShare;
    // SUBFOLDER-EXT: end — delete with the Subfolder feature
    private bool _folderPanelEnabled;
    // Global Search row: painted from the component's saved switch.
    private bool _globalSearchEnabled;
    // Diagnostics row (session-only log-level switch): true while the live
    // log level is Debug. Never persisted — a restart resets to OFF.
    private bool _diagnosticsEnabled;
    private bool _fixingSelection;
    // Read on the hook thread via IsMenuOpen (menu-open Esc swallow), so
    // volatile: a stale read would pass one Esc to the dialog.
    private volatile bool _menuOpen;
    // Features readme pop (owner request): single live instance, owned by
    // this popup (centers on it, counts as own chrome for dismissal).
    // Nulled on Closed so the next click builds a fresh one.
    private FeaturesWindow? _featuresWindow;
    private double _featuresDesignMinWidth;
    private double _featuresDesignMinHeight;
    private bool _featuresDesignMinCaptured;
    private bool _engineSentenceShown;
    private string? _statusBeforeEngine;
    private bool _emptyBeforeEngine;
    private string? _emptyTextBeforeEngine;
    // Popup size (owner request: 65–100% uniform scale of the whole popup
    // AND the lens menu, picked from the lens menu slider row). Base
    // geometry is captured once from the App.xaml tokens so 100% is today's
    // exact tree — no second size rule can diverge from the theme.
    private double _popupScale = SearchSettings.DefaultPopupScale;
    private double _basePopupWidth = 640;
    private double _basePopupHeight = 450;
    private double _basePopupMinHeight = 110;
    private double _basePopupMaxHeight = 560;
    // Last monitor DPI scale a session was placed with (physical px per DIP).
    // Feeds the shared top-border resizer's ghost line; 1.0 outside sessions.
    private double _lastMonitorScale = 1.0;
    // Shared top-border resize (same owner as the folder panel's grip):
    // rubber-band ghost while dragging, one real resize on release.
    private readonly TopBorderResizer _resizer;
    // Session vs GPU-warm: Window.IsVisible stays true while off-screen so
    // the next ShowFor skips the 500ms D3D rebuild. ISearchPopup.IsVisible
    // is this flag (adapter), so a warm HWND cannot pass the render guard
    // or eat clicks. Distinct from ShowEmptyQuery's idle "park".
    private bool _sessionVisible;
    private bool _warm;
    // Explorer window this session is anchored to. Stored on ShowFor so a
    // mid-session popup-size pick can re-fit inside the SAME Explorer window
    // — otherwise Width/Height change in place and the bottom-right inset
    // drifts. Cleared on Hide; Zero outside a session (constructor/controller
    // paints must never move anything).
    private IntPtr _sessionExplorerHwnd = IntPtr.Zero;
    // Open/Save sessions rest on the work-area corner. Explorer sessions
    // stay inside the Explorer window. Cleared on Hide.
    private bool _placeOnTaskbar;
    // Last size PositionNearExplorer applied, in DIPs. Zero until the first
    // fit. The notes card is capped to this when it is smaller than the
    // configured size, so a short Explorer window cannot leave the card
    // hanging outside the popup.
    private double _fittedWidthDip;
    private double _fittedHeightDip;
    // Physical rect the open popup must keep. WPF reapplies Window.Left/Top
    // (still the off-screen warm place) after a height change and scales
    // that by the monitor DPI, which shoved the shrunk panel outside
    // Explorer. See WindowPlacementPin (sole owner of the move + pin rule).
    private readonly WindowPlacementPin _placementPin = new();
    // First-frame timing (log.md end-to-end show cost): ShowFor stores the
    // starting keystroke's hook-thread Stopwatch stamp + session id and arms
    // a one-shot CompositionTarget.Rendering tick. popup.show fires when
    // Show() RETURNS, but WPF presents the first frame asynchronously
    // afterwards (cold D3D = 100s of ms there), so without this the log
    // understates perceived show time. No session id / no stamp = no line.
    private long _showKeyTs;
    private long _showSessionId;
    private bool _firstFrameArmed;

    // Motion + searching visuals (UX polish, 2026-09-12): popup open fade +
    // rise, first-results entrance, searching hairline pulse, first-paint
    // skeleton, per-row icon placeholders. Rules that keep this cheap AND
    // test-safe:
    // - Window.Opacity is NEVER animated (stays 1): first-frame timing and
    //   Esc-hide snappiness are untouched. Only the inner host animates.
    // - Every animation is From-based with synchronous FINAL base values,
    //   played ONLY when composed (PresentationSource != null). Headless /
    //   unit hosts never compose: they observe exactly today's synchronous
    //   state, so layout/render tests stay deterministic.
    // - Hide stays INSTANT by design (no fade-out): the Esc budget forbids
    //   teardown delay. The snap reads as snappy, Listary-like, not janky.
    private bool _searching;
    private bool _emptyStateShown;
    private Storyboard? _searchPulse;

    private const double OpenFadeMs = 110;
    private const double OpenRiseMs = 150;
    private const double OpenRisePx = 10;
    private const double ListEntranceMs = 110;
    private const double WorkPulseMs = 650;

    /// <summary>True when a render clock exists (real presentation).</summary>
    private bool IsComposed()
    {
        try { return PresentationSource.FromVisual(this) is not null; }
        catch { return false; }
    }

    /// <summary>
    /// True between <see cref="ShowFor"/> and <see cref="Hide"/> — the
    /// user-visible session. A GPU-warm off-screen window is NOT this.
    /// </summary>
    public bool IsSessionVisible => _sessionVisible;

    /// <summary>
    /// True while the lens settings menu is open. The controller consults
    /// this before the outside-click dismissal rule: the menu is a separate
    /// window OUTSIDE the popup rect, so without this every menu click
    /// would end the session the user is configuring.
    /// </summary>
    public bool IsMenuOpen => _menuOpen;

    private const string IdleStatus = "Type to search";
    private const string NoMatchStatus = "No match found";
    // Transient footer/card feedback while the controller starts or
    // restarts Everything (see ShowEngineStarting / ShowEngineRestarting);
    // the post-action refresh repaints it.
    private const string StartStatus = "Starting Everything…";
    private const string RestartStatus = "Restarting Everything…";
    private const string PopupAutomationId = "ExplorerTypeSearch.Popup";

    /// <summary>
    /// Trailing icon-reveal pause (hang guard 2026-09-12): result TEXT renders
    /// instantly per keystroke, but shell icon extraction (<see
    /// cref="Services.SystemFileIcons"/>) waits until typing pauses this long
    /// and then resolves once for the current rows — rapid typing pays zero
    /// shell calls. ONE owner: every schedule site reads this, never a
    /// literal delay elsewhere. Change this one line to retune the pause.
    /// Short (125ms): half the previous 250ms pause. Placeholder glyphs stay
    /// in every row, so icons still chase the text and never block it.
    /// Rapid typing still restarts this timer and pays zero shell calls.
    /// The shorter wait does not add threads, cache entries, or a larger
    /// shell burst — only the idle pauses are halved.
    /// </summary>
    public const int IconRevealDelayMs = 125;

    // Trailing icon reveal (see IconRevealDelayMs): restarted on every render;
    // the tick paints only its own generation while a session is visible, so
    // a superseded render or a session end can never paint stale icons.
    // Same trailing-merge shape as ShellSelectionSync's mirror timer.
    // Perf: icons resolve in small batches (IconBatchSize) with a yield
    // between them, so one 50-row render never blocks the dispatcher behind
    // Esc — Esc interleaves after at most one batch.
    private readonly DispatcherTimer _iconTimer;
    private IReadOnlyList<SearchResultViewModel> _iconRows =
        Array.Empty<SearchResultViewModel>();
    private int _iconGeneration;
    private int _iconScheduledGeneration;
    private int _iconIndex;

    /// <summary>
    /// Rows resolved per icon tick. Bounds each UI-thread block so Esc can
    /// interleave between batches instead of waiting behind 50 shell calls.
    /// Small (4): each EnsureIcon is a shell round trip, and a tick already
    /// running when Esc arrives cannot be preempted — smaller batches shrink
    /// that worst-case wait. Icons still fill progressively via the gap below.
    /// Stays 4 when the pauses are shortened: a faster list must not enlarge
    /// the shell burst or the Esc stall.
    /// </summary>
    public const int IconBatchSize = 4;

    /// <summary>
    /// Gap between icon batches, in milliseconds. Half the previous 30ms,
    /// so a full list fills about twice as fast after the first wait
    /// (<see cref="IconRevealDelayMs"/>). One owner, same as that pause.
    /// Same number of shell calls; the ticks are just closer together.
    /// </summary>
    public const int IconBatchGapMs = 15;

    public SearchPopup()
    {
        InitializeComponent();
        ModeButton.ContextMenu.Opened += (_, _) =>
        {
            _menuOpen = true;
            StartOnLoginMenuOpening?.Invoke(this, EventArgs.Empty);
        };
        ModeButton.ContextMenu.Closed += (_, _) =>
        {
            _menuOpen = false;
            // WPF restores focus to the menu's owner when it closes. This
            // window is a NOACTIVATE tool window, so that can leave it as
            // the foreground: every later keystroke would classify as
            // NonExplorer and Explorer's keyboard would look dead. Hand the
            // foreground back to the session window (now, and once more
            // after the menu teardown finishes).
            ReturnForegroundTo(_sessionExplorerHwnd);
            try
            {
                Dispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() => ReturnForegroundTo(_sessionExplorerHwnd)));
            }
            catch { }
        };
        ApplyKeyCapLabel(HintKeyEnterIcon, "Enter");
        ApplyKeyCapLabel(HintKeyEscIcon, "Esc");
        // Slider range from the single settings-owned range (XAML cannot take
        // an int x:Static for the double-typed range — it throws at first
        // render). Suppressed: raising Minimum coerces Value and would
        // otherwise echo back as a user pick before the paint below.
        _suppressMaxResultsEcho = true;
        try
        {
            MaxResultsSlider.Minimum = SearchSettings.MinMaxResults;
            MaxResultsSlider.Maximum = SearchSettings.MaxMaxResults;
        }
        finally
        {
            _suppressMaxResultsEcho = false;
        }
        SetMaxResults(_maxResults);
        // Base geometry from the theme tokens (fallbacks mirror App.xaml so
        // a missing token still sizes today's window, never zero). Paints
        // the default 100% — an identity transform, today's exact tree.
        _basePopupWidth = AppTheme.FontSize("PopupWidth", 640);
        _basePopupHeight = AppTheme.FontSize("PopupHeight", 450);
        _basePopupMinHeight = AppTheme.FontSize("PopupMinHeight", 110);
        _basePopupMaxHeight = AppTheme.FontSize("PopupMaxHeight", 560);
        // Size-slider range from the single settings-owned range (same
        // XAML-limitation note as the max-results slider above). Suppressed:
        // raising Minimum coerces Value and would otherwise echo back as a
        // user pick before the paint below.
        _suppressPopupSizeEcho = true;
        try
        {
            PopupSizeSlider.Minimum = SearchSettings.MinPopupScalePercent;
            PopupSizeSlider.Maximum = SearchSettings.MaxPopupScalePercent;
        }
        finally
        {
            _suppressPopupSizeEcho = false;
        }
        SetPopupScale(_popupScale);
        // Top-border drag (shared owner with the folder panel): the resizer
        // owns the ghost line + pointer math; this window only commits
        // (base height + re-anchor + persist event). One window serves both
        // the Explorer and the Open/Save sessions, so one wiring covers both.
        _resizer = new TopBorderResizer(this, TopResizeGrip, _placementPin);
        _resizer.IsVisible = () => _sessionVisible;
        _resizer.GetMinHeightDip = () => SearchSettings.MinPopupHeightDip * _popupScale;
        _resizer.GetMaxHeightDip = () => SearchSettings.MaxPopupHeightDip * _popupScale;
        _resizer.GetMonitorScale = () => _lastMonitorScale;
        _resizer.Committed += OnResizeCommitted;
        _resizer.Attach();
        // The query caret paints only while a session owns the keyboard
        // (ShowSession). A warm off-screen window never blinks.
        try
        {
            QueryCaret.IsActive = false;
            QueryCaret.Visibility = Visibility.Collapsed;
        }
        catch { }
        _iconTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(IconRevealDelayMs),
        };
        _iconTimer.Tick += OnIconTimerTick;
    }

    /// <summary>Reflects the persisted/active mode in the toggle row.</summary>
    public void SetMatchMode(SearchMatchMode mode)
    {
        _mode = mode;
        bool isAnd = mode == SearchMatchMode.And;
        ModeToggleTitle.Text = isAnd ? "Match all words" : "Match any word";
        ModeToggleSubtitle.Text = isAnd
            ? "AND · Click to switch to Any"
            : "OR · Click to switch to All";
        ModeTogglePillText.Text = isAnd ? "AND" : "OR";
        ModeButton.ToolTip = isAnd
            ? "Match all words (AND) — click to change"
            : "Match any word (OR) — click to change";
    }

    /// <summary>Reflects the persisted/effective limit in the max-results row.</summary>
    public void SetMaxResults(int value)
    {
        int clamped = SearchSettings.ClampMaxResults(value);
        _maxResults = clamped;
        MaxResultsPillText.Text = clamped.ToString();
        MaxResultsSubtitle.Text = clamped.ToString() + " shown · 5 to 50";
        if ((int)Math.Round(MaxResultsSlider.Value) != clamped)
        {
            _suppressMaxResultsEcho = true;
            try { MaxResultsSlider.Value = clamped; }
            finally { _suppressMaxResultsEcho = false; }
        }
    }

    /// <summary>Currently applied popup scale (1.0 = today's exact tree).</summary>
    public double PopupScale => _popupScale;

    /// <summary>
    /// Applies a uniform popup scale (see <see cref="SearchSettings"/>): the
    /// whole popup content scales via <c>LayoutTransform</c> (fonts, icons,
    /// paddings, pills — everything inside <c>RootScaleHost</c>), the window
    /// size follows from the theme base geometry, and the lens
    /// <c>ContextMenu</c> (a separate window outside that tree) takes the
    /// same transform so the menu matches. At 100% both transforms are the
    /// shared identity — literally today's tree. Never raises
    /// <see cref="PopupSizeChanged"/> (controller-driven paint, same rule as
    /// <see cref="SetMaxResults"/>). A mid-session pick re-anchors with the
    /// same rule that showed the session: Explorer stays inside that window,
    /// and an Open or Save list stays on the work-area corner. The
    /// right/bottom edges stay put while the top-left absorbs the size
    /// change; outside a session nothing moves. Never throws: a
    /// transform miss only leaves the new size unpainted, never breaks search.
    /// </summary>
    public void SetPopupScale(double scale)
    {
        try
        {
            double normalized = SearchSettings.NormalizePopupScale(scale);
            bool sizeChanged = Math.Abs(normalized - _popupScale) > 0.0001;
            _popupScale = normalized;
            int percent = (int)Math.Round(normalized * 100);
            PopupSizePillText.Text = SearchSettings.PopupScalePercent(normalized);
            PopupSizeSubtitle.Text = percent.ToString() + "% · "
                + SearchSettings.MinPopupScalePercent.ToString() + " to "
                + SearchSettings.MaxPopupScalePercent.ToString();
            if ((int)Math.Round(PopupSizeSlider.Value) != percent)
            {
                _suppressPopupSizeEcho = true;
                try { PopupSizeSlider.Value = percent; }
                finally { _suppressPopupSizeEcho = false; }
            }
            Transform transform = Math.Abs(normalized - 1.0) < 0.0001
                ? Transform.Identity
                : new ScaleTransform(normalized, normalized);
            try { transform.Freeze(); } catch { } // Unfrozen still renders; freeze is only a perf hint.
            RootScaleHost.LayoutTransform = transform;
            if (ModeButton.ContextMenu is not null)
                ModeButton.ContextMenu.LayoutTransform = transform;
            Width = _basePopupWidth * normalized;
            Height = _basePopupHeight * normalized;
            MinHeight = _basePopupMinHeight * normalized;
            // A dragged-tall popup outgrows the token max: the cap follows
            // the height instead of clamping it back (same reason
            // ApplyFittedSize grows MaxHeight for small-work-area fits).
            MaxHeight = Math.Max(_basePopupMaxHeight * normalized, Height);
            ClampFeaturesWindow();
            if (sizeChanged && _sessionVisible)
            {
                if (_placeOnTaskbar)
                    PositionOnTaskbar(_sessionExplorerHwnd);
                else
                    PositionNearExplorer(_sessionExplorerHwnd);
            }
        }
        catch { }
    }

    /// <summary>
    /// Applies the persisted base height in DIPs at 100% (see
    /// <see cref="SearchSettings.PopupHeightDip"/>): the window size follows
    /// from the base geometry like <see cref="SetPopupScale"/>, and a live
    /// session re-anchors with the same rule that showed it (Explorer stays
    /// inside that window, Open/Save stays on the work-area corner) so the
    /// bottom edge stays put. Non-normalizable values are ignored, so a
    /// corrupt paint can never zero the popup. Never throws.
    /// </summary>
    public void SetPopupBaseHeight(double baseHeightDip)
    {
        try
        {
            double? normalized = SearchSettings.NormalizePopupHeight(baseHeightDip);
            if (normalized is null)
                return;
            _basePopupHeight = normalized.Value;
            Height = _basePopupHeight * _popupScale;
            MaxHeight = Math.Max(_basePopupMaxHeight * _popupScale, Height);
            ClampFeaturesWindow();
            if (_sessionVisible)
            {
                if (_placeOnTaskbar)
                    PositionOnTaskbar(_sessionExplorerHwnd);
                else
                    PositionNearExplorer(_sessionExplorerHwnd);
            }
        }
        catch { }
    }

    /// <summary>
    /// Top-border drag commit from the shared <see cref="TopBorderResizer"/>
    /// (final height in host DIPs, already clamped): converts back to base
    /// DIPs, paints through <see cref="SetPopupBaseHeight"/> (single
    /// re-anchor, bottom edge stays put in both session kinds), and reports
    /// once via <see cref="PopupHeightChanged"/> so the controller persists
    /// a single save. Never throws.
    /// </summary>
    private void OnResizeCommitted(double finalHeightDip)
    {
        try
        {
            double scale = _popupScale > 0 ? _popupScale : 1.0;
            double? normalized = SearchSettings.NormalizePopupHeight(finalHeightDip / scale);
            if (normalized is null)
                return;
            SetPopupBaseHeight(normalized.Value);
            try { PopupHeightChanged?.Invoke(this, _basePopupHeight); } catch { }
        }
        catch { }
    }

    /// <summary>Reflects whether the Startup-folder shortcut exists.</summary>
    public void SetStartOnLogin(bool enabled)
    {
        _startOnLogin = enabled;
        StartOnLoginSubtitle.Text = _startOnLogin
            ? "ON · Click to turn off"
            : "OFF · Click to turn on";
        StartOnLoginPillText.Text = _startOnLogin ? "ON" : "OFF";
    }

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    /// <summary>Paints the Include subfolders row from the saved choice.</summary>
    public void SetIncludeSubfolders(bool enabled, double share)
    {
        _includeSubfolders = enabled;
        _subfolderShare = SubfolderSearchOptions.NormalizeShare(share);
        SubfoldersSubtitle.Text = _includeSubfolders
            ? "ON · Click to turn off"
            : "OFF · Click to turn on";
        SubfoldersPillText.Text = _includeSubfolders ? "ON" : "OFF";
    }
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>Paints the Folder panel row from the saved choice.</summary>
    public void SetFolderPanelEnabled(bool enabled)
    {
        _folderPanelEnabled = enabled;
        FolderPanelSubtitle.Text = _folderPanelEnabled
            ? "ON · Click to turn off"
            : "OFF · Click to turn on";
        FolderPanelPillText.Text = _folderPanelEnabled ? "ON" : "OFF";
    }

    /// <summary>
    /// Paints the Global Search row (separate component). The row is a door
    /// to Global Search's own settings page, never a toggle: the master switch
    /// and the shortcut recorder live there, which is why the right-hand
    /// affordance is a gear rather than an ON/OFF pill. Never throws.
    /// </summary>
    public void SetGlobalSearch(bool enabled, string shortcutLabel)
    {
        try
        {
            _globalSearchEnabled = enabled;
            string gesture = string.IsNullOrWhiteSpace(shortcutLabel) ? "Ctrl Ctrl" : shortcutLabel;
            GlobalSearchSubtitle.Text = enabled
                ? "ON · " + gesture + " · Click for settings"
                : "OFF · Click to open its settings";
        }
        catch { }
    }

    /// <summary>
    /// Paints the Diagnostics row from the live log level. ON means Debug
    /// lines (per-keystroke classification) reach log.md until the row is
    /// clicked again or the app restarts. Same two-line + pill chrome as the
    /// toggles above; pure view, no re-search.
    /// </summary>
    public void SetDiagnosticsEnabled(bool enabled)
    {
        _diagnosticsEnabled = enabled;
        DiagnosticsSubtitle.Text = _diagnosticsEnabled
            ? "ON · Detailed log — turn off after"
            : "OFF · Turn on to log";
        DiagnosticsPillText.Text = _diagnosticsEnabled ? "ON" : "OFF";
    }

    /// <summary>
    /// Paints the lens stroke and the status-only Everything row from the
    /// host enum. No IPC, locate, or process start here.
    /// </summary>
    public void SetEverythingStatus(EverythingHostStatus status)
    {
        RestoreAfterEngineSentence();
        bool running = EverythingHostService.IsRunning(status);
        var brush = AppTheme.Brush(running ? "EngineStatusRunning" : "EngineStatusStopped", AppTheme.Brush("MutedText"));
        if (brush is not null)
        {
            LensIcon.Stroke = brush;
            EverythingStatusDot.Fill = brush;
        }

        EverythingStatusSubtitle.Text = EverythingHostService.MenuSubtitle(status);
    }

    /// <summary>
    /// Restart feedback (owner decision 2026-09-15): the same sentence in the
    /// footer and — only while the list is empty — on the idle/no-match card,
    /// so a running restart is visible without ever touching the rows. The
    /// post-restart refresh repaints it. Never throws.
    /// </summary>
    public void ShowEngineRestarting()
    {
        RememberBeforeEngineSentence();
        StatusText.Text = RestartStatus;
        if (ResultsList.Items.Count == 0)
            ShowEmptyState(RestartStatus);
        UpdateSearchingVisuals();
    }

    /// <summary>
    /// Start feedback (owner decision 2026-09-16): same transient paint shape
    /// as <see cref="ShowEngineRestarting"/> for the row click that starts a
    /// stopped engine.
    /// </summary>
    public void ShowEngineStarting()
    {
        RememberBeforeEngineSentence();
        StatusText.Text = StartStatus;
        if (ResultsList.Items.Count == 0)
            ShowEmptyState(StartStatus);
        UpdateSearchingVisuals();
    }

    /// <summary>
    /// Keeps the footer that was on screen before a restart or start
    /// sentence, so a failed attempt can put it back. A second sentence
    /// does not overwrite that saved footer with itself.
    /// </summary>
    private void RememberBeforeEngineSentence()
    {
        if (_engineSentenceShown)
            return;
        _statusBeforeEngine = StatusText.Text;
        _emptyBeforeEngine = _emptyStateShown;
        _emptyTextBeforeEngine = EmptyStateText.Text;
        _engineSentenceShown = true;
    }

    /// <summary>
    /// Puts the footer back when it is still the restart or start sentence.
    /// A search that already repainted the footer is left alone.
    /// </summary>
    private void RestoreAfterEngineSentence()
    {
        if (!_engineSentenceShown)
            return;
        _engineSentenceShown = false;
        if (StatusText.Text is not (RestartStatus or StartStatus))
            return;
        StatusText.Text = string.IsNullOrEmpty(_statusBeforeEngine) ? IdleStatus : _statusBeforeEngine;
        if (_emptyBeforeEngine)
            ShowEmptyState(string.IsNullOrEmpty(_emptyTextBeforeEngine) ? IdleStatus : _emptyTextBeforeEngine!);
        else
            HideEmptyState();
    }

    /// <summary>
    /// Everything row (owner decision 2026-09-15): a COMMAND row — closes the
    /// menu like Features, then dispatches to the controller, which owns the
    /// probe → paint → restart order. The view never locates, starts, or
    /// calls IPC (a not-running click ends as a silent no-op).
    /// </summary>
    private void EverythingStatusItem_Click(object sender, RoutedEventArgs e)
    {
        try { ModeButton.ContextMenu.IsOpen = false; }
        catch { }
        EverythingRestartClicked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Need-x64 empty-state card + footer. Same chrome as idle / no-match;
    /// only the sentence changes. Never "Search error".
    /// </summary>
    public void ShowEngineUnavailable()
    {
        ResultsList.ItemsSource = Array.Empty<SearchResultViewModel>();
        ResultsList.SelectedIndex = -1;
        StatusText.Text = EverythingHostService.UnavailableSentence;
        ShowEmptyState(EverythingHostService.UnavailableSentence);
        InvalidateIconReveal();
    }

    private void ModeButton_Click(object sender, RoutedEventArgs e)
    {
        var menu = ModeButton.ContextMenu;
        if (menu is null)
            return;
        menu.PlacementTarget = ModeButton;
        menu.Placement = PlacementMode.Bottom;
        _menuOpen = true;
        // Refresh before show so the ON/OFF pill is already right on first
        // paint. ContextMenu.Opened is a second pass (and may not fire in
        // headless tests that never realize the popup HWND).
        StartOnLoginMenuOpening?.Invoke(this, EventArgs.Empty);
        menu.IsOpen = true;
    }

    /// <inheritdoc />
    public void OpenOptionsMenu()
    {
        try
        {
            var menu = ModeButton.ContextMenu;
            if (menu is null)
                return;
            // Same menu instance the lens button owns — only the anchor
            // differs: the click is on the folder panel (bottom-left), while
            // the popup may be hidden or bottom-right. Mouse placement puts
            // the menu at the cursor so it never strands at a hidden target.
            menu.PlacementTarget = ModeButton;
            menu.Placement = PlacementMode.MousePoint;
            _menuOpen = true;
            StartOnLoginMenuOpening?.Invoke(this, EventArgs.Empty);
            menu.IsOpen = true;
        }
        catch { }
    }

    private void ModeToggleItem_Click(object sender, RoutedEventArgs e) =>
        RaiseModeSelected(_mode == SearchMatchMode.And ? SearchMatchMode.Or : SearchMatchMode.And);

    /// <summary>
    /// Popup-size slider (same dispatch shape as the max-results slider):
    /// drag picks any 65–100% scale, paints live, and raises exactly one
    /// change per user pick. Programmatic paints via
    /// <see cref="SetPopupScale"/> are suppressed (see
    /// <see cref="_suppressPopupSizeEcho"/>). The menu stays open while
    /// dragging (StaysOpenOnClick); pure view change, no re-search.
    /// </summary>
    private void PopupSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressPopupSizeEcho)
            return;
        double picked = SearchSettings.NormalizePopupScale(e.NewValue / 100.0);
        if (Math.Abs(picked - _popupScale) < 0.0001)
            return;
        TryButtonScreenPos(out System.Windows.Point before);
        SetPopupScale(picked);
        PopupSizeChanged?.Invoke(this, _popupScale);
        FollowLensMenuWithButton(before);
    }

    /// <summary>
    /// Popup-size pill (quick-jump presets): each click steps to the next
    /// entry of <see cref="SearchSettings.PopupSizePresets"/>
    /// (100 → 90 → 80 → 75 → 100); a custom slider value resets to 100%
    /// first. Paints via <see cref="SetPopupScale"/> and raises exactly one
    /// change. The menu stays open (shifted with the lens button, see
    /// <see cref="FollowLensMenuWithButton"/>) so the slider is right there
    /// for fine adjustment; pure view change, no re-search.
    /// </summary>
    private void PopupSizePill_Click(object sender, RoutedEventArgs e)
    {
        double next = SearchSettings.NextPresetPopupScale(_popupScale);
        if (Math.Abs(next - _popupScale) < 0.0001)
            return;
        TryButtonScreenPos(out System.Windows.Point before);
        SetPopupScale(next);
        PopupSizeChanged?.Invoke(this, _popupScale);
        FollowLensMenuWithButton(before);
    }

    /// <summary>
    /// Reads the lens button's current screen position (physical pixels,
    /// the same space as <c>GetWindowRect</c>). Returns false (NaN position)
    /// when the popup has no presentation yet — headless tests, teardown
    /// races. Never throws.
    /// </summary>
    private bool TryButtonScreenPos(out System.Windows.Point position)
    {
        try
        {
            position = ModeButton.PointToScreen(new System.Windows.Point(0, 0));
            return true;
        }
        catch
        {
            position = new System.Windows.Point(double.NaN, double.NaN);
            return false;
        }
    }

    /// <summary>
    /// Shifts the open lens menu by the exact screen delta the lens button
    /// just moved (<paramref name="buttonBefore"/> is its position captured
    /// before the scale pick). A scale pick moves the popup window (mid-
    /// session re-anchor) AND re-scales the button inside it, but the menu
    /// is a separate HWND that never follows its placement target — without
    /// this it strands at the old screen position after a jump. Moving the
    /// menu HWND preserves its exact alignment to the icon with no close /
    /// reopen: closing mid-dispatch stranded an orphan menu at the screen
    /// corner that later ignored <see cref="CloseMenu"/>, so this helper
    /// NEVER touches <c>IsOpen</c>. No-op when the menu is closed
    /// (controller paints, headless tests) or when nothing moved. Never
    /// throws: a missed shift only leaves the menu where it was.
    /// </summary>
    private void FollowLensMenuWithButton(System.Windows.Point buttonBefore)
    {
        try
        {
            if (double.IsNaN(buttonBefore.X) || double.IsNaN(buttonBefore.Y))
                return;
            var menu = ModeButton.ContextMenu;
            if (menu is null || !menu.IsOpen)
                return;
            System.Windows.Point after = ModeButton.PointToScreen(new System.Windows.Point(0, 0));
            int dx = (int)Math.Round(after.X - buttonBefore.X);
            int dy = (int)Math.Round(after.Y - buttonBefore.Y);
            if (dx == 0 && dy == 0)
                return;
            if (PresentationSource.FromVisual(menu) is not HwndSource source
                || source.Handle == IntPtr.Zero)
                return;
            if (!NativeMethods.GetWindowRect(source.Handle, out var rc))
                return;
            NativeMethods.SetWindowPos(source.Handle, IntPtr.Zero,
                rc.Left + dx, rc.Top + dy,
                rc.Right - rc.Left, rc.Bottom - rc.Top,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }
        catch { }
    }

    private void PopupSizeDecrease_Click(object sender, RoutedEventArgs e) =>
        StepPopupSize(-1);

    private void PopupSizeIncrease_Click(object sender, RoutedEventArgs e) =>
        StepPopupSize(1);

    private void StepPopupSize(int deltaPercent)
    {
        int current = (int)Math.Round(_popupScale * 100);
        double picked = SearchSettings.NormalizePopupScale((current + deltaPercent) / 100.0);
        if (Math.Abs(picked - _popupScale) < 0.0001)
            return;
        TryButtonScreenPos(out System.Windows.Point before);
        SetPopupScale(picked);
        PopupSizeChanged?.Invoke(this, _popupScale);
        FollowLensMenuWithButton(before);
    }

    /// <summary>
    /// Start-on-login toggle (StaysOpenOnClick, owner request 2026-09-13):
    /// the menu stays open so the repainted ON/OFF pill is visible in place
    /// — never force-close it here.
    /// </summary>
    private void StartOnLoginItem_Click(object sender, RoutedEventArgs e)
    {
        StartOnLoginClicked?.Invoke(this, EventArgs.Empty);
    }

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    private void SubfoldersItem_Click(object sender, RoutedEventArgs e)
    {
        SubfoldersToggled?.Invoke(this, EventArgs.Empty);
    }
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>
    /// Folder-panel toggle (StaysOpenOnClick, same as the subfolders row):
    /// the menu stays open so the repainted ON/OFF pill is visible in place.
    /// </summary>
    private void FolderPanelItem_Click(object sender, RoutedEventArgs e)
    {
        FolderPanelToggled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Diagnostics toggle (StaysOpenOnClick, same as the toggles above):
    /// the menu stays open so the repainted ON/OFF pill is visible in place.
    /// </summary>
    private void DiagnosticsItem_Click(object sender, RoutedEventArgs e)
    {
        DiagnosticsToggled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Global Search row: closes the menu and opens the component's settings
    /// page (same pattern as the Features row). Pure dispatch — nothing about
    /// Global Search is decided here.
    /// </summary>
    private void GlobalSearchItem_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            e.Handled = true;
            CloseMenu();
            GlobalSearchClicked?.Invoke(this, EventArgs.Empty);
        }
        catch { }
    }

    /// <summary>
    /// The live Features readme pop, or null when closed. Single instance
    /// (see <c>FeaturesItem_Click</c>); the dismissal guards read it too.
    /// </summary>
    public FeaturesWindow? ActiveFeaturesWindow => _featuresWindow;

    /// <summary>
    /// Features readme row (same dispatch shape as the toggles): close the
    /// menu and show the scrollable <see cref="FeaturesWindow"/> pop (one
    /// live instance, re-shown on repeat clicks). Owned by this popup so it
    /// centers on it, counts as own chrome for session dismissal, and closes
    /// with the session (<see cref="Hide"/>). Never throws: a readme failure
    /// must never break search.
    /// </summary>
    private void FeaturesItem_Click(object sender, RoutedEventArgs e)
    {
        try { ModeButton.ContextMenu.IsOpen = false; }
        catch { }
        try
        {
            if (_featuresWindow is null)
            {
                // Owner only once a HWND exists (WPF rejects an owner that
                // was never shown): in prod the menu implies a shown popup;
                // unowned it simply centers on the screen instead.
                _featuresWindow = new FeaturesWindow();
                try
                {
                    if (IsVisible)
                        _featuresWindow.Owner = this;
                }
                catch { }
                _featuresWindow.Closed += (_, _) => _featuresWindow = null;
            }
            ClampFeaturesWindow();
            _featuresWindow.Show();
            try { _featuresWindow.Activate(); }
            catch { }
        }
        catch { }
    }

    /// <summary>
    /// Containment (owner request 2026-09-13): the notes card is chrome of
    /// the session, so it is capped to the popup's current geometry minus
    /// <c>FeaturesCardInset</c> per side and can never stick out of the
    /// search popup at any 65–100% scale. The user's own smaller size (or
    /// grip resize) survives; the card's ScrollViewer scrolls whatever no
    /// longer fits. Also re-applied when <see cref="SetPopupScale"/> changes
    /// the popup size while the card is open. Never throws.
    /// </summary>
    private void ClampFeaturesWindow()
    {
        try
        {
            var window = _featuresWindow;
            if (window is null)
                return;
            // Intended DIP geometry (theme base × scale): Window.Width/Height
            // sync to the physical-pixel move, so they are not a reliable
            // source on mixed-DPI hosts; the scale math is deterministic.
            if (!_featuresDesignMinCaptured)
            {
                _featuresDesignMinWidth = window.MinWidth;
                _featuresDesignMinHeight = window.MinHeight;
                _featuresDesignMinCaptured = true;
            }
            double inset = AppTheme.FontSize("FeaturesCardInset", 12) * 2;
            double popupWidth = _basePopupWidth * _popupScale;
            double popupHeight = _basePopupHeight * _popupScale;
            if (_fittedWidthDip > 0)
                popupWidth = Math.Min(popupWidth, _fittedWidthDip);
            if (_fittedHeightDip > 0)
                popupHeight = Math.Min(popupHeight, _fittedHeightDip);
            double capW = Math.Max(160, popupWidth - inset);
            double capH = Math.Max(120, popupHeight - inset);
            window.MinWidth = Math.Min(_featuresDesignMinWidth, capW);
            window.MinHeight = Math.Min(_featuresDesignMinHeight, capH);
            window.MaxWidth = Math.Max(window.MinWidth, capW);
            window.MaxHeight = Math.Max(window.MinHeight, capH);
            if (window.Width > window.MaxWidth)
                window.Width = window.MaxWidth;
            if (window.Height > window.MaxHeight)
                window.Height = window.MaxHeight;
        }
        catch { }
    }

    /// <summary>
    /// Session-end containment (owner request 2026-09-13): hiding the popup
    /// is the sole session-end path, so the notes card closes with it —
    /// it must never float alone after the search popup goes away. The
    /// <c>Closed</c> handler clears <c>_featuresWindow</c>. Never throws.
    /// </summary>
    private void CloseFeaturesWindow()
    {
        try { _featuresWindow?.Close(); } catch { }
    }

    /// <summary>
    /// Match-mode toggle (StaysOpenOnClick, owner request 2026-09-13): the
    /// menu stays open so the flipped AND/OR pill is visible in place —
    /// never force-close it here.
    /// </summary>
    private void RaiseModeSelected(SearchMatchMode mode)
    {
        if (mode == _mode)
            return;
        SetMatchMode(mode);
        MatchModeChanged?.Invoke(this, mode);
    }

    private void MaxResultsSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressMaxResultsEcho)
            return;
        int picked = SearchSettings.ClampMaxResults((int)Math.Round(e.NewValue));
        if (picked == _maxResults)
            return;
        SetMaxResults(picked);
        MaxResultsChanged?.Invoke(this, _maxResults);
    }

    private void MaxResultsDecrease_Click(object sender, RoutedEventArgs e) =>
        StepMaxResults(-1);

    private void MaxResultsIncrease_Click(object sender, RoutedEventArgs e) =>
        StepMaxResults(1);

    private void StepMaxResults(int delta)
    {
        int picked = SearchSettings.ClampMaxResults(_maxResults + delta);
        if (picked == _maxResults)
            return;
        SetMaxResults(picked);
        MaxResultsChanged?.Invoke(this, _maxResults);
    }

    public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
        ShowSession(explorerHwnd, folder, hookTimestamp, sessionId, onTaskbar: false);

    /// <summary>
    /// Open or Save search. Same paint as <see cref="ShowFor"/>. The list
    /// is placed on the work-area corner of the monitor that contains
    /// <paramref name="dialogHwnd"/>, not inside that window.
    /// </summary>
    public void ShowForFilePicker(IntPtr dialogHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) =>
        ShowSession(dialogHwnd, folder, hookTimestamp, sessionId, onTaskbar: true);

    private void ShowSession(
        IntPtr explorerHwnd, string folder, long hookTimestamp, long sessionId, bool onTaskbar)
    {
        _warm = false;
        _sessionVisible = true;
        _sessionExplorerHwnd = explorerHwnd;
        _placeOnTaskbar = onTaskbar;
        _searching = false;
        IsHitTestVisible = true;
        if (Opacity < 1)
            Opacity = 1;
        System.Windows.Automation.AutomationProperties.SetAutomationId(this, PopupAutomationId);
        // This session owns the keyboard, so its query field is the sole
        // active caret in the app.
        try
        {
            QueryCaret.IsActive = true;
            QueryCaret.Visibility = Visibility.Visible;
        }
        catch { }

        SetQuery(string.Empty);
        SetQuerySelection(false);
        SetResults(Array.Empty<SearchResult>(), string.Empty);
        StatusText.Text = string.Empty;
        SetSearching(false);
        SetFolderPath(folder, onTaskbar);

        if (onTaskbar)
            PositionOnTaskbar(explorerHwnd);
        else
            PositionNearExplorer(explorerHwnd);
        // Cold detector (200ms-budget accounting): a warm HWND stays shown
        // off-screen, so IsVisible false here means this show pays HWND
        // creation + D3D rebuild + template inflation (500-800ms). Logged so
        // a blown budget points at the right segment instead of ShowFor.
        bool cold = !IsVisible;
        // Arm BEFORE Show: the first Rendering tick after this is the
        // closest timestamp to real pixels (see fields). Re-arms every
        // session; Hide disarms so a cancelled show never logs late.
        _showKeyTs = hookTimestamp;
        _showSessionId = sessionId;
        ArmFirstFrame();
        Show();
        if (cold && sessionId > 0)
            AppLogger.PopupColdShow(sessionId);
        ApplyClickThrough(false);
        // A warm HWND is only MOVED into place (SWP_NOZORDER), so it keeps
        // whatever depth it had — and the folder panel raises the Open/Save
        // window to the top of the topmost band, above this list (owner
        // report 2026-11-15: the list sat behind the file window). Assert
        // the band on every show: the list belongs above the file window,
        // the file window above the panel.
        RaiseToTopBand();
        // Do not activate/focus this window. Explorer remains the owner.
        PlayOpenAnimation();
    }

    /// <summary>
    /// Puts this window at the top of the topmost band without moving,
    /// resizing, or activating it. The window is already topmost
    /// (<c>Topmost="True"</c>); this only re-orders it, so a NOACTIVATE move
    /// or another topmost window raised later cannot leave the list covered
    /// by the Open/Save window it belongs beside. Never throws.
    /// </summary>
    private void RaiseToTopBand()
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            NativeMethods.SetWindowPos(
                hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
        catch { }
    }

    /// <summary>
    /// Open motion: inner host fades 0→1 while rising 10px→0 (ease-out).
    /// Base values in XAML ARE the final state; the From values below only
    /// manifest with a render clock (see <see cref="IsComposed"/>). Skipped
    /// headless: sync final state, zero test impact. Never throws.
    /// </summary>
    private void PlayOpenAnimation()
    {
        if (!IsComposed())
            return;
        try
        {
            var fade = new DoubleAnimation(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(OpenFadeMs)))
            {
                FillBehavior = FillBehavior.Stop,
            };
            Storyboard.SetTarget(fade, RootScaleHost);
            Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));
            var rise = new DoubleAnimation(OpenRisePx, 0.0, new Duration(TimeSpan.FromMilliseconds(OpenRiseMs)))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop,
            };
            Storyboard.SetTarget(rise, RootRiseTransform);
            Storyboard.SetTargetProperty(rise, new PropertyPath(TranslateTransform.YProperty));
            var sb = new Storyboard();
            sb.Children.Add(fade);
            sb.Children.Add(rise);
            sb.Begin(this);
        }
        catch { }
    }

    /// <summary>
    /// First-results entrance: the list fades 0.35→1 once per session (empty
    /// → rows transition only). Per-keystroke re-renders paint instantly —
    /// fading every keystroke would shimmer constantly. Composed-only, like
    /// <see cref="PlayOpenAnimation"/>. Never throws.
    /// </summary>
    private void PlayListEntrance()
    {
        if (!IsComposed())
            return;
        try
        {
            var fade = new DoubleAnimation(0.35, 1.0, new Duration(TimeSpan.FromMilliseconds(ListEntranceMs)))
            {
                FillBehavior = FillBehavior.Stop,
            };
            Storyboard.SetTarget(fade, ResultsList);
            Storyboard.SetTargetProperty(fade, new PropertyPath(UIElement.OpacityProperty));
            var sb = new Storyboard();
            sb.Children.Add(fade);
            sb.Begin(this);
        }
        catch { }
    }

    /// <summary>
    /// Searching-work visual (single owner): the skeleton shows only when
    /// searching with ZERO rows and no empty-state card (first query of a
    /// session). Stops/resets everything otherwise. Base values are always
    /// restored synchronously after stopping the shimmer, so a mid-flight
    /// stop never freezes a half-faded skeleton. Never throws.
    /// </summary>
    private void UpdateSearchingVisuals()
    {
        try
        {
            StopSearchPulse();
            bool showWork = _searching && _sessionVisible;
            SkeletonHost.Opacity = 1.0;
            SkeletonHost.Visibility =
                (showWork && !_emptyStateShown && ResultsList.Items.Count == 0)
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (showWork)
                StartSearchPulse();
        }
        catch { }
    }

    /// <summary>
    /// In-flight shimmer: the skeleton breathes 0.45↔1 until stopped.
    /// Composed-only (a clockless Begin would freeze the From value).
    /// Controllable (stopped by name owner) so Hide/results restore base
    /// values deterministically. Never throws.
    /// </summary>
    private void StartSearchPulse()
    {
        if (!IsComposed())
            return;
        try
        {
            var sb = new Storyboard
            {
                RepeatBehavior = RepeatBehavior.Forever,
                AutoReverse = true,
            };
            var bones = new DoubleAnimation(0.45, 1.0, new Duration(TimeSpan.FromMilliseconds(WorkPulseMs)));
            Storyboard.SetTarget(bones, SkeletonHost);
            Storyboard.SetTargetProperty(bones, new PropertyPath(UIElement.OpacityProperty));
            sb.Children.Add(bones);
            _searchPulse = sb;
            sb.Begin(this, true);
        }
        catch { }
    }

    private void StopSearchPulse()
    {
        try { _searchPulse?.Stop(this); } catch { }
        _searchPulse = null;
    }

    /// <summary>
    /// One-shot first-frame tick (see <c>_showKeyTs</c>): logs
    /// <c>popup.firstframe</c> with keypress→pixels ms, then disarms.
    /// Rendering fires per frame, so this must unsubscribe on first fire —
    /// and <see cref="Hide"/> unsubscribes too, so a show cancelled before
    /// any frame never logs a stale line into the next session.
    /// </summary>
    private void ArmFirstFrame()
    {
        try
        {
            DisarmFirstFrame();
            if (_showKeyTs > 0 && _showSessionId > 0)
            {
                _firstFrameArmed = true;
                CompositionTarget.Rendering += OnFirstFrameAfterShow;
            }
        }
        catch { }
    }

    private void DisarmFirstFrame()
    {
        try
        {
            if (_firstFrameArmed)
            {
                _firstFrameArmed = false;
                CompositionTarget.Rendering -= OnFirstFrameAfterShow;
            }
        }
        catch { }
    }

    private void OnFirstFrameAfterShow(object? sender, EventArgs e)
    {
        try
        {
            DisarmFirstFrame();
            if (_sessionVisible && _showKeyTs > 0 && _showSessionId > 0)
                AppLogger.PopupFirstFrame(_showSessionId, AppLogger.KeyMs(_showKeyTs));
        }
        catch { }
        finally
        {
            _showKeyTs = 0;
            _showSessionId = 0;
        }
    }

    /// <summary>
    /// Ends the user-visible session and keeps the HWND GPU-warm off-screen
    /// (opacity 0, click-through, no AutomationId) so the next
    /// <see cref="ShowFor"/> is a move + fade, not a 500ms D3D rebuild.
    /// Hides the session from UIA / E2E Find-Popup. Idempotent.
    /// Perf: Esc does only the cheap visual teardown here (no Show, no
    /// UpdateLayout — those were the slow-close bills); the full re-warm
    /// compose tick is deferred to ApplicationIdle so Esc returns now.
    /// </summary>
    /// <summary>
    /// Closes the lens settings menu if open. Called from <see cref="Hide"/>
    /// so a dismissed session never leaves an orphan menu behind (the menu
    /// is a separate window outside the popup rect — hiding the popup alone
    /// would strand it). Also called by the controller before outside-click
    /// / foreground dismissal while the menu is open. Never throws. Sets
    /// <c>_menuOpen</c> directly as well as <c>IsOpen = false</c>: the
    /// <c>Closed</c> event is the normal path, but a headless / already-torn
    /// -down menu must not leave the flag stuck true (a stuck flag used to
    /// suppress every later dismissal — the stuck-session bug).
    /// </summary>
    public void CloseMenu()
    {
        try { _menuOpen = false; } catch { }
        try
        {
            var menu = ModeButton?.ContextMenu;
            if (menu is not null && menu.IsOpen)
                menu.IsOpen = false;
        }
        catch { }
    }

    public new void Hide()
    {
        // Captured before the session state is cleared: hiding the popup
        // while it owns the foreground must hand the keyboard back to the
        // Explorer/dialog window, or every later keystroke lands on this
        // parked, invisible window (no panel, no arrows, no address bar).
        IntPtr restoreTo = _sessionExplorerHwnd;
        _sessionVisible = false;
        try { _resizer.Abandon(); } catch { }
        _sessionExplorerHwnd = IntPtr.Zero;
        _placeOnTaskbar = false;
        _placementPin.Unpin();
        _searching = false;
        try
        {
            QueryCaret.IsActive = false;
            QueryCaret.Visibility = Visibility.Collapsed;
        }
        catch { }
        SetFolderPath(null, false);
        DisarmFirstFrame();
        UpdateSearchingVisuals();
        InvalidateIconReveal();
        try { CloseMenu(); } catch { }
        CloseFeaturesWindow();
        try
        {
            IsHitTestVisible = false;
            System.Windows.Automation.AutomationProperties.SetAutomationId(this, string.Empty);
            Opacity = 0;
            ApplyClickThrough(true);
            Left = SystemParameters.VirtualScreenLeft - Math.Max(Width, 64) - 64;
            Top = SystemParameters.VirtualScreenTop - Math.Max(Height, 64) - 64;
        }
        catch { }
        // Parking alone does not move the foreground: if this window owned
        // it (lens-menu teardown), hand it back to the session window now
        // and once more after the menu teardown has settled.
        ReturnForegroundTo(restoreTo);
        try
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.Background, new Action(() => ReturnForegroundTo(restoreTo)));
        }
        catch { }
        try
        {
            Dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle, new Action(EnsureWarm));
        }
        catch { }
    }

    /// <summary>
    /// Hands the foreground back to the session's Explorer/dialog window
    /// when — and only when — this NOACTIVATE popup actually owns it. The
    /// popup never takes typed input: leaving it foreground (WPF menus
    /// restore focus to their owner) makes every keystroke classify as
    /// <c>NonExplorer</c>, so the search panel stops appearing and Explorer's
    /// arrows/address bar look dead. No-op when another window is in front,
    /// so this can never steal focus from the user. Never throws.
    /// </summary>
    private void ReturnForegroundTo(IntPtr target)
    {
        try
        {
            if (target == IntPtr.Zero || !NativeMethods.IsWindow(target))
                return;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || NativeMethods.GetForegroundWindow() != hwnd)
                return;
            NativeMethods.SetForegroundWindow(target);
        }
        catch { }
    }

    /// <summary>
    /// System-attention return (sleep/hibernate resume, unlock, display
    /// change): abandon the pre-sleep placement pin (the monitor/DPI may have
    /// changed) and rebuild the warm state from the CURRENT virtual screen,
    /// so the next keystroke paints inside the screen instead of the old
    /// rectangle. A live session is the controller's to end first
    /// (<c>ForegroundLost</c>); while one is visible this is a no-op.
    /// Never throws.
    /// </summary>
    public void RecoverAfterResume()
    {
        try
        {
            if (_sessionVisible)
                return;
            _placementPin.Unpin();
            _warm = false;
            EnsureWarm();
        }
        catch { }
    }

    /// <summary>
    /// Cheap keep-alive: HWND shown off-screen at opacity 0, click-through,
    /// no session AutomationId. No-op while a session is visible or when
    /// already warm. Invoked from idle startup and whenever Explorer is
    /// focused, so the first letter after a pause does not rebuild D3D.
    /// </summary>
    public void EnsureWarm()
    {
        if (_sessionVisible)
            return;
        try
        {
            QueryCaret.IsActive = false;
            QueryCaret.Visibility = Visibility.Collapsed;
        }
        catch { }
        if (_warm && IsVisible)
        {
            // Explorer-focus re-arm: a cheap compose tick so Windows
            // working-set trim does not leave D3D dead until the first letter.
            try { InvalidateVisual(); } catch { }
            return;
        }
        try
        {
            IsHitTestVisible = false;
            System.Windows.Automation.AutomationProperties.SetAutomationId(this, string.Empty);
            Left = SystemParameters.VirtualScreenLeft - Math.Max(Width, 64) - 64;
            Top = SystemParameters.VirtualScreenTop - Math.Max(Height, 64) - 64;
            // HWND first (no paint), then Show. A first Show at opacity 0
            // without a source can leave IsVisible false in some STA hosts.
            _ = new WindowInteropHelper(this).EnsureHandle();
            ApplyClickThrough(true);
            Show();
            try { UpdateLayout(); } catch { }
            Opacity = 0;
            _warm = true;
        }
        catch
        {
            _warm = false;
        }
    }

    public void SetQuery(string query)
    {
        QueryText.Text = query ?? string.Empty;
        SetQueryCaret(QueryText.Text.Length, QueryText.Text.Length, 0);
    }

    /// <summary>
    /// Draws the caret at <paramref name="caret"/> and a mark over any
    /// selection. The whole line still uses the selection colours when
    /// every character is selected. The caret paints only while a session is
    /// visible (the query owns the keyboard then); a hidden/warm popup keeps
    /// the placement but stays caret-free.
    /// </summary>
    public void SetQueryCaret(int caret, int selectionStart, int selectionLength)
    {
        string text = QueryText.Text ?? string.Empty;
        bool all = text.Length > 0 && selectionStart <= 0 && selectionLength >= text.Length;
        if (all)
        {
            SetQuerySelection(true);
            QuerySelectionMark.Visibility = Visibility.Collapsed;
        }
        else if (selectionLength > 0)
        {
            SetQuerySelection(false);
        }
        else
        {
            SetQuerySelection(false);
            QuerySelectionMark.Visibility = Visibility.Collapsed;
        }
        TextBoxFit.HugText(QueryText);
        CaretPlacement.Place(QueryCaret, QuerySelectionMark, QueryText, caret, selectionStart, selectionLength);
        if (all)
            QuerySelectionMark.Visibility = Visibility.Collapsed;
        try
        {
            QueryCaret.IsActive = _sessionVisible;
            QueryCaret.Visibility = _sessionVisible ? Visibility.Visible : Visibility.Collapsed;
        }
        catch { }
        QueryCaret.Reveal();
    }

    /// <summary>
    /// Full folder path above the search box. File-picker sessions only.
    /// Explorer leaves it hidden. A long path wraps at each separator.
    /// </summary>
    private void SetFolderPath(string? folder, bool show)
    {
        if (!show || string.IsNullOrWhiteSpace(folder))
        {
            FolderPath.Text = string.Empty;
            FolderPath.Visibility = Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(FolderPath, "Current folder");
            return;
        }
        string path = folder.Trim();
        FolderPath.Text = FolderPathText.ForDisplay(path);
        System.Windows.Automation.AutomationProperties.SetName(FolderPath, path);
        FolderPath.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Parked empty-query state (see <c>ISearchPopup.ShowEmptyQuery</c>):
    /// blank list, neutral invitation — never the "No match found" styling,
    /// which is reserved for searched queries with zero hits.
    /// </summary>
    public void ShowEmptyQuery()
    {
        ResultsList.ItemsSource = Array.Empty<SearchResultViewModel>();
        ResultsList.SelectedIndex = -1;
        StatusText.Text = IdleStatus;
        ShowEmptyState(IdleStatus);
        InvalidateIconReveal();
        UpdateSearchingVisuals();
    }

    /// <summary>
    /// Query-text selection highlight (see <c>ISearchPopup.SetQuerySelection</c>).
    /// Uses the OS selection colors (shared system brushes — follows the
    /// user's theme, no local color invention). Both brushes are restored
    /// explicitly: ClearValue would also wipe the XAML values, and a bare
    /// TextBox falls back to its default WHITE chrome (a TextBlock falls
    /// back to transparent, which is why the old code got away with it) —
    /// that white brick hid every typed letter.
    /// </summary>
    public void SetQuerySelection(bool selected)
    {
        if (selected)
        {
            QueryText.Background = System.Windows.SystemColors.HighlightBrush;
            QueryText.Foreground = System.Windows.SystemColors.HighlightTextBrush;
        }
        else
        {
            QueryText.Background = System.Windows.Media.Brushes.Transparent;
            QueryText.Foreground = AppTheme.Brush("QueryTextForeground", System.Windows.Media.Brushes.White);
        }
    }

    /// <summary>
    /// Searching indicator. Clearing it never wipes a status message: it
    /// only replaces the "Searching…" text it set, so "No match found" and
    /// "Search error" survive the searching→done transition that follows
    /// every SetResults/SetError call in the orchestrator.
    /// </summary>
    public void SetSearching(bool searching)
    {
        if (searching)
            StatusText.Text = "Searching…";
        else if (StatusText.Text == "Searching…")
            StatusText.Text = string.Empty;
        _searching = searching;
        UpdateSearchingVisuals();
    }

    /// <summary>
    /// Generic error state. The detail message is intentionally NOT shown:
    /// exception text may embed folder paths or query text (PII), so the
    /// popup renders a fixed string. The parameter is kept (not removed) so
    /// the <c>ISearchPopup</c> contract and recording fakes still capture
    /// the code/category for logs and tests.
    /// </summary>
    public void SetError(string message)
    {
        _ = message;
        StatusText.Text = "Search error";
        HideEmptyState();
        UpdateSearchingVisuals();
    }

    public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
    {
        // Tokenized once per render (not per row): the raw query may carry
        // leading/trailing/multi spaces, while matching and highlighting run
        // on words — so "mai " still highlights "mai" (Q5).
        bool wasEmpty = ResultsList.Items.Count == 0;
        var words = EverythingQueryBuilder.Tokenize(query);
        var rows = results
            .Select((r, i) => new SearchResultViewModel(r, i + 1, words))
            .ToList();
        int directCount = rows.Count;
        int deeperCount = 0;
        // SUBFOLDER-EXT: start — delete with the Subfolder feature
        (rows, directCount, deeperCount) = BuildGroupedRows(results, words);
            // SUBFOLDER-EXT: end — delete with the Subfolder feature
        ResultsList.ItemsSource = rows;
        // Text paints NOW (instant); icons wait for the typing pause —
        // rows render iconless until the trailing tick fills them.
        ArmIconReveal(rows);

        if (ResultsList.Items.Count > 0)
        {
            HideEmptyState();
            SelectFirst();
            // Entrance motion once per session (empty → rows): updates paint
            // instantly, no per-keystroke shimmer (see PlayListEntrance).
            if (wasEmpty)
                PlayListEntrance();
            int shown = directCount + deeperCount;
            bool paintedBoth = false;
            // SUBFOLDER-EXT: start — delete with the Subfolder feature
            if (SubfolderListText.ShowBothGroups(directCount, deeperCount))
            {
                SetBothGroupsStatus(directCount, deeperCount);
                paintedBoth = true;
            }
            // SUBFOLDER-EXT: end — delete with the Subfolder feature
            if (!paintedBoth && truncated)
                SetTopResultsStatus(shown);
            else if (!paintedBoth)
                SetResultCountStatus(shown);
        }
        else
        {
            // Explicit empty state (owner requirement 2026-09-10): never a
            // blank list, and with zero rows no file path is shown either.
            StatusText.Text = NoMatchStatus;
            // Empty query is idle (ShowFor / park), not a failed search —
            // the no-match card is only for a typed query with zero hits.
            if (string.IsNullOrEmpty(query))
                HideEmptyState();
            else
                ShowEmptyState(NoMatchStatus);
        }
        UpdateSearchingVisuals();
    }

    /// <summary>
    /// (Re)starts the trailing icon reveal for <paramref name="rows"/>: text
    /// is already painted, icons land <see cref="IconRevealDelayMs"/> after
    /// the last render. Empty rows stop the timer (nothing to reveal).
    /// Runs on the UI thread like every caller. Never throws.
    /// </summary>
    private void ArmIconReveal(IReadOnlyList<SearchResultViewModel> rows)
    {
        try
        {
            _iconGeneration++;
            _iconRows = rows;
            _iconIndex = 0;
            _iconScheduledGeneration = _iconGeneration;
            _iconTimer.Stop();
            if (rows.Count != 0)
            {
                _iconTimer.Interval = TimeSpan.FromMilliseconds(IconRevealDelayMs);
                _iconTimer.Start();
            }
        }
        catch { }
    }

    /// <summary>
    /// Cancels any pending icon reveal (empty states, session end, teardown):
    /// a tick that can no longer match its generation paints nothing.
    /// Runs on the UI thread like every caller. Never throws.
    /// </summary>
    private void InvalidateIconReveal()
    {
        try
        {
            _iconGeneration++;
            _iconRows = Array.Empty<SearchResultViewModel>();
            _iconIndex = 0;
            _iconTimer.Stop();
        }
        catch { }
    }

    /// <summary>
    /// Trailing icon tick: bulk-fills the CURRENT rows' icons in batches,
    /// after the typing pause. Stale ticks (superseded render, hidden
    /// session) no-op — the same stale-guard idiom as the search pipeline.
    /// Fail-soft like the lookup itself: icons must never break search.
    /// Never throws.
    /// </summary>
    private void OnIconTimerTick(object? sender, EventArgs e)
    {
        try
        {
            _iconTimer.Stop();
            if (!_sessionVisible)
                return;
            if (_iconScheduledGeneration != _iconGeneration)
                return;
            int i = _iconIndex;
            int end = Math.Min(i + IconBatchSize, _iconRows.Count);
            for (; i < end; i++)
            {
                try { _iconRows[i].EnsureIcon(); } catch { }
            }
            _iconIndex = i;
            if (_iconIndex < _iconRows.Count)
            {
                if (_iconScheduledGeneration != _iconGeneration || !_sessionVisible)
                    return;
                _iconTimer.Interval = TimeSpan.FromMilliseconds(IconBatchGapMs);
                _iconTimer.Start();
            }
        }
        catch { }
    }

    /// <summary>
    /// Status-bar count: digits use <c>StatusCountFontWeight</c>, the
    /// " result(s)" label stays regular. Same Run-in-TextBlock wiring as
    /// <see cref="HighlightPartsBehavior"/> — mixed weight inside one
    /// TextBlock so the AutomationId and layout slot stay unchanged.
    /// </summary>
    private void SetResultCountStatus(int count)
    {
        var weight = CountWeight();
        StatusText.Inlines.Clear();
        StatusText.Inlines.Add(new Run(count.ToString()) { FontWeight = weight });
        StatusText.Inlines.Add(new Run(count == 1 ? " result" : " results"));
    }

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    private (List<SearchResultViewModel> Rows, int Direct, int Deeper) BuildGroupedRows(
        IReadOnlyList<SearchResult> results, IReadOnlyList<string> words)
    {
        int directCount = 0;
        int deeperCount = 0;
        foreach (var result in results)
        {
            if (string.IsNullOrEmpty(result.RelativeDir))
                directCount++;
            else
                deeperCount++;
        }
        int subCap = SubfolderListText.DeeperCap(_maxResults, _subfolderShare, directCount);
        var rows = new List<SearchResultViewModel>();
        int number = 1;
        bool dividerAdded = false;
        foreach (var result in results)
        {
            if (!dividerAdded && deeperCount > 0 && !string.IsNullOrEmpty(result.RelativeDir))
            {
                rows.Add(SearchResultViewModel.Divider(SubfolderListText.Divider(deeperCount, subCap)));
                dividerAdded = true;
            }
            rows.Add(new SearchResultViewModel(result, number, words));
            number++;
        }
        return (rows, directCount, deeperCount);
    }

    private void SetBothGroupsStatus(int directCount, int deeperCount)
    {
        var weight = CountWeight();
        StatusText.Inlines.Clear();
        StatusText.Inlines.Add(new Run("Showing "));
        StatusText.Inlines.Add(new Run(directCount.ToString()) { FontWeight = weight });
        StatusText.Inlines.Add(new Run("+"));
        StatusText.Inlines.Add(new Run(deeperCount.ToString())
        {
            FontWeight = weight,
            FontStyle = AppTheme.EmphasisFontStyle(),
        });
        StatusText.Inlines.Add(new Run("="));
        StatusText.Inlines.Add(new Run((directCount + deeperCount).ToString()) { FontWeight = weight });
    }
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>
    /// Overflow status (more ranked hits than the visible cap): same
    /// TextBlock and bold-digit chrome as <see cref="SetResultCountStatus"/>,
    /// wording "Showing the top N" so the count is not mistaken for a
    /// complete folder listing.
    /// </summary>
    private void SetTopResultsStatus(int count)
    {
        var weight = CountWeight();
        StatusText.Inlines.Clear();
        StatusText.Inlines.Add(new Run("Showing the top "));
        StatusText.Inlines.Add(new Run(count.ToString()) { FontWeight = weight });
    }

    private FontWeight CountWeight() => AppTheme.CountFontWeight();

    private void ShowEmptyState(string message)
    {
        EmptyStateText.Text = message;
        EmptyStateHost.Visibility = Visibility.Visible;
        _emptyStateShown = true;
    }

    private void HideEmptyState()
    {
        EmptyStateHost.Visibility = Visibility.Collapsed;
        _emptyStateShown = false;
    }

    /// <summary>
    /// Turns a key-cap word into a filled letter outline so it stays sharp
    /// at this size (the same reason the arrows are Paths, not glyphs).
    /// </summary>
    private void ApplyKeyCapLabel(Path path, string text)
    {
        double em = AppTheme.FontSize("KeyCapLabelEmSize", 12) is double size ? size : 12;
        double height = AppTheme.FontSize("KeyCapLabelSize", 9) is double h ? h : 9;
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(
                AppTheme.MonoFontFamily(),
                AppTheme.BodyFontStyle(),
                AppTheme.TitleFontWeight(),
                FontStretches.Normal),
            em,
            System.Windows.Media.Brushes.Black,
            pixelsPerDip: 1.0);
        var geometry = formatted.BuildGeometry(new System.Windows.Point(0, 0));
        geometry.Freeze();
        path.Data = geometry;
        var bounds = geometry.Bounds;
        if (bounds.Height > 0)
            path.Width = height * (bounds.Width / bounds.Height);
    }

    public void MoveSelection(int delta)
    {
        if (delta == 0 || ResultsList.Items.Count == 0)
            return;
        int index = ResultsList.SelectedIndex;
        int step = delta < 0 ? -1 : 1;
        for (int n = 0; n < Math.Abs(delta); n++)
        {
            int next = NextReal(index, step);
            if (next < 0)
                return;
            index = next;
        }
        ResultsList.SelectedIndex = index;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    private int NextReal(int from, int step)
    {
        int count = ResultsList.Items.Count;
        if (count == 0)
            return -1;
        int index = from;
        for (int n = 0; n < count; n++)
        {
            index += step;
            if (index < 0)
                index = count - 1;
            if (index >= count)
                index = 0;
            if (ResultsList.Items[index] is SearchResultViewModel vm && !vm.IsDivider)
                return index;
        }
        return -1;
    }

    /// <summary>
    /// Home key (see <c>ISearchPopup.SelectFirst</c>): highlight the first
    /// row and bring it into view. Silent no-op on an empty list.
    /// </summary>
    public void SelectFirst()
    {
        for (int i = 0; i < ResultsList.Items.Count; i++)
        {
            if (ResultsList.Items[i] is SearchResultViewModel vm && !vm.IsDivider)
            {
                ResultsList.SelectedIndex = i;
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
                return;
            }
        }
    }

    /// <summary>
    /// End key (see <c>ISearchPopup.SelectLast</c>): highlight the last row
    /// and bring it into view. Silent no-op on an empty list.
    /// </summary>
    public void SelectLast()
    {
        for (int i = ResultsList.Items.Count - 1; i >= 0; i--)
        {
            if (ResultsList.Items[i] is SearchResultViewModel vm && !vm.IsDivider)
            {
                ResultsList.SelectedIndex = i;
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
                return;
            }
        }
    }

    public void ActivateSelected()
    {
        if (ResultsList.SelectedItem is SearchResultViewModel vm && !vm.IsDivider)
            ResultActivated?.Invoke(this, vm.Result);
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fixingSelection)
            return;
        if (ResultsList.SelectedItem is not SearchResultViewModel vm || !vm.IsDivider)
            return;
        _fixingSelection = true;
        try
        {
            int next = NextReal(ResultsList.SelectedIndex, 1);
            if (next >= 0)
                ResultsList.SelectedIndex = next;
        }
        finally
        {
            _fixingSelection = false;
        }
    }

    /// <summary>
    /// Currently highlighted result for selection mirroring (see
    /// <c>ISearchPopup.SelectedResult</c>). Null when the list is empty.
    /// </summary>
    public SearchResult? SelectedResult =>
        ResultsList.SelectedItem is SearchResultViewModel vm ? vm.Result : null;

    /// <summary>
    /// Own top-level HWND once the window source exists (Zero before
    /// first Show). Used by the controller to recognize our own
    /// foreground events: the popup becoming foreground is interacting
    /// with the search app, never attention loss.
    /// </summary>
    public IntPtr WindowHandle
    {
        get
        {
            try { return new WindowInteropHelper(this).Handle; }
            catch { return IntPtr.Zero; }
        }
    }

    /// <summary>
    /// True when <paramref name="hwnd"/> is our own popup window OR the open
    /// Features readme pop (owned chrome — same exemption as the lens menu:
    /// reading it is interacting with the search app, never attention loss).
    /// </summary>
    public bool IsOwnWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        if (hwnd == WindowHandle)
            return true;
        try
        {
            var window = _featuresWindow;
            if (window is not null && hwnd == new WindowInteropHelper(window).Handle)
                return true;
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Physical-pixel hit test for the outside-click dismissal rule: true
    /// when (<paramref name="x"/>, <paramref name="y"/>) (physical screen
    /// pixels, as delivered by the low-level mouse hook) lands inside this
    /// popup OR the open Features readme pop (owned chrome — reading it is
    /// interacting with the search app, never attention loss). False while
    /// hidden. The view owns this geometry; the dismissal
    /// DECISION lives in <c>SessionDismissalPolicy</c>. Must run on the UI
    /// thread (the sole caller is the dispatched click handler).
    /// <para/>
    /// Implemented with Win32 <c>GetWindowRect</c> (physical pixels — the
    /// same space as the hook) so no DIP conversion can misclassify an
    /// inside click as outside on scaled monitors. Any unresolvable
    /// geometry reports outside so the session ends rather than going stale.
    /// </summary>
    public bool ContainsPhysicalPoint(int x, int y)
    {
        if (!_sessionVisible)
            return false;
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return false;
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
                return false;
            if (x >= rect.Left && x < rect.Right
                && y >= rect.Top && y < rect.Bottom)
                return true;
            return IsInFeaturesWindow(x, y);
        }
        catch
        {
            // Unresolvable geometry must never veto a dismissal: report
            // outside so the session ends rather than going stale.
            return false;
        }
    }

    /// <summary>
    /// Readme-chrome hit test (see <see cref="ContainsPhysicalPoint"/>):
    /// true while the Features pop is visible and the point lands inside
    /// its window rect. Closed/hidden/unknown geometry reads outside.
    /// Never throws.
    /// </summary>
    private bool IsInFeaturesWindow(int x, int y)
    {
        try
        {
            var window = _featuresWindow;
            if (window is null || !window.IsVisible)
                return false;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return false;
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
                return false;
            return x >= rect.Left && x < rect.Right
                && y >= rect.Top && y < rect.Bottom;
        }
        catch
        {
            return false;
        }
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // A double-click on the scrollbar, the blank area, or the subfolder
        // divider must not open the highlighted file.
        if (e.OriginalSource is not DependencyObject source)
            return;
        if (ItemsControl.ContainerFromElement(ResultsList, source) is not ListBoxItem item)
            return;
        if (item.DataContext is not SearchResultViewModel vm || vm.IsDivider)
            return;
        ActivateSelected();
    }

    /// <summary>
    /// Fits the popup inside the Explorer window, 1px in from the bottom and
    /// right, and inside that monitor's work area. Open and Save sessions
    /// use <see cref="PositionOnTaskbar"/> instead. A smaller window
    /// shrinks the popup; the configured size is the maximum. All in
    /// PHYSICAL pixels via <see cref="WindowPlacementPin.MovePhysical"/>. Physical is the only
    /// unambiguous unit across monitors: WPF's <c>Window.Left/Top</c> are
    /// 1/96" logical and get re-scaled by the window's current monitor DPI,
    /// which put the popup off-screen once the mixed-DPI second monitor was
    /// in play (dotnet/wpf#4127). Never throws: a positioning failure must
    /// fall back, never break search.
    /// </summary>
    /// <summary>
    /// No real anchor window (missing or fake handle): park the window
    /// entirely off every monitor instead of flashing at the primary
    /// work-area corner. Production always passes a live Explorer or dialog
    /// handle, so this is the fail-soft path for a window that vanished
    /// between the context read and the show — and it keeps automated tests
    /// (which use fake handles) from painting anything on the desktop.
    /// </summary>
    private void ParkOffScreen()
    {
        try
        {
            _placementPin.Unpin();
            Left = SystemParameters.VirtualScreenLeft - Math.Max(Width, 64) - 64;
            Top = SystemParameters.VirtualScreenTop - Math.Max(Height, 64) - 64;
        }
        catch { }
    }

    private void PositionNearExplorer(IntPtr explorerHwnd)
    {
        try
        {
            if (explorerHwnd == IntPtr.Zero || !NativeMethods.IsWindow(explorerHwnd))
            {
                ParkOffScreen();
                return;
            }
            IntPtr monitor = NativeMethods.MonitorFromWindow(explorerHwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                monitor = NativeMethods.MonitorFromWindow(IntPtr.Zero, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
            if (monitor == IntPtr.Zero || !TryMonitorInfo(monitor, out var info))
                return; // no geometry: stay warm off-screen, never mis-place

            // Visible glass, not the invisible resize border. When that
            // cannot be read, the window rect, then the monitor.
            if (!TryVisibleFrame(explorerHwnd, out var anchor))
                anchor = info.rcMonitor;

            double scale = TargetScale(explorerHwnd);
            _lastMonitorScale = scale;
            double configuredW = _basePopupWidth * _popupScale;
            double configuredH = _basePopupHeight * _popupScale;
            var (left, top, width, height) = PopupPlacement.ComputePhysical(
                anchor.Left, anchor.Top, anchor.Right, anchor.Bottom,
                configuredW, configuredH,
                info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom,
                scale);
            HoldPin(left, top, width, height, scale, configuredW, configuredH);
        }
        catch { }
    }

    /// <summary>
    /// Places an Open or Save list on the work-area corner of the monitor
    /// that contains <paramref name="dialogHwnd"/>. That window's rectangle
    /// is not read. DPI comes from the dialog. A missing monitor leaves the
    /// popup where it is.
    /// </summary>
    private void PositionOnTaskbar(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
            {
                ParkOffScreen();
                return;
            }
            IntPtr monitor = NativeMethods.MonitorFromWindow(dialogHwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                monitor = NativeMethods.MonitorFromWindow(IntPtr.Zero, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
            if (monitor == IntPtr.Zero || !TryMonitorInfo(monitor, out var info))
                return;

            double scale = TargetScale(dialogHwnd);
            _lastMonitorScale = scale;
            double configuredW = _basePopupWidth * _popupScale;
            double configuredH = _basePopupHeight * _popupScale;
            var (left, top, width, height) = PopupPlacement.ComputeTaskbarCorner(
                configuredW, configuredH,
                info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom,
                scale);
            HoldPin(left, top, width, height, scale, configuredW, configuredH);
        }
        catch { }
    }

    /// <summary>
    /// Remembers the physical rect, sizes the WPF tree to it, and moves the
    /// HWND. The placement hook keeps this rect when WPF tries to move the
    /// window afterwards.
    /// </summary>
    private void HoldPin(
        double left, double top, double width, double height,
        double scale, double configuredW, double configuredH)
    {
        int leftPx = (int)Math.Round(left);
        int topPx = (int)Math.Round(top);
        int widthPx = Math.Max(1, (int)Math.Round(width));
        int heightPx = Math.Max(1, (int)Math.Round(height));
        _placementPin.Pin(leftPx, topPx, widthPx, heightPx);
        ApplyFittedSize(scale, configuredW, configuredH, widthPx, heightPx);
        WindowPlacementPin.MovePhysical(this, leftPx, topPx, widthPx, heightPx);
    }

    /// <summary>
    /// Visible frame of <paramref name="hwnd"/> in physical pixels.
    /// Prefers the glass bounds (no invisible border). Falls back to the
    /// window rect. False when neither can be read.
    /// </summary>
    private static bool TryVisibleFrame(IntPtr hwnd, out NativeMethods.RECT rect)
    {
        rect = default;
        try
        {
            int bytes = Marshal.SizeOf<NativeMethods.RECT>();
            if (NativeMethods.DwmGetWindowAttribute(
                    hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, bytes) == 0
                && rect.Right > rect.Left && rect.Bottom > rect.Top)
                return true;
        }
        catch { }
        try { return NativeMethods.GetWindowRect(hwnd, out rect); }
        catch { return false; }
    }

    /// <summary>
    /// Writes the fitted size onto the WPF window so the results list
    /// reflows and <see cref="MinHeight"/> cannot force the window back
    /// outside Explorer. An unshrunk fit keeps the exact configured DIP
    /// size (100% stays 640×450). DIP size is applied before
    /// <see cref="WindowPlacementPin.MovePhysical"/>, which owns the real
    /// screen rect. The fit rule itself is <see cref="PopupPlacement.FitDip"/>
    /// (same owner as the folder panel).
    /// </summary>
    private void ApplyFittedSize(
        double scale, double configuredWidth, double configuredHeight,
        double physicalWidth, double physicalHeight)
    {
        double dipW = PopupPlacement.FitDip(configuredWidth, scale, physicalWidth);
        double dipH = PopupPlacement.FitDip(configuredHeight, scale, physicalHeight);
        if (!double.IsFinite(dipW) || !double.IsFinite(dipH) || dipW <= 0 || dipH <= 0)
            return;

        _fittedWidthDip = dipW;
        _fittedHeightDip = dipH;
        double configuredMin = _basePopupMinHeight * _popupScale;
        double fittedMin = Math.Min(configuredMin, dipH);
        if (MinHeight > dipH)
            MinHeight = fittedMin;
        if (MaxHeight < dipH)
            MaxHeight = dipH;
        Width = dipW;
        Height = dipH;
        if (Math.Abs(MinHeight - fittedMin) > 0.01)
            MinHeight = fittedMin;
        ClampFeaturesWindow();
    }

    /// <summary>
    /// Explorer monitor's DPI scale (physical px per 1/96" DIP). Falls back to
    /// 1.0 (96 DPI) when the window is gone; never throws.
    /// </summary>
    private static double TargetScale(IntPtr explorerHwnd)
    {
        try
        {
            uint dpi = NativeMethods.GetDpiForWindow(explorerHwnd);
            if (dpi >= 48)
                return dpi / 96.0;
        }
        catch { }
        return 1.0;
    }

    private static bool TryMonitorInfo(IntPtr monitor, out NativeMethods.MONITORINFO info)
    {
        info = new NativeMethods.MONITORINFO
        {
            cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>(),
        };
        try { return NativeMethods.GetMonitorInfo(monitor, ref info); }
        catch { return false; }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _placementPin.Attach(this);
        ApplyClickThrough(!_sessionVisible);
    }

    /// <summary>
    /// Teardown: a pending icon tick must never fire into a closed window.
    /// The generation bump makes any in-flight tick a no-op first.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        try { InvalidateIconReveal(); } catch { }
        base.OnClosed(e);
    }

    /// <summary>
    /// Layered click-through while GPU-warm (not a session). Always keeps
    /// NOACTIVATE + TOOLWINDOW. Never throws: a style miss only means the
    /// off-screen window might still hit-test, and ContainsPhysicalPoint
    /// already reports outside while not session-visible.
    /// </summary>
    private void ApplyClickThrough(bool enable)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
            if (enable)
                exStyle |= NativeMethods.WS_EX_TRANSPARENT;
            else
                exStyle &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
        }
        catch { }
    }

    /// <summary>
    /// One result row. A CLASS with reference equality, not a record: WPF's
    /// <c>ListBox</c>/<c>Selector</c> selection is identity-based, and
    /// value-equal records desynced it — setting <c>SelectedIndex</c> left the
    /// container selected while the property stayed put, so Up/Down could not
    /// walk the list (owner-reported). Mutable INPC view models want identity.
    /// </summary>
    private sealed class SearchResultViewModel : INotifyPropertyChanged
    {
        public SearchResultViewModel(SearchResult result, int number, IReadOnlyList<string> words)
        {
            Result = result;
            Number = number;
            Words = words;
            Parts = MatchHighlighter.MultiSplit(Result.Name, Words);
            PathParts = MatchHighlighter.MultiSplit(Result.RelativeDir, Words);
        }

        private SearchResultViewModel(string dividerText)
        {
            IsDivider = true;
            DividerText = dividerText;
            Result = new SearchResult(string.Empty, string.Empty, false);
            Words = Array.Empty<string>();
            Parts = MatchHighlighter.MultiSplit(string.Empty, Words);
            PathParts = Parts;
        }

        public static SearchResultViewModel Divider(string text) => new(text);

        public bool IsDivider { get; }

        public string DividerText { get; } = "";

        public bool HasSubPath => !IsDivider && !string.IsNullOrEmpty(Result.RelativeDir);

        public SearchResult Result { get; }

        public int Number { get; }

        public IReadOnlyList<string> Words { get; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name => Result.Name;

        /// <summary>
        /// Pill category + captions (see <c>FileExtensionCategory</c>): the
        /// XAML row template binds <c>Category</c> (brush triggers) and
        /// <c>PillText</c> ("PDF"/"FOLDER") — name-only rows carry no second
        /// line (UX-005, owner 2026-09-10). Data only, colors live in
        /// App.xaml tokens.
        /// </summary>
        public FileCategory Category =>
            FileExtensionCategory.Classify(Result.Name, Result.IsFolder);

        public string PillText =>
            FileExtensionCategory.PillText(Result.Name, Result.IsFolder);

        // Matched-text parts (see MatchHighlighter): computed ONCE per row.
        // Words arrive tokenized per render (not per row) from SetResults;
        // the decision lives in the service, the Runs wiring in
        // HighlightPartsBehavior — this is data only.
        public IReadOnlyList<MatchHighlighter.NamePart> Parts { get; }

        public IReadOnlyList<MatchHighlighter.NamePart> PathParts { get; }

        /// <summary>
        /// The icon Explorer itself shows for this row (registered type
        /// icon, or the file's own icon for real .exe/.lnk/… paths). Starts
        /// null so rows paint TEXT instantly; the trailing reveal tick fills
        /// it via <see cref="EnsureIcon"/> after the typing pause. Null
        /// renders a layout-stable blank slot (the XAML Image is fixed-size),
        /// never a broken search: the lookup never throws.
        /// </summary>
        public ImageSource? Icon
        {
            get => _icon;
            private set
            {
                if (ReferenceEquals(_icon, value))
                    return;
                _icon = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            }
        }

        private ImageSource? _icon;

        /// <summary>
        /// Resolves this row's icon once (idempotent: cache hits make repeats
        /// free). Called ONLY by the trailing reveal tick for current rows —
        /// never per keystroke, never for superseded renders. Never throws.
        /// </summary>
        public void EnsureIcon()
        {
            try
            {
                if (IsDivider || _icon is not null)
                    return;
                Icon = SystemFileIcons.Lookup(Result.Name, Result.FullPath, Result.IsFolder);
            }
            catch { }
        }
    }
}
