using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI;

public partial class SearchPopup : Window
{
    public event EventHandler<SearchResult>? ResultActivated;

    /// <summary>
    /// Raised when the user picks a match mode in the lens settings menu.
    /// The controller persists it and re-runs the live session, if any.
    /// </summary>
    public event EventHandler<SearchMatchMode>? MatchModeChanged;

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

    private SearchMatchMode _mode = SearchMatchMode.And;
    private bool _startOnLogin;
    private bool _menuOpen;

    /// <summary>
    /// True while the lens settings menu is open. The controller consults
    /// this before the outside-click dismissal rule: the menu is a separate
    /// window OUTSIDE the popup rect, so without this every menu click
    /// would end the session the user is configuring.
    /// </summary>
    public bool IsMenuOpen => _menuOpen;

    private const string IdleStatus = "Type to search";
    private const string NoMatchStatus = "No match found";

    public SearchPopup()
    {
        InitializeComponent();
        ModeButton.ContextMenu.Opened += (_, _) =>
        {
            _menuOpen = true;
            StartOnLoginMenuOpening?.Invoke(this, EventArgs.Empty);
        };
        ModeButton.ContextMenu.Closed += (_, _) => _menuOpen = false;
        ApplyKeyCapLabel(HintKeyEnterIcon, "Enter");
        ApplyKeyCapLabel(HintKeyEscIcon, "Esc");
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

    /// <summary>Reflects whether the Startup-folder shortcut exists.</summary>
    public void SetStartOnLogin(bool enabled)
    {
        _startOnLogin = enabled;
        StartOnLoginSubtitle.Text = _startOnLogin
            ? "ON · Click to turn off"
            : "OFF · Click to turn on";
        StartOnLoginPillText.Text = _startOnLogin ? "ON" : "OFF";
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

    private void ModeToggleItem_Click(object sender, RoutedEventArgs e) =>
        RaiseModeSelected(_mode == SearchMatchMode.And ? SearchMatchMode.Or : SearchMatchMode.And);

    private void StartOnLoginItem_Click(object sender, RoutedEventArgs e)
    {
        ModeButton.ContextMenu.IsOpen = false;
        StartOnLoginClicked?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseModeSelected(SearchMatchMode mode)
    {
        ModeButton.ContextMenu.IsOpen = false;
        if (mode == _mode)
            return;
        SetMatchMode(mode);
        MatchModeChanged?.Invoke(this, mode);
    }

    public void ShowFor(IntPtr explorerHwnd, string folder)
    {
        SetQuery(string.Empty);
        SetQuerySelection(false);
        SetResults(Array.Empty<SearchResult>(), string.Empty);
        StatusText.Text = string.Empty;
        SetSearching(false);

        PositionNearExplorer(explorerHwnd);
        Show();
        // Do not activate/focus this window. Explorer remains the owner.
    }

    public void SetQuery(string query) => QueryText.Text = query;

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
    }

    /// <summary>
    /// Query-text selection highlight (see <c>ISearchPopup.SetQuerySelection</c>).
    /// Uses the OS selection colors (shared system brushes — follows the
    /// user's theme, no local color invention); clearing restores the white
    /// query text (QueryTextForeground token). NOTE: Foreground must be
    /// re-applied explicitly — ClearValue would also wipe the XAML
    /// StaticResource value, leaving inherited/default (not white).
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
            QueryText.ClearValue(TextBlock.BackgroundProperty);
            QueryText.Foreground = TryFindResource("QueryTextForeground") as System.Windows.Media.Brush
                ?? System.Windows.Media.Brushes.White;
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
    }

    public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false)
    {
        // Tokenized once per render (not per row): the raw query may carry
        // leading/trailing/multi spaces, while matching and highlighting run
        // on words — so "mai " still highlights "mai" red (Q5).
        var words = EverythingQueryBuilder.Tokenize(query);
        ResultsList.ItemsSource = results
            .Select((r, i) => new SearchResultViewModel(r, i + 1, words))
            .ToList();

        if (ResultsList.Items.Count > 0)
        {
            HideEmptyState();
            ResultsList.SelectedIndex = 0;
            if (truncated)
                SetTopResultsStatus(ResultsList.Items.Count);
            else
                SetResultCountStatus(ResultsList.Items.Count);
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

    private FontWeight CountWeight() =>
        TryFindResource("StatusCountFontWeight") is FontWeight fw
            ? fw
            : FontWeights.Bold;

    private void ShowEmptyState(string message)
    {
        EmptyStateText.Text = message;
        EmptyStateHost.Visibility = Visibility.Visible;
    }

    private void HideEmptyState() =>
        EmptyStateHost.Visibility = Visibility.Collapsed;

    /// <summary>
    /// Turns a key-cap word into a filled letter outline so it stays sharp
    /// at this size (the same reason the arrows are Paths, not glyphs).
    /// </summary>
    private void ApplyKeyCapLabel(Path path, string text)
    {
        double em = TryFindResource("KeyCapLabelEmSize") is double size ? size : 12;
        double height = TryFindResource("KeyCapLabelSize") is double h ? h : 9;
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(
                new System.Windows.Media.FontFamily("Segoe UI"),
                FontStyles.Normal,
                FontWeights.SemiBold,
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
        if (ResultsList.Items.Count == 0) return;

        int index = ResultsList.SelectedIndex + delta;
        if (index < 0) index = ResultsList.Items.Count - 1;
        if (index >= ResultsList.Items.Count) index = 0;

        ResultsList.SelectedIndex = index;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    /// <summary>
    /// Home key (see <c>ISearchPopup.SelectFirst</c>): highlight the first
    /// row and bring it into view. Silent no-op on an empty list.
    /// </summary>
    public void SelectFirst()
    {
        if (ResultsList.Items.Count == 0) return;
        ResultsList.SelectedIndex = 0;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    /// <summary>
    /// End key (see <c>ISearchPopup.SelectLast</c>): highlight the last row
    /// and bring it into view. Silent no-op on an empty list.
    /// </summary>
    public void SelectLast()
    {
        if (ResultsList.Items.Count == 0) return;
        ResultsList.SelectedIndex = ResultsList.Items.Count - 1;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    public void ActivateSelected()
    {
        if (ResultsList.SelectedItem is SearchResultViewModel vm)
            ResultActivated?.Invoke(this, vm.Result);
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
    /// True when <paramref name="hwnd"/> is our own popup window.
    /// </summary>
    public bool IsOwnWindow(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && hwnd == WindowHandle;

    /// <summary>
    /// Physical-pixel hit test for the outside-click dismissal rule: true
    /// when (<paramref name="x"/>, <paramref name="y"/>) (physical screen
    /// pixels, as delivered by the low-level mouse hook) lands inside this
    /// popup. False while hidden. The view owns this geometry; the dismissal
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
        if (!IsVisible)
            return false;
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return false;
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
                return false;
            return x >= rect.Left && x < rect.Right
                && y >= rect.Top && y < rect.Bottom;
        }
        catch
        {
            // Unresolvable geometry must never veto a dismissal: report
            // outside so the session ends rather than going stale.
            return false;
        }
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => ActivateSelected();

    private void PositionNearExplorer(IntPtr explorerHwnd)
    {
        const double Margin = 12;
        double popupWidth = Width;
        double popupHeight = ActualHeight > 0 ? ActualHeight : Height;

        // Position in WPF DIPs, resolved from the Explorer window's own monitor.
        // Never throws: a positioning failure must fall back, never break search.
        try
        {
            if (NativeMethods.GetWindowRect(explorerHwnd, out var rect))
            {
                uint dpi = 96;
                try { dpi = NativeMethods.GetDpiForWindow(explorerHwnd); } catch { }
                if (dpi == 0) dpi = 96;
                double scale = dpi / 96.0;

                // Device pixels; handles negative-coordinate monitors natively.
                var workPx = System.Windows.Forms.Screen.FromHandle(explorerHwnd).WorkingArea;

                double expRight = rect.Right / scale;
                double expBottom = rect.Bottom / scale;
                double waLeft = workPx.Left / scale;
                double waTop = workPx.Top / scale;
                double waRight = workPx.Right / scale;
                double waBottom = workPx.Bottom / scale;

                double left = Math.Max(waLeft, Math.Min(expRight - popupWidth - Margin, waRight - popupWidth));
                double top = Math.Max(waTop, Math.Min(expBottom - popupHeight - Margin, waBottom - popupHeight));

                Left = left;
                Top = top;
                return;
            }
        }
        catch { }

        var primary = SystemParameters.WorkArea;
        Left = primary.Right - popupWidth - Margin;
        Top = primary.Bottom - popupHeight - Margin;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
            exStyle | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
    }

    private sealed record SearchResultViewModel(SearchResult Result, int Number, IReadOnlyList<string> Words)
    {
        public string Name => Result.Name;

        /// <summary>
        /// Pill category + captions (see <c>FileExtensionCategory</c>): the
        /// XAML row template binds <c>Category</c> (brush triggers),
        /// <c>PillText</c> ("PDF"/"FOLDER") and <c>MetaText</c> (second
        /// line) — data only, colors live in App.xaml tokens.
        /// </summary>
        public FileCategory Category =>
            FileExtensionCategory.Classify(Result.Name, Result.IsFolder);

        public string PillText =>
            FileExtensionCategory.PillText(Result.Name, Result.IsFolder);

        public string MetaText =>
            FileExtensionCategory.TypeLabel(Result.Name, Result.IsFolder);

        // Matched-text parts (see MatchHighlighter): computed ONCE per row.
        // Words arrive tokenized per render (not per row) from SetResults;
        // the decision lives in the service, the Runs wiring in
        // HighlightPartsBehavior — this is data only.
        public IReadOnlyList<MatchHighlighter.NamePart> Parts { get; } =
            MatchHighlighter.MultiSplit(Result.Name, Words);

        /// <summary>
        /// The icon Explorer itself shows for this row (registered type
        /// icon, or the file's own icon for real .exe/.lnk/… paths). Null
        /// degrades to a blank slot — the lookup never throws, so search
        /// can never break over an icon.
        /// </summary>
        public ImageSource? Icon =>
            SystemFileIcons.Lookup(Result.Name, Result.FullPath, Result.IsFolder);
    }
}
