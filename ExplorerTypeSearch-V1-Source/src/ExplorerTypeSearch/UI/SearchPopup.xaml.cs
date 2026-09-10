using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI;

public partial class SearchPopup : Window
{
    public event EventHandler<SearchResult>? ResultActivated;

    public SearchPopup()
    {
        InitializeComponent();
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
        StatusText.Text = "Type to search";
    }

    /// <summary>
    /// Query-text selection highlight (see <c>ISearchPopup.SetQuerySelection</c>).
    /// Uses the OS selection colors (shared system brushes — follows the
    /// user's theme, no local color invention); clearing restores the XAML
    /// values via ClearValue.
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
            QueryText.ClearValue(TextBlock.ForegroundProperty);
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
    }

    public void SetResults(IReadOnlyList<SearchResult> results, string query)
    {
        ResultsList.ItemsSource = results
            .Select((r, i) => new SearchResultViewModel(r, i + 1, query))
            .ToList();

        if (ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = 0;
            if (StatusText.Text == "No match found")
                StatusText.Text = string.Empty;
        }
        else
        {
            // Explicit empty state (owner requirement 2026-09-10): never a
            // blank list, and with zero rows no file path is shown either.
            StatusText.Text = "No match found";
        }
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
    /// Physical-pixel hit test for the outside-click dismissal rule: true
    /// when (<paramref name="x"/>, <paramref name="y"/>) (physical screen
    /// pixels, as delivered by the low-level mouse hook) lands inside this
    /// popup. False while hidden. The view owns this geometry because only
    /// it knows the DIP↔pixel scale (<see cref="PointFromScreen"/>); the
    /// dismissal DECISION lives in <c>SessionDismissalPolicy</c>. Must run
    /// on the UI thread (the sole caller is the dispatched click handler).
    /// </summary>
    public bool ContainsPhysicalPoint(int x, int y)
    {
        if (!IsVisible || ActualWidth <= 0 || ActualHeight <= 0)
            return false;
        try
        {
            var local = PointFromScreen(new System.Windows.Point(x, y));
            return local.X >= 0 && local.X < ActualWidth
                && local.Y >= 0 && local.Y < ActualHeight;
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

    private sealed record SearchResultViewModel(SearchResult Result, int Number, string Query)
    {
        public string Name => Result.Name;

        // Matched-text split (see MatchHighlighter): one-line delegations
        // so the row template can bind three Runs (middle one red). The
        // decision lives in the service; this is wiring only.
        private MatchHighlighter.HighlightedName Split => MatchHighlighter.Split(Result.Name, Query);
        public string NameBefore => Split.Before;
        public string NameMatch => Split.Match;
        public string NameAfter => Split.After;

        /// <summary>
        /// The icon Explorer itself shows for this row (registered type
        /// icon, or the file's own icon for real .exe/.lnk/… paths). Null
        /// degrades to a blank slot — the lookup never throws, so search
        /// can never break over an icon.
        /// </summary>
        public ImageSource? Icon =>
            SystemFileIcons.Lookup(Result.Name, Result.FullPath, Result.IsFolder);
    }

    private static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        // NOTE: GetDpiForWindow lives in user32.dll (winuser.h), NOT shcore.dll.
        // A wrong-DLL P/Invoke throws EntryPointNotFound and silently fell back
        // to 96 DPI, double-scaling every coordinate on scaled monitors.
        [DllImport("user32.dll")]
        public static extern uint GetDpiForWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    }
}
