using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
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
public sealed partial class SearchPopupRenderTests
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
                if (list.Items.Count != 2 || list.SelectedIndex != 0)
                    throw new InvalidOperationException(diag);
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
    /// Selection contract on the REAL ListBox: SetResults highlights the first
    /// row and MoveSelection walks it (no disappearing highlight). Guards the
    /// owner-reported "arrow makes the highlight vanish" regression.
    /// </summary>
    [Fact]
    public void SetResults_SelectsFirstRow_MoveSelectionChangesIndex()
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
                popup.SetResults(
                    new[]
                    {
                        new SearchResult("a.txt", "C:\\docs\\a.txt", false),
                        new SearchResult("b.txt", "C:\\docs\\b.txt", false),
                        new SearchResult("c.txt", "C:\\docs\\c.txt", false),
                    },
                    "x");
                var list = (ListBox)popup.FindName("ResultsList")!;
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                int afterSet = list.SelectedIndex;
                popup.MoveSelection(1);
                int afterDown = list.SelectedIndex;
                popup.MoveSelection(-1);
                int afterUp = list.SelectedIndex;
                diag = $"set={afterSet} down={afterDown} up={afterUp} items={list.Items.Count}";
                if (afterSet != 0 || afterDown != 1 || afterUp != 0)
                    throw new InvalidOperationException(diag);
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
    /// Empty-list guards: Home/End/Enter on no rows are silent no-ops —
    /// pressing Enter with zero results must never crash or fire activation.
    /// </summary>
    [Fact]
    public void SelectFirst_SelectLast_ActivateSelected_OnEmptyList_SilentNoOp()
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
                int activations = 0;
                popup.ResultActivated += (_, _) => activations++;
                popup.SelectFirst();
                popup.SelectLast();
                popup.ActivateSelected();
                var list = (ListBox)popup.FindName("ResultsList")!;
                diag = $"items={list.Items.Count}, selected={list.SelectedIndex}, activations={activations}, resultNull={popup.SelectedResult is null}";
                if (list.Items.Count != 0 || list.SelectedIndex != -1 || activations != 0 || popup.SelectedResult is not null)
                    throw new InvalidOperationException(diag);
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
    /// Enter/double-click wiring: activating with rows fires exactly one
    /// activation carrying the highlighted (top) row.
    /// </summary>
    [Fact]
    public void ActivateSelected_WithResults_FiresOnceWithTopRow()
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
                popup.SetResults(
                    new[]
                    {
                        new SearchResult("a.txt", "C:\\docs\\a.txt", false),
                        new SearchResult("b.txt", "C:\\docs\\b.txt", false),
                    },
                    "x");
                SearchResult? activated = null;
                int calls = 0;
                popup.ResultActivated += (_, r) => { calls++; activated = r; };
                popup.ActivateSelected();
                diag = $"calls={calls}, name={activated?.Name}";
                if (calls != 1 || activated?.Name != "a.txt")
                    throw new InvalidOperationException(diag);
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
    /// Outside-click geometry: a hidden popup contains nothing (so clicks
    /// dismiss), and the zero handle is never "our own window".
    /// </summary>
    [Fact]
    public void HiddenPopup_ContainsNothing_ZeroIsNotOwnWindow()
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
                bool contains = popup.ContainsPhysicalPoint(100, 100);
                bool own = popup.IsOwnWindow(IntPtr.Zero);
                diag = $"contains={contains}, own={own}";
                if (contains || own)
                    throw new InvalidOperationException(diag);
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
    /// Highlight wiring: parts become Runs (empty parts skipped), null clears,
    /// non-text elements are ignored, and the value round-trips. A row must
    /// never crash or mis-render from a degenerate part list.
    /// </summary>
    [Fact]
    public void HighlightParts_PartsBecomeRuns_NullClears_NonTextIgnored()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureTestApplication();
                var text = new TextBlock();
                var parts = new[]
                {
                    new MatchHighlighter.NamePart("app", true),
                    new MatchHighlighter.NamePart(string.Empty, false),
                    new MatchHighlighter.NamePart("le.txt", false),
                };
                HighlightPartsBehavior.SetParts(text, parts);
                int runs = text.Inlines.Count;
                var runList = text.Inlines.OfType<Run>().ToList();
                var roundTrip = HighlightPartsBehavior.GetParts(text);
                var matchBrush = Application.Current!.TryFindResource("MatchHighlight") as Brush;
                var primaryBrush = Application.Current.TryFindResource("PrimaryText") as Brush;
                HighlightPartsBehavior.SetParts(text, null);
                int afterClear = text.Inlines.Count;
                var button = new System.Windows.Controls.Button();
                HighlightPartsBehavior.SetParts(button, parts);
                diag = $"runs={runs}, roundTrip={roundTrip?.Count}, afterClear={afterClear}, " +
                       $"t0={runList.ElementAtOrDefault(0)?.Text}, t1={runList.ElementAtOrDefault(1)?.Text}";
                if (runs != 2 || roundTrip?.Count != 3 || afterClear != 0)
                    throw new InvalidOperationException(diag);
                if (runList.Count != 2 || runList[0].Text != "app" || runList[1].Text != "le.txt")
                    throw new InvalidOperationException(diag);
                if (matchBrush is not null && !ReferenceEquals(runList[0].Foreground, matchBrush))
                    throw new InvalidOperationException("match brush mismatch");
                if (primaryBrush is not null && !ReferenceEquals(runList[1].Foreground, primaryBrush))
                    throw new InvalidOperationException("primary brush mismatch");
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
                var queryText = (TextBox)popup.FindName("QueryText")!;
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

    private static string MeasureFooter(SearchPopup popup, string state)
    {
        var chrome = (Border)popup.FindName("RootScaleHost")!;
        var queryText = (TextBox)popup.FindName("QueryText")!;
        var queryBar = QueryBarOf(queryText);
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

    /// <summary>
    /// Footer key caps: arrow hints AND Enter/Esc labels are vector Paths
    /// (Unicode glyphs and 10px TextBlocks sit off-center and blur). Every
    /// glyph is centered inside its box. Token padding is vertically
    /// symmetric so the old 1,0 optical hack cannot return.
    /// </summary>
    [Fact]
    public void HintKeyCaps_ArrowsAreVectorAndCenteredInBox()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                var padding = (Thickness)resources["KeyCapPadding"];
                diag = padding.Top == padding.Bottom
                    ? "pad:ok"
                    : $"pad:FAIL top={padding.Top} bottom={padding.Bottom}";

                popup = new SearchPopup();
                LayoutPopup(popup, resources);

                var upBox = (Border)popup.FindName("HintKeyUp")!;
                var downBox = (Border)popup.FindName("HintKeyDown")!;
                var upIcon = (System.Windows.Shapes.Path)popup.FindName("HintKeyUpIcon")!;
                var downIcon = (System.Windows.Shapes.Path)popup.FindName("HintKeyDownIcon")!;
                var enterBox = (Border)popup.FindName("HintKeyEnter")!;
                var escBox = (Border)popup.FindName("HintKeyEsc")!;
                var enterIcon = (System.Windows.Shapes.Path)popup.FindName("HintKeyEnterIcon")!;
                var escIcon = (System.Windows.Shapes.Path)popup.FindName("HintKeyEscIcon")!;

                diag += " | " + MeasureCapAlignment(upBox, upIcon, "up");
                diag += " | " + MeasureCapAlignment(downBox, downIcon, "down");
                diag += " | " + MeasureCapAlignment(enterBox, enterIcon, "enter");
                diag += " | " + MeasureCapAlignment(escBox, escIcon, "esc");

                bool keysAreText = upBox.Child is TextBlock
                                   || downBox.Child is TextBlock
                                   || enterBox.Child is TextBlock
                                   || escBox.Child is TextBlock;
                if (keysAreText)
                    diag += " | FAIL keys-are-text";
                if (enterIcon.Data is null || enterIcon.Data.Bounds.IsEmpty)
                    diag += " | FAIL enter-empty-geometry";
                if (escIcon.Data is null || escIcon.Data.Bounds.IsEmpty)
                    diag += " | FAIL esc-empty-geometry";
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
    /// Product name sits in the existing pill chrome at the end of the hint
    /// strip, uses the ProductDisplayName token, and stays visible in every
    /// status-bar state (it is chrome, not search state).
    /// </summary>
    [Fact]
    public void BrandPill_ShowsProductName_AtEndOfHintStrip_InEveryStatus()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                string product = (string)resources["ProductDisplayName"];
                diag = string.IsNullOrWhiteSpace(product) ? "FAIL empty-name" : $"name={product}";
                if (resources["BrandPillBackground"] is not Brush)
                    diag += " | FAIL missing-BrandPillBackground";

                popup = new SearchPopup();

                popup.ShowEmptyQuery();
                LayoutPopup(popup, resources);
                diag += " | " + DescribeBrand(popup, "empty", product);

                popup.SetSearching(true);
                LayoutPopup(popup, resources);
                diag += " | " + DescribeBrand(popup, "searching", product);

                popup.SetSearching(false);
                popup.SetResults(
                    new[] { new SearchResult("apple.txt", "C:\\docs\\apple.txt", false) },
                    "app");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeBrand(popup, "results", product);

                popup.SetResults(Array.Empty<SearchResult>(), "zzz");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeBrand(popup, "no-match", product);

                popup.SetError("x");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeBrand(popup, "error", product);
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
        Assert.True(
            !diag.Contains("FAIL", StringComparison.Ordinal),
            diag);
    }

    /// <summary>
    /// Option B: idle and no-match repeat the footer sentence inside a
    /// results-area box (never a blank hole). The footer line stays. The
    /// box hides when rows exist, on ShowFor (empty query is not a failed
    /// search), and on error.
    /// </summary>
    [Fact]
    public void EmptyStateBox_MirrorsFooter_IdleAndNoMatch_HidesWhenRowsExist()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                popup = new SearchPopup();

                popup.ShowEmptyQuery();
                LayoutPopup(popup, resources);
                diag = DescribeEmpty(popup, "idle",
                    expectVisible: true, expectText: "Type to search",
                    expectStatus: "Type to search");

                popup.SetResults(Array.Empty<SearchResult>(), "zzz");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "no-match",
                    expectVisible: true, expectText: "No match found",
                    expectStatus: "No match found");

                popup.SetResults(
                    new[] { new SearchResult("apple.txt", "C:\\docs\\apple.txt", false) },
                    "app");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "results",
                    expectVisible: false, expectText: "",
                    expectStatus: null);

                popup.SetResults(Array.Empty<SearchResult>(), string.Empty);
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "empty-query-results",
                    expectVisible: false, expectText: "",
                    expectStatus: "No match found");

                popup.ShowEmptyQuery();
                popup.SetError("x");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "error",
                    expectVisible: false, expectText: "",
                    expectStatus: "Search error");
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
        Assert.True(
            !diag.Contains("FAIL", StringComparison.Ordinal),
            diag);
    }

    /// <summary>
    /// Lens "Start on login" row: default OFF, SetStartOnLogin paints ON/OFF
    /// via the same two-line + pill chrome as match-mode, click only raises
    /// (no shortcut I/O in the view), menu open asks the controller to
    /// re-read the file. Stable AutomationId.
    /// </summary>
    [Fact]
    public void StartOnLogin_PillFollowsSet_ClickOnlyRaises()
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
                var item = (MenuItem)popup.FindName("StartOnLoginItem")!;
                var pill = (TextBlock)popup.FindName("StartOnLoginPillText")!;
                var subtitle = (TextBlock)popup.FindName("StartOnLoginSubtitle")!;
                string id = AutomationProperties.GetAutomationId(item);
                diag = $"default={pill.Text};id={id}";
                if (pill.Text != "OFF" || id != "ExplorerTypeSearch.StartOnLogin")
                    throw new InvalidOperationException(diag);

                popup.SetStartOnLogin(true);
                diag = $"on={pill.Text};sub={subtitle.Text}";
                if (pill.Text != "ON" || subtitle.Text != "ON · Click to turn off")
                    throw new InvalidOperationException(diag);

                popup.SetStartOnLogin(false);
                diag = $"off={pill.Text};sub={subtitle.Text}";
                if (pill.Text != "OFF" || subtitle.Text != "OFF · Click to turn on")
                    throw new InvalidOperationException(diag);

                int clicks = 0;
                popup.StartOnLoginClicked += (_, _) => clicks++;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                diag = $"clicks={clicks};pill={pill.Text}";
                if (clicks != 1 || pill.Text != "OFF")
                    throw new InvalidOperationException(diag);

                int opens = 0;
                popup.StartOnLoginMenuOpening += (_, _) => opens++;
                var button = (Button)popup.FindName("ModeButton")!;
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                try
                {
                    diag = $"opens={opens};menuOpen={popup.IsMenuOpen}";
                    if (opens < 1 || !popup.IsMenuOpen)
                        throw new InvalidOperationException(diag);
                }
                finally
                {
                    button.ContextMenu.IsOpen = false;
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
    }

    /// <summary>
    /// Lens toggle rows (owner request 2026-09-13): "Match all words" and
    /// "Start on login" flip their value in place — like the max-results and
    /// popup-size rows, the menu must stay open (StaysOpenOnClick, no
    /// handler-forced close) so the repainted pill is visible without
    /// reopening the menu.
    /// </summary>
    [Fact]
    public void LensToggles_StayOpenOnClick()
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
                var modeItem = (MenuItem)popup.FindName("ModeToggleItem")!;
                var loginItem = (MenuItem)popup.FindName("StartOnLoginItem")!;
                var modePill = (TextBlock)popup.FindName("ModeTogglePillText")!;
                var button = (Button)popup.FindName("ModeButton")!;
                diag = $"stays={modeItem.StaysOpenOnClick},{loginItem.StaysOpenOnClick}";
                if (!modeItem.StaysOpenOnClick || !loginItem.StaysOpenOnClick)
                    throw new InvalidOperationException("toggle rows must stay open on click");

                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag += $";open={popup.IsMenuOpen}";
                if (!popup.IsMenuOpen)
                    throw new InvalidOperationException(diag);

                modeItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                diag += $";afterModeOpen={popup.IsMenuOpen};pill={modePill.Text}";
                if (!popup.IsMenuOpen || modePill.Text != "OR")
                    throw new InvalidOperationException(diag);

                loginItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                diag += $";afterLoginOpen={popup.IsMenuOpen}";
                if (!popup.IsMenuOpen)
                    throw new InvalidOperationException(diag);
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

    [Fact]
    public void EmptyStateBox_NeedX64_MirrorsFooter_IdleAndNoMatchUnchanged()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                popup = new SearchPopup();

                popup.ShowEmptyQuery();
                LayoutPopup(popup, resources);
                diag = DescribeEmpty(popup, "idle",
                    expectVisible: true, expectText: "Type to search",
                    expectStatus: "Type to search");

                popup.ShowEngineUnavailable();
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "need-x64",
                    expectVisible: true,
                    expectText: EverythingHostService.UnavailableSentence,
                    expectStatus: EverythingHostService.UnavailableSentence);

                popup.SetResults(Array.Empty<SearchResult>(), "zzz");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "no-match",
                    expectVisible: true, expectText: "No match found",
                    expectStatus: "No match found");

                popup.ShowEmptyQuery();
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "idle-again",
                    expectVisible: true, expectText: "Type to search",
                    expectStatus: "Type to search");

                popup.ShowEngineUnavailable();
                popup.SetError("x");
                LayoutPopup(popup, resources);
                diag += " | " + DescribeEmpty(popup, "error",
                    expectVisible: false, expectText: "",
                    expectStatus: "Search error");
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
        Assert.True(
            !diag.Contains("FAIL", StringComparison.Ordinal),
            diag);
    }

    [Fact]
    public void EverythingStatus_LensAndRow_FollowHost_ExistingRowsUnchanged()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var resources = System.Windows.Application.Current!.Resources;
                popup = new SearchPopup();

                var modeId = AutomationProperties.GetAutomationId(
                    (MenuItem)popup.FindName("ModeToggleItem")!);
                var loginId = AutomationProperties.GetAutomationId(
                    (MenuItem)popup.FindName("StartOnLoginItem")!);
                var item = (MenuItem)popup.FindName("EverythingStatusItem")!;
                var subtitle = (TextBlock)popup.FindName("EverythingStatusSubtitle")!;
                var dot = (Ellipse)popup.FindName("EverythingStatusDot")!;
                var ring = (System.Windows.Shapes.Path)popup.FindName("LensIcon")!;
                string id = AutomationProperties.GetAutomationId(item);
                string dotId = AutomationProperties.GetAutomationId(dot);
                diag = $"ids={modeId},{loginId},{id},{dotId};defaultSub={subtitle.Text}";
                if (modeId != "ExplorerTypeSearch.ModeToggle"
                    || loginId != "ExplorerTypeSearch.StartOnLogin"
                    || id != "ExplorerTypeSearch.EverythingStatus"
                    || dotId != "ExplorerTypeSearch.EverythingStatusDot")
                    throw new InvalidOperationException(diag);
                if (item.IsCheckable)
                    throw new InvalidOperationException("Everything row must not be a toggle");
                if (subtitle.Text != "Not installed · Need x64")
                    throw new InvalidOperationException(diag);

                // Owner request 2026-09-13: the Everything row is the LAST row
                // in the lens menu (after Features & notes). Only the last
                // item is pinned — the order above it stays the owner's live
                // layout, not a test-owned arrangement.
                var menu = item.Parent as System.Windows.Controls.ContextMenu;
                bool isLast = menu is not null && menu.Items.Count > 0
                    && ReferenceEquals(menu.Items[menu.Items.Count - 1], item);
                diag += $";isLast={isLast};rows={menu?.Items.Count}";
                if (!isLast)
                    throw new InvalidOperationException("Everything row must be last");

                // Owner decision 2026-09-15: the row is a COMMAND now (quiet
                // engine restart) — it must close the menu on click, unlike
                // the in-place toggles. Status paint is still click-independent.
                if (item.StaysOpenOnClick)
                    throw new InvalidOperationException("Everything restart row must close the menu");

                var stopped = (SolidColorBrush)resources["EngineStatusStopped"];
                var running = (SolidColorBrush)resources["EngineStatusRunning"];
                if (!BrushIs(ring.Stroke, stopped) || !BrushIs(dot.Fill, stopped))
                    throw new InvalidOperationException($"default color {ring.Stroke}/{dot.Fill}");

                popup.SetEverythingStatus(EverythingHostStatus.Running);
                diag = $"run={subtitle.Text}";
                if (subtitle.Text != "Running · Click to restart Everything"
                    || !BrushIs(ring.Stroke, running)
                    || !BrushIs(dot.Fill, running))
                    throw new InvalidOperationException(diag);

                popup.SetEverythingStatus(EverythingHostStatus.InstalledStopped);
                diag = $"stop={subtitle.Text}";
                if (subtitle.Text != "Not running · Click to start"
                    || !BrushIs(ring.Stroke, stopped)
                    || !BrushIs(dot.Fill, stopped))
                    throw new InvalidOperationException(diag);

                popup.SetEverythingStatus(EverythingHostStatus.NotInstalled);
                diag = $"miss={subtitle.Text}";
                if (subtitle.Text != "Not installed · Need x64"
                    || !BrushIs(ring.Stroke, stopped))
                    throw new InvalidOperationException(diag);

                // Owner decision 2026-09-15: a click dispatches exactly one
                // restart request (the controller owns probe/paint/restart)
                // and never repaints the status itself.
                int restarts = 0;
                popup.EverythingRestartClicked += (_, _) => restarts++;
                string before = subtitle.Text;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                diag = $"click sub={subtitle.Text};restarts={restarts}";
                if (subtitle.Text != before)
                    throw new InvalidOperationException("Everything row click must not change status");
                if (restarts != 1)
                    throw new InvalidOperationException("Everything row click must raise exactly one restart");

                var andPill = (TextBlock)popup.FindName("ModeTogglePillText")!;
                var loginPill = (TextBlock)popup.FindName("StartOnLoginPillText")!;
                diag = $"pills={andPill.Text},{loginPill.Text}";
                if (andPill.Text != "AND" || loginPill.Text != "OFF")
                    throw new InvalidOperationException(diag);
            }
            catch (Exception ex)
            {
                error = ex;
                diag += $" threw={ex.GetType().Name}:{ex.Message}";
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
    /// Max-results lens row: same two-line + pill chrome as its siblings,
    /// slider range bound to the single settings-owned range, paint clamps,
    /// and −/+/slider all raise exactly one change (no echo, no event when
    /// already at the floor/ceiling).
    /// </summary>
    [Fact]
    public void MaxResults_Row_PaintsLimits_AndRaisesChanges()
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

                var row = (MenuItem)popup.FindName("MaxResultsItem")!;
                var slider = (Slider)popup.FindName("MaxResultsSlider")!;
                var pill = (TextBlock)popup.FindName("MaxResultsPillText")!;
                var subtitle = (TextBlock)popup.FindName("MaxResultsSubtitle")!;
                var decrease = (Button)popup.FindName("MaxResultsDecrease")!;
                var increase = (Button)popup.FindName("MaxResultsIncrease")!;
                string rowId = AutomationProperties.GetAutomationId(row);
                string sliderId = AutomationProperties.GetAutomationId(slider);
                string decId = AutomationProperties.GetAutomationId(decrease);
                string incId = AutomationProperties.GetAutomationId(increase);
                diag = $"ids={rowId},{sliderId},{decId},{incId}";
                if (rowId != "ExplorerTypeSearch.MaxResults"
                    || sliderId != "ExplorerTypeSearch.MaxResultsSlider"
                    || decId != "ExplorerTypeSearch.MaxResultsDecrease"
                    || incId != "ExplorerTypeSearch.MaxResultsIncrease")
                    throw new InvalidOperationException(diag);
                if (row.IsCheckable)
                    throw new InvalidOperationException("Max-results row must not be a toggle");
                if (!row.StaysOpenOnClick)
                    throw new InvalidOperationException("Max-results row must stay open while dragging");

                diag = $"default pill={pill.Text} sub={subtitle.Text} slider={slider.Value}";
                if (pill.Text != "20" || !subtitle.Text.Contains("20"))
                    throw new InvalidOperationException(diag);
                if (slider.Minimum != SearchSettings.MinMaxResults
                    || slider.Maximum != SearchSettings.MaxMaxResults
                    || slider.Value != SearchSettings.DefaultMaxResults)
                    throw new InvalidOperationException(diag);

                // Paint path (controller-driven, never raises).
                int raises = 0;
                popup.MaxResultsChanged += (_, _) => raises++;
                popup.SetMaxResults(7);
                diag = $"paint pill={pill.Text} sub={subtitle.Text} slider={slider.Value} raises={raises}";
                if (pill.Text != "7" || !subtitle.Text.Contains("7") || slider.Value != 7)
                    throw new InvalidOperationException(diag);
                if (raises != 0)
                    throw new InvalidOperationException("SetMaxResults must not raise");

                // Clamp path: 200 means max, 2 means min.
                popup.SetMaxResults(200);
                popup.SetMaxResults(2);
                diag = $"clamp pill={pill.Text} slider={slider.Value}";
                if (pill.Text != "5" || slider.Value != 5)
                    throw new InvalidOperationException(diag);
                popup.SetMaxResults(200);
                if (pill.Text != "50" || slider.Value != 50)
                    throw new InvalidOperationException(diag);

                // Stepper path: one raise per real change.
                popup.SetMaxResults(20);
                var seen = new List<int>();
                popup.MaxResultsChanged += (_, v) => seen.Add(v);
                increase.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                decrease.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag = $"steps pill={pill.Text} seen=[{string.Join(",", seen)}]";
                if (pill.Text != "20" || seen.Count != 2 || seen[0] != 21 || seen[1] != 20)
                    throw new InvalidOperationException(diag);

                // Floor: stepping down at 5 changes nothing and raises nothing.
                popup.SetMaxResults(5);
                seen.Clear();
                decrease.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag = $"floor pill={pill.Text} seen={seen.Count}";
                if (pill.Text != "5" || seen.Count != 0)
                    throw new InvalidOperationException(diag);

                // Slider path (user drag moves Value, same as setting it).
                slider.Value = 30;
                diag = $"slider pill={pill.Text} seen=[{string.Join(",", seen)}]";
                if (pill.Text != "30" || seen.Count != 1 || seen[0] != 30)
                    throw new InvalidOperationException(diag);
            }
            catch (Exception ex)
            {
                error = ex;
                diag += $" threw={ex.GetType().Name}:{ex.Message}";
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
    /// GPU-warm HWND (Explorer-focus / idle startup): not a session, not
    /// UIA-findable, not a click target. ShowFor promotes it to a session;
    /// Hide returns to warm without a session so E2E Find-Popup stays dark.
    /// </summary>
    [Fact]
    public void EnsureWarm_NotASession_ShowForPromotes_HideReturnsToWarm()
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
                ISearchPopup adapter = new SearchPopupAdapter(popup);

                popup.EnsureWarm();
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                string warmId = AutomationProperties.GetAutomationId(popup);
                diag = $"warm session={popup.IsSessionVisible} adapter={adapter.IsVisible} " +
                       $"id=[{warmId}] hit={popup.ContainsPhysicalPoint(0, 0)}";
                if (popup.IsSessionVisible || adapter.IsVisible
                    || !string.IsNullOrEmpty(warmId)
                    || popup.ContainsPhysicalPoint(0, 0)
                    || popup.ContainsPhysicalPoint(10, 10))
                    throw new InvalidOperationException(diag);

                popup.EnsureWarm();
                popup.EnsureWarm();

                popup.ShowFor(IntPtr.Zero, "C:\\");
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
                string liveId = AutomationProperties.GetAutomationId(popup);
                diag = $"live session={popup.IsSessionVisible} adapter={adapter.IsVisible} id=[{liveId}]";
                if (!popup.IsSessionVisible || !adapter.IsVisible
                    || liveId != "ExplorerTypeSearch.Popup")
                    throw new InvalidOperationException(diag);

                adapter.Hide();
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
                string hiddenId = AutomationProperties.GetAutomationId(popup);
                diag = $"hide session={popup.IsSessionVisible} adapter={adapter.IsVisible} " +
                       $"id=[{hiddenId}] hit={popup.ContainsPhysicalPoint(0, 0)}";
                if (popup.IsSessionVisible || adapter.IsVisible
                    || !string.IsNullOrEmpty(hiddenId)
                    || popup.ContainsPhysicalPoint(0, 0))
                    throw new InvalidOperationException(diag);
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

    private static bool BrushIs(System.Windows.Media.Brush? actual, SolidColorBrush expected) =>
        actual is SolidColorBrush solid && solid.Color == expected.Color;

    private static string DescribeEmpty(
        SearchPopup popup,
        string state,
        bool expectVisible,
        string expectText,
        string? expectStatus)
    {
        var host = (Border)popup.FindName("EmptyStateHost")!;
        var text = (TextBlock)popup.FindName("EmptyStateText")!;
        var status = (TextBlock)popup.FindName("StatusText")!;
        bool visible = host.Visibility == Visibility.Visible
                       && host.ActualWidth > 0
                       && host.ActualHeight > 0;
        string id = AutomationProperties.GetAutomationId(text);
        bool idOk = id == "ExplorerTypeSearch.EmptyState";
        bool visOk = expectVisible ? visible : host.Visibility == Visibility.Collapsed;
        bool textOk = !expectVisible || text.Text == expectText;
        string statusRendered = status.Inlines.Count > 0
            ? string.Concat(status.Inlines.OfType<Run>().Select(r => r.Text))
            : status.Text;
        bool statusOk = expectStatus is null
            || statusRendered == expectStatus
            || status.Text == expectStatus;
        bool ok = visOk && textOk && statusOk && idOk;
        return $"{state}:{(ok ? "ok" : "FAIL")} vis={host.Visibility} " +
               $"box=[{text.Text}] status=[{status.Text}|{statusRendered}] " +
               $"w={host.ActualWidth:0.0} h={host.ActualHeight:0.0} id=[{id}]";
    }

    private static void LayoutPopup(SearchPopup popup, ResourceDictionary resources)
    {
        // Measure the chrome Border, not the Window: a Window with no HWND
        // (never Show()'d) reports 0x0. Same pattern as the row-template
        // tests, which measure the ListBox rather than depending on Show().
        double width = (double)resources["PopupWidth"];
        double height = (double)resources["PopupHeight"];
        var chrome = (Border)popup.FindName("RootScaleHost")!;
        chrome.Measure(new Size(width, height));
        chrome.Arrange(new Rect(0, 0, width, height));
        chrome.UpdateLayout();
    }

    private static string DescribeBrand(SearchPopup popup, string state, string product)
    {
        var brand = popup.FindName("BrandPill") as Border;
        var text = popup.FindName("BrandPillText") as TextBlock;
        var statusText = (TextBlock)popup.FindName("StatusText")!;
        var statusGrid = (Grid)statusText.Parent;
        var hints = statusGrid.Children.OfType<StackPanel>().Single();
        var last = hints.Children.Count > 0 ? hints.Children[hints.Children.Count - 1] : null;
        var chrome = (Border)popup.FindName("RootScaleHost")!;
        Point ToChrome(FrameworkElement el, Point p) =>
            el.TransformToVisual(chrome).Transform(p);

        bool named = brand is not null && text is not null;
        bool label = text?.Text == product;
        bool atEnd = named && ReferenceEquals(last, brand);
        bool visible = brand is not null
                       && brand.Visibility == Visibility.Visible
                       && brand.ActualWidth > 0
                       && brand.ActualHeight > 0;
        bool inside = false;
        if (brand is not null && brand.ActualWidth > 0)
        {
            double right = ToChrome(brand, new Point(brand.ActualWidth, 0)).X;
            double chromeRight = chrome.ActualWidth - chrome.BorderThickness.Right;
            inside = right <= chromeRight + 0.5;
        }

        string id = brand is null
            ? ""
            : AutomationProperties.GetAutomationId(brand);
        bool idOk = id == "ExplorerTypeSearch.Brand";

        bool ok = named && label && atEnd && visible && inside && idOk;
        return $"{state}:{(ok ? "ok" : "FAIL")} text=[{text?.Text}] " +
               $"atEnd={atEnd} visible={visible} inside={inside} id=[{id}] " +
               $"w={brand?.ActualWidth:0.0} h={brand?.ActualHeight:0.0}";
    }

    private static string MeasureCapAlignment(
        FrameworkElement box, FrameworkElement glyph, string name)
    {
        Point Local(Point p) => glyph.TransformToVisual(box).Transform(p);
        var topLeft = Local(new Point(0, 0));
        var bottomRight = Local(new Point(glyph.ActualWidth, glyph.ActualHeight));
        var center = Local(new Point(glyph.ActualWidth / 2, glyph.ActualHeight / 2));
        var boxCenter = new Point(box.ActualWidth / 2, box.ActualHeight / 2);
        double dx = Math.Abs(center.X - boxCenter.X);
        double dy = Math.Abs(center.Y - boxCenter.Y);
        bool sized = box.ActualWidth > 0 && box.ActualHeight > 0
                     && glyph.ActualWidth > 0 && glyph.ActualHeight > 0;
        bool inside = sized
                      && topLeft.X >= -0.5
                      && topLeft.Y >= -0.5
                      && bottomRight.X <= box.ActualWidth + 0.5
                      && bottomRight.Y <= box.ActualHeight + 0.5;
        bool centered = sized && dx <= 1.0 && dy <= 1.0;
        string verdict = inside && centered ? "ok" : "FAIL";
        return $"{name}:{verdict} dx={dx:0.00} dy={dy:0.00} " +
               $"box={box.ActualWidth:0.0}x{box.ActualHeight:0.0} " +
               $"glyph={glyph.ActualWidth:0.0}x{glyph.ActualHeight:0.0}";
    }

    /// <summary>
    /// Icon deferral (hang guard 2026-09-12): rows paint TEXT instantly with
    /// blank icon slots — no shell lookup runs per render. Fails if any
    /// realized row already carries an icon synchronously after SetResults.
    /// </summary>
    [Fact]
    public void Icons_DeferUntilPause_RowsRenderIconlessFirst()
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
                popup.SetResults(
                    new[]
                    {
                        new SearchResult("notes.txt", "C:\\docs\\notes.txt", false),
                        new SearchResult("report.pdf", "C:\\docs\\report.pdf", false),
                    },
                    "re");
                var list = (ListBox)popup.FindName("ResultsList")!;
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                int realized = 0;
                int iconless = 0;
                for (int i = 0; i < list.Items.Count; i++)
                {
                    var container = list.ItemContainerGenerator.ContainerFromIndex(i)
                        as DependencyObject;
                    var image = FindRowImage(container);
                    if (image is null)
                        throw new InvalidOperationException($"row {i}: no Image slot");
                    realized++;
                    if (image.Source is null)
                        iconless++;
                }
                diag = $"realized={realized}, iconless={iconless}";
                if (realized == 0 || iconless != realized)
                    throw new InvalidOperationException(diag);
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
    /// Icon reveal: after the typing pause the trailing tick fills the
    /// current rows' icons with no further render. State-based pump (never a
    /// bare sleep — the STA thread must keep pumping for the timer to fire).
    /// </summary>
    [Fact]
    public void Icons_AppearAfterPause_WithoutNewRender()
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
                // Live session (never activates headless): the reveal tick only
                // paints while a session is visible, exactly like production.
                popup.ShowFor(IntPtr.Zero, "C:\\");
                popup.SetResults(
                    new[]
                    {
                        new SearchResult("notes.txt", "C:\\docs\\notes.txt", false),
                        new SearchResult("report.pdf", "C:\\docs\\report.pdf", false),
                    },
                    "re");
                var list = (ListBox)popup.FindName("ResultsList")!;
                // Headless-safe containers: Show() is order/load-dependent
                // in-suite (a shown window can stay invisible with zero size),
                // so measure a fixed viewport like the deferral test — the
                // session (for the tick) still comes from ShowFor above.
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                bool revealed = PumpUntil(() =>
                {
                    list.UpdateLayout();
                    for (int i = 0; i < list.Items.Count; i++)
                    {
                        var container = list.ItemContainerGenerator.ContainerFromIndex(i)
                            as DependencyObject;
                        if (FindRowImage(container)?.Source is not null)
                            return true;
                    }
                    return false;
                }, TimeSpan.FromSeconds(10));
                diag = $"revealed={revealed}";
                if (!revealed)
                    throw new InvalidOperationException(diag);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// Motion headless-safety (UX polish): entrance animations are From-based
    /// with synchronous final base values and play only when composed. A
    /// headless ShowFor/SetResults must therefore observe exactly today's
    /// state — host opacity 1, no rise offset, list opacity 1 — never a
    /// frozen From value.
    /// </summary>
    [Fact]
    public void Motion_Headless_StaysAtFinalState()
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
                popup.SetResults(
                    new[] { new SearchResult("notes.txt", "C:\\docs\\notes.txt", false) },
                    "n");
                var host = (Border)popup.FindName("RootScaleHost")!;
                var rise = (TranslateTransform)popup.FindName("RootRiseTransform")!;
                var list = (ListBox)popup.FindName("ResultsList")!;
                diag = $"host={host.Opacity} rise={rise.Y} list={list.Opacity}";
                if (host.Opacity != 1.0 || rise.Y != 0.0 || list.Opacity != 1.0)
                    throw new InvalidOperationException(diag);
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
    /// Searching-work visual: while searching with zero rows the skeleton
    /// shows; it clears when searching stops. Synchronous state (no clock
    /// needed) — safe headless.
    /// </summary>
    [Fact]
    public void SearchingVisuals_Skeleton_FollowsSearching()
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
                var bones = (StackPanel)popup.FindName("SkeletonHost")!;
                popup.SetSearching(true);
                diag = $"on:bones={bones.Visibility}";
                if (bones.Visibility != Visibility.Visible)
                    throw new InvalidOperationException(diag);
                popup.SetSearching(false);
                diag = $"off:bones={bones.Visibility}";
                if (bones.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException(diag);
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
    /// Icon schedule is half the previous pause (250ms, then 30ms between
    /// batches of 4) so icons finish about twice as soon. The batch stays 4:
    /// shortening the waits must not pull more shell work onto one tick.
    /// One owner for both surfaces: UI/IconReveal.
    /// </summary>
    [Fact]
    public void IconSchedule_IsHalfThePreviousPause_BatchStaysSmall()
    {
        Assert.Equal(125, IconReveal.DelayMs);
        Assert.Equal(15, IconReveal.GapMs);
        Assert.Equal(4, IconReveal.BatchSize);
    }

    /// <summary>
    /// The pause is real and it is the short one. Right after the names
    /// paint, and still after one dispatcher slice, the icon slot is empty.
    /// The icon then lands before the old quarter-second pause would have
    /// allowed. A timer that ignores <see cref="IconReveal.DelayMs"/>
    /// and keeps waiting 250ms fails this. Cache is warmed first so the
    /// Windows lookup is not what the clock is measuring.
    /// </summary>
    [Fact]
    public void Icons_StayBlankThroughTheFirstSlice_ThenLandBeforeTheOldPause()
    {
        RunIconPopup(
            popup =>
            {
                WarmIconCache();
                var list = PrepareIconList(popup);
                var sw = Stopwatch.StartNew();
                BindFileRows(popup, list, "n", "notes.txt");
                if (RowHasIcon(list, 0))
                    throw new InvalidOperationException("icon painted with the text");
                PumpOneSlice();
                if (sw.ElapsedMilliseconds < 110 && RowHasIcon(list, 0))
                    throw new InvalidOperationException(
                        $"icon painted at {sw.ElapsedMilliseconds}ms, before the pause");
                // 200ms is inside the old 250ms pause, so this fails if the
                // wait was not actually shortened. One cached icon is a
                // dictionary hit; the clock starts at SetResults, not at
                // opening the window.
                const int budgetMs = 200;
                bool landed = sw.ElapsedMilliseconds <= budgetMs && PumpUntil(
                    () => RowHasIcon(list, 0),
                    TimeSpan.FromMilliseconds(Math.Max(0, budgetMs - sw.ElapsedMilliseconds)));
                if (!landed || sw.ElapsedMilliseconds > budgetMs)
                    throw new InvalidOperationException(
                        $"landed={landed} at {sw.ElapsedMilliseconds}ms");
            });
    }

    /// <summary>
    /// A full group is 4. All four icons land on the first tick, and the
    /// fifth row — the one past that group — lands too, from the next tick.
    /// This test proves end-to-end landing through the shared reveal only:
    /// the speed (125ms pause, 4 per batch, 15ms gap) is pinned clock-free by
    /// <see cref="IconRevealTests"/> and the constants test above, because a
    /// wall-clock budget here flaked on a loaded machine (260ms exceeded
    /// once with all five icons rendered — the behaviour was right and the
    /// clock was wrong). Generous timeout; failure means icons never land.
    /// </summary>
    [Fact]
    public void Icons_FourRowsLandTogether_FifthRowFollowsBeforeTheOldSchedule()
    {
        RunIconPopup(
            popup =>
            {
                WarmIconCache();
                string[] names = ["a.txt", "b.pdf", "c.docx", "d.xlsx", "e.png"];
                var list = PrepareIconList(popup);
                BindFileRows(popup, list, "a", names);
                // Generous: a hung reveal (or a superseded generation that
                // fills nothing) fails here instead of hanging the suite —
                // RunIconPopup joins the render thread with its own ceiling.
                bool all = PumpUntil(
                    () => RevealedIconCount(list) == names.Length,
                    TimeSpan.FromSeconds(10));
                int shown = RevealedIconCount(list);
                if (!all || shown != names.Length)
                    throw new InvalidOperationException(
                        $"shown={shown}/{names.Length} items={list.Items.Count}");
            });
    }

    /// <summary>
    /// A folder uses the shared folder icon, not a file-type icon. It still
    /// waits out the same shortened pause instead of painting with the text.
    /// </summary>
    [Fact]
    public void Icons_FolderRow_LandsInsideTheShorterPause()
    {
        RunIconPopup(
            popup =>
            {
                WarmIconCache();
                var list = PrepareIconList(popup);
                var sw = Stopwatch.StartNew();
                popup.SetResults(
                    new[] { new SearchResult("Docs", @"C:\Docs", true) },
                    "d");
                LayoutList(list);
                if (RowHasIcon(list, 0))
                    throw new InvalidOperationException("folder icon painted with the text");
                const int budgetMs = 200;
                bool landed = sw.ElapsedMilliseconds <= budgetMs && PumpUntil(
                    () => RowHasIcon(list, 0),
                    TimeSpan.FromMilliseconds(Math.Max(0, budgetMs - sw.ElapsedMilliseconds)));
                if (!landed || sw.ElapsedMilliseconds > budgetMs)
                    throw new InvalidOperationException(
                        $"landed={landed} at {sw.ElapsedMilliseconds}ms");
            });
    }

    /// <summary>
    /// Zero rows stop the icon timer. Clearing a list that was about to
    /// receive icons must not throw and must not leave a row behind.
    /// </summary>
    [Fact]
    public void Icons_ClearedList_StaysEmpty()
    {
        RunIconPopup(
            popup =>
            {
                var list = PrepareIconList(popup);
                BindFileRows(popup, list, "n", "notes.txt");
                popup.SetResults(Array.Empty<SearchResult>(), "zzz");
                LayoutList(list);
                PumpFor(TimeSpan.FromMilliseconds(400));
                if (list.Items.Count != 0)
                    throw new InvalidOperationException($"items={list.Items.Count}");
            });
    }

    /// <summary>
    /// Esc (Hide) before the pause: the row stays blank. A tick that
    /// arrives late must not paint a session that has already closed.
    /// </summary>
    [Fact]
    public void Icons_HideBeforePause_LeavesTheRowBlank()
    {
        RunIconPopup(
            popup =>
            {
                var list = PrepareIconList(popup);
                BindFileRows(popup, list, "n", "notes.txt");
                popup.Hide();
                PumpFor(TimeSpan.FromMilliseconds(400));
                LayoutList(list);
                if (RowHasIcon(list, 0))
                    throw new InvalidOperationException("icon painted after Hide");
            });
    }

    /// <summary>
    /// Row icon placeholder: iconless rows show the glyph (never a blank
    /// hole, no layout shift when the real icon lands); once the trailing
    /// reveal fills the Source, the placeholder hides — with no new render.
    /// </summary>
    [Fact]
    public void RowPlaceholder_ShowsWhileIconless_HidesOnReveal()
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
                popup.SetResults(
                    new[] { new SearchResult("notes.txt", "C:\\docs\\notes.txt", false) },
                    "n");
                var list = (ListBox)popup.FindName("ResultsList")!;
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                var container = list.ItemContainerGenerator.ContainerFromIndex(0)
                    as DependencyObject;
                var image = FindRowImage(container);
                var glyph = FindRowPlaceholder(container);
                diag = $"iconless:srcNull={image?.Source is null} glyph={glyph?.Visibility}";
                if (image?.Source is not null)
                    throw new InvalidOperationException(diag);
                if (glyph?.Visibility != Visibility.Visible)
                    throw new InvalidOperationException(diag);
                bool revealed = PumpUntil(() =>
                {
                    list.UpdateLayout();
                    var c = list.ItemContainerGenerator.ContainerFromIndex(0)
                        as DependencyObject;
                    if (FindRowImage(c)?.Source is null)
                        return false;
                    return FindRowPlaceholder(c)?.Visibility != Visibility.Visible;
                }, TimeSpan.FromSeconds(10));
                diag = $"revealed={revealed}";
                if (!revealed)
                    throw new InvalidOperationException(diag);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>First Path under a row container (the icon placeholder glyph).</summary>
    private static System.Windows.Shapes.Path? FindRowPlaceholder(DependencyObject? root)
    {
        if (root is null)
            return null;
        if (root is System.Windows.Shapes.Path path)
            return path;
        int children = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < children; i++)
        {
            var found = FindRowPlaceholder(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
    }

    /// <summary>
    /// Stale icon tick: a render superseded before the pause must never paint
    /// — only the current rows get icons, and the list still shows the latest
    /// render exactly.
    /// </summary>
    [Fact]
    public void Icons_SupersededRender_DoesNotPaintOldRows()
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
                // Live session (never activates headless): the reveal tick only
                // paints while a session is visible, exactly like production.
                popup.ShowFor(IntPtr.Zero, "C:\\");
                popup.SetResults(
                    new[] { new SearchResult("old.txt", "C:\\docs\\old.txt", false) },
                    "o");
                popup.SetResults(
                    new[] { new SearchResult("new.pdf", "C:\\docs\\new.pdf", false) },
                    "n");
                var list = (ListBox)popup.FindName("ResultsList")!;
                // Headless-safe containers: Show() is order/load-dependent
                // in-suite (a shown window can stay invisible with zero size),
                // so measure a fixed viewport like the deferral test — the
                // session (for the tick) still comes from ShowFor above.
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                bool revealed = PumpUntil(() =>
                {
                    list.UpdateLayout();
                    var container = list.ItemContainerGenerator.ContainerFromIndex(0)
                        as DependencyObject;
                    return FindRowImage(container)?.Source is not null;
                }, TimeSpan.FromSeconds(10));
                diag = $"revealed={revealed}, items={list.Items.Count}, " +
                       $"selected={popup.SelectedResult?.Name}";
                if (!revealed)
                    throw new InvalidOperationException(diag);
                if (list.Items.Count != 1 || popup.SelectedResult?.Name != "new.pdf")
                    throw new InvalidOperationException(diag);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// Session end before the pause: Hide invalidates the pending reveal —
    /// the tick must no-op instead of touching a hidden session.
    /// </summary>
    [Fact]
    public void Icons_HideBeforeTick_NeverThrows()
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
                popup.SetResults(
                    new[] { new SearchResult("notes.txt", "C:\\docs\\notes.txt", false) },
                    "n");
                popup.Hide();
                PumpFor(TimeSpan.FromMilliseconds(900));
                diag = "survived";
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

    [Fact]
    public void SetResults_MoveSelection_WrapsLastToFirst()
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
                popup.SetResults(
                    new[]
                    {
                        new SearchResult("a.txt", "C:\\docs\\a.txt", false),
                        new SearchResult("b.txt", "C:\\docs\\b.txt", false),
                        new SearchResult("c.txt", "C:\\docs\\c.txt", false),
                    },
                    "x");
                var list = (ListBox)popup.FindName("ResultsList")!;
                list.Measure(new Size(500, 300));
                list.Arrange(new Rect(0, 0, 500, 300));
                list.UpdateLayout();
                popup.MoveSelection(1);
                popup.MoveSelection(1);
                int atLast = list.SelectedIndex;
                popup.MoveSelection(1);
                int wrappedToFirst = list.SelectedIndex;
                popup.MoveSelection(-1);
                int wrappedToLast = list.SelectedIndex;
                popup.SelectLast();
                int selectLast = list.SelectedIndex;
                popup.SelectFirst();
                int selectFirst = list.SelectedIndex;
                diag = $"last={atLast} wrap0={wrappedToFirst} wrapLast={wrappedToLast} " +
                       $"end={selectLast} home={selectFirst} name={popup.SelectedResult?.Name}";
                if (atLast != 2 || wrappedToFirst != 0 || wrappedToLast != 2
                    || selectLast != 2 || selectFirst != 0
                    || popup.SelectedResult?.Name != "a.txt")
                    throw new InvalidOperationException(diag);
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
    /// Select-all paints the OS highlight; releasing it must restore the
    /// transparent box (never ClearValue: a bare TextBox falls back to its
    /// default white chrome, which hid every typed letter live).
    /// </summary>
    [Fact]
    public void SetQuerySelection_PaintsOsHighlight_AndRestoresTokenForeground()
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
                popup.SetQuery("apple");
                var query = (TextBox)popup.FindName("QueryText")!;
                popup.SetQuerySelection(true);
                bool selectedBg = ReferenceEquals(query.Background, SystemColors.HighlightBrush);
                bool selectedFg = ReferenceEquals(query.Foreground, SystemColors.HighlightTextBrush);
                popup.SetQuerySelection(false);
                var token = Application.Current!.TryFindResource("QueryTextForeground") as Brush;
                bool restoredFg = token is null || ReferenceEquals(query.Foreground, token)
                    || Equals(query.Foreground, token);
                bool bgTransparent = Equals(query.Background, System.Windows.Media.Brushes.Transparent);
                diag = $"selBg={selectedBg} selFg={selectedFg} restoredFg={restoredFg} bgTransparent={bgTransparent}";
                if (!selectedBg || !selectedFg || !restoredFg || !bgTransparent)
                    throw new InvalidOperationException(diag);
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

    [Fact]
    public void SetError_NeverShowsExceptionText_LeavesRows()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                var resources = Application.Current!.Resources;
                popup = new SearchPopup();
                popup.SetResults(
                    new[] { new SearchResult("apple.txt", "C:\\docs\\apple.txt", false) },
                    "app");
                popup.SetError(@"C:\secret\path boom");
                LayoutPopup(popup, resources);
                var list = (ListBox)popup.FindName("ResultsList")!;
                var status = (TextBlock)popup.FindName("StatusText")!;
                string statusText = status.Text;
                var host = (Border)popup.FindName("EmptyStateHost")!;
                diag = $"items={list.Items.Count} status=[{statusText}] empty={host.Visibility}";
                if (list.Items.Count != 1)
                    throw new InvalidOperationException(diag);
                if (statusText != "Search error")
                    throw new InvalidOperationException(diag);
                if (statusText.Contains("secret", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("boom", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(diag);
                if (host.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException(diag);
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

    [Fact]
    public void ShowFor_DefaultSession_BlankList_NotNoMatch()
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
                popup.ShowFor(IntPtr.Zero, @"C:\");
                var list = (ListBox)popup.FindName("ResultsList")!;
                var query = (TextBox)popup.FindName("QueryText")!;
                var status = (TextBlock)popup.FindName("StatusText")!;
                var host = (Border)popup.FindName("EmptyStateHost")!;
                string id = AutomationProperties.GetAutomationId(popup);
                diag = $"visible={popup.IsSessionVisible} items={list.Items.Count} " +
                       $"q=[{query.Text}] status=[{status.Text}] empty={host.Visibility} " +
                       $"id=[{id}] hit={popup.IsHitTestVisible}";
                if (!popup.IsSessionVisible || !popup.IsHitTestVisible)
                    throw new InvalidOperationException(diag);
                if (list.Items.Count != 0 || query.Text.Length != 0)
                    throw new InvalidOperationException(diag);
                if (status.Text == "No match found")
                    throw new InvalidOperationException(diag);
                if (id != "ExplorerTypeSearch.Popup")
                    throw new InvalidOperationException(diag);
                popup.Hide();
                string hiddenId = AutomationProperties.GetAutomationId(popup);
                if (popup.IsSessionVisible || popup.IsHitTestVisible || hiddenId.Length != 0)
                    throw new InvalidOperationException($"after hide id=[{hiddenId}] vis={popup.IsSessionVisible}");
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

    [Fact]
    public void SetMatchMode_PaintsOrPill_DoesNotRaiseChange()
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
                int raised = 0;
                popup.MatchModeChanged += (_, _) => raised++;
                var pill = (TextBlock)popup.FindName("ModeTogglePillText")!;
                popup.SetMatchMode(SearchMatchMode.Or);
                string orText = pill.Text;
                popup.SetMatchMode(SearchMatchMode.And);
                string andText = pill.Text;
                diag = $"or=[{orText}] and=[{andText}] raised={raised}";
                if (!orText.Equals("OR", StringComparison.OrdinalIgnoreCase)
                    || !andText.Equals("AND", StringComparison.OrdinalIgnoreCase)
                    || raised != 0)
                    throw new InvalidOperationException(diag);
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
    /// One STA popup session. The body runs on the dispatcher thread and
    /// reports failure by throwing; this wrapper surfaces that as the
    /// xUnit error, same shape as the other render tests.
    /// </summary>
    private static void RunIconPopup(Action<SearchPopup> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Render thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    /// <summary>
    /// Pulls the common type icons and the folder icon into the process
    /// cache so a later row pays a dictionary hit, not a shell call.
    /// </summary>
    private static void WarmIconCache()
    {
        SystemFileIcons.Lookup("notes.txt", null, false);
        SystemFileIcons.Lookup("a.txt", null, false);
        SystemFileIcons.Lookup("b.pdf", null, false);
        SystemFileIcons.Lookup("c.docx", null, false);
        SystemFileIcons.Lookup("d.xlsx", null, false);
        SystemFileIcons.Lookup("e.png", null, false);
        SystemFileIcons.Lookup("Docs", @"C:\Docs", true);
    }

    private static ListBox PrepareIconList(SearchPopup popup)
    {
        popup.ShowFor(IntPtr.Zero, "C:\\");
        return (ListBox)popup.FindName("ResultsList")!;
    }

    private static void BindFileRows(SearchPopup popup, ListBox list, string query, params string[] names)
    {
        popup.SetResults(
            names.Select(name => new SearchResult(name, @"C:\docs\" + name, false)).ToArray(),
            query);
        LayoutList(list);
    }

    private static void LayoutList(ListBox list)
    {
        list.Measure(new Size(500, 600));
        list.Arrange(new Rect(0, 0, 500, 600));
        list.UpdateLayout();
        if (list.Items.Count > 0)
            list.ScrollIntoView(list.Items[list.Items.Count - 1]);
        list.UpdateLayout();
    }

    private static bool RowHasIcon(ListBox list, int index)
    {
        if (index < 0 || index >= list.Items.Count)
            return false;
        var container = list.ItemContainerGenerator.ContainerFromIndex(index) as DependencyObject;
        return FindRowImage(container)?.Source is not null;
    }

    private static int RevealedIconCount(ListBox list)
    {
        int shown = 0;
        for (int i = 0; i < list.Items.Count; i++)
        {
            if (RowHasIcon(list, i))
                shown++;
        }
        return shown;
    }

    /// <summary>State-based dispatcher pump: nested frames until ready() or timeout.</summary>
    private static bool PumpUntil(Func<bool> ready, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            bool done;
            try
            {
                done = ready();
            }
            catch
            {
                return false;
            }
            if (done)
                return true;
            if (sw.Elapsed >= timeout)
                return false;
            PumpOneSlice();
        }
    }

    /// <summary>Lets dispatcher time pass via frames (never Thread.Sleep — the
    /// STA thread must keep pumping for timers to fire).</summary>
    private static void PumpFor(TimeSpan duration)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < duration)
            PumpOneSlice();
    }

    private static void PumpOneSlice()
    {
        var frame = new DispatcherFrame();
        var wake = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(50),
        };
        wake.Tick += (_, _) => { wake.Stop(); frame.Continue = false; };
        wake.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>First Image under a row container (the icon slot).</summary>
    private static Image? FindRowImage(DependencyObject? root)
    {
        if (root is null)
            return null;
        if (root is Image image)
            return image;
        int children = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < children; i++)
        {
            var found = FindRowImage(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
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