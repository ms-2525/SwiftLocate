using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Ticket 01 render contract: the empty panel shell uses the shared theme
/// (geometry 448×473 at 100%, 34px search bar, count line + product pill),
/// geometry/colour token types are pinned (a mistyped token is a
/// first-render crash — existing precedent), AutomationIds are stable, and
/// the lens menu carries one Folder-panel row right after Include
/// subfolders. Same STA pattern as the search-popup render tests.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FolderPanelWindowRenderTests : IDisposable
{
    public void Dispose()
    {
        TestTeardown.DrainLogger();
    }

    private static void EnsureTestApplication() => TestApplication.Ensure();

    [Fact]
    public void PanelGeometry_Is448x473_With34pxSearchBar()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            FolderPanelWindow? panel = null;
            try
            {
                EnsureTestApplication();
                panel = new FolderPanelWindow();
                var bar = (Border)panel.FindName("PanelSearchBar")!;
                diag = $"w={panel.Width} h={panel.Height} bar={bar.Height} scale={panel.PanelScale}";
                if (panel.Width != 448 || panel.Height != 473)
                    throw new InvalidOperationException(diag);
                if (bar.Height != 34)
                    throw new InvalidOperationException(diag);
                if (panel.PanelScale != 1.0)
                    throw new InvalidOperationException(diag);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void PanelScale_80_ScalesWindow_AndKeepsIdentityAt100()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            FolderPanelWindow? panel = null;
            try
            {
                EnsureTestApplication();
                panel = new FolderPanelWindow();
                var host = (Border)panel.FindName("RootScaleHost")!;
                if (!host.LayoutTransform.Value.IsIdentity)
                    throw new InvalidOperationException("100% must be identity");

                panel.SetPanelScale(0.8);
                diag = $"w={panel.Width} h={panel.Height} scale={panel.PanelScale}";
                if (Math.Abs(panel.Width - 358.4) > 0.001 || Math.Abs(panel.Height - 378.4) > 0.001)
                    throw new InvalidOperationException(diag);
                var scale = (ScaleTransform)host.LayoutTransform;
                if (scale.ScaleX != 0.8 || scale.ScaleY != 0.8)
                    throw new InvalidOperationException(diag);

                panel.SetPanelScale(7.0);
                if (panel.Width != 448 || panel.Height != 473 || panel.PanelScale != 1.0)
                    throw new InvalidOperationException("clamp: " + diag);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void PanelThemeTokens_Exist_WithExactTypes()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureTestApplication();
                object? width = Application.Current.TryFindResource("FolderPanelWidth");
                object? height = Application.Current.TryFindResource("FolderPanelHeight");
                object? bar = Application.Current.TryFindResource("FolderPanelSearchHeight");
                object? open = Application.Current.TryFindResource("FolderOpenForeground");
                object? favourite = Application.Current.TryFindResource("FolderFavouriteForeground");
                object? history = Application.Current.TryFindResource("FolderHistoryForeground");
                diag = $"types={width?.GetType().Name},{height?.GetType().Name},{bar?.GetType().Name}," +
                       $"{open?.GetType().Name},{favourite?.GetType().Name},{history?.GetType().Name}";
                // Geometry must be Double (a GridLength/Brush token here
                // crashes first render — existing precedent); colours must
                // be SolidColorBrush.
                if (width is not double w || w != 448)
                    throw new InvalidOperationException(diag);
                if (height is not double h || h != 473)
                    throw new InvalidOperationException(diag);
                if (bar is not double b || b != 34)
                    throw new InvalidOperationException(diag);
                if (open is not SolidColorBrush || favourite is not SolidColorBrush || history is not SolidColorBrush)
                    throw new InvalidOperationException(diag);
                string openHex = ((SolidColorBrush)open!).Color.ToString();
                string favHex = ((SolidColorBrush)favourite!).Color.ToString();
                string histHex = ((SolidColorBrush)history!).Color.ToString();
                diag += $" colors={openHex},{favHex},{histHex}";
                if (!openHex.Equals("#FFF6D35A", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(diag);
                if (!favHex.Equals("#FFF579B4", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(diag);
                if (!histHex.Equals("#FF9AA0A6", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(diag);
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

    [Fact]
    public void PanelAutomationIds_AreStable()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            FolderPanelWindow? panel = null;
            try
            {
                EnsureTestApplication();
                panel = new FolderPanelWindow();
                string windowId = AutomationProperties.GetAutomationId(panel);
                var query = (TextBox)panel.FindName("FolderPanelQuery")!;
                var list = (StackPanel)panel.FindName("SectionsHost")!;
                var empty = (Border)panel.FindName("PanelEmptyState")!;
                diag = $"window={windowId} query={AutomationProperties.GetAutomationId(query)} " +
                       $"list={AutomationProperties.GetAutomationId(list)} empty={AutomationProperties.GetAutomationId(empty)}";
                if (windowId != "ExplorerTypeSearch.FolderPanel")
                    throw new InvalidOperationException(diag);
                if (AutomationProperties.GetAutomationId(query) != "ExplorerTypeSearch.FolderPanelQuery")
                    throw new InvalidOperationException(diag);
                if (AutomationProperties.GetAutomationId(list) != "ExplorerTypeSearch.FolderPanelList")
                    throw new InvalidOperationException(diag);
                if (AutomationProperties.GetAutomationId(empty) != "ExplorerTypeSearch.FolderPanelEmptyState")
                    throw new InvalidOperationException(diag);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void PanelQuery_RendersControllerText_AndClickAcquires()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            FolderPanelWindow? panel = null;
            try
            {
                EnsureTestApplication();
                panel = new FolderPanelWindow();
                var query = (TextBox)panel.FindName("FolderPanelQuery")!;
                diag = $"focusable={query.Focusable} readonly={query.IsReadOnly} tab={query.IsTabStop}";
                // The box never takes focus (NOACTIVATE window): the
                // controller renders text, clicks only notify.
                if (query.Focusable || !query.IsReadOnly || query.IsTabStop)
                    throw new InvalidOperationException(diag);

                int clicks = 0;
                ((IFolderPanelView)panel).SearchBoxClicked += (_, _) => clicks++;
                ((IFolderPanelView)panel).SetQueryText("gst");
                diag = $"text={query.Text} clicks={clicks}";
                if (query.Text != "gst")
                    throw new InvalidOperationException(diag);

                var bar = (Border)panel.FindName("PanelSearchBar")!;
                bar.RaiseEvent(new MouseButtonEventArgs(
                    Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                {
                    RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
                });
                if (clicks != 1)
                    throw new InvalidOperationException($"clicks={clicks}");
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void LensRow_SitsAfterSubfolders_PaintsToggle_AndRaisesOnce()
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
                var row = (MenuItem)popup.FindName("FolderPanelItem")!;
                var pill = (TextBlock)popup.FindName("FolderPanelPillText")!;
                var subtitle = (TextBlock)popup.FindName("FolderPanelSubtitle")!;
                diag = $"row={AutomationProperties.GetAutomationId(row)} pill={AutomationProperties.GetAutomationId(pill)}";
                // The row id is distinct from the panel window's
                // ExplorerTypeSearch.FolderPanel (one stable name per element).
                if (AutomationProperties.GetAutomationId(row) != "ExplorerTypeSearch.FolderPanelMenu"
                    || AutomationProperties.GetAutomationId(pill) != "ExplorerTypeSearch.FolderPanelToggle")
                    throw new InvalidOperationException(diag);
                if (!row.StaysOpenOnClick)
                    throw new InvalidOperationException("Folder-panel row must stay open on click");

                // Order: Search group (Mode, Max results, Subfolders), a divider,
                // then the Display group led by the Folder-panel row.
                var menu = ((Button)popup.FindName("ModeButton")!).ContextMenu;
                int subfoldersAt = -1, folderAt = -1;
                for (int i = 0; i < menu.Items.Count; i++)
                {
                    if (menu.Items[i] is MenuItem item)
                    {
                        if (item.Name == "SubfoldersItem")
                            subfoldersAt = i;
                        if (item.Name == "FolderPanelItem")
                            folderAt = i;
                    }
                }
                diag = $"subfoldersAt={subfoldersAt} folderAt={folderAt}";
                if (subfoldersAt < 0 || folderAt != subfoldersAt + 2
                    || menu.Items[subfoldersAt + 1] is not System.Windows.Controls.Separator)
                    throw new InvalidOperationException(diag);

                // Paint path (controller-driven, never raises).
                int raises = 0;
                popup.FolderPanelToggled += (_, _) => raises++;
                popup.SetFolderPanelEnabled(false);
                diag = $"off pill={pill.Text} sub={subtitle.Text} raises={raises}";
                if (pill.Text != "OFF" || !subtitle.Text.Contains("Click to turn on") || raises != 0)
                    throw new InvalidOperationException(diag);
                popup.SetFolderPanelEnabled(true);
                diag = $"on pill={pill.Text} sub={subtitle.Text} raises={raises}";
                if (pill.Text != "ON" || !subtitle.Text.Contains("Click to turn off") || raises != 0)
                    throw new InvalidOperationException(diag);

                // Click path: exactly one raise.
                row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (raises != 1)
                    throw new InvalidOperationException($"click raises={raises}");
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

    private static FolderPanelFilterResult SampleFiltered(string query) =>
        FolderPanelFilter.Apply(
            new[] { @"C:\A\One", @"D:\B\Two" },
            Array.Empty<string>(),
            new[] { @"C:\A\One" },
            query);

    private static FolderPanelFilterResult SampleWithFavourites() =>
        FolderPanelFilter.Apply(
            new[] { @"C:\A\One" },
            new[] { @"C:\F\One", @"C:\F\Two" },
            Array.Empty<string>(),
            "");

    private static string HeaderLabelText(Border headerWrapper)
    {
        var grid = (Grid)headerWrapper.Child;
        return ((TextBlock)grid.Children[1]).Text;
    }

    private static System.Windows.Media.Brush RowIconBrush(Border row)
    {
        var grid = (Grid)row.Child;
        var host = (Border)grid.Children[0];
        var icon = (System.Windows.Shapes.Path)host.Child;
        return (System.Windows.Media.Brush)icon.Fill;
    }

    private static System.Windows.Media.Color RowIconColor(Border row) =>
        ((System.Windows.Media.SolidColorBrush)RowIconBrush(row)).Color;

    private static System.Windows.Media.Color TokenColor(string key) =>
        ((System.Windows.Media.SolidColorBrush)Application.Current.TryFindResource(key)!).Color;

    private static string RowTooltip(Border row) => row.ToolTip as string ?? string.Empty;

    private static TextBlock RowPathBlock(Border row)
    {
        var grid = (Grid)row.Child;
        var stack = (StackPanel)grid.Children[1];
        return (TextBlock)stack.Children[1];
    }

    private static void RunPanelCase(Action<FolderPanelWindow> body, out Exception? error, out string diag)
    {
        Exception? captured = null;
        string capturedDiag = string.Empty;
        FolderPanelWindow? panel = null;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureTestApplication();
                panel = new FolderPanelWindow();
                body(panel);
            }
            catch (Exception ex)
            {
                captured = ex;
                capturedDiag = ex.Message;
            }
            finally
            {
                try { panel?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        bool joined = thread.Join(TimeSpan.FromSeconds(15));
        error = !joined ? new TimeoutException("Render thread hung.") : captured;
        diag = capturedDiag;
    }

    [Fact]
    public void RenderSections_BuildsHeadersRows_WithCounts_AndSelection()
    {
        RunPanelCase(panel =>
        {
            var result = SampleFiltered("");
            var host = (StackPanel)panel.FindName("SectionsHost")!;
            var empty = (Border)panel.FindName("PanelEmptyState")!;
            var count = (System.Windows.Documents.Run)panel.FindName("PanelStatusCount")!;

            // The selected-row tint is active-only (the same rule as the
            // drawn caret): the panel must own the keyboard for the first row
            // to carry it.
            ((IFolderPanelView)panel).SetFilterActive(true);
            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, null, "", 3);

            // 3 headers (Open + header-only Favourites + History) + 3 rows;
            // headers carry counts; rows full paths.
            if (host.Children.Count != 6)
                throw new InvalidOperationException($"children={host.Children.Count}");
            if (HeaderLabelText((Border)host.Children[0]) != "Open · 2")
                throw new InvalidOperationException("open header");
            if (HeaderLabelText((Border)host.Children[3]) != "Favourites · 0")
                throw new InvalidOperationException("fav header");
            if (HeaderLabelText((Border)host.Children[4]) != "History · 1")
                throw new InvalidOperationException("history header");
            if (RowTooltip((Border)host.Children[1]) != @"C:\A\One")
                throw new InvalidOperationException("row path");
            // First row highlighted; empty card hidden; count line shown.
            var selected = (Border)host.Children[1];
            var expected = (System.Windows.Media.Brush)Application.Current.TryFindResource("SelectedBackground")!;
            if (!((System.Windows.Media.SolidColorBrush)selected.Background).Color
                .Equals(((System.Windows.Media.SolidColorBrush)expected).Color))
                throw new InvalidOperationException("selection");
            if (empty.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("empty card");
            if (count.Text != "3")
                throw new InvalidOperationException($"count={count.Text}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void RowHighlight_IsActiveOnly_NoPersistentTint()
    {
        RunPanelCase(panel =>
        {
            var result = SampleFiltered("");
            var host = (StackPanel)panel.FindName("SectionsHost")!;
            var view = (IFolderPanelView)panel;
            var selected = (System.Windows.Media.Brush)Application.Current.TryFindResource("SelectedBackground")!;

            // Idle panel (keyboard never acquired): the selected row is plain,
            // so nothing looks "activated" while the panel is unused.
            view.RenderSections(result.Sections, 0, null, "", 3);
            var row = (Border)host.Children[1];
            if (row.Tag is not true)
                throw new InvalidOperationException("row not tagged selected");
            if (!((SolidColorBrush)row.Background).Color.Equals(Colors.Transparent))
                throw new InvalidOperationException(
                    $"idle tint={((SolidColorBrush)row.Background).Color}");

            // Acquiring the keyboard tints the selected row; the tint reacts
            // without a rebuild (the controller calls SetFilterActive alone).
            view.SetFilterActive(true);
            if (!((SolidColorBrush)row.Background).Color
                .Equals(((SolidColorBrush)selected).Color))
                throw new InvalidOperationException("active tint missing");

            // Releasing it clears the tint again.
            view.SetFilterActive(false);
            if (!((SolidColorBrush)row.Background).Color.Equals(Colors.Transparent))
                throw new InvalidOperationException(
                    $"released tint={((SolidColorBrush)row.Background).Color}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void RowPath_WrapsAtSeparators_Upright_NeverEllipsised()
    {
        RunPanelCase(panel =>
        {
            var result = SampleFiltered("");
            var host = (StackPanel)panel.FindName("SectionsHost")!;

            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, null, "", 3);

            var path = RowPathBlock((Border)host.Children[1]);
            if (path.FontStyle != FontStyles.Normal)
                throw new InvalidOperationException($"style={path.FontStyle}");
            // Same contract as the file-picker FolderPath: wrap, never trim.
            if (path.TextWrapping != TextWrapping.Wrap || path.TextTrimming != TextTrimming.None)
                throw new InvalidOperationException($"wrap={path.TextWrapping} trim={path.TextTrimming}");
            // Display text carries a zero-width break after each separator;
            // the raw path stays the tooltip and the accessible name.
            if (path.Text != FolderPathText.ForDisplay(@"C:\A\One"))
                throw new InvalidOperationException($"text={path.Text.Replace(FolderPathText.Break, '|')}");
            if (AutomationProperties.GetName(path) != @"C:\A\One")
                throw new InvalidOperationException($"name={AutomationProperties.GetName(path)}");
            if (RowTooltip((Border)host.Children[1]) != @"C:\A\One")
                throw new InvalidOperationException("tooltip path");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void RowPath_LongPath_WrapsToMultipleLines()
    {
        RunPanelCase(panel =>
        {
            var parts = new string[20];
            for (int i = 0; i < parts.Length; i++)
                parts[i] = "TaxReturnFolder" + i.ToString("00");
            string longPath = @"C:\Clients\" + string.Join(@"\", parts);
            var result = FolderPanelFilter.Apply(
                new[] { longPath }, Array.Empty<string>(), Array.Empty<string>(), "");
            var host = (StackPanel)panel.FindName("SectionsHost")!;

            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, null, "", 1);

            var row = (Border)host.Children[1];
            var path = RowPathBlock(row);
            row.Measure(new Size(380, double.PositiveInfinity));
            row.Arrange(new Rect(0, 0, 380, row.DesiredSize.Height));
            double oneLine = path.FontSize * 1.6;
            if (!(path.ActualHeight > oneLine))
                throw new InvalidOperationException(
                    $"height={path.ActualHeight} oneLine={oneLine}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void RenderSections_Filtering_NOfM_AndSectionColours()
    {
        RunPanelCase(panel =>
        {
            var result = SampleFiltered("one");
            var host = (StackPanel)panel.FindName("SectionsHost")!;

            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, null, "one", 2);

            if (host.Children.Count != 4)
                throw new InvalidOperationException($"children={host.Children.Count}");
            if (HeaderLabelText((Border)host.Children[0]) != "Open · 1 of 2")
                throw new InvalidOperationException("open n-of-m");
            if (HeaderLabelText((Border)host.Children[2]) != "History · 1 of 1")
                throw new InvalidOperationException("history n-of-m");
            // Yellow = Open, grey = History (theme tokens, never local hex).
            if (!RowIconColor((Border)host.Children[1]).Equals(TokenColor("FolderOpenForeground")))
                throw new InvalidOperationException("open colour");
            if (!RowIconColor((Border)host.Children[3]).Equals(TokenColor("FolderHistoryForeground")))
                throw new InvalidOperationException("history colour");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void RenderSections_EmptyState_WithAndWithoutQuery()
    {
        RunPanelCase(panel =>
        {
            var empty = (Border)panel.FindName("PanelEmptyState")!;
            var emptyText = (TextBlock)panel.FindName("PanelEmptyText")!;
            var host = (StackPanel)panel.FindName("SectionsHost")!;

            ((IFolderPanelView)panel).RenderSections(
                Array.Empty<FolderPanelSection>(), -1, null, "", 0);
            if (empty.Visibility != Visibility.Visible || host.Children.Count != 0)
                throw new InvalidOperationException("empty");
            if (emptyText.Text != "No folders yet")
                throw new InvalidOperationException($"text={emptyText.Text}");

            ((IFolderPanelView)panel).RenderSections(
                Array.Empty<FolderPanelSection>(), -1, null, "zzz", 0);
            if (!emptyText.Text.Contains("zzz"))
                throw new InvalidOperationException($"query text={emptyText.Text}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void RenderSections_FooterMessage_OverridesCount_AndRowClickJumps()
    {
        RunPanelCase(panel =>
        {
            var result = SampleFiltered("");
            var message = (TextBlock)panel.FindName("PanelFooterMessage")!;
            var countText = (TextBlock)panel.FindName("PanelCountText")!;
            var host = (StackPanel)panel.FindName("SectionsHost")!;
            string? clicked = null;
            ((IFolderPanelView)panel).FolderRowActivated += p => clicked = p;

            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, "Switched to One", "", 3);
            if (message.Visibility != Visibility.Visible || message.Text != "Switched to One")
                throw new InvalidOperationException("message");
            if (countText.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("count not hidden");

            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, null, "", 3);
            if (message.Visibility != Visibility.Collapsed || countText.Visibility != Visibility.Visible)
                throw new InvalidOperationException("count restored");

            var row = (Border)host.Children[1];
            row.RaiseEvent(new MouseButtonEventArgs(
                Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            {
                RoutedEvent = UIElement.MouseLeftButtonDownEvent,
            });
            if (clicked != @"C:\A\One")
                throw new InvalidOperationException($"clicked={clicked}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void PanelFooter_CarriesNoHintKeycaps()
    {
        RunPanelCase(panel =>
        {
            var texts = new List<string>();
            CollectTexts(panel, texts);
            foreach (string hint in new[] { "↑↓", "⏎", "Esc", "move", "jump", "back" })
            {
                if (texts.Contains(hint))
                    throw new InvalidOperationException($"hint keycap still present: {hint}");
            }
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void ShowAt_ClampedRect_FitsContent_AndHoldsThePinnedPhysicalRect()
    {
        RunPanelCase(panel =>
        {
            var view = (IFolderPanelView)panel;
            // Off-screen rect (still 300×200 physical at 100%): the test
            // proves the fit + pin hold without painting on the desktop.
            panel.Left = -8000;
            panel.Top = -8000;
            view.ShowAt(-8000, -8000, 300, 200, 1.0);
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
            IntPtr hwnd = new WindowInteropHelper(panel).Handle;
            if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var pinned))
                throw new InvalidOperationException("no window rect");
            // Content reflowed to the clamped rect (never the 448×473 shell).
            if (panel.Width >= 448 || panel.Height >= 473)
                throw new InvalidOperationException($"fit={panel.Width}x{panel.Height}");
            if (pinned.Left != -8000 || pinned.Top != -8000
                || pinned.Right != -7700 || pinned.Bottom != -7800)
                throw new InvalidOperationException(
                    $"rect={pinned.Left},{pinned.Top},{pinned.Right},{pinned.Bottom}");

            // A later WPF move pass must not escape the pinned rect.
            panel.Left += 250;
            panel.Top += 250;
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
            if (!NativeMethods.GetWindowRect(hwnd, out var afterMove))
                throw new InvalidOperationException("no window rect after move");
            if (afterMove.Left != -8000 || afterMove.Top != -8000
                || afterMove.Right != -7700 || afterMove.Bottom != -7800)
                throw new InvalidOperationException(
                    $"escaped={afterMove.Left},{afterMove.Top},{afterMove.Right},{afterMove.Bottom}");
            view.Hide();
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// Scroll contract (owner report 2026-11-23): a freshly shown panel starts
    /// at the TOP even though the hidden window kept the offset from the
    /// previous session, while every plain re-render (typing, a jump, a
    /// history refresh) leaves the owner's scroll position untouched. The
    /// reset is consumed by the first render after a hidden→shown transition,
    /// never by a re-render.
    /// </summary>
    [Fact]
    public void ShowAt_ResetsScrollToTop_ButReRenderKeepsTheOwnerPosition()
    {
        RunPanelCase(panel =>
        {
            var view = (IFolderPanelView)panel;
            var scroller = (ScrollViewer)panel.FindName("FolderScroller")!;
            var many = FolderPanelFilter.Apply(
                Enumerable.Range(0, 40).Select(i => $@"C:\Many\Folder{i:00}").ToArray(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                "");

            // Small enough that 40 rows overflow: the offset can actually move.
            panel.Left = -8000;
            panel.Top = -8000;
            view.ShowAt(-8000, -8000, 448, 220, 1.0);
            view.RenderSections(many.Sections, 0, null, "", many.VisibleCount);
            Settle();
            if (scroller.ScrollableHeight <= 0)
                throw new InvalidOperationException($"not scrollable={scroller.ScrollableHeight}");

            // The owner scrolls down; a plain re-render must keep that spot.
            scroller.ScrollToVerticalOffset(scroller.ScrollableHeight);
            Settle();
            double scrolled = scroller.VerticalOffset;
            if (scrolled <= 0)
                throw new InvalidOperationException($"did not scroll={scrolled}");
            view.RenderSections(many.Sections, 5, null, "", many.VisibleCount);
            Settle();
            if (scroller.VerticalOffset != scrolled)
                throw new InvalidOperationException(
                    $"re-render moved scroll {scrolled}->{scroller.VerticalOffset}");

            // Hide, then show again: the fresh session starts at the TOP.
            view.Hide();
            view.ShowAt(-8000, -8000, 448, 220, 1.0);
            view.RenderSections(many.Sections, 0, null, "", many.VisibleCount);
            Settle();
            if (scroller.VerticalOffset != 0)
                throw new InvalidOperationException($"fresh show not at top={scroller.VerticalOffset}");
            view.Hide();
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>Runs one WPF layout turn so a queued scroll offset lands.</summary>
    private static void Settle() =>
        Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);

    private static void CollectTexts(DependencyObject node, List<string> texts)
    {
        foreach (object child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is TextBlock block)
                texts.Add(block.Text);
            if (child is DependencyObject dependency)
                CollectTexts(dependency, texts);
        }
    }

    private static Border FavouritesHeader(StackPanel host)
    {
        foreach (var child in host.Children)
        {
            if (child is Border wrapper && wrapper.Tag as string == "Header:Favourites")
                return wrapper;
        }
        throw new InvalidOperationException("no favourites header");
    }

    private static Border ManageButton(Border headerWrapper)
    {
        var grid = (Grid)headerWrapper.Child;
        var manage = (Border)grid.Children[3];
        string id = AutomationProperties.GetAutomationId(manage);
        if (id != "ExplorerTypeSearch.FolderPanelFavouritesManage")
            throw new InvalidOperationException($"manage id={id}");
        return manage;
    }

    private static void ClickLeft(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(
            Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
        });

    [Fact]
    public void Favourites_ManageButton_OpensPage_AndNormalRowsStayFlat()
    {
        RunPanelCase(panel =>
        {
            var result = SampleWithFavourites();
            var host = (StackPanel)panel.FindName("SectionsHost")!;

            bool manageClicked = false;
            var view = (IFolderPanelView)panel;
            view.FavouritesManageRequested += (_, _) => manageClicked = true;
            view.RenderSections(result.Sections, 0, null, "", 3);

            // Sliders manage button on the Favourites header; click notifies.
            var header = FavouritesHeader(host);
            ClickLeft(ManageButton(header));
            if (!manageClicked)
                throw new InvalidOperationException("manage click");

            // Favourite rows: pink icon, full path tooltip, no row actions
            // (management lives on the Favourites page).
            // Children: [0] Open header, [1] Open row, [2] Fav header,
            // [3]/[4] fav rows.
            var first = (Border)host.Children[3];
            if (!RowIconColor(first).Equals(TokenColor("FolderFavouriteForeground")))
                throw new InvalidOperationException("pink");
            if (RowTooltip(first) != @"C:\F\One")
                throw new InvalidOperationException("fav path");
            var grid = (Grid)first.Child;
            // Icon, text, and the shared chosen-row bar (UI/RowChrome).
            if (grid.Children.Count != 3)
                throw new InvalidOperationException($"row children={grid.Children.Count}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void FavouritesPage_ShowsEntriesAndBothSwitches_AndCloses()
    {
        RunPanelCase(panel =>
        {
            var view = (IFolderPanelView)panel;
            var page = (System.Windows.Controls.Grid)panel.FindName("FavouritesPage")!;
            var list = (StackPanel)panel.FindName("FavouritesPageList")!;
            var add = (TextBox)panel.FindName("FavouriteAddText")!;
            var hint = (TextBlock)panel.FindName("FavouriteAddHint")!;

            var entries = new[]
            {
                new FavouriteEntry(@"C:\F\One", ShowInPanel: true, ShowInGlobalSearch: false),
                new FavouriteEntry(@"C:\F\Two", ShowInPanel: false, ShowInGlobalSearch: true),
            };
            view.SetFavouritesPage(true, entries);
            view.SetFavouriteEditor(true, @"C:\part", "That folder was not found.");

            if (page.Visibility != Visibility.Visible)
                throw new InvalidOperationException("page hidden");
            if (list.Children.Count != 2)
                throw new InvalidOperationException($"rows={list.Children.Count}");
            if (add.Text != @"C:\part")
                throw new InvalidOperationException($"add text={add.Text}");
            if (hint.Text != "That folder was not found.")
                throw new InvalidOperationException($"hint={hint.Text}");

            view.SetFavouritesPage(false, Array.Empty<FavouriteEntry>());
            if (page.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("page not collapsed");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void PanelOptionsButton_ReusesLensGeometry_PaintsStatus_AndRoutesMenuOnly()
    {
        RunPanelCase(panel =>
        {
            var button = (Button)panel.FindName("PanelOptionsButton")!;
            var icon = (System.Windows.Shapes.Path)panel.FindName("PanelOptionsIcon")!;
            string buttonId = AutomationProperties.GetAutomationId(button);
            if (buttonId != "ExplorerTypeSearch.FolderPanelOptions")
                throw new InvalidOperationException($"options id={buttonId}");
            if (button.Focusable || button.Cursor != System.Windows.Input.Cursors.Hand)
                throw new InvalidOperationException("options button must be focus-free with a hand cursor");
            if (button.ToolTip as string != "Search options — click to change")
                throw new InvalidOperationException($"tooltip={button.ToolTip}");

            // Same single-glyph vector lens as the search popup (not the old
            // thin magnifier): identical geometry, 2px status stroke.
            EnsureTestApplication();
            var popup = new SearchPopup();
            try
            {
                var lens = (System.Windows.Shapes.Path)popup.FindName("LensIcon")!;
                if (icon.Data.ToString() != lens.Data.ToString())
                    throw new InvalidOperationException($"geometry={icon.Data}");
                if (icon.StrokeThickness != lens.StrokeThickness)
                    throw new InvalidOperationException($"stroke={icon.StrokeThickness}");
            }
            finally
            {
                try { popup.Close(); } catch { }
            }

            // Status paint follows the host (green = Running), same tokens.
            var view = (IFolderPanelView)panel;
            view.SetOptionsStatus(EverythingHostStatus.Running);
            var running = (SolidColorBrush)Application.Current.TryFindResource("EngineStatusRunning")!;
            if (!((SolidColorBrush)icon.Stroke).Color.Equals(running.Color))
                throw new InvalidOperationException("running colour");
            view.SetOptionsStatus(EverythingHostStatus.InstalledStopped);
            var stopped = (SolidColorBrush)Application.Current.TryFindResource("EngineStatusStopped")!;
            if (!((SolidColorBrush)icon.Stroke).Color.Equals(stopped.Color))
                throw new InvalidOperationException("stopped colour");

            // Icon click raises OptionsClicked and NEVER SearchBoxClicked
            // (menu-only: the filter keyboard stays untouched).
            int options = 0, acquires = 0;
            view.OptionsClicked += (_, _) => options++;
            view.SearchBoxClicked += (_, _) => acquires++;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (options != 1 || acquires != 0)
                throw new InvalidOperationException($"options={options} acquires={acquires}");

            // Empty-bar click still acquires exactly once (typing path intact).
            var bar = (Border)panel.FindName("PanelSearchBar")!;
            bar.RaiseEvent(new MouseButtonEventArgs(
                Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            {
                RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
            });
            if (acquires != 1 || options != 1)
                throw new InvalidOperationException($"bar options={options} acquires={acquires}");
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void Favourites_EmptyUnfiltered_ShowsHeaderOnly_WithManageButton()
    {
        RunPanelCase(panel =>
        {
            var result = FolderPanelFilter.Apply(
                new[] { @"C:\A\One" }, Array.Empty<string>(), Array.Empty<string>(), "");
            var host = (StackPanel)panel.FindName("SectionsHost")!;

            ((IFolderPanelView)panel).RenderSections(result.Sections, 0, null, "", 1);

            // Header-only: the manage button stays reachable before the
            // first favourite.
            var header = FavouritesHeader(host);
            if (HeaderLabelText(header) != "Favourites · 0")
                throw new InvalidOperationException("header count");
            ManageButton(header);

            // While filtering with no match the section hides entirely.
            var filtered = FolderPanelFilter.Apply(
                new[] { @"C:\A\One" }, Array.Empty<string>(), Array.Empty<string>(), "zzz");
            ((IFolderPanelView)panel).RenderSections(filtered.Sections, -1, null, "zzz", 0);
            foreach (var child in host.Children)
            {
                if (child is Border b && b.Tag as string == "Header:Favourites")
                    throw new InvalidOperationException("fav header shown while filtering");
            }
        }, out var error, out var diag);
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }
}
