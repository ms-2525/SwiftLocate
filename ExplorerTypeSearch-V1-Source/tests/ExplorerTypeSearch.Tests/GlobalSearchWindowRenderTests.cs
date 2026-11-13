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
/// (docs/Global-Search-Files-Logic.md): a file row draws a different glyph
/// from a folder row, and the two keyword boxes carry the saved words plus
/// stable AutomationIds. Same STA pattern as the other window render tests.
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
    public void FileRow_UsesADifferentGlyphThanAFolderRow()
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
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 1",
                        [new GlobalSearchRow(
                            @"D:\Work\GST\gst-notes.txt", GlobalSearchSectionKind.Results, false)]),
                ],
                0,
                "gst",
                null,
                "Ctrl Ctrl",
                true,
                null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(2, rows.Count);
            Geometry? folder = IconOf(rows[0]);
            Geometry? file = IconOf(rows[1]);
            Assert.NotNull(folder);
            Assert.NotNull(file);
            Assert.NotSame(folder, file);
        });
    }

    [Fact]
    public void SettingsPage_ShowsBothKeywordBoxesAndTheError()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, true,
                "dir:", "fi:", SearchKindWords.ShapeError);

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
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);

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
                true, true, "Ctrl Ctrl", true, true, "dir:", "fi:", null);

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
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);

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
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);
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
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);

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
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);
            var host = (StackPanel)window.FindName("SettingsHost")!;
            Border info = Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRules");
            ClickLeft(info);

            // A controller repaint rebuilds the page; the card must survive it.
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);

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
            view.ShowSettings(true, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);
            var host = (StackPanel)window.FindName("SettingsHost")!;
            ClickLeft(Descendants<Border>(host).Single(b =>
                AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchAliasesRules"));

            view.ShowSettings(false, true, "Ctrl Ctrl", true, true, "folder:", "file:", null);

            var page = (Grid)window.FindName("SettingsPage")!;
            Assert.Equal(Visibility.Collapsed, page.Visibility);
        });
    }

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

    private static Geometry? IconOf(DependencyObject row) =>
        Descendants<System.Windows.Shapes.Path>(row).FirstOrDefault()?.Data;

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
