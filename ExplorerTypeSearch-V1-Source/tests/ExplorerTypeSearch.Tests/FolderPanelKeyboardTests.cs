using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Panel keyboard ownership through the controller seam: only a search-bar
/// click acquires; typing builds the query and paints the view; Esc clears
/// first then releases; hiding/disabling releases; the panel window itself
/// never hides or releases. Fakes only.
/// </summary>
public sealed class FolderPanelKeyboardTests
{
    private static readonly IntPtr Foreground = new(0xF07D);
    private static readonly IntPtr Dialog = new(0xD1A0);

    private sealed class Scope
    {
        public FakeFolderPanelView View { get; } = new();
        public FakeFolderPanelProbe Probe { get; } = new();

        public Scope()
        {
            Probe.OnProbe = _ => new FolderPanelPlacement(Dialog, 0, 0, 1920, 1080, 1.0);
        }

        public FolderPanelController Build() => new(() => View, Probe, () => 1.0);

        public FolderPanelController EnabledWithKeyboard()
        {
            var controller = Build();
            controller.SetEnabled(true);
            controller.Observe(Foreground);
            controller.AcquireKeyboard();
            return controller;
        }
    }

    [Fact]
    public void AcquireKeyboard_OnlyWhenEnabled()
    {
        var scope = new Scope();
        var controller = scope.Build();

        controller.AcquireKeyboard();
        Assert.False(controller.OwnsKeyboard);

        controller.SetEnabled(true);
        controller.AcquireKeyboard();
        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void SearchBoxClicked_AcquiresKeyboard_WhenEnabled()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        // Real flow: the window is showing before any click can land on it
        // (showing creates the view and wires the click event).
        controller.Observe(Foreground);

        scope.View.RaiseSearchBoxClicked();
        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void ForegroundChangeOutsideThePanel_ReleasesKeyboard()
    {
        // Folder-Panel-Spec: any foreground change releases the keyboard. A
        // panel that kept it would append the owner's typing to its filter and
        // still let Enter/Esc reach the dialog.
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        Assert.True(controller.OwnsKeyboard);
        // The foreground is no longer this picker (or the program owning it).
        scope.Probe.OnProbe = _ => null;

        controller.Observe(Foreground);

        Assert.False(controller.OwnsKeyboard);
    }

    [Fact]
    public void ForegroundOnTheDialogsOwnWindow_KeepsKeyboard()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        Assert.True(controller.OwnsKeyboard);

        controller.Observe(Dialog);

        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void OptionsClicked_ReleasesKeyboard_BeforeTheMenuOpens()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        Assert.True(controller.OwnsKeyboard);

        scope.View.RaiseOptionsClicked();

        Assert.False(controller.OwnsKeyboard);
    }

    [Fact]
    public void SearchBoxClicked_Disabled_DoesNothing()
    {
        // Shown (event wired), then switched off: a stale search-bar click
        // must not take the keyboard back.
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        controller.SetEnabled(false);

        scope.View.RaiseSearchBoxClicked();
        Assert.False(controller.OwnsKeyboard);
    }

    [Fact]
    public void AppendChar_BuildsQuery_PaintsView_AndReachesNothingElse()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();

        controller.AppendChar('g');
        controller.AppendChar('s');
        controller.AppendChar('t');

        Assert.Equal("gst", controller.Query);
        Assert.True(controller.HasQueryText);
        Assert.Equal(new[] { "g", "gs", "gst" }, scope.View.QueryTexts);
    }

    [Fact]
    public void AppendChar_WithoutOwnership_Ignored()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.AppendChar('g');

        Assert.Equal(string.Empty, controller.Query);
        Assert.False(controller.HasQueryText);
        Assert.Empty(scope.View.QueryTexts);
    }

    [Fact]
    public void BackspaceQuery_DeletesLastChar_EmptyStays_KeepsKeyboard()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        controller.AppendChar('g');
        controller.AppendChar('s');

        controller.BackspaceQuery();
        Assert.Equal("g", controller.Query);
        Assert.Equal("g", scope.View.QueryTexts[^1]);

        controller.BackspaceQuery();
        Assert.Equal(string.Empty, controller.Query);
        Assert.False(controller.HasQueryText);
        Assert.True(controller.OwnsKeyboard);

        int paints = scope.View.QueryTexts.Count;
        controller.BackspaceQuery();
        Assert.Equal(string.Empty, controller.Query);
        Assert.Equal(paints, scope.View.QueryTexts.Count);
        Assert.True(controller.OwnsKeyboard);
    }

    [Fact]
    public void BackspaceQuery_WithoutOwnership_OrWhileEditorOpen_IsIgnored()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.BackspaceQuery();
        Assert.Equal(string.Empty, controller.Query);

        controller = scope.EnabledWithKeyboard();
        controller.OpenFavouritesPage();
        controller.AppendChar('g');
        controller.BackspaceQuery();
        Assert.Equal(string.Empty, controller.Query);
        Assert.Equal("g", scope.View.Editors[^1].Text);
    }

    [Fact]
    public void ClearQuery_ClearsText_ButKeepsKeyboard()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        controller.AppendChar('g');

        controller.ClearQuery();

        Assert.Equal(string.Empty, controller.Query);
        Assert.False(controller.HasQueryText);
        Assert.True(controller.OwnsKeyboard);
        Assert.Equal(string.Empty, scope.View.QueryTexts[^1]);
    }

    [Fact]
    public void MoveAndConfirm_NoRows_SafeNoOp_KeepKeyboard()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();

        var exception = Record.Exception(() =>
        {
            controller.MoveHighlight(-1);
            controller.MoveHighlight(1);
            controller.ConfirmSelection();
        });

        Assert.Null(exception);
        Assert.True(controller.OwnsKeyboard);
        Assert.Empty(scope.View.QueryTexts);
    }

    [Fact]
    public void ReleaseKeyboard_HandsBack()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();

        controller.ReleaseKeyboard();

        Assert.False(controller.OwnsKeyboard);
        // The query stays for the next acquire; only Esc clears text.
        Assert.Equal(string.Empty, controller.Query);
        Assert.Contains(false, scope.View.FilterActiveCalls);
    }

    [Fact]
    public void CaretActive_FollowsKeyboardOwnership()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.Contains(false, scope.View.FilterActiveCalls);

        controller.AcquireKeyboard();
        Assert.True(scope.View.FilterActive);

        controller.ReleaseKeyboard();
        Assert.False(scope.View.FilterActive);
    }

    [Fact]
    public void SetEnabledOff_ReleasesKeyboard_AndHides()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        controller.AppendChar('g');
        Assert.True(((IFolderPanelView)scope.View).IsVisible);

        controller.SetEnabled(false);

        Assert.False(controller.OwnsKeyboard);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void Observe_NonPicker_ReleasesKeyboard_AndHides()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        Assert.True(((IFolderPanelView)scope.View).IsVisible);

        scope.Probe.OnProbe = _ => null;
        controller.Observe(Foreground);

        Assert.False(controller.OwnsKeyboard);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void Observe_SameDialogAgain_KeepsOwnership_AndStaysVisible()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        controller.AppendChar('g');

        controller.Observe(Foreground);

        Assert.True(controller.OwnsKeyboard);
        Assert.Equal("g", controller.Query);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void IsPanelContext_DialogOrPanel_True_EverythingElse_False()
    {
        var scope = new Scope();
        var controller = scope.EnabledWithKeyboard();
        var panelHandle = new IntPtr(0x9A4E);
        scope.View.Handle = panelHandle;

        Assert.True(controller.IsPanelContext(Dialog));
        Assert.True(controller.IsPanelContext(panelHandle));
        Assert.False(controller.IsPanelContext(new IntPtr(0xBEEF)));
        Assert.False(controller.IsPanelContext(IntPtr.Zero));

        controller.ReleaseKeyboard();
        Assert.False(controller.IsPanelContext(Dialog));

        controller.AcquireKeyboard();
        controller.SetEnabled(false);
        Assert.False(controller.IsPanelContext(Dialog));
    }

    [Fact]
    public void ContainsPoint_DelegatesToView_UnknownReadsOutside()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);

        scope.View.HitTest = (x, y) => x == 10 && y == 20;
        Assert.True(controller.ContainsPoint(10, 20));
        Assert.False(controller.ContainsPoint(0, 0));

        var hidden = new FolderPanelController(() => null!, scope.Probe, () => 1.0);
        Assert.False(hidden.ContainsPoint(10, 20));
    }
}
