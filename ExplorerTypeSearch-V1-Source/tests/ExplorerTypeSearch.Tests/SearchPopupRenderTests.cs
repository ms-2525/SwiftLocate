using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Guards popup template instantiation. A mistyped theme token (e.g. a
/// Double where GridLength is required) compiles cleanly but throws
/// XamlParseException at FIRST RENDER — the production crash where the
/// first search completed and the app died painting row 1. `LoadContent`
/// is the exact failing operation (FrameworkTemplate.LoadTemplateXaml);
/// virtualized containers cannot be forced without showing UI, so the
/// templates are instantiated directly on an STA thread.
/// <para/>
/// Shares the LoggerSerial collection so it never runs in parallel with
/// AppControllerTests: both realize the single WPF Application's resource
/// dictionary, and concurrent realization corrupts the non-concurrent
/// dictionary ("Cannot create more than one Application" / dictionary
/// corruption — observed 2026-09-11).
/// </summary>
[Collection("LoggerSerial")]
public sealed class SearchPopupRenderTests
{
    /// <summary>
    /// xUnit runs all tests in one AppDomain: only the FIRST test may
    /// construct the singleton <c>Application</c>. Later tests reuse it
    /// (its resources were initialized by whoever created it). Serialized
    /// across classes via <see cref="TestApplication"/>.
    /// </summary>
    private static void EnsureTestApplication() => TestApplication.Ensure();

    [Fact]
    public void RowTemplates_Instantiate_WithoutThrowing()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            try
            {
                // Theme tokens resolve against Application.Resources. NOTE:
                // unlike Window, an Application ctor does NOT load its XAML
                // (production Main() calls InitializeComponent explicitly),
                // so the test must do the same or every token lookup fails.
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                diag = $"tokens={resources.Count}, " +
                        $"hasIconColumn={resources.Contains("ResultIconColumnWidth")}";
                var popup = new SearchPopup();
                var list = (ListBox)popup.FindName("ResultsList")!;
                // ItemTemplate: icon-column Width token lives here.
                var itemRoot = (FrameworkElement)list.ItemTemplate.LoadContent();
                // Row ControlTemplate: row/corner tokens live here.
                var templateSetter = list.ItemContainerStyle.Setters
                    .OfType<Setter>()
                    .First(s => s.Property == Control.TemplateProperty);
                var rowRoot = (FrameworkElement)((ControlTemplate)templateSetter.Value).LoadContent();
                diag += $", itemRoot={itemRoot.GetType().Name}, rowRoot={rowRoot.GetType().Name}";
                popup.Close();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// Guards row rendering WITH data — the exact production first-render
    /// path (2026-09-10 crash: TwoWay-by-default <c>Run.Text</c> bindings on
    /// the get-only highlight properties threw at container generation,
    /// killing the process on the first search with results).
    /// <c>LoadContent</c> above can never catch this class of fault: without
    /// a data item no binding attaches. This test delivers real results
    /// through the public <c>SetResults</c> seam and forces a synchronous
    /// layout pass, so binding-attach faults go red here instead of in prod.
    /// </summary>
    [Fact]
    public void RowTemplate_WithData_RendersWithoutThrowing()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                // Zero HWND: positioning falls back to the primary work area;
                // the window never activates (NOACTIVATE), it only hosts layout.
                popup.ShowFor(IntPtr.Zero, "C:\\");
                popup.SetResults(
                    new[]
                    {
                        new SearchResult("apple.txt", "C:\\docs\\apple.txt", false),
                        new SearchResult("pineapple.doc", "C:\\docs\\pineapple.doc", false),
                    },
                    "app");
                // Show() is async: pump the queue so the window takes effect,
                // then force layout synchronously (see below for why).
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
                popup.UpdateLayout();
                var list = (ListBox)popup.FindName("ResultsList")!;
                diag = $"items={list.Items.Count}, selected={list.SelectedIndex}";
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// Guards the rendered filename TEXT (2026-09-10: file "main" rendered
    /// as "mai n" — XAML whitespace/newlines between the three highlight
    /// Runs collapses to literal spaces, splitting the name). Fails on the
    /// text content, not the colors: same name, matching part red.
    /// </summary>
    [Fact]
    public void RowTemplate_WithData_RendersNameWithoutGaps()
    {
        Exception? error = null;
        string rendered = string.Empty;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                // Headless by design: the popup is NEVER shown. Depending on
                // Show() made this test order/load-dependent (in-suite the
                // window could stay invisible with zero size, so no row
                // containers generated). Measuring the list with a fixed
                // viewport generates containers synchronously on this STA
                // thread — deterministic with or without a visible window.
                popup = new SearchPopup();
                popup.SetResults(
                    new[] { new SearchResult("main.txt", "C:\\docs\\main.txt", false) },
                    "mai");
                var list = (ListBox)popup.FindName("ResultsList")!;
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                var container = list.ItemContainerGenerator.ContainerFromIndex(0)
                    as DependencyObject;
                diag = $"items={list.Items.Count}, " +
                       $"genStatus={list.ItemContainerGenerator.Status}, " +
                       $"containerNull={container is null}";
                // Concatenate the Runs: TextBlock.Text stays empty when
                // Inlines are set directly, and the phantom spaces (if any)
                // live inside those very Runs.
                rendered = FindNameTextBlock(container) is TextBlock nameBlock
                    ? string.Concat(nameBlock.Inlines.OfType<Run>().Select(r => r.Text))
                    : "<no-textblock>";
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
        Assert.True(rendered == "main.txt", $"diag=[{diag}] rendered=[{rendered}]");
    }

    /// <summary>
    /// Guards per-word red highlighting end to end (Q3): every matched word
    /// renders with the shared MatchHighlight brush, gaps with the default —
    /// same name, matches in red.
    /// </summary>
    [Fact]
    public void RowTemplate_WithWords_MatchedRunsAreRed()
    {
        Exception? error = null;
        var redTexts = new List<string>();
        var gapTexts = new List<string>();
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                popup.SetResults(
                    new[] { new SearchResult("my annual report.docx", @"C:\docs\my annual report.docx", false) },
                    "annual report");
                var list = (ListBox)popup.FindName("ResultsList")!;
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                var container = list.ItemContainerGenerator.ContainerFromIndex(0)
                    as DependencyObject;
                var nameBlock = FindNameTextBlock(container);
                diag = $"containerNull={container is null}, blockNull={nameBlock is null}";
                if (nameBlock is null)
                    return;
                var expectedRed = System.Windows.Application.Current!.Resources["MatchHighlight"] as Brush;
                foreach (var run in nameBlock.Inlines.OfType<Run>())
                {
                    if (expectedRed is not null && ReferenceEquals(run.Foreground, expectedRed))
                        redTexts.Add(run.Text);
                    else
                        gapTexts.Add(run.Text);
                }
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
        Assert.Equal(["annual", "report"], redTexts);
        Assert.Equal(["my ", " ", ".docx"], gapTexts);
    }

    /// <summary>
    /// Ctrl+A selection (BRD FR-021) must hug the typed query, not flood the
    /// whole query bar. The query TextBlock is the DockPanel's fill child:
    /// under the default Stretch sizing it is as wide as the bar, so the
    /// selection Background painted the entire bar blue (reported live).
    /// Left sizing keeps the painted box to the text itself.
    /// </summary>
    [Fact]
    public void QueryText_DoesNotStretchAcrossQueryBar()
    {
        Exception? error = null;
        HorizontalAlignment alignment = default;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureTestApplication();
                var popup = new SearchPopup();
                var queryText = (TextBlock)popup.FindName("QueryText")!;
                alignment = queryText.HorizontalAlignment;
                popup.Close();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"error=[{error}]");
        Assert.Equal(HorizontalAlignment.Left, alignment);
    }

    /// <summary>
    /// Footer chrome invariant (owner screenshot 2026-09-11): the hint
    /// strip sits in the band between the query bar and the popup bottom
    /// padding. <c>StatusBarMargin.Top</c> equals <c>PopupPadding</c> and
    /// <c>StatusBarMargin.Bottom</c> is 0 so the padding below the row is
    /// not double-counted — equal air above and below the text.
    /// </summary>
    [Fact]
    public void StatusBarMargin_CentersHintStripInFooterBand()
    {
        Exception? error = null;
        Thickness queryBarMargin = default;
        Thickness statusBarMargin = default;
        Thickness popupPadding = default;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                queryBarMargin = (Thickness)resources["QueryBarMargin"];
                statusBarMargin = (Thickness)resources["StatusBarMargin"];
                popupPadding = (Thickness)resources["PopupPadding"];
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"error=[{error}]");
        Assert.Equal(
            queryBarMargin.Bottom + statusBarMargin.Top,
            statusBarMargin.Bottom + popupPadding.Bottom);
    }

    /// <summary>
    /// Live layout of the same footer band across every status-bar state
    /// (empty / searching / results / no-match / error). Token arithmetic
    /// above can still drift from the visual tree (query-bar border, text
    /// metrics); this measures the realized gap from the search-box bottom
    /// to the hint strip and from the hint strip to the popup bottom border.
    /// Also pins left status text and right keyboard hints on one midline.
    /// </summary>
    [Fact]
    public void StatusBar_IsVerticallyCentered_BetweenQueryBarAndBottomBorder()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                popup.ShowFor(IntPtr.Zero, "C:\\");
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
                popup.UpdateLayout();

                popup.ShowEmptyQuery();
                popup.UpdateLayout();
                diag = MeasureFooter(popup, "empty");

                popup.SetSearching(true);
                popup.UpdateLayout();
                diag += " | " + MeasureFooter(popup, "searching");

                popup.SetSearching(false);
                popup.SetResults(
                    new[] { new SearchResult("apple.txt", "C:\\docs\\apple.txt", false) },
                    "app");
                popup.UpdateLayout();
                diag += " | " + MeasureFooter(popup, "results");

                popup.SetResults(Array.Empty<SearchResult>(), "zzz");
                popup.UpdateLayout();
                diag += " | " + MeasureFooter(popup, "no-match");

                popup.SetError("x");
                popup.UpdateLayout();
                diag += " | " + MeasureFooter(popup, "error");
            }
            catch (Exception ex)
            {
                error = ex;
                if (diag.Length > 0)
                    diag += " | ";
                diag += $"threw={ex.GetType().Name}:{ex.Message}";
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
        Assert.DoesNotContain("FAIL", diag, StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns a per-state diagnostic. Prefixes <c>FAIL</c> when the hint
    /// strip is not vertically centered in the footer band, or when the
    /// left status text and right keyboard hints sit on different midlines.
    /// </summary>
    private static string MeasureFooter(SearchPopup popup, string state)
    {
        var chrome = (Border)popup.Content;
        var queryText = (TextBlock)popup.FindName("QueryText")!;
        var queryBar = (Border)((DockPanel)queryText.Parent).Parent;
        var statusText = (TextBlock)popup.FindName("StatusText")!;
        var statusGrid = (Grid)statusText.Parent;
        var hints = statusGrid.Children.OfType<StackPanel>().Single();

        Point Query(FrameworkElement el, Point p) =>
            el.TransformToVisual(chrome).Transform(p);

        double queryBarBottom = Query(queryBar, new Point(0, queryBar.ActualHeight)).Y;
        double statusTop = Query(statusText, new Point(0, 0)).Y;
        double statusBottom = Query(statusText, new Point(0, statusText.ActualHeight)).Y;
        double hintsTop = Query(hints, new Point(0, 0)).Y;
        double hintsBottom = Query(hints, new Point(0, hints.ActualHeight)).Y;
        double contentTop = Math.Min(statusTop, hintsTop);
        double contentBottom = Math.Max(statusBottom, hintsBottom);
        double borderInnerBottom = chrome.ActualHeight - chrome.BorderThickness.Bottom;
        double gapAbove = contentTop - queryBarBottom;
        double gapBelow = borderInnerBottom - contentBottom;
        double statusMid = (statusTop + statusBottom) / 2;
        double hintsMid = (hintsTop + hintsBottom) / 2;
        double midDelta = Math.Abs(statusMid - hintsMid);
        double gapDelta = Math.Abs(gapAbove - gapBelow);

        bool centered = gapDelta <= 1.5;
        bool aligned = midDelta <= 1.5;
        string verdict = centered && aligned ? "ok" : "FAIL";
        return $"{state}:{verdict} above={gapAbove:0.0} below={gapBelow:0.0} " +
               $"gapDelta={gapDelta:0.0} midDelta={midDelta:0.0} " +
               $"statusH={statusText.ActualHeight:0.0} hintsH={hints.ActualHeight:0.0}";
    }

    /// <summary>
    /// Owner: only the result-count digits are bold; the " result(s)" label
    /// stays regular. Other status strings (idle / searching / empty / error)
    /// have no count, so none of their text is bold.
    /// </summary>
    [Fact]
    public void StatusCount_NumberIsBold_LabelAndOtherStatesAreNot()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var bold = (FontWeight)System.Windows.Application.Current!.Resources["StatusCountFontWeight"];
                popup = new SearchPopup();

                popup.SetResults(
                    new[] { new SearchResult("apple.txt", "C:\\docs\\apple.txt", false) },
                    "app");
                diag = DescribeCount(popup, "one", bold, expectedDigits: "1", expectedLabel: " result");

                popup.SetResults(
                    new[]
                    {
                        new SearchResult("apple.txt", "C:\\docs\\apple.txt", false),
                        new SearchResult("apricot.txt", "C:\\docs\\apricot.txt", false),
                    },
                    "ap");
                diag += " | " + DescribeCount(popup, "many", bold, expectedDigits: "2", expectedLabel: " results");

                popup.SetResults(
                    new[]
                    {
                        new SearchResult("apple.txt", "C:\\docs\\apple.txt", false),
                        new SearchResult("apricot.txt", "C:\\docs\\apricot.txt", false),
                    },
                    "ap", truncated: true);
                diag += " | " + DescribeTop(popup, "truncated", bold, expectedDigits: "2");

                popup.SetResults(Array.Empty<SearchResult>(), "zzz");
                diag += " | " + DescribePlain(popup, "no-match", "No match found", bold);

                popup.ShowEmptyQuery();
                diag += " | " + DescribePlain(popup, "empty", "Type to search", bold);

                popup.SetSearching(true);
                diag += " | " + DescribePlain(popup, "searching", "Searching…", bold);

                popup.SetError("x");
                diag += " | " + DescribePlain(popup, "error", "Search error", bold);
            }
            catch (Exception ex)
            {
                error = ex;
                if (diag.Length > 0)
                    diag += " | ";
                diag += $"threw={ex.GetType().Name}:{ex.Message}";
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
        Assert.DoesNotContain("FAIL", diag, StringComparison.Ordinal);
    }

    private static string DescribeTop(
        SearchPopup popup, string state, FontWeight bold, string expectedDigits)
    {
        var status = (TextBlock)popup.FindName("StatusText")!;
        var runs = status.Inlines.OfType<Run>().ToList();
        string rendered = string.Concat(runs.Select(r => r.Text));
        bool ok = runs.Count == 2
                  && runs[0].Text == "Showing the top "
                  && runs[0].FontWeight != bold
                  && runs[1].Text == expectedDigits
                  && runs[1].FontWeight == bold
                  && rendered == "Showing the top " + expectedDigits;
        return $"{state}:{(ok ? "ok" : "FAIL")} text=[{rendered}] " +
               $"runs={runs.Count} " +
               string.Join(",", runs.Select(r => $"{r.Text}:{r.FontWeight}"));
    }

    private static string DescribeCount(
        SearchPopup popup, string state, FontWeight bold, string expectedDigits, string expectedLabel)
    {
        var status = (TextBlock)popup.FindName("StatusText")!;
        var runs = status.Inlines.OfType<Run>().ToList();
        string rendered = string.Concat(runs.Select(r => r.Text));
        bool ok = runs.Count == 2
                  && runs[0].Text == expectedDigits
                  && runs[0].FontWeight == bold
                  && runs[1].Text == expectedLabel
                  && runs[1].FontWeight != bold
                  && rendered == expectedDigits + expectedLabel;
        return $"{state}:{(ok ? "ok" : "FAIL")} text=[{rendered}] " +
               $"runs={runs.Count} " +
               string.Join(",", runs.Select(r => $"{r.Text}:{r.FontWeight}"));
    }

    private static string DescribePlain(
        SearchPopup popup, string state, string expectedText, FontWeight bold)
    {
        var status = (TextBlock)popup.FindName("StatusText")!;
        var runs = status.Inlines.OfType<Run>().ToList();
        bool anyBold = runs.Any(r => r.FontWeight == bold);
        bool ok = status.Text == expectedText && !anyBold;
        return $"{state}:{(ok ? "ok" : "FAIL")} text=[{status.Text}] bold={anyBold}";
    }

    /// <summary>First ellipsis-trimmed TextBlock under a row container (the name line).</summary>
    private static TextBlock? FindNameTextBlock(DependencyObject? root)
    {
        if (root is null)
            return null;
        if (root is TextBlock tb && tb.TextTrimming == TextTrimming.CharacterEllipsis)
            return tb;
        int children = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < children; i++)
        {
            var found = FindNameTextBlock(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
    }
}