using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;
using TextBox = System.Windows.Controls.TextBox;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Render contract for the file rows and the keyword settings group
/// (docs/Global-Search-Files-Logic.md): the curated lists keep their defined
/// folder colours (Favourites pink, History/Recent grey) while whole-disk result rows
/// draw the real Explorer icon from the shared SystemFileIcons owner (folder
/// icon or registered type icon), and the two keyword boxes carry the saved
/// words plus stable AutomationIds. Same STA pattern as the other window
/// render tests.
/// </summary>
[Collection("LoggerSerial")]
public sealed class GlobalSearchWindowRenderTests : IDisposable
{
    public void Dispose() => TestTeardown.DrainLogger();

    private static void RunOnSta(Action<GlobalSearchWindow> action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            GlobalSearchWindow? window = null;
            try
            {
                TestApplication.Ensure();
                window = new GlobalSearchWindow();
                action(window);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { window?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    [Fact]
    public void CuratedRows_KeepTheirDefinedColour_ResultsRowsUseTheRealExplorerIcon()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Favourites, "Favourites", "Favourites · 1",
                        [new GlobalSearchRow(@"D:\Work\GST Returns", GlobalSearchSectionKind.Favourites)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.History, "History", "History · 1",
                        [new GlobalSearchRow(@"D:\Work\GST", GlobalSearchSectionKind.History)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 2",
                        [
                            new GlobalSearchRow(
                                @"D:\Work\GST\Returns", GlobalSearchSectionKind.Results),
                            new GlobalSearchRow(
                                @"D:\Work\GST\gst-notes.txt", GlobalSearchSectionKind.Results, false),
                        ]),
                ],
                0,
                "gst",
                null,
                "Ctrl Ctrl",
                true,
                null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(4, rows.Count);

            // Curated lists: the defined folder colour, no shell image.
            Assert.Same(
                AppTheme.Brush("FolderFavouriteForeground"),
                IconFill(rows[0]));
            Assert.Empty(Descendants<Image>(rows[0]));
            Assert.Same(
                AppTheme.Brush("FolderHistoryForeground"),
                IconFill(rows[1]));
            Assert.Empty(Descendants<Image>(rows[1]));

            // Whole-disk results: real shell icons, folder and file types.
            Image? folderIcon = Descendants<Image>(rows[2]).FirstOrDefault();
            Image? fileIcon = Descendants<Image>(rows[3]).FirstOrDefault();
            Assert.NotNull(folderIcon);
            Assert.NotNull(fileIcon);
            Assert.Same(
                SystemFileIcons.Lookup("Returns", null, isFolder: true),
                folderIcon!.Source);
            Assert.Same(
                SystemFileIcons.Lookup("gst-notes.txt", null, isFolder: false),
                fileIcon!.Source);
            Assert.NotSame(folderIcon.Source, fileIcon.Source);
        });
    }

    [Fact]
    public void RecentSection_FileUsesTheRealTypeIcon_FolderKeepsTheGreyGlyph()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Recent, "Recent", "Recent · 2",
                        [
                            new GlobalSearchRow(
                                @"C:\Work\GST", GlobalSearchSectionKind.Recent, IsFolder: true),
                            new GlobalSearchRow(
                                @"C:\Work\GST\Notice.pdf", GlobalSearchSectionKind.Recent,
                                IsFolder: false),
                        ]),
                ],
                0,
                "@recent",
                null,
                "Ctrl Ctrl",
                true,
                null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(2, rows.Count);

            // The folder keeps the curated grey glyph.
            Assert.Same(AppTheme.Brush("FolderHistoryForeground"), IconFill(rows[0]));
            Assert.Empty(Descendants<Image>(rows[0]));

            // The file draws the real registered type icon, like a result row.
            Image? icon = Descendants<Image>(rows[1]).FirstOrDefault();
            Assert.NotNull(icon);
            Assert.Same(
                SystemFileIcons.Lookup("Notice.pdf", null, isFolder: false),
                icon!.Source);
        });
    }

    [Fact]
    public void SettingsPage_ClearRecentRow_IsEnabledOnlyWhenRecentHasItems()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            Border clear = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchClearRecent");
            Assert.True(clear.IsEnabled);
            Assert.Contains(
                Descendants<TextBlock>(host),
                t => t.Text == "Forget the files and folders remembered by @recent. History stays.");

            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, false);

            host = (StackPanel)window.FindName("SettingsHost")!;
            clear = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchClearRecent");
            Assert.False(clear.IsEnabled);
            Assert.Contains(
                Descendants<TextBlock>(host),
                t => t.Text == "Nothing is remembered by @recent. History stays.");
        });
    }

    [Fact]
    public void SettingsPage_HasOneHistorySwitch_OnlyForGlobalSearch()
    {
        // Owner decision 2026-11-14: the Open/Save folder panel always shows
        // History, so its switch is gone and must never come back.
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text)
                .ToList();

            Assert.Contains("SHOW HISTORY IN GLOBAL SEARCH", texts);
            Assert.Contains(
                "Grey folder rows, newest first, capped at 20. The Open/Save folder panel always shows History.",
                texts);
            Assert.DoesNotContain("SHOW HISTORY IN THE OPEN/SAVE FOLDER PANEL", texts);
            Assert.DoesNotContain(
                "The same history list, shown inside Open and Save windows.", texts);
        });
    }

    [Fact]
    public void SettingsPage_ShowsBothKeywordBoxesAndTheError()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true,
                "dir:", "fi:", SearchKindWords.ShapeError, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            var boxes = Descendants<TextBox>(host)
                .Where(b => !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(b)))
                .ToDictionary(
                    b => AutomationProperties.GetAutomationId(b), b => b.Text);

            Assert.Equal("dir:", boxes["ExplorerTypeSearch.GlobalSearchFolderKeyword"]);
            Assert.Equal("fi:", boxes["ExplorerTypeSearch.GlobalSearchFileKeyword"]);
            Assert.Contains(
                Descendants<TextBlock>(host),
                t => t.Text == SearchKindWords.ShapeError);
        });
    }

    [Fact]
    public void SettingsPage_ShowsTheExcludedFoldersRow()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text)
                .ToList();

            Assert.Contains("EXCLUDED FOLDERS", texts);
            Assert.Contains("Excluded folders", texts);
            Assert.Contains("Manage…", texts);
            Assert.Contains(
                Descendants<Border>(host),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchExclusionsSettingsManage");
        });
    }

    [Fact]
    public void ExclusionsPage_ListsEveryPath_AndShowsTheEmptySentence()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowExclusionsPage(
                true,
                [
                    new ExcludedPathEntry(@"D:\Work\node_modules", true),
                    new ExcludedPathEntry(@"D:\Gone", false),
                ],
                "That folder was not found.");

            var page = (Grid)window.FindName("ExclusionsPage")!;
            Assert.Equal(Visibility.Visible, page.Visibility);
            var count = (TextBlock)window.FindName("ExclusionsPageCount")!;
            Assert.Equal("2 excluded folders", count.Text);
            var list = (StackPanel)window.FindName("ExclusionsListHost")!;
            Assert.Equal(2, list.Children.Count);
            Assert.Contains(Descendants<TextBlock>(list), t => t.Text == "Folder not found");
            var error = (TextBlock)window.FindName("ExcludedPageError")!;
            Assert.Equal("That folder was not found.", error.Text);

            view.ShowExclusionsPage(true, [], null);

            Assert.Equal("0 excluded folders", count.Text);
            var empty = (TextBlock)window.FindName("ExclusionsEmpty")!;
            Assert.Equal(Visibility.Visible, empty.Visibility);
        });
    }

    [Fact]
    public void SettingsPage_ListsEveryReadOnlyShortcut()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, "dir:", "fi:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text)
                .ToList();

            Assert.Contains("SHORTCUTS", texts);

            Border card = Descendants<Border>(host).Single(b =>
                Descendants<TextBlock>(b).Any(t =>
                    t.Text.StartsWith("Actions menu", StringComparison.Ordinal)));
            List<string> caps = Descendants<TextBlock>(card)
                .Select(t => t.Text)
                .Where(t => t.Length <= 12)
                .ToList();

            // The gesture itself is already shown in the row above — the
            // reference card must not repeat it.
            Assert.DoesNotContain("Ctrl Ctrl", caps);
            Assert.Contains("Esc", caps);
            Assert.Contains("Ctrl", caps);
            Assert.Contains("Enter", caps);
            Assert.Contains("Alt", caps);
            Assert.Contains("K", caps);
            Assert.Contains("C", caps);
            Assert.Contains("Shift", caps);
            Assert.Contains(
                texts, t => t.StartsWith("Open the containing folder", StringComparison.Ordinal));
            Assert.Contains(
                texts, t => t.StartsWith("Properties of the highlighted item", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void SettingsPage_ShowsTheFolderAliasesRow()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text)
                .ToList();

            Assert.Contains("FOLDER ALIASES", texts);
            Assert.Contains("Folder aliases", texts);
            Assert.Contains(
                Descendants<Border>(host),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesSettingsManage");
        });
    }

    [Fact]
    public void AliasesPage_ListsEveryAlias_AndShowsTheEmptySentence()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowAliasesPage(
                true,
                [
                    new FolderAliasPageEntry("od", @"D:\OneDrive", true),
                    new FolderAliasPageEntry("wk", @"D:\Work", false),
                ],
                "That alias is already used.");

            var page = (Grid)window.FindName("AliasesPage")!;
            Assert.Equal(Visibility.Visible, page.Visibility);
            var count = (TextBlock)window.FindName("AliasesPageCount")!;
            Assert.Equal("2 aliases", count.Text);
            var list = (StackPanel)window.FindName("AliasesListHost")!;
            Assert.Equal(2, list.Children.Count);
            List<string> texts = Descendants<TextBlock>(list).Select(t => t.Text).ToList();
            Assert.Contains("@od", texts);
            Assert.Contains("@wk", texts);
            Assert.Contains("Folder not found", texts);
            var error = (TextBlock)window.FindName("AliasPageError")!;
            Assert.Equal("That alias is already used.", error.Text);

            view.ShowAliasesPage(true, [], null);

            Assert.Equal("0 aliases", count.Text);
            var empty = (TextBlock)window.FindName("AliasesEmpty")!;
            Assert.Equal(Visibility.Visible, empty.Visibility);
        });
    }

    [Fact]
    public void AliasesPage_HasTheTwoBoxesAndTheAddButton()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowAliasesPage(true, [], null);

            var page = (Grid)window.FindName("AliasesPage")!;
            Dictionary<string, TextBox> boxes = Descendants<TextBox>(page)
                .Where(b => !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(b)))
                .ToDictionary(b => AutomationProperties.GetAutomationId(b)!);

            Assert.Contains("ExplorerTypeSearch.GlobalSearchAliasName", boxes.Keys);
            Assert.Contains("ExplorerTypeSearch.GlobalSearchAliasPath", boxes.Keys);
            Assert.Contains(
                Descendants<Border>(page),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesAdd");
            Assert.Contains(
                Descendants<Border>(page),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesBack");
        });
    }

    [Fact]
    public void AliasesPage_ClosedRestoresTheSettingsPage()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);
            view.ShowAliasesPage(true, [new FolderAliasPageEntry("od", @"D:\OneDrive", true)], null);

            view.ShowAliasesPage(false, [], null);

            var page = (Grid)window.FindName("AliasesPage")!;
            Assert.Equal(Visibility.Collapsed, page.Visibility);
            var settings = (Grid)window.FindName("SettingsPage")!;
            Assert.Equal(Visibility.Visible, settings.Visibility);
        });
    }

    [Fact]
    public void AliasScope_DrawsTheQueryGreen_AndThePlainScopeDoesNot()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;

            view.Render([], -1, "@od gst", null, "Ctrl Ctrl", true, null,
                "Type what to find in OneDrive, or press Enter to open the folder.", true);

            var box = (TextBox)window.FindName("QueryBox")!;
            Brush green = AppTheme.Brush("EngineStatusRunning");
            Assert.Equal(green.ToString(), box.Foreground.ToString());

            view.Render([], -1, "gst", null, "Ctrl Ctrl", true, null);

            Assert.Equal(
                AppTheme.Brush("QueryTextForeground").ToString(),
                box.Foreground.ToString());
        });
    }

    [Fact]
    public void ScopeEmptyText_ReplacesTheNoMatchSentence()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;

            view.Render([], -1, "@od", null, "Ctrl Ctrl", true, null,
                "Type what to find in OneDrive, or press Enter to open the folder.", true);

            var card = (Border)window.FindName("EmptyCard")!;
            var text = (TextBlock)window.FindName("EmptyText")!;
            Assert.Equal(Visibility.Visible, card.Visibility);
            Assert.Equal(
                "Type what to find in OneDrive, or press Enter to open the folder.",
                text.Text);

            view.Render([], -1, "zzz", null, "Ctrl Ctrl", true, null);

            Assert.StartsWith("No files or folders match", text.Text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void EmptyEnter_IsRaisedOnlyWhenNoRowIsHighlighted()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            int emptyEnters = 0;
            int activated = 0;
            view.EmptyEnterPressed += (_, _) => emptyEnters++;
            view.RowActivated += (_, _) => activated++;

            // No rows: Enter is the alias jump.
            view.Render([], -1, "@od", null, "Ctrl Ctrl", true, null,
                "Type what to find in OneDrive, or press Enter to open the folder.", true);
            PressEnter(window);

            Assert.Equal(1, emptyEnters);
            Assert.Equal(0, activated);

            // One row: Enter opens the row and never the alias folder.
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 1",
                        [new GlobalSearchRow(@"D:\OneDrive\GST Notes.txt",
                            GlobalSearchSectionKind.Results, false)]),
                ],
                0, "@od gst", null, "Ctrl Ctrl", true, null, null, true);
            PressEnter(window);

            Assert.Equal(1, emptyEnters);
            Assert.Equal(1, activated);
        });
    }

    /// <summary>
    /// Raises a real Enter PreviewKeyDown on the window, exercising the same
    /// handler the owner's keypress reaches. A window that was never shown has
    /// no presentation source of its own, so a hidden HWND supplies one; the
    /// window itself is never shown and never takes the foreground.
    /// </summary>
    private static void PressEnter(GlobalSearchWindow window)
    {
        using var host = new HwndSource(new HwndSourceParameters("swiftlocate-test-input")
        {
            WindowStyle = 0,
            Width = 1,
            Height = 1,
        });
        var args = new System.Windows.Input.KeyEventArgs(
            System.Windows.Input.Keyboard.PrimaryDevice,
            host,
            0,
            System.Windows.Input.Key.Enter)
        {
            RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
        };
        window.RaiseEvent(args);
    }

    [Fact]
    public void FolderAliasesRow_HasAnInfoButton_ThatRevealsTheRulesTable()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            Border info = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRules");
            Assert.Equal("i", Descendants<TextBlock>(info).Single().Text);

            // Closed: the card is not on the page yet.
            Assert.DoesNotContain(
                Descendants<Border>(host),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRulesCard");

            ClickLeft(info);

            host = (StackPanel)window.FindName("SettingsHost")!;
            Border card = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRulesCard");
            List<string> cells = Descendants<TextBlock>(card).Select(t => t.Text).ToList();

            // Header and every rule from the alias-versus-snippet table.
            Assert.Contains("RULE", cells);
            Assert.Contains("FOLDER ALIAS", cells);
            Assert.Contains("SNIPPET TRIGGER", cells);
            Assert.Contains("Starts with @", cells);
            Assert.Contains("Allowed characters", cells);
            Assert.Contains("Length", cells);
            Assert.Contains("Case", cells);
            Assert.Contains("Extra @ inside", cells);
            Assert.Contains("Trailing ~", cells);
            Assert.Contains("Example", cells);
            Assert.Contains("only a–z, 0–9, - and _", cells);
            Assert.Contains("anything except a space", cells);
            Assert.Contains("1–16 characters", cells);
            Assert.Contains("1–32 characters", cells);
            Assert.Contains("ignored — @OD is @od", cells);
            Assert.Contains("significant — @gm@ is not @GM@", cells);
            Assert.Contains("@od~ = that folder only", cells);
            Assert.Contains("allowed — @gm@", cells);
            Assert.Contains("@od, @OD, @od~, @c", cells);
            Assert.Contains("@gm@, sig, inv-2026", cells);
            // The intro sentence sits above the card, on the same page.
            Assert.Contains(
                Descendants<TextBlock>(host).Select(t => t.Text),
                c => c.StartsWith(
                    "A word is a folder alias or a snippet trigger", StringComparison.Ordinal));

            // The toggle closes it again.
            ClickLeft(info);

            host = (StackPanel)window.FindName("SettingsHost")!;
            Assert.DoesNotContain(
                Descendants<Border>(host),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRulesCard");
        });
    }

    [Fact]
    public void FolderAliasesRulesCard_KeepsItsOpenStateAcrossPaints()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);
            var host = (StackPanel)window.FindName("SettingsHost")!;
            Border info = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRules");
            ClickLeft(info);

            // A controller repaint rebuilds the page; the card must survive it.
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            host = (StackPanel)window.FindName("SettingsHost")!;
            Assert.Contains(
                Descendants<Border>(host),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRulesCard");
        });
    }

    [Fact]
    public void FolderAliasesRulesCard_IsGoneWhenSettingsClose()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);
            var host = (StackPanel)window.FindName("SettingsHost")!;
            ClickLeft(Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRules"));

            view.ShowSettings(false, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var page = (Grid)window.FindName("SettingsPage")!;
            Assert.Equal(Visibility.Collapsed, page.Visibility);
        });
    }

    /// <summary>
    /// Regression (owner 2026-11-14): the reset shortcut button's glyph used
    /// to be a 9px arc whose gap was so small and whose arrowhead was so
    /// small that both collapsed into the stroke — it read as a plain circle
    /// with a nick, not as a reset icon. The icon only carries meaning if the
    /// open gap and the arrowhead both survive; at a 9px box they do not, so
    /// this pins the larger box as well.
    /// </summary>
    [Fact]
    public void ShortcutResetButton_DrawsAnOpenArcWithAnArrowhead()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            Border reset = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchShortcutReset");

            Assert.Equal("Reset shortcut to Ctrl Ctrl", reset.ToolTip);

            var glyph = (System.Windows.Shapes.Path)reset.Child;
            // The glyph must be drawn larger than the sibling row glyphs: a
            // 9px arc cannot show both the gap and the arrowhead.
            Assert.True(
                glyph.Width >= 12,
                $"Reset glyph is {glyph.Width}px; at that size the gap and " +
                "arrowhead collapse into the stroke and it stops reading as a reset icon.");

            PathGeometry path = PathGeometry.CreateFromGeometry(glyph.Data);
            // Two figures: the swept arc, then the arrowhead polyline.
            Assert.Equal(2, path.Figures.Count);

            PathFigure arc = path.Figures[0];
            ArcSegment sweep = arc.Segments.OfType<ArcSegment>().Single();
            PathFigure headFigure = path.Figures[1];

            Assert.True(sweep.IsLargeArc, "The reset arc should sweep most of the circle.");

            // Gap width — a near-closed ring is the bug.
            double radius = sweep.Size.Width;
            double chord = Distance(arc.StartPoint, sweep.Point);
            double gapDegrees = 2 * Math.Asin(Math.Min(1, chord / (2 * radius))) * 180 / Math.PI;
            Assert.True(
                gapDegrees >= 40,
                $"Arc gap is {gapDegrees:F0}° — the ring reads as closed, which is the " +
                "blob the owner reported. Widen it so the opening is unmistakable.");
            Assert.True(
                gapDegrees <= 110,
                $"Arc gap is {gapDegrees:F0}° — that is too much of an opening to read " +
                "as a circle.");

            // The arrowhead is a chevron at the open end: two points, running
            // from one wing through the tip out to the other wing.
            var head = headFigure.Segments.OfType<PolyLineSegment>().Single();
            Assert.Equal(2, head.Points.Count);
            Point tip = head.Points[0];
            Assert.True(
                Distance(tip, sweep.Point) < 0.01,
                "The arrowhead's point must land on the arc's open end, or the " +
                "two strokes read as a ring with a dent.");
            Assert.True(
                Distance(headFigure.StartPoint, arc.StartPoint) > 1.0,
                "The arrowhead must be a separate stroke from the arc.");
        });
    }

    /// <summary>
    /// Regression (owner 2026-11-14): Ctrl+C copied the path but the cursor
    /// jumped to the first Favourites row. The window's Up/Down move only
    /// touched its own index; the controller never heard about it, so the
    /// footer repaint it triggers re-rendered row 0. The window must report
    /// every move.
    /// </summary>
    [Fact]
    public void MovingTheHighlight_ReportsTheNewIndexToTheController()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            var reported = new List<int>();
            view.SelectionChanged += reported.Add;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Favourites, "Favourites", "Favourites · 1",
                        [new GlobalSearchRow(@"D:\Work\GST Returns", GlobalSearchSectionKind.Favourites)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.History, "History", "History · 1",
                        [new GlobalSearchRow(@"E:\Compliance\GST Notices", GlobalSearchSectionKind.History)]),
                ],
                0, "gst", null, "Ctrl Ctrl", true, null);

            RaiseKey(window, System.Windows.Input.Key.Down);

            Assert.Equal([1], reported);

            // A right-click selects its row through the same path.
            ClickRight(RowBorders(window)[0]);

            Assert.Equal([1, 0], reported);
        });
    }

    private static void RaiseKey(GlobalSearchWindow window, System.Windows.Input.Key key)
    {
        using var host = new HwndSource(new HwndSourceParameters("swiftlocate-test-input")
        {
            WindowStyle = 0,
            Width = 1,
            Height = 1,
        });
        var args = new System.Windows.Input.KeyEventArgs(
            System.Windows.Input.Keyboard.PrimaryDevice,
            host,
            0,
            key)
        {
            RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent,
        };
        window.RaiseEvent(args);
    }

    private static void ClickRight(UIElement element) =>
        element.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, 0,
            System.Windows.Input.MouseButton.Right)
        {
            RoutedEvent = UIElement.MouseRightButtonDownEvent,
        });

    private static double Distance(Point a, Point b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    /// <summary>Raises a real left-button press on the element.</summary>
    private static void ClickLeft(UIElement element) =>
        element.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, 0,
            System.Windows.Input.MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
        });

    private static List<Border> RowBorders(GlobalSearchWindow window)
    {
        var host = (StackPanel)window.FindName("SectionsHost")!;
        return host.Children.OfType<Border>().Where(b => b.Tag is bool).ToList();
    }

    /// <summary>The row icon's fill when it is the flat coloured glyph.</summary>
    private static Brush? IconFill(Border row) =>
        Descendants<System.Windows.Shapes.Path>(row).FirstOrDefault()?.Fill;

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;
            foreach (T deeper in Descendants<T>(child))
                yield return deeper;
        }
    }
}
