using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Ticket 02 routing proof through the real <see cref="AppController"/>
/// keyboard/mouse pipeline with a fake panel (view + probe): while the panel
/// owns the keyboard, consumed keys reach the panel only and start no
/// search; Esc clears first then hands back; outside clicks release; with
/// the feature off the pipeline makes zero panel calls. Same STA +
/// reflection pattern as the app-controller tests.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FolderPanelAppRoutingTests : IDisposable
{
    private static readonly MethodInfo KeyMethod =
        typeof(AppController).GetMethod(
            "HandleKey", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo ClickMethod =
        typeof(AppController).GetMethod(
            "HandleMouseClick", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo SwallowMethod =
        typeof(AppController).GetMethod(
            "ShouldSwallowOnHookThread", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo ForegroundMethod =
        typeof(AppController).GetMethod(
            "HandleForeground", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo ScaleMethod =
        typeof(AppController).GetMethod(
            "ApplyPopupScale", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private sealed class SessionPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) => Visible = true;
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public void SetQuerySelection(bool selected) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false) { }
        public void SetError(string message) { }
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => null;
        public bool ContainsScreenPoint(int x, int y) => false;
    }

    private sealed class Scope
    {
        public FakeFolderPanelView View { get; } = new();
        public FakeFolderPanelProbe Probe { get; } = new();
        public int Created { get; private set; }
        public FolderPanelController Panel { get; }

        public Scope()
        {
            // The panel now stays hidden unless the file window could actually
            // be parked beside it (unmovable/elevated dialogs stay hidden).
            // This harness proves key routing, not parking, so the placement
            // reports success — same shape as the panel's own tests.
            Panel = new FolderPanelController(
                () => { Created++; return View; }, Probe, () => 1.0,
                dialogPlacement: AlwaysPlaced.Instance);
        }
    }

    private sealed class AlwaysPlaced : IDialogBesidePanel
    {
        public static readonly AlwaysPlaced Instance = new();

        public bool Place(
            IntPtr dialog,
            double panelRightPx,
            double workLeftPx, double workTopPx,
            double workRightPx, double workBottomPx,
            double monitorScale,
            bool reclaimOffTarget = false) => true;

        public void Restore() { }

        public void KeepInFront(IntPtr dialog) => _ = dialog;

        public void ReleaseFront() { }
    }

    public void Dispose()
    {
        TestTeardown.DrainLogger();
    }

    private static void EnsureTestApplication() => TestApplication.Ensure();

    private static void RunOnSta(Action work, out Exception? error)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureTestApplication();
                work();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        bool joined = thread.Join(TimeSpan.FromSeconds(15));
        error = !joined ? new TimeoutException("STA work hung.") : captured;
    }

    private static AppController BuildController(
        SearchOrchestrator sessions, SearchPopup popup, Scope scope, SearchSettings? settings = null) =>
        BuildController(sessions, popup, scope.Panel, settings);

    private static AppController BuildController(
        SearchOrchestrator sessions,
        SearchPopup popup,
        FolderPanelController panel,
        SearchSettings? settings = null,
        DialogFolderSyncService? dialogSync = null,
        Action? persistSettings = null) =>
        new(
            Dispatcher.CurrentDispatcher,
            new KeyboardHookService(),
            new MouseHookService(),
            new ForegroundWatcherService(),
            new ExplorerContextService(),
            sessions,
            popup,
            settings ?? new SearchSettings(),
            dialogSync: dialogSync,
            folderPanel: panel,
            persistSettings: persistSettings);

    private static void Key(AppController controller, KeyboardEvent e) =>
        KeyMethod.Invoke(controller, new object[] { e });

    private static void Foreground(AppController controller, IntPtr hwnd) =>
        ForegroundMethod.Invoke(controller, new object[] { hwnd });

    private static void ApplyScale(AppController controller, double scale) =>
        ScaleMethod.Invoke(controller, new object[] { scale });

    private static void Click(AppController controller, int x, int y, MouseButton button = MouseButton.Left) =>
        ClickMethod.Invoke(
            controller, new object[] { new MouseClickEvent(x, y, button) });

    private static bool Swallow(AppController controller, int vk) =>
        (bool)SwallowMethod.Invoke(
            controller, new object[] { new KeyPress(vk, false, false, false) })!;

    [Fact]
    public void Key_PanelOwns_UpDownEnter_DoNotStartASession()
    {
        bool stillOwning = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.AcquireKeyboard();

            Key(controller, KeyboardEvent.FromVirtualKey(0x26));
            Key(controller, KeyboardEvent.FromVirtualKey(0x28));
            Key(controller, KeyboardEvent.FromVirtualKey(0x0D));

            stillOwning = scope.Panel.OwnsKeyboard;
            noSession = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(stillOwning);
        Assert.True(noSession);
    }

    [Fact]
    public void Key_PanelOwns_EscWithText_Clears_AndKeepsKeyboard()
    {
        bool cleared = false;
        bool stillOwning = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.AcquireKeyboard();
            scope.Panel.AppendChar('g');

            Key(controller, KeyboardEvent.FromVirtualKey(0x1B));

            cleared = !scope.Panel.HasQueryText && scope.Panel.Query.Length == 0;
            stillOwning = scope.Panel.OwnsKeyboard;
            noSession = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(cleared);
        Assert.True(stillOwning);
        Assert.True(noSession);
    }

    [Fact]
    public void Key_PanelOwns_EscEmpty_Releases_AndRoutesAsToday()
    {
        bool released = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.AcquireKeyboard();

            // Empty text: hands the keyboard back; idle Esc stays silent.
            Key(controller, KeyboardEvent.FromVirtualKey(0x1B));

            released = !scope.Panel.OwnsKeyboard;
            noSession = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(released);
        Assert.True(noSession);
    }

    [Fact]
    public void Key_PanelOwns_EscEmpty_WithLiveSession_Releases_AndEndsSessionAsToday()
    {
        // Release hands the keyboard back AND the key still routes: the live
        // search ends on the Esc fast path exactly as without the panel.
        bool released = false;
        bool sessionEnded = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            orch.StartSessionAsync(new IntPtr(0xC11C), @"C:\PanelRoute", 'a');
            scope.Panel.SetEnabled(true);
            scope.Panel.AcquireKeyboard();

            Key(controller, KeyboardEvent.FromVirtualKey(0x1B));

            released = !scope.Panel.OwnsKeyboard;
            sessionEnded = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(released);
        Assert.True(sessionEnded);
    }

    [Fact]
    public void Click_OutsidePanel_WithLiveSession_Releases_AndEndsSessionAsToday()
    {
        // An outside click hands the keyboard back AND still ends the live
        // search exactly as without the panel.
        bool released = false;
        bool sessionEnded = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup(), scope);
            orch.StartSessionAsync(new IntPtr(0xC11C), @"C:\PanelRoute", 'a');
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.Panel.AcquireKeyboard();
            scope.View.HitTest = (x, y) => false;

            Click(controller, 5, 5);

            released = !scope.Panel.OwnsKeyboard;
            sessionEnded = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(released);
        Assert.True(sessionEnded);
    }

    [Fact]
    public void Key_EditorOpen_Esc_CancelsPrompt_AndKeepsKeyboard()
    {
        bool cancelled = false;
        bool stillOwning = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.View.RaiseFavouritesManageRequested();
            if (!scope.Panel.EditorOpen)
                throw new InvalidOperationException("Editor did not open.");

            Key(controller, KeyboardEvent.FromVirtualKey(0x1B));

            cancelled = !scope.Panel.EditorOpen;
            stillOwning = scope.Panel.OwnsKeyboard;
            noSession = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(cancelled);
        Assert.True(stillOwning);
        Assert.True(noSession);
    }

    [Fact]
    public void Key_EditorOpen_Letter_AppendsToTheEditor()
    {
        bool appended = false;
        bool stillOwning = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.View.RaiseFavouritesManageRequested();
            if (!scope.Panel.EditorOpen)
                throw new InvalidOperationException("Editor did not open.");

            Key(controller, KeyboardEvent.FromVirtualKey(0x41));

            var editor = scope.View.Editors[^1];
            appended = editor.Open && editor.Text.Length > 0;
            stillOwning = scope.Panel.OwnsKeyboard;
            noSession = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(appended, "A letter while the prompt is open did not reach the editor.");
        Assert.True(stillOwning);
        Assert.True(noSession);
    }

    [Fact]
    public void Key_EditorOpen_BackspaceDeletes_DeleteClears()
    {
        bool edited = false;
        bool cleared = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.View.RaiseFavouritesManageRequested();
            scope.Panel.AppendChar('C');
            scope.Panel.AppendChar('D');

            Key(controller, KeyboardEvent.FromVirtualKey(0x08));
            edited = scope.View.Editors[^1].Text == "C";
            Key(controller, KeyboardEvent.FromVirtualKey(0x25));
            Key(controller, KeyboardEvent.FromVirtualKey(0x2E));
            cleared = scope.View.Editors[^1].Text == string.Empty;

            if (!scope.Panel.EditorOpen || !scope.Panel.OwnsKeyboard)
                throw new InvalidOperationException("prompt/ownership lost");
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(edited, "Backspace did not delete the last prompt character.");
        Assert.True(cleared, "Delete did not clear the prompt.");
    }

    [Fact]
    public void Swallow_EditorOpen_Letter_Swallowed_InPanelContext()
    {        bool swallowed = false;
        bool hadRoot = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            IntPtr root = foreground == IntPtr.Zero
                ? IntPtr.Zero
                : NativeMethods.GetRootWindow(foreground);
            hadRoot = root != IntPtr.Zero;
            if (!hadRoot)
                return;
            scope.Probe.OnProbe = _ => new FolderPanelPlacement(root, 0, 0, 1920, 1080, 1.0);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.View.RaiseFavouritesManageRequested();

            swallowed = Swallow(controller, 0x41);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(hadRoot, "The test needs a foreground window to prove the panel swallow.");
        Assert.True(swallowed);
    }

    [Fact]
    public void Click_OutsidePanel_Releases_InsidePanel_Keeps()
    {
        bool releasedOutside = false;
        bool keptInside = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup(), scope);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.Panel.AcquireKeyboard();
            scope.View.HitTest = (x, y) => x == 100 && y == 100;

            Click(controller, 100, 100);
            keptInside = scope.Panel.OwnsKeyboard;
            Click(controller, 5, 5);
            releasedOutside = !scope.Panel.OwnsKeyboard;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(keptInside);
        Assert.True(releasedOutside);
    }

    [Fact]
    public void Key_FilterOwns_BackspaceDeletesLastLetter_NotTheFileNameBox()
    {
        string query = "kept";
        bool stillOwning = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.Panel.AcquireKeyboard();
            scope.Panel.AppendChar('g');
            scope.Panel.AppendChar('s');

            Key(controller, KeyboardEvent.FromVirtualKey(0x08));
            query = scope.Panel.Query;
            Key(controller, KeyboardEvent.FromVirtualKey(0x08));
            Key(controller, KeyboardEvent.FromVirtualKey(0x08));
            stillOwning = scope.Panel.OwnsKeyboard && scope.Panel.Query.Length == 0;
            noSession = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.Equal("g", query);
        Assert.True(stillOwning, "An extra Backspace on an empty filter gave the keyboard back.");
        Assert.True(noSession, "Backspace started a search.");
    }

    [Fact]
    public void Swallow_PanelOwns_Backspace_Swallowed_InPanelContext()
    {
        bool swallowed = false;
        bool hadRoot = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            IntPtr root = foreground == IntPtr.Zero
                ? IntPtr.Zero
                : NativeMethods.GetRootWindow(foreground);
            hadRoot = root != IntPtr.Zero;
            if (!hadRoot)
                return;
            scope.Probe.OnProbe = _ => new FolderPanelPlacement(root, 0, 0, 1920, 1080, 1.0);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.Panel.AcquireKeyboard();

            swallowed = Swallow(controller, 0x08);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(hadRoot, "The test needs a foreground window to prove the panel swallow.");
        Assert.True(swallowed, "Backspace reached the file-name box.");
    }

    [Fact]
    public void Swallow_PanelOwns_TypingKey_Swallowed_InPanelContext()
    {
        bool swallowed = false;
        bool hadRoot = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope, settings);
            // Bind the panel context to the LIVE foreground root so the
            // hook gate can agree deterministically (existing precedent).
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            IntPtr root = foreground == IntPtr.Zero
                ? IntPtr.Zero
                : NativeMethods.GetRootWindow(foreground);
            hadRoot = root != IntPtr.Zero;
            if (!hadRoot)
                return;
            scope.Probe.OnProbe = _ => new FolderPanelPlacement(root, 0, 0, 1920, 1080, 1.0);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            scope.Panel.AcquireKeyboard();

            swallowed = Swallow(controller, 0x41);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(hadRoot, "The test needs a foreground window to prove the panel swallow.");
        Assert.True(swallowed);
    }

    [Fact]
    public void Swallow_PanelNotOwning_PassesThrough()
    {
        bool swallowed = true;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup(), scope);
            swallowed = Swallow(controller, 0x41);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.False(swallowed);
    }

    [Fact]
    public void FeatureOff_KeyboardPipeline_MakesZeroPanelCalls()
    {
        // With the feature OFF the app is today's app: keys and clicks flow
        // exactly as before and neither create the view nor consult the
        // probe. Up with no session is deterministically a no-op.
        int probeCalls = -1;
        int created = -1;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup(), scope);

            Key(controller, KeyboardEvent.FromVirtualKey(0x26));
            Click(controller, 5, 5);

            probeCalls = scope.Probe.Calls;
            created = scope.Created;
            noSession = !orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.Equal(0, probeCalls);
        Assert.Equal(0, created);
        Assert.True(noSession);
    }

    [Fact]
    public void Toggle_Click_Flips_Persists_EnablesPanel_AndPaintsPill()
    {
        // The lens row click is the composition-root wire: flip the saved
        // choice, persist it once, repaint the pill, show/enable the panel.
        bool firstFlipOk = false;
        bool secondFlipOk = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            int persists = 0;
            var popup = new SearchPopup();
            using var controller = BuildController(
                orch, popup, scope.Panel, settings, persistSettings: () => persists++);
            var row = (MenuItem)popup.FindName("FolderPanelItem")!;
            var pill = (TextBlock)popup.FindName("FolderPanelPillText")!;

            row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            firstFlipOk = settings.FolderPanel.Enabled && persists == 1
                && scope.Panel.Enabled && pill.Text == "ON";

            row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            secondFlipOk = !settings.FolderPanel.Enabled && persists == 2
                && !scope.Panel.Enabled && pill.Text == "OFF";
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(firstFlipOk, "Turn-on click did not flip/persist/enable/paint.");
        Assert.True(secondFlipOk, "Turn-off click did not flip/persist/disable/paint.");
    }

    [Fact]
    public void Construction_AppliesSavedOn_EnablesPanel_AndPaintsPill()
    {
        // Restart path: the saved ON must enable the panel and paint the
        // pill before any click.
        bool applied = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup, scope.Panel, settings);
            var pill = (TextBlock)popup.FindName("FolderPanelPillText")!;

            applied = scope.Panel.Enabled && pill.Text == "ON";
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(applied, "Saved ON was not applied at construction.");
    }

    [Fact]
    public void Foreground_Picker_ShowsPanel_ThroughTheController()
    {
        // The foreground event is the only show path in production; dropping
        // the Observe forward leaves the panel never shown.
        bool shown = false;
        int probes = 0;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope.Panel, settings);

            Foreground(controller, new IntPtr(0x7A11));

            probes = scope.Probe.Calls;
            shown = scope.View.Shown.Count == 1;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.Equal(1, probes);
        Assert.True(shown, "The panel did not show on the foreground event.");
    }

    [Fact]
    public void Foreground_OwnProcessWindow_FollowsTheOwnWindowRule()
    {
        // Browse on a Global Search page opens OUR Open window. The panel
        // must still follow it, so an own-process foreground has to reach
        // ObserveOwnWindow instead of being skipped (owner report 2026-11-16).
        // The second look tells the two rules apart: a plain Observe would
        // HIDE the panel on a non-picker look, while the own-window rule
        // leaves a panel it did not start alone (the lens menu case).
        bool shown = false;
        bool kept = false;
        int created = 0;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(orch, new SearchPopup(), scope.Panel, settings);
            var own = new Window();
            try
            {
                IntPtr ownHwnd = new System.Windows.Interop.WindowInteropHelper(own).EnsureHandle();

                Foreground(controller, ownHwnd);
                created = scope.Created;
                shown = scope.View.Shown.Count == 1;

                scope.Probe.OnProbe = _ => null;
                Foreground(controller, ownHwnd);
                kept = ((IFolderPanelView)scope.View).IsVisible;
            }
            finally
            {
                own.Close();
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.Equal(1, created);
        Assert.True(shown, "Our own picker's foreground did not reach the panel.");
        Assert.True(kept, "A second own-window look hid the panel (plain Observe was used).");
    }

    [Fact]
    public void PopupScale_Change_ReanchorsPanel_AndPersists()
    {
        bool scaled = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            int persists = 0;
            // The panel must read the settings scale (production wiring), so
            // the shared scale change is observable on the view.
            var panel = new FolderPanelController(
                () => scope.View, scope.Probe, () => settings.PopupScale);
            using var controller = BuildController(
                orch, new SearchPopup(), panel, settings,
                persistSettings: () => persists++);
            Foreground(controller, new IntPtr(0x7A11));
            if (scope.View.Shown.Count != 1)
                throw new InvalidOperationException("panel did not show first");

            ApplyScale(controller, 0.8);

            scaled = settings.PopupScale == 0.8
                && persists == 1
                && scope.View.Scales.Contains(0.8)
                && scope.View.Shown.Count == 2;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(scaled, "The scale change did not persist/re-scale/re-anchor the panel.");
    }

    [Fact]
    public void ExplorerVisit_Enabled_FeedsPanelHistory_AndPersists_ThroughTheApp()
    {
        bool wired = false;
        RunOnSta(() =>
        {
            using var temp = new TempFolder();
            var history = new FolderPanelHistory();
            int persists = 0;
            var panel = new FolderPanelController(
                () => new FakeFolderPanelView(), new FakeFolderPanelProbe(), () => 1.0,
                history: history, persist: () => persists++);
            var sync = new DialogFolderSyncService();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            using var controller = BuildController(
                orch, new SearchPopup(), panel, settings, dialogSync: sync);

            Assert.True(sync.NoteExplorerFolder(temp.Path));

            wired = history.Entries.Count == 1
                && history.Entries[0] == temp.Normalized
                && persists == 1;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(wired, "An Explorer visit did not reach panel history through the app wiring.");
    }

    [Fact]
    public void PanelOptionsClick_OpensSharedLensMenu_WithoutAcquiringKeyboard()
    {
        // The panel lens button dispatches to the ONE lens menu owned by the
        // search popup: the click opens that menu and never takes the filter
        // keyboard.
        bool opened = false;
        bool owning = true;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup, scope.Panel, settings);
            scope.Panel.SetEnabled(true);
            scope.Panel.Observe(new IntPtr(0xF07D));
            if (scope.Created != 1)
                throw new InvalidOperationException("panel view was not created");

            scope.View.RaiseOptionsClicked();

            var lensButton = (Button)popup.FindName("ModeButton")!;
            opened = lensButton.ContextMenu.IsOpen;
            owning = scope.Panel.OwnsKeyboard;
            try { lensButton.ContextMenu.IsOpen = false; } catch { }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(opened, "The panel lens click did not open the shared lens menu.");
        Assert.False(owning, "The panel lens click took the filter keyboard.");
    }

    [Fact]
    public void Key_PanelOwns_MenuOpen_Esc_ClosesMenuOnly_AndKeepsFilter()
    {
        // Menu-first Esc while the panel owns the keyboard: the shared lens
        // menu closes, the filter text and keyboard ownership survive (no
        // ClearText, no Release).
        bool menuClosed = false;
        bool textKept = false;
        bool owningKept = false;
        bool noSession = false;
        RunOnSta(() =>
        {
            var scope = new Scope();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            var settings = new SearchSettings();
            settings.FolderPanel.Enabled = true;
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup, scope.Panel, settings);
            try
            {
                scope.Panel.SetEnabled(true);
                scope.Panel.Observe(new IntPtr(0xF07D));
                scope.Panel.AcquireKeyboard();
                scope.Panel.AppendChar('g');
                popup.OpenOptionsMenu();
                if (!popup.IsMenuOpen)
                    throw new InvalidOperationException("menu did not open");

                Key(controller, KeyboardEvent.FromVirtualKey(0x1B));

                menuClosed = !popup.IsMenuOpen;
                textKept = scope.Panel.HasQueryText && scope.Panel.Query == "g";
                owningKept = scope.Panel.OwnsKeyboard;
                noSession = !orch.IsSessionActive;
            }
            finally
            {
                try { popup.CloseMenu(); } catch { }
                try { popup.Close(); } catch { }
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(menuClosed, "Esc did not close the lens menu.");
        Assert.True(textKept, "Esc with the menu open cleared the panel filter.");
        Assert.True(owningKept, "Esc with the menu open released the panel keyboard.");
        Assert.True(noSession, "Esc started a search.");
    }

    [Fact]
    public void ExplorerVisit_Disabled_WritesNothing_ThroughTheApp()
    {
        // OFF means OFF: the existing visit rule still records for Quick
        // Switch, but panel history and the settings write stay untouched.
        bool inert = false;
        RunOnSta(() =>
        {
            using var temp = new TempFolder();
            var history = new FolderPanelHistory();
            int persists = 0;
            var panel = new FolderPanelController(
                () => new FakeFolderPanelView(), new FakeFolderPanelProbe(), () => 1.0,
                history: history, persist: () => persists++);
            var sync = new DialogFolderSyncService();
            var sessionPopup = new SessionPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(@"C:\PanelRoute", "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(
                orch, new SearchPopup(), panel, new SearchSettings(), dialogSync: sync);

            Assert.True(sync.NoteExplorerFolder(temp.Path));

            inert = history.Entries.Count == 0 && persists == 0;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(inert, "The disabled panel recorded or wrote a visit.");
    }
}
