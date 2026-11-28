using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
/// folder colours (Favourites pink, History grey, Recent amber, My lists
/// purple, Folder aliases green) while whole-disk result rows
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
    public void LongResultList_PaintsOneScreenfulNow_AndQueuesTheRestBelowInput()
    {
        // Laying out all 85 rows in one paint froze typing for 410-780 ms
        // (measured 18/11/2026): only the first screenful is built in Render.
        RunOnSta(window =>
        {
            var rows = new List<GlobalSearchRow>();
            for (int i = 0; i < 85; i++)
                rows.Add(new GlobalSearchRow($@"C:\Work\file{i}.txt", GlobalSearchSectionKind.Results, IsFolder: false));
            ((IGlobalSearchView)window).Render(
                [new GlobalSearchSection(GlobalSearchSectionKind.Results, "Search results", "Search results · 85", rows)],
                0, "file", null, "Ctrl", true, null, skeletonRows: 3);
            var host = (StackPanel)window.FindName("SectionsHost")!;
            int RowCount() => host.Children.OfType<Border>().Count(b => b.Tag is bool);

            Assert.InRange(RowCount(), 1, 12);

            // Every queued batch runs before a lower-priority item does.
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Assert.Equal(85, RowCount());
            // The skeleton stays below the real rows, never between them.
            Assert.True(host.Children[^1] is Border { Tag: not bool });
        });
    }

    [Fact]
    public void OpenFrame_BuildsTheWholeListInOnePass_WithNoPlaceholderAndNoSecondLayout()
    {
        // Owner report 2026-11-20: the window opened, showed a loading
        // skeleton for a split second, then repainted the rows - everything
        // jumped. The open now builds the whole list in the paint that runs
        // before Show, so the first visible frame is already the finished
        // list: no bones, no queued batches, no later fill-in.
        RunOnSta(window =>
        {
            var rows = new List<GlobalSearchRow>();
            for (int i = 0; i < 30; i++)
                rows.Add(new GlobalSearchRow($@"C:\Work\file{i}.txt", GlobalSearchSectionKind.Results));
            ((IGlobalSearchView)window).Render(
                [new GlobalSearchSection(GlobalSearchSectionKind.Results, "Search results", "Results", rows)],
                0, string.Empty, null, "Ctrl", true, null, completeFrame: true);

            var host = (StackPanel)window.FindName("SectionsHost")!;
            int RowCount() => host.Children.OfType<Border>().Count(b => b.Tag is bool);

            // Everything is in the tree before the window is shown, and no
            // batch is left to append later.
            Assert.Equal(30, RowCount());
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Assert.Equal(30, RowCount());
            // No loading placeholder anywhere in the opened list.
            Assert.DoesNotContain(
                host.Children.OfType<Border>(),
                b => AutomationProperties.GetAutomationId(b)
                    == "ExplorerTypeSearch.GlobalSearchSkeleton");
        });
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
                        GlobalSearchSectionKind.Recent, "Recent", "Recent · 1",
                        [new GlobalSearchRow(@"D:\Work\Notices", GlobalSearchSectionKind.Recent)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.List, "@myexe", "@MYEXE · 1",
                        [new GlobalSearchRow(@"C:\Tools", GlobalSearchSectionKind.List)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.FolderAlias, "Folder aliases", "Folder aliases · 1",
                        [new GlobalSearchRow(
                            @"D:\OneDrive", GlobalSearchSectionKind.FolderAlias, Name: "@od")]),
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
            Assert.Equal(7, rows.Count);
            // Icons land after the text (the shared trailing reveal), so the
            // shell work is never part of this paint.
            window.FlushIconRevealForTests();

            // Curated lists: one defined colour per kind, no shell image.
            Assert.Same(AppTheme.Brush("FolderFavouriteForeground"), IconFill(rows[0]));
            Assert.Empty(Descendants<Image>(rows[0]));
            Assert.Same(AppTheme.Brush("FolderHistoryForeground"), IconFill(rows[1]));
            Assert.Empty(Descendants<Image>(rows[1]));
            Assert.Same(AppTheme.Brush("FolderRecentForeground"), IconFill(rows[2]));
            Assert.Empty(Descendants<Image>(rows[2]));
            Assert.Same(AppTheme.Brush("FolderListForeground"), IconFill(rows[3]));
            Assert.Empty(Descendants<Image>(rows[3]));
            Assert.Same(AppTheme.Brush("FolderAliasForeground"), IconFill(rows[4]));
            Assert.Empty(Descendants<Image>(rows[4]));

            // The header carries the same colour as its rows; whole-disk
            // results keep the neutral hint colour.
            Assert.Same(
                AppTheme.Brush("FolderFavouriteForeground"),
                HeaderLabel(window, "FAVOURITES").Foreground);
            Assert.Same(
                AppTheme.Brush("FolderHistoryForeground"),
                HeaderLabel(window, "HISTORY").Foreground);
            Assert.Same(
                AppTheme.Brush("FolderRecentForeground"),
                HeaderLabel(window, "RECENT").Foreground);
            Assert.Same(
                AppTheme.Brush("FolderListForeground"),
                HeaderLabel(window, "@MYEXE").Foreground);
            Assert.Same(
                AppTheme.Brush("FolderAliasForeground"),
                HeaderLabel(window, "FOLDER ALIASES").Foreground);
            Assert.Same(
                AppTheme.Brush("HintText"),
                HeaderLabel(window, "SEARCH RESULTS").Foreground);

            // Whole-disk results: real shell icons, folder and file types.
            Image? folderIcon = Descendants<Image>(rows[5]).FirstOrDefault();
            Image? fileIcon = Descendants<Image>(rows[6]).FirstOrDefault();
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
    public void HiddenRow_CarriesTheMark_AndAnOrdinaryRowDoesNot()
    {
        // Owner request 2026-11-23: a row Windows marks Hidden must never look
        // like an ordinary folder once `Show hidden` lets it through. The mark
        // is a closed eye beside the name, and it must land on THAT row only -
        // a row without the flag keeps the exact shape it had before.
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 2",
                        [
                            new GlobalSearchRow(
                                @"C:\Users\me\AppData\Local", GlobalSearchSectionKind.Results,
                                IsHidden: true),
                            new GlobalSearchRow(
                                @"D:\Work\GST Returns", GlobalSearchSectionKind.Results),
                        ]),
                ],
                0,
                "",
                null,
                "Ctrl Ctrl",
                true,
                null,
                skeletonRows: 0,
                completeFrame: true);

            List<Border> rows = RowBorders(window);
            Assert.Equal(2, rows.Count);

            // The mark is the only 12px stroked Path a row draws besides its
            // 24px icon slot; find it by its Automation name, which is what a
            // screen reader announces.
            Border? mark = Descendants<Border>(rows[0])
                .FirstOrDefault(b => AutomationProperties.GetName(b) == "Hidden in Explorer");
            Assert.NotNull(mark);
            Assert.Same(AppTheme.Brush("MutedText"), ((System.Windows.Shapes.Path)mark!.Child).Stroke);
            Assert.DoesNotContain(
                Descendants<Border>(rows[1]),
                b => AutomationProperties.GetName(b) == "Hidden in Explorer");
        });
    }

    [Fact]
    public void FolderAliasRow_ShowsTheAliasName_AndClickingItFillsTheBox()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.FolderAlias, "Folder aliases", "Folder aliases · 1",
                        [new GlobalSearchRow(
                            @"D:\OneDrive", GlobalSearchSectionKind.FolderAlias, Name: "@od")]),
                ],
                0,
                "",
                null,
                "Ctrl Ctrl",
                true,
                null);

            Border row = Assert.Single(RowBorders(window));
            List<string> texts = Descendants<TextBlock>(row)
                .Select(t => t.Text.Replace("\u200B", string.Empty, StringComparison.Ordinal))
                .ToList();
            Assert.Contains("@od", texts);
            Assert.Contains(@"D:\OneDrive", texts);

            ClickLeft(row);

            // A picker row types its alias into the box; it does not open.
            Assert.Equal("@od ", window.QueryTextForTests);
        });
    }

    [Fact]
    public void RecentSection_FileUsesTheRealTypeIcon_FolderKeepsTheAmberGlyph()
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
            // Same trailing reveal as the Explorer popup: fill, then assert.
            window.FlushIconRevealForTests();

            // The folder keeps the curated amber glyph.
            Assert.Same(AppTheme.Brush("FolderRecentForeground"), IconFill(rows[0]));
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
    public void RecentSection_EveryRowCarriesARemoveButton_ThatForgetsOnlyThatPath()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            var removed = new List<string>();
            int activated = 0;
            view.RecentRemoveRequested += removed.Add;
            view.RowActivated += (_, _) => activated++;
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
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 1",
                        [
                            new GlobalSearchRow(
                                @"D:\Work\GST Returns", GlobalSearchSectionKind.Results),
                        ]),
                ],
                0,
                "@recent",
                null,
                "Ctrl Ctrl",
                true,
                null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(3, rows.Count);

            // Both Recent rows carry their own ×; the disk row does not.
            Border firstRemove = Descendants<Border>(rows[0])
                .Single(b => Equals(b.ToolTip, "Remove from recent"));
            Border secondRemove = Descendants<Border>(rows[1])
                .Single(b => Equals(b.ToolTip, "Remove from recent"));
            Assert.DoesNotContain(
                Descendants<Border>(rows[2]),
                b => Equals(b.ToolTip, "Remove from recent"));

            ClickLeft(firstRemove);

            Assert.Equal([@"C:\Work\GST"], removed);
            Assert.Equal(0, activated);

            ClickLeft(secondRemove);

            Assert.Equal([@"C:\Work\GST", @"C:\Work\GST\Notice.pdf"], removed);
            Assert.Equal(0, activated);
        });
    }

    [Fact]
    public void ResultRows_UnseenTypeWaitsForTheReveal_SeenTypePaintsWithTheText()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            // An extension no other test asks for, so its icon is not cached yet.
            const string path = @"C:\Work\gst-notes.gstrevealprobe";
            void RenderOne() => view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 1",
                        [new GlobalSearchRow(path, GlobalSearchSectionKind.Results, IsFolder: false)]),
                ],
                0, "gst", null, "Ctrl Ctrl", true, null);

            RenderOne();
            List<Border> rows = RowBorders(window);
            Assert.Single(rows);
            // The text is painted and no shell lookup ran in the paint: the
            // slot stays blank until the reveal fills it (owner request
            // 2026-11-15).
            Assert.Empty(Descendants<Image>(rows[0]));

            window.FlushIconRevealForTests();

            ImageSource? expected = SystemFileIcons.Lookup(
                "gst-notes.gstrevealprobe", path, isFolder: false);
            Assert.NotNull(expected);
            Assert.Same(expected, Descendants<Image>(rows[0]).FirstOrDefault()?.Source);

            // Now cached: the next paint carries the icon with the text, still
            // without a shell call (SystemFileIcons.TryGetCached).
            RenderOne();
            Assert.Same(expected, Descendants<Image>(RowBorders(window)[0]).FirstOrDefault()?.Source);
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
    public void SettingsGroups_AndManagementPages_UseTheListColours()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);
            var settings = (StackPanel)window.FindName("SettingsHost")!;

            // Layout 2026-11-28: merged sections are neutral; list colours
            // live on the management pages and result rows only.
            foreach (string group in new[] { "GENERAL", "HISTORY & RECENT", "SEARCH KEYWORDS", "SEARCH RESULTS", "FOLDERS & LISTS", "SHORTCUTS & COMMANDS" })
                Assert.Same(AppTheme.Brush("HintText"), GroupLabel(settings, group).Foreground);

            view.ShowAliasesPage(
                true, [new FolderAliasPageEntry("od", @"D:\OneDrive", true)], null);
            var aliases = (Grid)window.FindName("AliasesPage")!;
            Assert.Same(
                AppTheme.Brush("FolderAliasForeground"),
                PageTitle(aliases, "Folder aliases").Foreground);

            view.ShowListsPage(true, [new ListAliasPageEntry("myexe", 2)], null);
            var lists = (Grid)window.FindName("ListsPage")!;
            Assert.Same(
                AppTheme.Brush("FolderListForeground"),
                PageTitle(lists, "My lists").Foreground);

            view.ShowListItemsPage(true, "myexe", [], null);
            Assert.Same(
                AppTheme.Brush("FolderListForeground"),
                ((TextBlock)window.FindName("ListItemsTitle")!).Foreground);

            view.ShowFavouritesPage(
                true,
                [new FavouriteEntry(@"D:\Pinned", ShowInPanel: true, ShowInGlobalSearch: true)],
                null);
            var favourites = (Grid)window.FindName("FavouritesPage")!;
            Assert.Same(
                AppTheme.Brush("FolderFavouriteForeground"),
                PageTitle(favourites, "Favourites").Foreground);

            view.ShowExclusionsPage(true, [new ExcludedPathEntry(@"D:\No", true)], null);
            var exclusions = (Grid)window.FindName("ExclusionsPage")!;
            Assert.Same(
                AppTheme.Brush("CloseGlyph"),
                PageTitle(exclusions, "Excluded folders").Foreground);
        });
    }

    /// <summary>
    /// Layout 2026-11-28: Excluded folders, Folder aliases and My lists share
    /// one "Folders & lists" section; each row carries its own name and live
    /// count so the section scans without singletons.
    /// </summary>
    [Fact]
    public void SettingsSections_ShowTheirItemCount_AndDoNotRepeatTheNameInTheRow()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true,
                exclusionCount: 3, aliasCount: 2, listCount: 4);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            var texts = Descendants<TextBlock>(host).ToList();

            Assert.Contains(texts, t => t.Text == "FOLDERS & LISTS");
            Assert.Contains(texts, t => t.Text == "Excluded folders · 3");
            Assert.Contains(texts, t => t.Text == "Folder aliases · 2");
            Assert.Contains(texts, t => t.Text == "My lists · 4");

            // A later paint updates the numbers instead of keeping stale ones.
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true,
                exclusionCount: 7, aliasCount: 0, listCount: 1);
            host = (StackPanel)window.FindName("SettingsHost")!;
            texts = Descendants<TextBlock>(host).ToList();
            Assert.Contains(texts, t => t.Text == "Excluded folders · 7");
            Assert.Contains(texts, t => t.Text == "Folder aliases · 0");
            Assert.Contains(texts, t => t.Text == "My lists · 1");
            Assert.DoesNotContain(texts, t => t.Text == "Excluded folders · 3");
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

            Assert.Contains("HISTORY & RECENT", texts);
            Assert.Contains("History", texts);
            Assert.Contains(
                "Grey folder rows, newest first, capped at 20. The Open/Save folder panel always shows History.",
                texts);
            Assert.DoesNotContain("SHOW HISTORY IN THE OPEN/SAVE FOLDER PANEL", texts);
            Assert.DoesNotContain(
                "The same history list, shown inside Open and Save windows.", texts);
        });
    }

    [Fact]
    public void SettingsPageClose_ClosesTheWholeWindow_WhileBackReturnsToTheList()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var close = (Border)window.FindName("SettingsCloseHotspot")!;
            Assert.Equal(
                "ExplorerTypeSearch.GlobalSearchSettingsClose",
                AutomationProperties.GetAutomationId(close));
            Assert.Equal("Close", AutomationProperties.GetName(close));
            var glyph = (System.Windows.Shapes.Path)window.FindName("SettingsCloseGlyph")!;
            Assert.Same(AppTheme.Brush("CloseGlyph"), glyph.Stroke);

            var dismissed = 0;
            var back = 0;
            view.DismissRequested += (_, _) => dismissed++;
            view.SettingsClosed += (_, _) => back++;
            ClickLeft(close);

            Assert.Equal(1, dismissed);
            Assert.Equal(0, back);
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

            Assert.Contains("FOLDERS & LISTS", texts);
            Assert.Contains(texts, t => t.StartsWith("Excluded folders ·", StringComparison.Ordinal));
            Assert.Contains("Manage…", texts);
            Assert.Contains(
                texts, t => t.StartsWith("Hidden from every search", StringComparison.Ordinal));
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

            Assert.Contains("SHORTCUTS & COMMANDS", texts);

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

            Assert.Contains("FOLDERS & LISTS", texts);
            Assert.Contains(
                texts, t => t.StartsWith("Folder aliases ·", StringComparison.Ordinal));
            Assert.Contains(
                texts, t => t.StartsWith("Type @alias as the first word", StringComparison.Ordinal));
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
    public void SettingsPage_HasMyListsGroup_WithManageButton()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, true);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text)
                .ToList();

            Assert.Contains("FOLDERS & LISTS", texts);
            Assert.Contains(
                texts, t => t.StartsWith("My lists ·", StringComparison.Ordinal));
            Assert.Contains(
                texts, t => t.StartsWith("Type @name as the first word", StringComparison.Ordinal));
            Assert.Contains(
                Descendants<Border>(host),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchListsSettingsManage");
        });
    }

    [Fact]
    public void ListsPage_ListsEveryList_WithCountAndError()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowListsPage(
                true,
                [
                    new ListAliasPageEntry("myexe", 3),
                    new ListAliasPageEntry("work", 1),
                ],
                null);

            var page = (Grid)window.FindName("ListsPage")!;
            Assert.Equal(Visibility.Visible, page.Visibility);
            var count = (TextBlock)window.FindName("ListsPageCount")!;
            Assert.Equal("2 lists", count.Text);
            var list = (StackPanel)window.FindName("ListsListHost")!;
            Assert.Equal(2, list.Children.Count);
            List<string> texts = Descendants<TextBlock>(list).Select(t => t.Text).ToList();
            Assert.Contains("@myexe", texts);
            Assert.Contains("3 items", texts);
            Assert.Contains("1 item", texts);

            view.ShowListsPage(true, [], "That alias is already used.");

            Assert.Equal("0 lists", count.Text);
            var empty = (TextBlock)window.FindName("ListsEmpty")!;
            Assert.Equal(Visibility.Visible, empty.Visibility);
            var error = (TextBlock)window.FindName("ListsPageError")!;
            Assert.Equal("That alias is already used.", error.Text);

            view.ShowListsPage(false, [], null);

            Assert.Equal(Visibility.Collapsed, page.Visibility);
        });
    }

    [Fact]
    public void ListsPage_HasNameBox_Add_Back_AndItemsPageHasItsChrome()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowListsPage(true, [], null);

            var page = (Grid)window.FindName("ListsPage")!;
            Dictionary<string, TextBox> boxes = Descendants<TextBox>(page)
                .Where(b => !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(b)))
                .ToDictionary(b => AutomationProperties.GetAutomationId(b)!);

            Assert.Contains("ExplorerTypeSearch.GlobalSearchListName", boxes.Keys);
            Assert.Contains(
                Descendants<Border>(page),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchListsAdd");
            Assert.Contains(
                Descendants<Border>(page),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.GlobalSearchListsBack");

            view.ShowListItemsPage(
                true,
                "myexe",
                [
                    new ListAliasItemEntry(@"C:\Tools\ShareX.exe", false, true),
                    new ListAliasItemEntry(@"D:\Work\GST", true, true),
                    new ListAliasItemEntry(@"C:\Tools\Old.exe", false, false),
                ],
                null);

            var items = (Grid)window.FindName("ListItemsPage")!;
            Assert.Equal(Visibility.Visible, items.Visibility);
            var title = (TextBlock)window.FindName("ListItemsTitle")!;
            Assert.Equal("@myexe", title.Text);
            var itemCount = (TextBlock)window.FindName("ListItemsPageCount")!;
            Assert.Equal("3 items", itemCount.Text);
            var host = (StackPanel)window.FindName("ListItemsListHost")!;
            Assert.Equal(3, host.Children.Count);
            List<string> texts = Descendants<TextBlock>(host).Select(t => t.Text).ToList();
            Assert.Contains("ShareX.exe", texts);
            Assert.Contains("File not found", texts);
            Assert.DoesNotContain("Folder not found", texts);
            Dictionary<string, TextBox> itemBoxes = Descendants<TextBox>(items)
                .Where(b => !string.IsNullOrEmpty(AutomationProperties.GetAutomationId(b)))
                .ToDictionary(b => AutomationProperties.GetAutomationId(b)!);
            Assert.Contains("ExplorerTypeSearch.GlobalSearchListItemPath", itemBoxes.Keys);
            List<string> buttons = Descendants<Border>(items)
                .Select(b => AutomationProperties.GetAutomationId(b) ?? string.Empty)
                .ToList();
            Assert.Contains("ExplorerTypeSearch.GlobalSearchListItemsBrowse", buttons);
            Assert.Contains("ExplorerTypeSearch.GlobalSearchListItemsAdd", buttons);
            Assert.Contains("ExplorerTypeSearch.GlobalSearchListItemsSort", buttons);
            Assert.Contains("ExplorerTypeSearch.GlobalSearchListItemsBack", buttons);

            view.ShowListItemsPage(false, "myexe", [], null);

            Assert.Equal(Visibility.Collapsed, items.Visibility);
        });
    }

    [Fact]
    public void ListScope_PaintsGreenQuery_AndFileNotFoundOnDeadFiles()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            var rows = new[]
            {
                new GlobalSearchRow(@"C:\Tools\ShareX.exe", GlobalSearchSectionKind.List, false, true),
                new GlobalSearchRow(@"C:\Tools\Old.exe", GlobalSearchSectionKind.List, false, false),
            };
            var section = new GlobalSearchSection(
                GlobalSearchSectionKind.List, "@myexe", "@myexe · 2", rows);

            view.Render([section], 0, "@myexe", null, "Ctrl Ctrl", true, null, null, true);

            var box = (TextBox)window.FindName("QueryBox")!;
            Assert.Equal(AppTheme.Brush("EngineStatusRunning"), box.Foreground);
            var host = (StackPanel)window.FindName("SectionsHost")!;
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text)
                .ToList();
            Assert.Contains("File not found", texts);
        });
    }

    [Fact]
    public void RunCountBadge_ShowsTheSavedCount_OnEveryLiveRowWithOne_AndNoColumnForZero()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 3",
                        [
                            new GlobalSearchRow(
                                @"C:\Tools\MonitorManager.exe", GlobalSearchSectionKind.Results,
                                IsFolder: false, Opens: 3),
                            new GlobalSearchRow(
                                @"C:\Docs\monitor-manager-exe-preference.md",
                                GlobalSearchSectionKind.Results, IsFolder: false),
                            new GlobalSearchRow(
                                @"C:\Tools\TrafficMonitor.exe", GlobalSearchSectionKind.Results,
                                IsFolder: false, Opens: 250),
                        ]),
                ],
                0, "monitor exe", null, "Ctrl Ctrl", true, null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(3, rows.Count);

            Border three = Descendants<Border>(rows[0]).Single(b =>
                BadgeName(b) == "Opened 3 times from Global Search");
            Assert.Equal("3", Descendants<TextBlock>(three).Single().Text);
            Assert.Equal(22, three.Width);
            Assert.Equal(22, three.Height);
            Assert.Equal(new CornerRadius(11), three.CornerRadius);

            // A row with no saved count keeps today's two columns: icon + text.
            var zeroRow = (Grid)rows[1].Child;
            Assert.Equal(2, zeroRow.ColumnDefinitions.Count);
            Assert.DoesNotContain(
                Descendants<Border>(rows[1]),
                b => BadgeName(b).StartsWith("Opened ", StringComparison.Ordinal));

            Border many = Descendants<Border>(rows[2]).Single(b =>
                BadgeName(b) == "Opened 250 times from Global Search");
            Assert.Equal("99+", Descendants<TextBlock>(many).Single().Text);
        });
    }

    [Fact]
    public void RunCountBadge_ShowsFolderCounts_AndKeepsTheRecentRemoveButtonLast()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            var removed = new List<string>();
            view.RecentRemoveRequested += removed.Add;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Favourites, "Favourites", "Favourites · 1",
                        [new GlobalSearchRow(
                            @"D:\Work\GST", GlobalSearchSectionKind.Favourites, Opens: 2)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Recent, "Recent", "Recent · 1",
                        [new GlobalSearchRow(
                            @"C:\Work\GST\Notice.pdf", GlobalSearchSectionKind.Recent,
                            IsFolder: false, Opens: 3)]),
                ],
                0, "@recent", null, "Ctrl Ctrl", true, null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(2, rows.Count);

            Border folderBadge = Descendants<Border>(rows[0]).Single(b =>
                BadgeName(b) == "Opened 2 times from Global Search");
            Assert.Equal("2", Descendants<TextBlock>(folderBadge).Single().Text);

            Border badge = Descendants<Border>(rows[1]).Single(b =>
                BadgeName(b) == "Opened 3 times from Global Search");
            Border remove = Descendants<Border>(rows[1]).Single(b =>
                Equals(b.ToolTip, "Remove from recent"));
            var grid = (Grid)rows[1].Child;
            Assert.Equal(4, grid.ColumnDefinitions.Count);
            Assert.Equal(2, Grid.GetColumn(badge));
            Assert.Equal(3, Grid.GetColumn(remove));

            ClickLeft(remove);
            Assert.Equal([@"C:\Work\GST\Notice.pdf"], removed);
        });
    }

    [Fact]
    public void RunCountBadge_AOneRunReadsAsOneTime_AndADeadRowNeverShowsOne()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Favourites, "Favourites", "Favourites · 1",
                        [new GlobalSearchRow(
                            @"D:\Gone", GlobalSearchSectionKind.Favourites,
                            Exists: false, Opens: 2)]),
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Results, "Search results", "Search results · 1",
                        [new GlobalSearchRow(
                            @"C:\Tools\once.exe", GlobalSearchSectionKind.Results,
                            IsFolder: false, Opens: 1)]),
                ],
                0, "gst", null, "Ctrl Ctrl", true, null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(2, rows.Count);
            Assert.DoesNotContain(
                Descendants<Border>(rows[0]),
                b => BadgeName(b).StartsWith("Opened ", StringComparison.Ordinal));
            Assert.Contains(
                "Folder not found",
                Descendants<TextBlock>(rows[0]).Select(t => t.Text));

            Border one = Descendants<Border>(rows[1]).Single(b =>
                BadgeName(b) == "Opened 1 time from Global Search");
            Assert.Equal("1", Descendants<TextBlock>(one).Single().Text);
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
    public void Keyboard_TabReachesTheQueryBox_AndNeverTrapsInTheList()
    {
        // The window takes focus (unlike the NOACTIVATE Explorer popup), so
        // Tab must reach the query box and wrap inside the window (Cycle),
        // never escaping to the app behind and never getting stuck in the
        // scroll region: contrast the folder-panel query box, which is
        // deliberately NOT a tab stop because the panel owns keyboard by
        // click, not by focus.
        RunOnSta(window =>
        {
            var box = (TextBox)window.FindName("QueryBox")!;
            var scroller = (ScrollViewer)window.FindName("Scroller")!;

            Assert.True(box.Focusable);
            Assert.True(box.IsTabStop);
            Assert.False(scroller.Focusable);
            Assert.Equal(
                KeyboardNavigationMode.Cycle,
                KeyboardNavigation.GetTabNavigation(window));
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

    // ---- phased loading (docs/Global-Search-Phased-Loading-Logic.md) ----

    [Fact]
    public void Skeleton_PaintsGreyPlaceholders_ThatAreNeverRowsOrTheEmptyCard()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                Array.Empty<GlobalSearchSection>(),
                0,
                "vsr",
                GlobalSearchController.SearchingSentence,
                "Ctrl Ctrl",
                true,
                null,
                null,
                false,
                skeletonRows: 3);

            var host = (StackPanel)window.FindName("SectionsHost")!;
            List<Border> skeletons = host.Children.OfType<Border>()
                .Where(b => AutomationProperties.GetAutomationId(b)
                    == "ExplorerTypeSearch.GlobalSearchSkeleton")
                .ToList();

            Assert.Equal(3, skeletons.Count);
            Assert.All(skeletons, s => Assert.False(s.IsHitTestVisible));
            // Never a result: the selection helpers only read bool-tagged
            // Borders, so a skeleton can never be highlighted, opened or
            // counted.
            Assert.Empty(RowBorders(window));
            // The card would claim a verdict before the engine answered.
            Assert.Equal(
                Visibility.Collapsed,
                ((Border)window.FindName("EmptyCard")!).Visibility);
            Assert.Empty(Descendants<TextBlock>(skeletons[0]));
            Assert.Empty(Descendants<Image>(skeletons[0]));
        });
    }

    [Fact]
    public void PathStageDivider_RendersItsOwnHeader_AndThePathRowsAfterTheNameRows()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
            [
                new GlobalSearchSection(
                    GlobalSearchSectionKind.Results, "Search results", "Search results · 1",
                    [new GlobalSearchRow(@"C:\Tools\publish", GlobalSearchSectionKind.Results)]),
                new GlobalSearchSection(
                    GlobalSearchSectionKind.Results,
                    GlobalSearchFilter.PathStageTitle,
                    GlobalSearchFilter.PathStageTitle + " · 1",
                    [new GlobalSearchRow(
                        @"C:\Tools\publish\old", GlobalSearchSectionKind.Results)]),
            ],
                0,
                "publish",
                null,
                "Ctrl Ctrl",
                true,
                null);

            List<Border> rows = RowBorders(window);
            Assert.Equal(2, rows.Count);
            Assert.Equal(@"C:\Tools\publish", rows[0].ToolTip);
            Assert.Equal(@"C:\Tools\publish\old", rows[1].ToolTip);
            Assert.NotNull(HeaderLabel(window, "ALSO MATCHING FOLDER PATHS"));
            // The skeleton is gone: the divider replaced it with real rows.
            var host = (StackPanel)window.FindName("SectionsHost")!;
            Assert.DoesNotContain(
                host.Children.OfType<Border>(),
                b => AutomationProperties.GetAutomationId(b)
                    == "ExplorerTypeSearch.GlobalSearchSkeleton");
        });
    }

    // ---- command words (docs/Search-Commands-Logic.md) ----

    private static string TextOf(TextBlock block) =>
        block.Inlines.Count == 0
            ? block.Text.Replace("\u200B", string.Empty, StringComparison.Ordinal)
            : string.Concat(block.Inlines
                .OfType<System.Windows.Documents.Run>()
                .Select(run => run.Text)).Replace("\u200B", string.Empty, StringComparison.Ordinal);

    [Fact]
    public void CommandRow_ShowsItsTitleAndOneLine_AndOpensFromEnterAndClick()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            var words = new List<string>();
            view.CommandRequested += words.Add;
            var activated = new List<string>();
            view.RowActivated += (path, _) => activated.Add(path);
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Commands, "Commands", "Commands",
                        [new GlobalSearchRow(
                            "snippets", GlobalSearchSectionKind.Commands,
                            Name: "Snippets",
                            Detail: "Add, edit, pause or delete saved snippets")]),
                ],
                0,
                "snippets",
                null,
                "Ctrl Ctrl",
                true,
                null);

            Border row = Assert.Single(RowBorders(window));
            Assert.Equal("Add, edit, pause or delete saved snippets", row.ToolTip);
            List<TextBlock> texts = Descendants<TextBlock>(row).ToList();
            Assert.Contains(texts, t => TextOf(t) == "Snippets");
            // Rendered, not merely held in Text: attaching the row's brush
            // clears the inlines, so a line that only sets Text paints blank
            // (the owner saw exactly that on 20/11).
            TextBlock detail = texts.Single(
                t => TextOf(t) == "Add, edit, pause or delete saved snippets");
            Assert.Equal(
                "Add, edit, pause or delete saved snippets",
                string.Concat(detail.Inlines
                    .OfType<System.Windows.Documents.Run>()
                    .Select(run => run.Text)));
            // A screen reader must hear the sentence, not the typed word.
            Assert.Equal(
                "Add, edit, pause or delete saved snippets",
                AutomationProperties.GetName(detail));
            Assert.NotNull(HeaderLabel(window, "COMMANDS"));

            // Rule 4: the gear button's outline, never a folder or file glyph.
            System.Windows.Shapes.Path gear = Descendants<System.Windows.Shapes.Path>(row)
                .First(p => p.Fill is null && p.Stroke is not null);
            Assert.False(gear.Data!.Bounds.IsEmpty);

            // Enter and a click both ask for the page; neither opens a path.
            window.ActivateSelectedForTests();
            ClickLeft(row);
            Assert.Equal(["snippets", "snippets"], words);
            Assert.Empty(activated);

            // A command is not a path: its right-click opens no action menu.
            var menus = 0;
            view.RowMenuRequested += (_, _) => menus++;
            ClickRight(row);
            Assert.Equal(0, menus);
        });
    }

    [Fact]
    public void CommandRow_CountsAsOneRow_SoTheNoMatchCardStaysAway()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.Render(
                [
                    new GlobalSearchSection(
                        GlobalSearchSectionKind.Commands, "Commands", "Commands",
                        [new GlobalSearchRow(
                            "excluded", GlobalSearchSectionKind.Commands,
                            Name: "Excluded folders",
                            Detail: "Add or remove folders hidden from search")]),
                ],
                0,
                "excluded",
                null,
                "Ctrl Ctrl",
                true,
                null);

            Assert.Equal(
                Visibility.Collapsed,
                ((Border)window.FindName("EmptyCard")!).Visibility);
            var count = (TextBlock)window.FindName("CountText")!;
            Assert.Equal(Visibility.Visible, count.Visibility);
            Assert.Equal("1 match", count.Text);
        });
    }

    [Fact]
    public void SettingsPage_ListsTheCommandWords()
    {
        RunOnSta(window =>
        {
            var view = (IGlobalSearchView)window;
            view.ShowSettings(
                true, true, "Ctrl Ctrl", true, "folder:", "file:", null, 20, false);

            var host = (StackPanel)window.FindName("SettingsHost")!;
            GroupLabel(host, "SHORTCUTS & COMMANDS");
            List<string> texts = Descendants<TextBlock>(host)
                .Select(t => t.Text.Replace("\u200B", string.Empty, StringComparison.Ordinal))
                .ToList();
            foreach (SearchCommand command in SearchCommands.All)
                Assert.Contains(command.Word, texts);
            Assert.Contains("opens Snippets", texts);
        });
    }

    private static List<Border> RowBorders(GlobalSearchWindow window)
    {
        var host = (StackPanel)window.FindName("SectionsHost")!;
        return host.Children.OfType<Border>().Where(b => b.Tag is bool).ToList();
    }

    /// <summary>The section header label carrying this uppercased text.</summary>
    private static TextBlock HeaderLabel(GlobalSearchWindow window, string text)
    {
        var host = (StackPanel)window.FindName("SectionsHost")!;
        return Descendants<TextBlock>(host)
            .First(t => t.Text.StartsWith(text, StringComparison.Ordinal));
    }

    /// <summary>
    /// The hint strip is the same kit as the popup's: vector chevrons and
    /// filled Enter/Esc outlines, never 9px TextBlock glyphs (which blur and
    /// sit off-centre — the owner marked this strip on 18/11).
    /// </summary>
    [Fact]
    public void HintCaps_AreVectorOutlines_NotTextGlyphs()
    {
        RunOnSta(window =>
        {
            var enterBox = (Border)window.FindName("HintKeyEnter")!;
            var escBox = (Border)window.FindName("HintKeyEsc")!;
            var enterIcon = (System.Windows.Shapes.Path)window.FindName("HintKeyEnterIcon")!;
            var escIcon = (System.Windows.Shapes.Path)window.FindName("HintKeyEscIcon")!;
            var upIcon = (System.Windows.Shapes.Path)window.FindName("HintKeyUpIcon")!;
            var downIcon = (System.Windows.Shapes.Path)window.FindName("HintKeyDownIcon")!;

            Assert.IsType<System.Windows.Shapes.Path>(enterBox.Child);
            Assert.IsType<System.Windows.Shapes.Path>(escBox.Child);

            Assert.NotNull(enterIcon.Data);
            Assert.False(enterIcon.Data!.Bounds.IsEmpty);
            Assert.True(enterIcon.Data.Bounds.Width > enterIcon.Data.Bounds.Height,
                "Enter is a word: its outline must be wider than it is tall");

            Assert.NotNull(escIcon.Data);
            Assert.False(escIcon.Data!.Bounds.IsEmpty);
            Assert.NotNull(upIcon.Data);
            Assert.NotNull(downIcon.Data);

            // Labels use the shared 11px hint style, not a local 10px size.
            var app = Application.Current!;
            var hintStyle = Assert.IsType<Style>(app.TryFindResource("HintLabelStyle"));
            double statusSize = Assert.IsType<double>(app.TryFindResource("StatusFontSize"));
            Assert.Contains(hintStyle.Setters.OfType<Setter>(),
                setter => setter.Property == TextBlock.FontSizeProperty
                          && setter.Value is double size
                          && size == statusSize);
        });
    }

    /// <summary>The settings group heading with this uppercased text.</summary>
    private static TextBlock GroupLabel(StackPanel host, string text) =>
        Descendants<TextBlock>(host).First(t => t.Text == text);

    /// <summary>A page's title label (the header comes first in the visual tree).</summary>
    private static TextBlock PageTitle(Grid page, string text) =>
        Descendants<TextBlock>(page).First(t => t.Text == text);

    /// <summary>The row badge's accessible name (empty when it has none).</summary>
    private static string BadgeName(Border border) =>
        AutomationProperties.GetName(border) ?? string.Empty;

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

    [Theory]
    [InlineData("SettingsPage")]
    [InlineData("FavouritesPage")]
    [InlineData("ExclusionsPage")]
    [InlineData("AliasesPage")]
    [InlineData("ListsPage")]
    [InlineData("ListItemsPage")]
    [InlineData("RecorderOverlay")]
    public void EveryPage_KeepsThePanelCornersRound(string pageName)
    {
        // WPF never clips children to the panel's CornerRadius: a page with its
        // own square fill covered the rounded corners (owner report 2026-11-18).
        RunOnSta(window =>
        {
            var page = (Grid)window.FindName(pageName)!;
            Assert.Null(page.Background);
            var sheet = Assert.IsType<Border>(page.Children[0]);
            Assert.Same(window.FindResource("AppPanelSheet"), sheet.Style);
        });
    }
}
