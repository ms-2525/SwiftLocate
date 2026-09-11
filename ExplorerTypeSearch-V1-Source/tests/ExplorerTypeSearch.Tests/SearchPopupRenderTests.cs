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