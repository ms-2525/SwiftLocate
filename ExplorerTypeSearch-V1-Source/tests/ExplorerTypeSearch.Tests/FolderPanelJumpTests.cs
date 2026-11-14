using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Jump flow through the controller seam: Enter (or a row click) steers the
/// dialog through the ONE existing navigation entry point — never Open/Save,
/// never a launch. After a jump the dialog is the target (verified inside
/// the steer), the panel stays, the query clears, the keyboard returns to
/// the dialog, history moves the folder to the top, and the footer says what
/// happened. Failures and stale dialogs are silent. Fakes only.
/// </summary>
public sealed class FolderPanelJumpTests
{
    private static readonly IntPtr Foreground = new(0xF07D);
    private static readonly IntPtr Dialog = new(0xD1A0);
    private const string Target = @"C:\Jumps\Target";

    private sealed class Scope
    {
        public FakeFolderPanelView View { get; } = new();
        public FakeFolderPanelProbe Probe { get; } = new();
        public FakeFileDialogNavigator Navigator { get; } = new();
        public FolderPanelHistory History { get; } = new();
        public int Persists { get; private set; }
        public List<string> ExplorerFolders { get; set; } = new() { Target, @"C:\Jumps\Other" };

        public Scope()
        {
            Probe.OnProbe = _ => new FolderPanelPlacement(Dialog, 0, 0, 1920, 1080, 1.0);
        }

        public FolderPanelController Build() =>
            new(() => View, Probe, () => 1.0,
                readExplorerFolders: () => Task.FromResult<IReadOnlyList<string>>(ExplorerFolders),
                navigator: Navigator,
                history: History,
                persist: () => Persists++);

        /// <summary>
        /// Shows the panel and waits for the Explorer refresh render, so
        /// rows exist deterministically (initial paint + refresh paint).
        /// </summary>
        public void Show(FolderPanelController controller, int minRenders = 2)
        {
            controller.SetEnabled(true);
            controller.Observe(Foreground);
            WaitForRenders(minRenders);
        }

        public void WaitForRenders(int count)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (View.Renders.Count < count && DateTime.UtcNow < deadline)
                Thread.Sleep(10);
        }

        public void WaitForNavigations(int count)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (Navigator.Navigations.Count < count && DateTime.UtcNow < deadline)
                Thread.Sleep(10);
        }

        public void WaitForFooter(string message)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                if (View.Renders.Count != 0 && View.Renders[^1].FooterMessage == message)
                    return;
                Thread.Sleep(10);
            }
            // Failing loudly (not silently timing out): the footer is set
            // after history/persist/clear, so seeing it proves the whole
            // post-jump sequence finished.
            Assert.Equal(message,
                View.Renders.Count == 0 ? null : View.Renders[^1].FooterMessage);
        }
    }

    [Fact]
    public void ConfirmSelection_JumpsThroughNavigatorOnce()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();

        controller.ConfirmSelection();
        scope.WaitForNavigations(1);

        var nav = Assert.Single(scope.Navigator.Navigations);
        Assert.Equal(Dialog, nav.Dialog);
        Assert.Equal(Target, nav.Folder);
    }

    [Fact]
    public void ConfirmSelection_AfterJump_PanelStays_QueryClears_KeyboardReturns_HistoryTop_FooterSays()
    {
        var scope = new Scope();
        scope.History.RecordVisit(@"C:\Jumps\Older");
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();
        // The initial paint selects the first visible row (history-only at
        // that instant); pin the highlight to the first row explicitly so
        // the jump target is deterministic.
        controller.MoveHighlight(-99);
        Assert.Equal(0, scope.View.Renders[^1].SelectedFlatIndex);
        controller.AppendChar('u');
        Assert.True(controller.HasQueryText);

        controller.ConfirmSelection();
        scope.WaitForNavigations(1);
        scope.WaitForFooter("Switched to Target");

        // Panel stays, query clears, keyboard returns to the dialog.
        Assert.True(((IFolderPanelView)scope.View).IsVisible);
        Assert.Equal(string.Empty, controller.Query);
        Assert.False(controller.HasQueryText);
        Assert.False(controller.OwnsKeyboard);
        // History moves the folder to the top; persisted.
        Assert.Equal(Target, scope.History.Entries[0]);
        Assert.True(scope.Persists >= 1);
        // Footer says what happened.
        var last = scope.View.Renders[^1];
        Assert.Equal("Switched to Target", last.FooterMessage);
        Assert.Equal(string.Empty, last.Query);
    }

    [Fact]
    public void RowClick_Jumps_WithoutKeyboardOwnership()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);

        scope.View.RaiseFolderRowActivated(Target);
        scope.WaitForNavigations(1);

        var nav = Assert.Single(scope.Navigator.Navigations);
        Assert.Equal((Dialog, Target), nav);
    }

    [Fact]
    public void Jump_Failure_SaysSoAndLeavesThePanelUsable()
    {
        var scope = new Scope();
        scope.Navigator.OnNavigate = (_, _) => false;
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();
        controller.AppendChar('u');

        controller.ConfirmSelection();
        scope.WaitForNavigations(1);
        // The footer is painted AFTER the navigation attempt returns, so
        // waiting only for the navigation races the render that carries the
        // message (same rule as the success test's WaitForFooter).
        scope.WaitForFooter("Could not switch to that folder.");

        // Navigated once (attempted), but: no history, query kept, keyboard
        // kept, panel still visible — and the failure is stated, so a refused
        // steer never looks like a missed keypress.
        Assert.Single(scope.Navigator.Navigations);
        Assert.Empty(scope.History.Entries);
        Assert.Equal("u", controller.Query);
        Assert.True(controller.OwnsKeyboard);
        Assert.Equal("Could not switch to that folder.", scope.View.Renders[^1].FooterMessage);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void ConfirmSelection_EmptyList_SafeNoOp()
    {
        var scope = new Scope();
        scope.ExplorerFolders.Clear();
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();

        var exception = Record.Exception(() => controller.ConfirmSelection());

        Assert.Null(exception);
        Assert.Empty(scope.Navigator.Navigations);
        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void Jump_StaleDialog_NeverNavigates()
    {
        // Never observed: the view is wired (a query char creates it) but no
        // dialog placement was ever seen, so there is nothing to steer.
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.AcquireKeyboard();
        controller.AppendChar('u'); // creates + wires the view, no Observe

        scope.View.RaiseFolderRowActivated(Target);

        Assert.Empty(scope.Navigator.Navigations);
    }

    [Fact]
    public void Jump_DeadFavourite_NeverNavigates_AndIsFlagged()
    {
        // docs/Favourites-Logic.md §2: "A dead pin still shows Folder not
        // found, Enter does nothing". The row stays so the owner can remove
        // it from the page, but it must never steer the dialog.
        const string dead = @"C:\Jumps\Gone";
        var scope = new Scope();
        var favourites = new FolderPanelFavourites(new[] { dead });
        var controller = new FolderPanelController(
            () => scope.View, scope.Probe, () => 1.0,
            readExplorerFolders: () => Task.FromResult<IReadOnlyList<string>>(
                new[] { Target }),
            navigator: scope.Navigator,
            history: scope.History,
            favourites: favourites,
            folderExists: path => !path.Equals(dead, StringComparison.OrdinalIgnoreCase),
            persist: () => { });
        scope.Show(controller);
        controller.AcquireKeyboard();

        // Highlight the dead favourite row (sections: Open, then Favourites).
        controller.MoveHighlight(1);
        controller.ConfirmSelection();
        scope.View.RaiseFolderRowActivated(dead);

        Assert.Empty(scope.Navigator.Navigations);
        var row = Assert.Single(
            scope.View.Renders[^1].Sections.SelectMany(s => s.Rows),
            r => r.Path.Equals(dead, StringComparison.OrdinalIgnoreCase));
        Assert.True(row.Missing);
        Assert.Equal(FolderPanelSectionKind.Favourites, row.Kind);
    }

    [Fact]
    public void Jump_Disabled_NeverNavigates()
    {
        // Wired and shown first, THEN switched off: the stale row event must
        // not reach the navigator once the feature is off.
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        controller.SetEnabled(false);

        controller.ConfirmSelection();
        scope.View.RaiseFolderRowActivated(Target);

        Assert.Empty(scope.Navigator.Navigations);
    }

    [Fact]
    public void MoveHighlight_Clamps_AndKeepsValidSelection()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();

        controller.MoveHighlight(99);
        var last = scope.View.Renders[^1];
        Assert.Equal(1, last.SelectedFlatIndex);

        controller.MoveHighlight(-99);
        last = scope.View.Renders[^1];
        Assert.Equal(0, last.SelectedFlatIndex);
    }

    [Fact]
    public void FilterChange_ResetsInvalidSelection_ToFirst()
    {
        var scope = new Scope();
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();
        controller.MoveHighlight(1);
        Assert.Equal(1, scope.View.Renders[^1].SelectedFlatIndex);

        // Narrow to one row: the highlight returns to the first row.
        foreach (char c in "Other")
            controller.AppendChar(c);
        var last = scope.View.Renders[^1];
        Assert.Equal(0, last.SelectedFlatIndex);
        Assert.Equal(1, last.VisibleCount);
    }

    [Fact]
    public void MoveHighlight_WalksDuplicatePathsAcrossSections()
    {
        // Same folder in Open + History (the normal case: history records
        // Explorer visits) must still step row by row. Path-only selection
        // snapped the duplicate copy back to its first occurrence, so
        // Up/Down looked dead.
        const string dup = @"C:\Dup\Same";
        const string other = @"C:\Dup\Other";
        var scope = new Scope();
        scope.ExplorerFolders = new List<string> { dup, other };
        var controller = scope.Build();
        scope.Show(controller);
        controller.AcquireKeyboard();
        Assert.Equal(2, scope.View.Renders[^1].VisibleCount);
        Assert.Equal(0, scope.View.Renders[^1].SelectedFlatIndex);

        // Visiting the Explorer folder adds the History copy below without
        // moving the highlight off the Open copy.
        controller.OnExplorerVisit(dup);
        Assert.Equal(3, scope.View.Renders[^1].VisibleCount);
        Assert.Equal(0, scope.View.Renders[^1].SelectedFlatIndex);

        controller.MoveHighlight(1);
        Assert.Equal(1, scope.View.Renders[^1].SelectedFlatIndex);

        controller.MoveHighlight(1);
        Assert.Equal(2, scope.View.Renders[^1].SelectedFlatIndex);

        controller.MoveHighlight(1);
        Assert.Equal(2, scope.View.Renders[^1].SelectedFlatIndex);

        controller.MoveHighlight(-1);
        Assert.Equal(1, scope.View.Renders[^1].SelectedFlatIndex);

        controller.MoveHighlight(-1);
        Assert.Equal(0, scope.View.Renders[^1].SelectedFlatIndex);
    }

    [Fact]
    public void Observe_RefreshesOnAppear_NotWhileVisible()
    {
        var scope = new Scope();
        int reads = 0;
        var controller = new FolderPanelController(
            () => scope.View, scope.Probe, () => 1.0,
            readExplorerFolders: () =>
            {
                reads++;
                return Task.FromResult<IReadOnlyList<string>>(scope.ExplorerFolders);
            },
            navigator: scope.Navigator,
            history: scope.History);
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        scope.WaitForRenders(2);
        Assert.Equal(1, reads);

        controller.Observe(Foreground);
        Thread.Sleep(100);
        Assert.Equal(1, reads);
    }

}
