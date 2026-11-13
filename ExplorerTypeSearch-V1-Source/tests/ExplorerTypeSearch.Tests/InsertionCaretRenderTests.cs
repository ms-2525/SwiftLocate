using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The search line and the folder-panel boxes never take keyboard focus, so
/// Windows will not draw a caret for them. These tests pin the drawn caret:
/// it sits at the end of the typed text, stays inside the box when the line
/// is long, and only one box shows it while the add-favourite prompt is open.
/// </summary>
[Collection("LoggerSerial")]
public sealed class InsertionCaretRenderTests
{
    [Theory]
    [InlineData(0u, true)]
    [InlineData(uint.MaxValue, true)]
    [InlineData(530u, false)]
    public void BlinkInterval_IsSteadyOnlyWhenWindowsTurnsBlinkOff(uint milliseconds, bool steady)
    {
        TimeSpan? interval = InsertionCaret.BlinkInterval(milliseconds);

        if (steady)
            Assert.Null(interval);
        else
            Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), interval);
    }

    [Fact]
    public void SearchQuery_CaretSitsAtTheEnd_AndStaysInsideALongLine()
    {
        RunSearch(popup =>
        {
            ShowSearch(popup);
            popup.SetQuery("invoice");
            popup.UpdateLayout();

            var query = (TextBox)popup.FindName("QueryText")!;
            var caret = (FrameworkElement)popup.FindName("QueryCaret")!;
            var bar = QueryBarOf(query);
            AssertCaretAtEnd(query, caret, bar, "short");
            AssertCaretHugsRenderedEnd(query, caret, bar, "short");
            Assert.False(caret.IsHitTestVisible);
            Assert.Equal(HorizontalAlignment.Left, query.HorizontalAlignment);

            popup.SetQuerySelection(true);
            popup.UpdateLayout();
            if (query.ActualWidth >= bar.ActualWidth / 2)
                throw new InvalidOperationException("selection still floods the query bar");

            popup.SetQuery(new string('m', 80));
            popup.UpdateLayout();
            AssertCaretInside(caret, bar, "long");
            AssertCaretHugsRenderedEnd(query, caret, bar, "long");
        });
    }

    [Fact]
    public void SearchQuery_EmptyLine_StillShowsTheCaret()
    {
        RunSearch(popup =>
        {
            ShowSearch(popup);
            popup.SetQuery(string.Empty);
            popup.UpdateLayout();

            var query = (TextBox)popup.FindName("QueryText")!;
            var caret = (FrameworkElement)popup.FindName("QueryCaret")!;
            AssertCaretAtEnd(query, caret, QueryBarOf(query), "empty");
            AssertCaretHugsRenderedEnd(query, caret, QueryBarOf(query), "empty");
        });
    }

    [Fact]
    public void SearchQuery_HideHidesTheCaret_AndShowRestoresIt()
    {
        RunSearch(popup =>
        {
            ShowSearch(popup);
            popup.SetQuery("invoice");
            popup.UpdateLayout();

            var caret = (FrameworkElement)popup.FindName("QueryCaret")!;
            if (caret.Visibility != Visibility.Visible)
                throw new InvalidOperationException("search caret hidden while session visible");

            popup.Hide();
            Pump();
            popup.UpdateLayout();
            if (caret.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("search caret stayed up after hide");

            ShowSearch(popup);
            popup.SetQuery("invoice");
            popup.UpdateLayout();
            if (caret.Visibility != Visibility.Visible)
                throw new InvalidOperationException("search caret did not return on show");
        });
    }

    [Fact]
    public void FolderPanel_CaretFollowsTheActiveBox()
    {
        RunPanel(panel =>
        {
            // Park the real window off-screen for the whole test: render
            // assertions must never paint on the owner's desktop.
            panel.Left = -8000;
            panel.Top = -8000;
            panel.Show();
            Pump();
            panel.UpdateLayout();

            var view = (IFolderPanelView)panel;
            // A freshly shown panel owns no keyboard, so no caret blinks
            // until the search bar is clicked (the reported bug).
            var query = (TextBox)panel.FindName("FolderPanelQuery")!;
            var queryCaret = (FrameworkElement)panel.FindName("FolderPanelQueryCaret")!;
            if (queryCaret.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("filter caret blinked while inactive");

            view.SetFilterActive(true);
            view.SetQueryText("gst");
            panel.UpdateLayout();

            var bar = (FrameworkElement)panel.FindName("PanelSearchBar")!;
            AssertCaretAtEnd(query, queryCaret, bar, "filter");
            AssertCaretHugsRenderedEnd(query, queryCaret, bar, "filter");

            var result = FolderPanelFilter.Apply(
                new[] { @"C:\A\One" },
                new[] { @"C:\F\One" },
                Array.Empty<string>(),
                "");
            view.RenderSections(result.Sections, 0, null, "", 2);
            view.SetFavouritesPage(true, new[]
            {
                new FavouriteEntry(@"C:\F\One", ShowInPanel: true, ShowInGlobalSearch: true),
            });
            view.SetFavouriteEditor(true, @"C:\part", null);
            panel.UpdateLayout();

            if (queryCaret.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("filter caret stayed up while the favourites page was open");

            var editorCaret = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddCaret");
            var editorText = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddText");
            var editor = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddArea");
            AssertCaretAtEnd(editorText, editorCaret, editor, "favourite");
            AssertCaretHugsRenderedEnd((TextBox)editorText, editorCaret, editor, "favourite");

            view.SetFavouriteEditor(true, new string('p', 80), null);
            panel.UpdateLayout();
            editorCaret = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddCaret");
            editor = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddArea");
            AssertCaretInside(editorCaret, editor, "long favourite");
            AssertCaretHugsRenderedEnd(
                (TextBox)FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddText"),
                editorCaret, editor, "long favourite");

            view.SetFavouriteEditor(false, string.Empty, null);
            view.SetFavouritesPage(false, Array.Empty<FavouriteEntry>());
            panel.UpdateLayout();
            if (queryCaret.Visibility != Visibility.Visible)
                throw new InvalidOperationException("filter caret did not return");

            // Releasing the keyboard hides every caret; acquiring shows the
            // one box that owns it.
            view.SetFilterActive(false);
            panel.UpdateLayout();
            if (queryCaret.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("filter caret stayed up after release");

            view.SetFavouritesPage(true, new[]
            {
                new FavouriteEntry(@"C:\F\One", ShowInPanel: true, ShowInGlobalSearch: true),
            });
            view.SetFavouriteEditor(true, @"C:\part", null);
            panel.UpdateLayout();
            editorCaret = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddCaret");
            if (editorCaret.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("favourite caret blinked while inactive");

            view.SetFilterActive(true);
            view.SetFavouriteEditor(true, @"C:\part", null);
            panel.UpdateLayout();
            editorCaret = FindById(panel, "ExplorerTypeSearch.FolderPanelFavouriteAddCaret");
            if (editorCaret.Visibility != Visibility.Visible)
                throw new InvalidOperationException("favourite caret did not activate");
            if (queryCaret.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("filter caret stayed up while the favourite box was open");
        });
    }

    private static void ShowSearch(SearchPopup popup)
    {
        popup.ShowFor(IntPtr.Zero, @"C:\");
        Pump();
        popup.UpdateLayout();
    }

    private static void Pump() =>
        Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Background);

    private static Border QueryBarOf(DependencyObject start)
    {
        DependencyObject? node = start;
        while (node is not null)
        {
            if (node is Border border)
                return border;
            node = LogicalTreeHelper.GetParent(node);
        }
        throw new InvalidOperationException("query bar missing");
    }

    private static FrameworkElement FindById(DependencyObject root, string id)
    {
        FrameworkElement? found = null;
        Walk(root);
        return found ?? throw new InvalidOperationException($"missing {id}");

        void Walk(DependencyObject node)
        {
            if (found is not null)
                return;
            if (node is FrameworkElement element
                && AutomationProperties.GetAutomationId(element) == id)
            {
                found = element;
                return;
            }
            foreach (object child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject next)
                    Walk(next);
            }
        }
    }

    private static void AssertCaretAtEnd(
        FrameworkElement text, FrameworkElement caret, FrameworkElement host, string label)
    {
        if (caret.Visibility != Visibility.Visible)
            throw new InvalidOperationException($"{label}: caret hidden");
        if (caret.ActualWidth <= 0 || caret.ActualHeight <= 0)
            throw new InvalidOperationException($"{label}: caret has no size");
        Point textEnd = text.TranslatePoint(new Point(text.ActualWidth, 0), host);
        Point caretAt = caret.TranslatePoint(new Point(0, 0), host);
        double gap = caretAt.X - textEnd.X;
        // ±0.05 DIP slack: TranslatePoint rounds through device pixels
        // (plus async bundled-font load can shift the two FormattedText
        // measures by sub-pixel), so an exact -2.0 threshold flakes by
        // ~0.0004 on some hosts. The contract is unchanged: caret at text end.
        if (gap < -2.05 || gap > 8.05)
            throw new InvalidOperationException($"{label}: caret gap {gap:0.0}");
        AssertCaretInside(caret, host, label);
    }

    /// <summary>
    /// The normal-field pin: the drawn caret must sit at the RENDERED end
    /// of the text (read back from layout itself), not merely inside the
    /// box. The old parallel estimator passed <see cref="AssertCaretAtEnd"/>
    /// while floating ~8px past the last glyph on long lines.
    /// </summary>
    private static void AssertCaretHugsRenderedEnd(
        TextBox box, FrameworkElement caret, FrameworkElement host, string label)
    {
        if (caret.Visibility != Visibility.Visible)
            throw new InvalidOperationException($"{label}: caret hidden");
        box.UpdateLayout();
        Rect end = box.GetRectFromCharacterIndex(box.Text.Length);
        if (end.Width < 0 || end.Height <= 0)
            throw new InvalidOperationException($"{label}: no rendered end");
        Point renderedEnd = box.TranslatePoint(new Point(end.X, 0), host);
        Point caretAt = caret.TranslatePoint(new Point(0, 0), host);
        double gap = caretAt.X - renderedEnd.X;
        if (Math.Abs(gap) > 2.05)
            throw new InvalidOperationException($"{label}: caret {gap:0.0} from rendered end");
        AssertCaretInside(caret, host, label);
    }

    private static void AssertCaretInside(FrameworkElement caret, FrameworkElement host, string label)
    {
        if (host.ActualWidth < 40)
            throw new InvalidOperationException($"{label}: host not laid out ({host.ActualWidth:0.0})");
        Point at = caret.TranslatePoint(new Point(0, 0), host);
        if (at.X < -1 || at.X > host.ActualWidth)
            throw new InvalidOperationException(
                $"{label}: caret x={at.X:0.0} outside 0..{host.ActualWidth:0.0}");
    }

    /// <summary>
    /// Creates the shared WPF application on a thread that does not pump
    /// a dispatcher. A later test thread can show a window and exit
    /// without being the thread that constructed the application.
    /// </summary>
    private static void WarmApplication()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { TestApplication.Ensure(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Application warm hung.");
        if (error is not null)
            throw error;
    }

    private static void RunSearch(Action<SearchPopup> body)
    {
        WarmApplication();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                TestApplication.Ensure();
                popup = new SearchPopup();
                body(popup);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Search caret thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    private static void RunPanel(Action<FolderPanelWindow> body)
    {
        WarmApplication();
        Exception? error = null;
        var thread = new Thread(() =>
        {
            FolderPanelWindow? panel = null;
            try
            {
                TestApplication.Ensure();
                panel = new FolderPanelWindow();
                body(panel);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { panel?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Panel caret thread hung.");
        Assert.True(error is null, error?.ToString());
    }
}
