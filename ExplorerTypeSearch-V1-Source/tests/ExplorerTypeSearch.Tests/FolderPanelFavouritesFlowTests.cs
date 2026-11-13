using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Favourites page through the controller seam: the manage button opens the
/// page and takes the keyboard; Enter/Add appends existing folders and keeps
/// the page open with a plain message on bad paths or duplicates; Esc clears
/// the add line then closes; ▲/▼ reorder; × removes; PANEL/SEARCH flags are
/// per entry and persist immediately. Fakes only.
/// </summary>
public sealed class FolderPanelFavouritesFlowTests
{
    private static readonly IntPtr Foreground = new(0xF07D);
    private static readonly IntPtr Dialog = new(0xD1A0);

    private sealed class Scope
    {
        public FakeFolderPanelView View { get; } = new();
        public FakeFolderPanelProbe Probe { get; } = new();
        public FakeFileDialogNavigator Navigator { get; } = new();
        public FolderPanelHistory History { get; } = new();
        public FolderPanelFavourites Favourites { get; } = new();
        public int Persists { get; private set; }
        public int FavouritesChanged { get; private set; }
        public string? ClipboardText { get; set; }

        public Scope()
        {
            Probe.OnProbe = _ => new FolderPanelPlacement(Dialog, 0, 0, 1920, 1080, 1.0);
        }

        public FolderPanelController Build()
        {
            var controller = new FolderPanelController(
                () => View, Probe, () => 1.0,
                readExplorerFolders: () => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>()),
                navigator: Navigator,
                history: History,
                favourites: Favourites,
                readClipboardText: () => ClipboardText,
                folderExists: path => path.Equals(@"C:\Fav\One", StringComparison.OrdinalIgnoreCase)
                    || path.Equals(@"C:\Fav\Two", StringComparison.OrdinalIgnoreCase),
                persist: () => Persists++);
            controller.FavouritesChanged += (_, _) => FavouritesChanged++;
            return controller;
        }

        public void Show(FolderPanelController controller)
        {
            controller.SetEnabled(true);
            controller.Observe(Foreground);
        }
    }

    [Fact]
    public void ManageButton_OpensPage_AndTakesKeyboard()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);

        scope.View.RaiseFavouritesManageRequested();

        Assert.True(controller.EditorOpen);
        Assert.True(controller.OwnsKeyboard);
        var page = scope.View.FavouritesPages[^1];
        Assert.True(page.Open);
        Assert.Empty(page.Entries);
        var editor = Assert.Single(scope.View.Editors, e => e.Open);
        Assert.Equal(string.Empty, editor.Text);
        Assert.Null(editor.Error);
    }

    [Fact]
    public void ManageButton_Disabled_DoesNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        controller.SetEnabled(false);

        scope.View.RaiseFavouritesManageRequested();

        Assert.False(controller.EditorOpen);
        Assert.DoesNotContain(scope.View.FavouritesPages, p => p.Open);
    }

    [Fact]
    public void Submit_GoodPath_Adds_Persists_AndStaysOnPage()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        foreach (char c in @"C:\Fav\One")
            controller.AppendChar(c);

        controller.ConfirmSelection();

        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.True(scope.Persists >= 1);
        Assert.True(controller.EditorOpen);
        Assert.Equal(string.Empty, scope.View.Editors[^1].Text);
        var entry = Assert.Single(scope.View.FavouritesPages[^1].Entries);
        Assert.True(entry.ShowInPanel);
        Assert.True(entry.ShowInGlobalSearch);
    }

    [Fact]
    public void Submit_BadPath_ShowsMessage_AndStaysOpen()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        foreach (char c in @"C:\Nope\Missing")
            controller.AppendChar(c);

        controller.ConfirmSelection();

        Assert.Empty(scope.Favourites.Entries);
        Assert.Equal(0, scope.Persists);
        Assert.True(controller.EditorOpen);
        var editor = scope.View.Editors[^1];
        Assert.True(editor.Open);
        Assert.Equal("That folder was not found.", editor.Error);
    }

    [Fact]
    public void Submit_EmptyPath_ShowsPathHint_AndStaysOpen()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();

        controller.ConfirmSelection();

        Assert.True(controller.EditorOpen);
        Assert.False(string.IsNullOrEmpty(scope.View.Editors[^1].Error));
    }

    [Fact]
    public void Submit_Duplicate_ShowsMessage_AndStaysOpen()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        foreach (char c in @"C:\Fav\One")
            controller.AppendChar(c);
        controller.ConfirmSelection();

        foreach (char c in @"c:\fav\one")
            controller.AppendChar(c);
        controller.ConfirmSelection();

        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.True(controller.EditorOpen);
        Assert.Equal("That folder is already in favourites.", scope.View.Editors[^1].Error);
    }

    [Fact]
    public void Esc_ClearsTextFirst_ThenClosesPage()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        controller.AppendChar('C');

        controller.CancelFavouriteEditor();

        Assert.True(controller.EditorOpen);
        Assert.Equal(string.Empty, scope.View.Editors[^1].Text);

        controller.CancelFavouriteEditor();

        Assert.False(controller.EditorOpen);
        Assert.Empty(scope.Favourites.Entries);
        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void Typing_RepaintsPromptOnly_WithoutRebuildingSections()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        int rendersAfterOpen = scope.View.Renders.Count;
        int editorsAfterOpen = scope.View.Editors.Count;

        controller.AppendChar('C');

        Assert.Equal(editorsAfterOpen + 1, scope.View.Editors.Count);
        Assert.Equal(@"C", scope.View.Editors[^1].Text);
        Assert.Equal(rendersAfterOpen, scope.View.Renders.Count);

        controller.MoveCaret(TextCaretMove.Left, extend: false);

        Assert.Equal(@"C", scope.View.Editors[^1].Text);
        Assert.Equal(rendersAfterOpen, scope.View.Renders.Count);
    }

    [Fact]
    public void Backspace_DeletesLastChar_Delete_Clears_ClosedPageInert()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        foreach (char c in @"C:\Fa")
            controller.AppendChar(c);

        controller.BackspaceFavouriteEditor();
        Assert.Equal(@"C:\F", scope.View.Editors[^1].Text);

        controller.ClearFavouriteEditor();
        Assert.Equal(string.Empty, scope.View.Editors[^1].Text);

        int renders = scope.View.Renders.Count;
        controller.BackspaceFavouriteEditor();
        controller.ClearFavouriteEditor();
        Assert.Equal(renders, scope.View.Renders.Count);

        controller.CancelFavouriteEditor();
        controller.BackspaceFavouriteEditor();
        controller.ClearFavouriteEditor();
        Assert.False(controller.EditorOpen);
        Assert.Empty(scope.Favourites.Entries);
    }

    [Fact]
    public void Paste_AppendsClipboardText()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        scope.ClipboardText = @"C:\Fav\Two";

        controller.PasteClipboardIntoEditor();

        Assert.Equal(@"C:\Fav\Two", scope.View.Editors[^1].Text);
        controller.ConfirmSelection();
        Assert.Equal(new[] { @"C:\Fav\Two" }, scope.Favourites.Entries);
    }

    [Fact]
    public void Paste_QuotedPath_AddsTheFolderWithoutQuotes()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        scope.ClipboardText = "\"C:\\Fav\\One\"";

        controller.PasteClipboardIntoEditor();

        Assert.Equal("\"C:\\Fav\\One\"", scope.View.Editors[^1].Text);
        controller.ConfirmSelection();
        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.True(controller.EditorOpen);
    }

    [Fact]
    public void Paste_EmptyOrUnreadableClipboard_ChangesNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();

        scope.ClipboardText = null;
        controller.PasteClipboardIntoEditor();
        scope.ClipboardText = string.Empty;
        controller.PasteClipboardIntoEditor();

        Assert.Equal(string.Empty, scope.View.Editors[^1].Text);
    }

    [Fact]
    public void MoveUpDown_Reorder_AndPersist()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        scope.Favourites.TryAdd(@"C:\Fav\Two", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        int persists = scope.Persists;

        scope.View.RaiseFavouriteMoveDownRequested(@"C:\Fav\One");

        Assert.Equal(new[] { @"C:\Fav\Two", @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.True(scope.Persists > persists);
        Assert.Equal(new[] { @"C:\Fav\Two", @"C:\Fav\One" },
            scope.View.FavouritesPages[^1].Entries.Select(e => e.Path));

        scope.View.RaiseFavouriteMoveUpRequested(@"C:\Fav\One");
        Assert.Equal(new[] { @"C:\Fav\One", @"C:\Fav\Two" }, scope.Favourites.Entries);
    }

    [Fact]
    public void MoveAtEnds_IsNoOp()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        int pages = scope.View.FavouritesPages.Count;

        scope.View.RaiseFavouriteMoveUpRequested(@"C:\Fav\One");
        scope.View.RaiseFavouriteMoveDownRequested(@"C:\Fav\One");
        scope.View.RaiseFavouriteMoveUpRequested(@"C:\Missing");

        Assert.Equal(pages, scope.View.FavouritesPages.Count);
    }

    [Fact]
    public void Remove_Deletes_AndPersists()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();

        scope.View.RaiseFavouriteRemoveRequested(@"C:\Fav\One");

        Assert.Empty(scope.Favourites.Entries);
        Assert.True(scope.Persists >= 1);
        Assert.Empty(scope.View.FavouritesPages[^1].Entries);
    }

    [Fact]
    public void TogglePanel_HidesOnlyFromThePanel_AndPersists()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        scope.Favourites.TryAdd(@"C:\Fav\Two", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();

        scope.View.RaiseFavouritePanelVisibilityRequested(@"C:\Fav\One");

        Assert.Equal(new[] { @"C:\Fav\Two" }, scope.Favourites.PanelEntries);
        Assert.Equal(new[] { @"C:\Fav\One", @"C:\Fav\Two" }, scope.Favourites.GlobalSearchEntries);
        Assert.True(scope.Persists >= 1);
        Assert.Equal(1, scope.FavouritesChanged);
        var entry = Assert.Single(
            scope.View.FavouritesPages[^1].Entries, e => e.Path == @"C:\Fav\One");
        Assert.False(entry.ShowInPanel);
        Assert.True(entry.ShowInGlobalSearch);

        controller.CloseFavouritesPage();
        Assert.DoesNotContain(
            scope.View.Renders[^1].Sections
                .Where(s => s.Kind == FolderPanelSectionKind.Favourites)
                .SelectMany(s => s.Rows),
            r => r.Path == @"C:\Fav\One");
    }

    [Fact]
    public void ToggleGlobalSearch_HidesOnlyFromGlobalSearch_AndPersists()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();

        scope.View.RaiseFavouriteGlobalVisibilityRequested(@"C:\Fav\One");

        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.PanelEntries);
        Assert.Empty(scope.Favourites.GlobalSearchEntries);
        Assert.Equal(1, scope.FavouritesChanged);
        var entry = Assert.Single(scope.View.FavouritesPages[^1].Entries);
        Assert.True(entry.ShowInPanel);
        Assert.False(entry.ShowInGlobalSearch);
    }

    [Fact]
    public void Favourites_Filter_WithNOfM_AndHeaderOnlyWhenEmpty()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);

        var empty = scope.View.Renders[^1];
        var fav = Assert.Single(empty.Sections, s => s.Kind == FolderPanelSectionKind.Favourites);
        Assert.Equal("Favourites · 0", fav.HeaderText);
        Assert.Empty(fav.Rows);
        Assert.True(fav.ShowWhenEmpty);

        scope.View.RaiseFavouritesManageRequested();
        foreach (char c in @"C:\Fav\One")
            controller.AppendChar(c);
        controller.ConfirmSelection();
        controller.CloseFavouritesPage();
        controller.AppendChar('f');

        var filtered = scope.View.Renders[^1];
        var favFiltered = Assert.Single(
            filtered.Sections, s => s.Kind == FolderPanelSectionKind.Favourites);
        Assert.Equal("Favourites · 1 of 1", favFiltered.HeaderText);
    }

    [Fact]
    public void RowClick_Jump_ClosesPage()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouritesManageRequested();
        Assert.True(controller.EditorOpen);

        scope.View.RaiseFolderRowActivated(@"C:\Fav\One");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (controller.EditorOpen && DateTime.UtcNow < deadline)
            Thread.Sleep(10);

        Assert.False(controller.EditorOpen);
    }

    [Fact]
    public void Favourites_Off_AreUnreachable()
    {
        var scope = new Scope();
        var controller = scope.Build();

        scope.View.RaiseFavouritesManageRequested();
        scope.View.RaiseFavouriteRemoveRequested(@"C:\Fav\One");
        controller.OpenFavouritesPage();
        controller.SubmitFavouriteEditor();

        Assert.False(controller.EditorOpen);
        Assert.Empty(scope.Favourites.Entries);
        Assert.Equal(0, scope.Persists);
    }
}
