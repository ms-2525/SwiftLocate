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

        public Scope()
        {
            Probe.OnProbe = _ => Placement;
        }

        public FolderPanelController Build() =>
            new(() => { Created++; return View; }, Probe, () => Scale,
                history: History, persist: () => Persists++);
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
    public void Enabled_Picker_CreatesWindowOnce_AndShowsBottomLeft_AtSharedScale()
    {
        var scope = new Scope { Scale = 0.8 };
        var controller = scope.Build();
        controller.SetEnabled(true);

        controller.Observe(Foreground);
        controller.Observe(Foreground);

        Assert.Equal(1, scope.Created);
        Assert.Equal(2, scope.Probe.Calls);
        Assert.Equal(2, scope.View.Shown.Count);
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
    public void PanelDipSize_Is448x315()
    {
        Assert.Equal(448, FolderPanelController.PanelWidthDip);
        Assert.Equal(315, FolderPanelController.PanelHeightDip);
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
