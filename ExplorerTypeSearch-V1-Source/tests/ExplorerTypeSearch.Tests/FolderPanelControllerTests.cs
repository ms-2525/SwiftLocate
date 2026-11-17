using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The panel controller shows the panel bottom-left of a picker's monitor
/// while a native Open/Save window is in front and hides otherwise. OFF is
/// inert: the panel window is not even created, the probe is never
/// consulted, no window is shown and no visit is recorded or written — the
/// existing flows are unreachable through this controller. Fakes only (no
/// live windows), same pattern as the dialog-follow coordinator tests.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FolderPanelControllerTests : IDisposable
{
    private static readonly IntPtr Foreground = new(0xF07D);
    private static readonly FolderPanelPlacement Placement = new(
        new IntPtr(0xD1A0), 0, 0, 1920, 1080, 1.0);

    public void Dispose()
    {
        TestTeardown.DrainLogger();
    }

    private sealed class Scope
    {
        public FakeFolderPanelView View { get; } = new();
        public FakeFolderPanelProbe Probe { get; } = new();
        public FolderPanelHistory History { get; } = new();
        public int Created { get; private set; }
        public int Persists { get; private set; }
        public double Scale { get; set; } = 1.0;
        public double? Height { get; set; }

        public Scope()
        {
            Probe.OnProbe = _ => Placement;
        }

        public FolderPanelController Build(
            Action<Action>? scheduleRecheck = null,
            Func<IntPtr>? liveForeground = null,
            IDialogBesidePanel? dialogPlacement = null,
            Func<IntPtr, IntPtr>? ownerOf = null) =>
            new(() => { Created++; return View; }, Probe, () => Scale,
                history: History, persist: () => Persists++,
                panelHeightDip: Height,
                scheduleRecheck: scheduleRecheck,
                liveForeground: liveForeground,
                dialogPlacement: dialogPlacement,
                ownerOf: ownerOf);
    }

    [Fact]
    public void Constructor_RejectsNullCollaborators()
    {
        var scope = new Scope();
        Assert.Throws<ArgumentNullException>(() =>
            new FolderPanelController(null!, scope.Probe));
        Assert.Throws<ArgumentNullException>(() =>
            new FolderPanelController(() => scope.View, null!));
    }

    [Fact]
    public void Disabled_Observe_CreatesNoWindow_ConsultsNoProbe_ShowsNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();

        controller.Observe(Foreground);
        controller.Observe(Foreground);

        Assert.False(controller.Enabled);
        Assert.Equal(0, scope.Created);
        Assert.Equal(0, scope.Probe.Calls);
        Assert.Empty(scope.View.Shown);
        Assert.Equal(0, scope.View.HideCalls);
    }

    [Fact]
    public void Disabled_Observe_HidesAnAlreadyVisiblePanel_WithoutProbing()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);

        controller.SetEnabled(false);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);

        int calls = scope.Probe.Calls;
        controller.Observe(Foreground);
        Assert.Equal(calls, scope.Probe.Calls);
        Assert.Single(scope.View.Shown);
    }

    [Fact]
    public void OwnPicker_ShowsThePanel_AndParksItLikeAnyOtherPicker()
    {
        // Browse on a Global Search settings/list page opens OUR Open window.
        // It is a real picker, so the panel follows it exactly like another
        // program's (owner report 2026-11-16).
        var scope = new Scope();
        DialogBesideRequest? placed = null;
        var controller = scope.Build(dialogPlacement: new RecordingDialogPlacement(
            request => placed = request, () => { }));
        controller.SetEnabled(true);

        controller.ObserveOwnWindow(Foreground);

        Assert.Single(scope.View.Shown);
        Assert.NotNull(placed);
        Assert.Equal(Placement.DialogHwnd, placed.Value.Dialog);
    }

    [Fact]
    public void OwnPicker_StillBuildingItsBand_IsLookedAtAgain_ThenShowsThePanel()
    {
        // Audit 17/11/2026 (E2): our own Browse picker can come front before
        // its address band exists. Another program's picker is looked at
        // again until the band lands; ours returned at once, so the panel
        // never showed for it.
        var scope = new Scope();
        var pending = new Queue<Action>();
        var controller = scope.Build(scheduleRecheck: pending.Enqueue);
        controller.SetEnabled(true);
        scope.Probe.OnProbe = _ => null;
        scope.Probe.MayBecome = true;

        controller.ObserveOwnWindow(Foreground);
        Assert.Empty(scope.View.Shown);

        scope.Probe.OnProbe = _ => Placement; // the band is built now
        while (pending.Count > 0)
            pending.Dequeue().Invoke();

        Assert.Single(scope.View.Shown);
    }

    [Fact]
    public void OwnPicker_Closed_OwnerInFront_HidesThePanel()
    {
        // The picker's owner (Global Search) comes back when Browse closes.
        // The panel must not be left floating behind that window.
        var scope = new Scope();
        var owner = new IntPtr(0x0A11);
        var controller = scope.Build(ownerOf: _ => owner);
        controller.SetEnabled(true);
        controller.ObserveOwnWindow(Foreground);
        Assert.Single(scope.View.Shown);

        scope.Probe.OnProbe = _ => null;
        controller.ObserveOwnWindow(owner);

        Assert.False(((IFolderPanelView)scope.View).IsVisible);
        Assert.Equal(1, scope.View.HideCalls);
    }

    [Fact]
    public void OwnMenuInFront_WhileOurOwnPickerIsUp_KeepsThePanel()
    {
        // The panel's own lens menu is our window too, but it is not the
        // picker's owner: opening it must not hide the panel (which would
        // also put the still-open picker back).
        var scope = new Scope();
        var owner = new IntPtr(0x0A11);
        var released = 0;
        var controller = scope.Build(
            dialogPlacement: new RecordingDialogPlacement(_ => { }, () => released++),
            ownerOf: _ => owner);
        controller.SetEnabled(true);
        controller.ObserveOwnWindow(Foreground);
        Assert.Single(scope.View.Shown);

        scope.Probe.OnProbe = _ => null;
        controller.ObserveOwnWindow(new IntPtr(0x0E01));

        Assert.True(((IFolderPanelView)scope.View).IsVisible);
        Assert.Equal(0, released);
    }

    [Fact]
    public void OwnWindowInFront_WhileAForeignPickerIsUp_KeepsThePanel()
    {
        // A panel that belongs to another program's picker is never hidden
        // by our own chrome — the long-standing rule, unchanged.
        var scope = new Scope();
        var controller = scope.Build(ownerOf: _ => new IntPtr(0x0A11));
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.Single(scope.View.Shown);

        scope.Probe.OnProbe = _ => null;
        controller.ObserveOwnWindow(new IntPtr(0x0E02));

        Assert.True(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void Disabled_ObserveOwnWindow_ConsultsNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();

        controller.ObserveOwnWindow(Foreground);
        controller.ObserveOwnWindow(Foreground);

        Assert.False(controller.Enabled);
        Assert.Equal(0, scope.Created);
        Assert.Equal(0, scope.Probe.Calls);
        Assert.Empty(scope.View.Shown);
        Assert.Equal(0, scope.View.HideCalls);
    }

    [Fact]
    public void Enabled_Picker_CreatesWindowOnce_AndShowsBottomLeft_AtSharedScale()    {
        var scope = new Scope { Scale = 0.8 };
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        controller.Observe(Foreground);

        Assert.Equal(1, scope.Created);
        Assert.Equal(2, scope.Probe.Calls);
        Assert.Single(scope.View.Shown);
        var expected = PopupPlacement.ComputeTaskbarBottomLeft(
            FolderPanelController.PanelWidthDip * 0.8,
            FolderPanelController.PanelHeightDip * 0.8,
            0, 0, 1920, 1080, 1.0);
        Assert.Equal(expected.Left, scope.View.Shown[0].Left);
        Assert.Equal(expected.Top, scope.View.Shown[0].Top);
        Assert.Equal(expected.Width, scope.View.Shown[0].Width);
        Assert.Equal(expected.Height, scope.View.Shown[0].Height);
        Assert.Equal(1.0, scope.View.Shown[0].MonitorScale);
        Assert.Equal(0d, scope.View.Shown[0].Left);
        Assert.Equal(1080d, scope.View.Shown[0].Top + scope.View.Shown[0].Height);
    }

    [Fact]
    public void Enabled_Picker_AsksToPlaceTheDialogFiveDipPastThePanel()
    {
        var scope = new Scope();
        DialogBesideRequest? placed = null;
        int restores = 0;
        var controller = new FolderPanelController(
            () => scope.View, scope.Probe, () => 1.0,
            dialogPlacement: new RecordingDialogPlacement(
                request => placed = request,
                () => restores++));
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        Assert.NotNull(placed);
        Assert.Equal(Placement.DialogHwnd, placed.Value.Dialog);
        var panel = PopupPlacement.ComputeTaskbarBottomLeft(
            FolderPanelController.PanelWidthDip,
            FolderPanelController.PanelHeightDip,
            0, 0, 1920, 1080, 1.0);
        Assert.Equal(panel.Left + panel.Width, placed.Value.PanelRightPx);
        Assert.Equal(0d, placed.Value.WorkLeftPx);
        Assert.Equal(1080d, placed.Value.WorkBottomPx);
        Assert.Equal(1.0, placed.Value.MonitorScale);

        controller.SetEnabled(false);
        Assert.Equal(1, restores);
    }

    [Fact]
    public void Enabled_Picker_SchedulesBoundedSettlePlaces_AfterTheFirstPark()
    {
        // The park is followed by a short schedule of guarded re-asserts
        // (apps that undo the move after showing); each tick is one Place
        // through the same seam, so an inline scheduler sees exactly
        // 1 + DialogSettleHops calls and then stops. Only those ticks ask
        // to reclaim an off-target layout; the first park does not.
        var scope = new Scope();
        var flags = new List<bool>();
        var placement = new RecordingDialogPlacement(
            request => flags.Add(request.ReclaimOffTarget),
            () => { });
        var controller = scope.Build(
            scheduleRecheck: action => action(),
            dialogPlacement: placement);
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        Assert.Equal(1 + FolderPanelController.DialogSettleHops, flags.Count);
        Assert.False(flags[0]);
        Assert.All(flags.Skip(1), Assert.True);
        // Show, then each settle tick, puts the file window above the panel.
        Assert.Equal(1 + FolderPanelController.DialogSettleHops, placement.Raised);

        controller.SetEnabled(false);
        Assert.Equal(1, placement.Released);
    }

    [Fact]
    public void Enabled_Picker_SettleStops_WhenThePanelTurnsOff()
    {
        // A queued settle tick after panel-off must not re-park: the tick
        // bails when the panel is no longer showing the same dialog.
        var scope = new Scope();
        int places = 0;
        Action? run = null;
        var controller = scope.Build(
            scheduleRecheck: action => run += () => action(),
            dialogPlacement: new RecordingDialogPlacement(
                _ => places++,
                () => { }));
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.Equal(1, places);

        controller.SetEnabled(false);
        run?.Invoke();

        Assert.Equal(1, places);
    }

    [Fact]
    public void Enabled_UnmovableDialog_StaysHidden_SoElevatedPickersStayUsable()
    {
        // Live 2026-11-04: an elevated mmc picker denies SetWindowPos
        // (UIPI, 11x moved=False). The topmost panel must stay hidden
        // instead of covering that dialog's file list.
        var scope = new Scope();
        var pending = new Queue<Action>();
        var controller = scope.Build(
            scheduleRecheck: pending.Enqueue,
            dialogPlacement: new ScriptedDialogPlacement(new[] { false }));
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        while (pending.Count > 0)
            pending.Dequeue().Invoke();

        Assert.Empty(scope.View.Shown);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void Enabled_PendingPark_ShowsOnSettleSuccess()
    {
        // Transient first-park failure (dialog still opening) hides, then
        // the settle retry parks and shows — no foreground event needed.
        var scope = new Scope();
        var pending = new Queue<Action>();
        var controller = scope.Build(
            scheduleRecheck: pending.Enqueue,
            dialogPlacement: new ScriptedDialogPlacement(new[] { false, true }));
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        Assert.Empty(scope.View.Shown);

        pending.Dequeue().Invoke();

        Assert.Single(scope.View.Shown);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);
    }

    private sealed class ScriptedDialogPlacement : IDialogBesidePanel
    {
        private readonly Queue<bool> _results;
        private bool _last = true;

        public ScriptedDialogPlacement(IEnumerable<bool> results) =>
            _results = new Queue<bool>(results);

        public bool Place(
            IntPtr dialog, double panelRightPx,
            double workLeftPx, double workTopPx, double workRightPx, double workBottomPx,
            double monitorScale, bool reclaimOffTarget = false)
        {
            if (_results.Count > 0)
                _last = _results.Dequeue();
            return _last;
        }

        public int Raised { get; private set; }
        public int Released { get; private set; }

        public void KeepInFront(IntPtr dialog) => Raised++;

        public void ReleaseFront() => Released++;

        public void Restore() { }
    }

    private sealed class RecordingDialogPlacement : IDialogBesidePanel
    {
        private readonly Action<DialogBesideRequest> _place;
        private readonly Action _restore;

        public RecordingDialogPlacement(Action<DialogBesideRequest> place, Action restore)
        {
            _place = place;
            _restore = restore;
        }

        public bool Place(
            IntPtr dialog, double panelRightPx,
            double workLeftPx, double workTopPx, double workRightPx, double workBottomPx,
            double monitorScale, bool reclaimOffTarget = false)
        {
            _place(new DialogBesideRequest(
                dialog, panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                reclaimOffTarget));
            return true;
        }

        public int Raised { get; private set; }
        public int Released { get; private set; }

        public void KeepInFront(IntPtr dialog) => Raised++;

        public void ReleaseFront() => Released++;

        public void Restore() => _restore();
    }

    private readonly record struct DialogBesideRequest(
        IntPtr Dialog,
        double PanelRightPx,
        double WorkLeftPx,
        double WorkTopPx,
        double WorkRightPx,
        double WorkBottomPx,
        double MonitorScale,
        bool ReclaimOffTarget);

    [Fact]
    public void Enabled_Picker_PassesTheMonitorsDpiScaleToTheView()
    {
        var scope = new Scope();
        scope.Probe.OnProbe = _ => Placement with { MonitorScale = 1.5 };
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        Assert.Single(scope.View.Shown);
        Assert.Equal(1.5, scope.View.Shown[0].MonitorScale);
    }

    [Fact]
    public void Enabled_Picker_NonFiniteMonitorScale_FallsBackTo100Percent()
    {
        var scope = new Scope();
        scope.Probe.OnProbe = _ => Placement with { MonitorScale = double.NaN };
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        Assert.Single(scope.View.Shown);
        Assert.Equal(1.0, scope.View.Shown[0].MonitorScale);
    }

    [Fact]
    public void Enabled_NonPicker_CreatesNothing_StaysHidden()
    {
        var scope = new Scope();
        scope.Probe.OnProbe = _ => null;
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        controller.Observe(Foreground);

        Assert.Equal(2, scope.Probe.Calls);
        Assert.Equal(0, scope.Created);
        Assert.Empty(scope.View.Shown);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void Enabled_FileWindowStillOpening_ShowsOnceItBecomesAPicker()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        int probes = 0;
        scope.Probe.MayBecome = true;
        scope.Probe.OnProbe = _ => ++probes >= 3 ? Placement : null;
        var controller = scope.Build(pending.Enqueue);
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        Assert.Empty(scope.View.Shown);
        Assert.Equal(0, scope.Created);
        pending.Dequeue().Invoke();
        Assert.Empty(scope.View.Shown);

        pending.Dequeue().Invoke();

        Assert.Single(scope.View.Shown);
        Assert.Equal(1, scope.Created);
        // The show queued guarded settle ticks (dialog re-asserts), not
        // another watch look: drain the bounded chain, then nothing is left.
        while (pending.Count > 0)
            pending.Dequeue().Invoke();
        Assert.Empty(pending);
    }

    [Fact]
    public void Enabled_PlainDialogNeverGrowsABand_StaysHidden()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        scope.Probe.MayBecome = true;
        scope.Probe.OnProbe = _ => null;
        var controller = scope.Build(pending.Enqueue);
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        for (int i = 0; i < FolderPanelController.PickerSettleAttempts; i++)
            pending.Dequeue().Invoke();

        Assert.Empty(pending);
        Assert.Empty(scope.View.Shown);
        Assert.Equal(0, scope.Created);
    }

    [Fact]
    public void Enabled_QuestionBox_StaysHiddenAcrossTheLaterLooks()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        scope.Probe.MayBecome = false;
        scope.Probe.OnProbe = _ => null;
        var controller = scope.Build(pending.Enqueue, () => Foreground);
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        // A window that can never become a picker (a question box) is looked at
        // once and the gate is asked once; no recheck is scheduled, so nothing
        // can appear later.
        Assert.Empty(pending);
        Assert.Equal(1, scope.Probe.PendingCalls);
        Assert.Empty(scope.View.Shown);
        Assert.Equal(0, scope.Created);
    }

    [Fact]
    public void Enabled_AltTabBack_ShowsForTheWindowNowInFront()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        var switcher = new IntPtr(0x5117);
        IntPtr live = switcher;
        scope.Probe.OnProbe = hwnd => hwnd == Foreground ? Placement : null;
        // The window the notice names is a dialog that may still become the
        // picker, so the later look is allowed (the retry gate).
        scope.Probe.MayBecome = true;
        var controller = scope.Build(pending.Enqueue, () => live);
        controller.SetEnabled(true);

        // Alt+Tab's notice names the switcher. The program is not in front yet.
        controller.Observe(switcher);
        Assert.Empty(scope.View.Shown);

        // Releasing Alt lands on the program that still owns the file window.
        live = Foreground;
        pending.Dequeue().Invoke();

        Assert.Single(scope.View.Shown);
        // The show queued guarded settle ticks, not another watch look:
        // drain the bounded chain, then nothing is left.
        while (pending.Count > 0)
            pending.Dequeue().Invoke();
        Assert.Empty(pending);
    }

    [Fact]
    public void Enabled_LateSwitcherNotice_LeavesTheVisiblePanelWhereItIs()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        var switcher = new IntPtr(0x5117);
        scope.Probe.OnProbe = hwnd => hwnd == Foreground ? Placement : null;
        var controller = scope.Build(pending.Enqueue, () => Foreground);
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);

        // Alt+Tab can name the switcher after the file window is already in front.
        controller.Observe(switcher);
        while (pending.Count > 0)
            pending.Dequeue().Invoke();

        Assert.True(((IFolderPanelView)scope.View).IsVisible);
        Assert.Equal(0, scope.View.HideCalls);
        Assert.Single(scope.View.Shown);
    }

    [Fact]
    public void Enabled_StaleFileWindowNotice_HidesWhenAnotherProgramIsInFront()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        var other = new IntPtr(0x0A11);
        IntPtr live = Foreground;
        scope.Probe.OnProbe = hwnd => hwnd == Foreground ? Placement : null;
        var controller = scope.Build(pending.Enqueue, () => live);
        controller.SetEnabled(true);
        controller.Observe(Foreground);

        live = other;
        controller.Observe(Foreground);
        while (pending.Count > 0)
            pending.Dequeue().Invoke();

        Assert.False(((IFolderPanelView)scope.View).IsVisible);
        Assert.Equal(1, scope.View.HideCalls);
    }

    [Fact]
    public void Enabled_NewerWindow_DropsTheLateLook()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        scope.Probe.MayBecome = true;
        scope.Probe.OnProbe = _ => null;
        var controller = scope.Build(pending.Enqueue);
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Action late = pending.Dequeue();

        scope.Probe.MayBecome = false;
        controller.Observe(new IntPtr(0x0B0B));
        late.Invoke();

        Assert.Empty(scope.View.Shown);
        while (pending.Count > 0)
            pending.Dequeue().Invoke();
        Assert.Empty(scope.View.Shown);
    }

    [Fact]
    public void Disabled_DoesNotWaitForAFileWindow()
    {
        var scope = new Scope();
        var pending = new Queue<Action>();
        scope.Probe.MayBecome = true;
        var controller = scope.Build(pending.Enqueue);

        controller.Observe(Foreground);

        Assert.Empty(pending);
        Assert.Equal(0, scope.Probe.Calls);
        Assert.Equal(0, scope.Probe.PendingCalls);
    }

    [Fact]
    public void Enabled_DialogLeft_HidesVisiblePanel()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);

        scope.Probe.OnProbe = _ => null;
        controller.Observe(Foreground);

        Assert.False(((IFolderPanelView)scope.View).IsVisible);
        Assert.Single(scope.View.Shown);
    }

    [Fact]
    public void SetEnabled_Off_Hides_AndOn_Reprobes()
    {
        var scope = new Scope();
        var controller = scope.Build();

        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);

        controller.SetEnabled(false);
        Assert.False(controller.Enabled);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);

        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.True(((IFolderPanelView)scope.View).IsVisible);
        Assert.Equal(2, scope.View.Shown.Count);
    }

    [Fact]
    public void OnScaleChanged_RepaintsScale_AndReanchors()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.Single(scope.View.Shown);

        scope.Scale = 0.8;
        controller.OnScaleChanged();

        Assert.Equal(new[] { 0.8 }, scope.View.Scales);
        Assert.Equal(2, scope.View.Shown.Count);
        var expected = PopupPlacement.ComputeTaskbarBottomLeft(
            FolderPanelController.PanelWidthDip * 0.8,
            FolderPanelController.PanelHeightDip * 0.8,
            0, 0, 1920, 1080, 1.0);
        Assert.Equal(expected.Left, scope.View.Shown[1].Left);
        Assert.Equal(expected.Top, scope.View.Shown[1].Top);
        Assert.Equal(expected.Width, scope.View.Shown[1].Width);
        Assert.Equal(expected.Height, scope.View.Shown[1].Height);
    }

    [Fact]
    public void OnScaleChanged_Disabled_CreatesNothing_DoesNothing()
    {
        var scope = new Scope { Scale = 0.65 };
        var controller = scope.Build();

        controller.OnScaleChanged();

        Assert.Equal(0, scope.Created);
        Assert.Equal(0, scope.Probe.Calls);
        Assert.Empty(scope.View.Scales);
        Assert.Empty(scope.View.Shown);
    }

    [Fact]
    public void ProbeThrowing_FailSoft_HidesWithoutThrowing()
    {
        var scope = new Scope();
        scope.Probe.OnProbe = _ => throw new InvalidOperationException("probe down");
        var controller = scope.Build();
        controller.SetEnabled(true);

        var exception = Record.Exception(() => controller.Observe(Foreground));
        Assert.Null(exception);
        Assert.False(((IFolderPanelView)scope.View).IsVisible);
    }

    [Fact]
    public void NullViewFromFactory_FailSoft_HidesWithoutThrowing()
    {
        var probe = new FakeFolderPanelProbe();
        var controller = new FolderPanelController(() => null!, probe, () => 1.0);
        controller.SetEnabled(true);

        var exception = Record.Exception(() => controller.Observe(Foreground));
        Assert.Null(exception);
    }

    [Fact]
    public void PanelDipSize_Is448x473()
    {
        Assert.Equal(448, FolderPanelController.PanelWidthDip);
        Assert.Equal(473, FolderPanelController.PanelHeightDip);
    }

    [Fact]
    public void EffectiveHeight_Default_IsFactoryConstant()
    {
        var scope = new Scope();
        var controller = scope.Build();

        Assert.Equal(473, controller.EffectivePanelHeightDip());
        Assert.Null(controller.PanelHeightSetting);
    }

    [Fact]
    public void InitialHeight_UsedInShowAt_AndPushedToView()
    {
        var scope = new Scope { Height = 600 };
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        var expected = PopupPlacement.ComputeTaskbarBottomLeft(
            FolderPanelController.PanelWidthDip,
            600,
            0, 0, 1920, 1080, 1.0);
        Assert.Equal(expected.Height, scope.View.Shown[0].Height);
        Assert.Equal(600, Assert.Single(scope.View.BaseHeights));
    }

    [Fact]
    public void InitialHeight_OutOfRange_SnapsToMax()
    {
        var scope = new Scope { Height = 2000 };
        var controller = scope.Build();

        Assert.Equal(800, controller.EffectivePanelHeightDip());
    }

    [Fact]
    public void SetPanelHeight_PersistsNormalizes_AndPushesToView()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        int persists = scope.Persists;

        controller.SetPanelHeight(2000);

        Assert.Equal(800, controller.PanelHeightSetting);
        Assert.Equal(persists + 1, scope.Persists);
        Assert.Equal(800, Assert.Single(scope.View.BaseHeights.Skip(1)));
    }

    [Fact]
    public void SetPanelHeight_Disabled_CreatesNothing_PersistsNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();

        controller.SetPanelHeight(600);

        Assert.Equal(0, scope.Created);
        Assert.Equal(0, scope.Persists);
        Assert.Null(controller.PanelHeightSetting);
    }

    [Fact]
    public void ViewHeightChanged_FlowsToPersist()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        int persists = scope.Persists;

        scope.View.RaisePanelHeightChanged(600);

        Assert.Equal(600, controller.PanelHeightSetting);
        Assert.Equal(persists + 1, scope.Persists);
        Assert.Equal(600, scope.View.BaseHeights.Last());
    }

    [Fact]
    public void OnExplorerVisit_Disabled_RecordsNothing_PersistsNothing()
    {
        var scope = new Scope();
        var controller = scope.Build();

        controller.OnExplorerVisit(@"C:\Never\Recorded");

        Assert.Empty(scope.History.Entries);
        Assert.Equal(0, scope.Persists);
    }

    [Fact]
    public void OnExplorerVisit_Enabled_RecordsNewestFirst_AndPersistsImmediately()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);

        controller.OnExplorerVisit(@"C:\Visits\First");
        controller.OnExplorerVisit(@"C:\Visits\Second");
        controller.OnExplorerVisit(@"C:\Visits\First"); // revisit moves to top

        Assert.Equal(
            new[] { @"C:\Visits\First", @"C:\Visits\Second" }, scope.History.Entries);
        Assert.Equal(3, scope.Persists);
    }

    [Fact]
    public void OnExplorerVisit_EnabledVisible_Repaints()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        int renders = scope.View.Renders.Count;

        controller.OnExplorerVisit(@"C:\Visits\Fresh");

        Assert.True(scope.View.Renders.Count > renders);
    }

    [Fact]
    public void OnExplorerVisit_EnabledHidden_RecordsWithoutRepaint()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        scope.Probe.OnProbe = _ => null;
        controller.Observe(Foreground); // hides, stays enabled
        int renders = scope.View.Renders.Count;

        controller.OnExplorerVisit(@"C:\Visits\Hidden");

        Assert.Equal(new[] { @"C:\Visits\Hidden" }, scope.History.Entries);
        Assert.Equal(1, scope.Persists);
        Assert.Equal(renders, scope.View.Renders.Count);
    }

    [Fact]
    public void Observe_Appear_LogsPanelShown_WithCountsOnly()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var scope = new Scope();
        int reads = 0;
        var controller = new FolderPanelController(
            () => scope.View, scope.Probe, () => 1.0,
            readExplorerFolders: () =>
            {
                reads++;
                return Task.FromResult<IReadOnlyList<string>>(new[]
                {
                    @"C:\Private\Alpha", @"D:\Private\Beta",
                });
            });
        controller.SetEnabled(true);

        controller.Observe(Foreground);

        AppLogEvent? shown = WaitForPanelShow(sink);
        Assert.Equal(1, reads);
        Assert.NotNull(shown);
        Assert.Equal("open=2;visible=2", shown!.Detail);
        Assert.DoesNotContain("Private", shown.Detail, StringComparison.OrdinalIgnoreCase);

        // Re-observing the same dialog is not a new appearance.
        controller.Observe(Foreground);
        Assert.Equal(1, sink.Snapshot().Count(e => e.Event == AppLogEvents.PanelShow));
    }

    [Fact]
    public void OptionsClicked_Forwards_WithoutAcquiringKeyboard()
    {
        var scope = new Scope();
        var controller = scope.Build();
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.Equal(1, scope.Created);

        int forwarded = 0;
        controller.OptionsClicked += (_, _) => forwarded++;

        scope.View.RaiseOptionsClicked();

        Assert.Equal(1, forwarded);
        Assert.False(controller.OwnsKeyboard);
    }

    [Fact]
    public void SetOptionsStatus_StoredForLazyView_AndForwardedOnceShown()
    {
        var scope = new Scope();
        var controller = scope.Build();

        // Before first show the view does not exist: status is stored, no view call.
        controller.SetOptionsStatus(EverythingHostStatus.Running);
        Assert.Equal(0, scope.Created);
        Assert.Empty(scope.View.OptionsStatuses);

        // First show creates the view and applies the stored status.
        controller.SetEnabled(true);
        controller.Observe(Foreground);
        Assert.Equal(1, scope.Created);
        Assert.Contains(EverythingHostStatus.Running, scope.View.OptionsStatuses);

        // Later paints forward immediately.
        controller.SetOptionsStatus(EverythingHostStatus.InstalledStopped);
        Assert.Contains(EverythingHostStatus.InstalledStopped, scope.View.OptionsStatuses);
    }

    private static AppLogEvent? WaitForPanelShow(MemorySink sink)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            foreach (AppLogEvent entry in sink.Snapshot())
            {
                if (entry.Event == AppLogEvents.PanelShow)
                    return entry;
            }
            Thread.Sleep(20);
        }
        return null;
    }
}
