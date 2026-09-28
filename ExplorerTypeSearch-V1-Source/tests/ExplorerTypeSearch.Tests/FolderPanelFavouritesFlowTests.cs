using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Favourites flow through the controller seam: ★ opens the prompt (and
/// takes the keyboard); Enter adds existing folders, keeps the prompt open
/// with a plain message on bad paths, ignores duplicates with a message;
/// Esc cancels; ▲/▼ reorder; × removes; everything persists immediately
/// fail-soft. Fakes only (existence + clipboard injected).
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
        public string? ClipboardText { get; set; }

        public Scope()
        {
            Probe.OnProbe = _ => new FolderPanelPlacement(Dialog, 0, 0, 1920, 1080, 1.0);
        }

        public FolderPanelController Build() =>
            new(() => View, Probe, () => 1.0,
                readExplorerFolders: () => Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>()),
                navigator: Navigator,
                history: History,
                favourites: Favourites,
                readClipboardText: () => ClipboardText,
                folderExists: path => path.Equals(@"C:\Fav\One", StringComparison.OrdinalIgnoreCase)
                    || path.Equals(@"C:\Fav\Two", StringComparison.OrdinalIgnoreCase),
                persist: () => Persists++);

        public void Show(FolderPanelController controller)
        {
            controller.SetEnabled(true);
            controller.Observe(Foreground);
        }
    }

    [Fact]
    public void Star_OpensEditor_AndTakesKeyboard()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);

        scope.View.RaiseFavouriteAddRequested();

        Assert.True(controller.EditorOpen);
        Assert.True(controller.OwnsKeyboard);
        var editor = Assert.Single(scope.View.Editors, e => e.Open);
        Assert.Equal(string.Empty, editor.Text);
        Assert.Null(editor.Error);
    }

    [Fact]
    public void Star_Disabled_DoesNothing()
    {
        // Shown (event wired), then switched off: a stale star click must
        // not open the prompt.
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        controller.SetEnabled(false);

        scope.View.RaiseFavouriteAddRequested();

        Assert.False(controller.EditorOpen);
        Assert.DoesNotContain(scope.View.Editors, e => e.Open);
    }

    [Fact]
    public void Submit_GoodPath_Adds_Persists_Closes_WithMessage()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
        foreach (char c in @"C:\Fav\One")
            controller.AppendChar(c);

        controller.ConfirmSelection();

        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.True(scope.Persists >= 1);
        Assert.False(controller.EditorOpen);
        Assert.Equal("Added to favourites", scope.View.Renders[^1].FooterMessage);
    }

    [Fact]
    public void Submit_BadPath_ShowsMessage_AndStaysOpen()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
        foreach (char c in @"C:\Nope\Missing")
            controller.AppendChar(c);

        controller.ConfirmSelection();

        Assert.Empty(scope.Favourites.Entries);
        Assert.Equal(0, scope.Persists);
        Assert.True(controller.EditorOpen);
        var editor = scope.View.Editors[^1];
        Assert.True(editor.Open);
        Assert.False(string.IsNullOrEmpty(editor.Error));
        // The footer keeps the count line (the prompt carries the error).
        Assert.Null(scope.View.Renders[^1].FooterMessage);
    }

    [Fact]
    public void Submit_EmptyPath_ShowsMessage_AndStaysOpen()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();

        controller.ConfirmSelection();

        Assert.True(controller.EditorOpen);
        Assert.False(string.IsNullOrEmpty(scope.View.Editors[^1].Error));
    }

    [Fact]
    public void Submit_Duplicate_Ignored_WithMessage_Closes()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
        foreach (char c in @"C:\Fav\One")
            controller.AppendChar(c);
        controller.ConfirmSelection();
        Assert.Equal("Added to favourites", scope.View.Renders[^1].FooterMessage);

        scope.View.RaiseFavouriteAddRequested();
        foreach (char c in @"c:\fav\one")
            controller.AppendChar(c);
        controller.ConfirmSelection();

        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.False(controller.EditorOpen);
        Assert.Equal("Already in favourites", scope.View.Renders[^1].FooterMessage);
    }

    [Fact]
    public void Esc_CancelsEditor_WithoutAdding()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
        controller.AppendChar('C');

        controller.CancelFavouriteEditor();

        Assert.False(controller.EditorOpen);
        Assert.Empty(scope.Favourites.Entries);
        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void EditorTyping_RepaintsPromptOnly_WithoutRebuildingSections()
    {
        // Regression: every letter in the ★ prompt rebuilt the whole
        // sections list (rows + Geometry.Parse per icon + layout), which
        // made typing feel slow with results lagging behind.
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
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
    public void Backspace_DeletesLastChar_Delete_Clears_ClosedPromptInert()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
        foreach (char c in @"C:\Fa")
            controller.AppendChar(c);

        controller.BackspaceFavouriteEditor();
        Assert.Equal(@"C:\F", scope.View.Editors[^1].Text);

        controller.ClearFavouriteEditor();
        Assert.Equal(string.Empty, scope.View.Editors[^1].Text);

        // Empty prompt + no error: neither key repaints.
        int renders = scope.View.Renders.Count;
        controller.BackspaceFavouriteEditor();
        controller.ClearFavouriteEditor();
        Assert.Equal(renders, scope.View.Renders.Count);

        // Closed prompt: both are inert and add nothing.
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
        scope.View.RaiseFavouriteAddRequested();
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
        scope.View.RaiseFavouriteAddRequested();
        scope.ClipboardText = "\"C:\\Fav\\One\"";

        controller.PasteClipboardIntoEditor();

        // The box shows what was pasted. Enter accepts the quotes.
        Assert.Equal("\"C:\\Fav\\One\"", scope.View.Editors[^1].Text);
        controller.ConfirmSelection();
        Assert.Equal(new[] { @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.False(controller.EditorOpen);
        Assert.Equal("Added to favourites", scope.View.Renders[^1].FooterMessage);
    }

    [Fact]
    public void Paste_EmptyOrUnreadableClipboard_ChangesNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();

        scope.ClipboardText = null;
        controller.PasteClipboardIntoEditor();
        scope.ClipboardText = string.Empty;
        controller.PasteClipboardIntoEditor();

        Assert.Equal(string.Empty, scope.View.Editors[^1].Text);
    }

    [Fact]
    public void MoveUpDown_Reorder_Persists_WithMessage()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        scope.Favourites.TryAdd(@"C:\Fav\Two", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        int persists = scope.Persists;

        scope.View.RaiseFavouriteMoveDownRequested(@"C:\Fav\One");

        Assert.Equal(new[] { @"C:\Fav\Two", @"C:\Fav\One" }, scope.Favourites.Entries);
        Assert.True(scope.Persists > persists);
        Assert.Equal("Moved down", scope.View.Renders[^1].FooterMessage);

        scope.View.RaiseFavouriteMoveUpRequested(@"C:\Fav\One");
        Assert.Equal(new[] { @"C:\Fav\One", @"C:\Fav\Two" }, scope.Favourites.Entries);
        Assert.Equal("Moved up", scope.View.Renders[^1].FooterMessage);
    }

    [Fact]
    public void MoveAtEnds_IsNoOp()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        var controller = scope.Build();
        scope.Show(controller);
        WaitForRenders(scope, 2);
        int renders = scope.View.Renders.Count;

        scope.View.RaiseFavouriteMoveUpRequested(@"C:\Fav\One");
        scope.View.RaiseFavouriteMoveDownRequested(@"C:\Fav\One");
        scope.View.RaiseFavouriteMoveUpRequested(@"C:\Missing");

        Assert.Equal(renders, scope.View.Renders.Count);
    }

    private static void WaitForRenders(Scope scope, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (scope.View.Renders.Count < count && DateTime.UtcNow < deadline)
            Thread.Sleep(10);
    }

    [Fact]
    public void Remove_Deletes_Persists_WithMessage()
    {
        var scope = new Scope();
        scope.Favourites.TryAdd(@"C:\Fav\One", _ => true);
        var controller = scope.Build();
        scope.Show(controller);

        scope.View.RaiseFavouriteRemoveRequested(@"C:\Fav\One");

        Assert.Empty(scope.Favourites.Entries);
        Assert.True(scope.Persists >= 1);
        Assert.Equal(@"Removed from favourites: C:\Fav\One", scope.View.Renders[^1].FooterMessage);
    }

    [Fact]
    public void Favourites_Filter_WithNOfM_AndHeaderOnlyWhenEmpty()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);

        // Empty and unfiltered: header-only section keeps ★ reachable.
        var empty = scope.View.Renders[^1];
        var fav = Assert.Single(empty.Sections, s => s.Kind == FolderPanelSectionKind.Favourites);
        Assert.Equal("Favourites · 0", fav.HeaderText);
        Assert.Empty(fav.Rows);
        Assert.True(fav.ShowWhenEmpty);

        // Added: searchable with the other sections.
        scope.View.RaiseFavouriteAddRequested();
        foreach (char c in @"C:\Fav\One")
            controller.AppendChar(c);
        controller.ConfirmSelection();
        controller.AppendChar('f');
        var filtered = scope.View.Renders[^1];
        var favFiltered = Assert.Single(filtered.Sections, s => s.Kind == FolderPanelSectionKind.Favourites);
        Assert.Equal("Favourites · 1 of 1", favFiltered.HeaderText);
    }

    [Fact]
    public void RowClick_Jump_ClosesEditor()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        scope.View.RaiseFavouriteAddRequested();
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

        scope.View.RaiseFavouriteAddRequested();
        scope.View.RaiseFavouriteRemoveRequested(@"C:\Fav\One");
        controller.OpenFavouriteEditor();
        controller.SubmitFavouriteEditor();

        Assert.False(controller.EditorOpen);
        Assert.Empty(scope.Favourites.Entries);
        Assert.Equal(0, scope.Persists);
    }
}
