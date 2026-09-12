using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// AppController adapter contract: the controller owns no decisions (routing
/// lives in the pure policies, covered elsewhere) but it owns two guards the
/// policies cannot see — idle clicks never dismiss, and clicks into the open
/// lens settings menu never dismiss — plus the production composition root
/// (<c>CreateDefault</c>). The click entry point is private by necessity (its
/// only production caller is the global mouse hook, which can never run in a
/// test), so these tests invoke it via reflection; the menu-open case drives
/// the REAL popup menu so the guard is pinned end to end, not assumed.
/// Fixture shape mirrors the dismissal/query suites (instant search + inline
/// invoker + fake popup + LoggerSerial); the real <c>SearchPopup</c> lives on
/// a dedicated STA thread per the render-test precedent (it stays hidden, so
/// every point hit-tests as outside — exactly the outside-click case).
/// </summary>
[Collection("LoggerSerial")]
public sealed class AppControllerTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xC11C);
    private const string Folder = @"C:\ControllerClick";

    private static readonly MethodInfo ClickMethod =
        typeof(AppController).GetMethod(
            "HandleMouseClick", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo ForegroundMethod =
        typeof(AppController).GetMethod(
            "HandleForeground", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private sealed class InstantSearch : ISearchService
    {
        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>(
                new[] { new SearchResult("alpha.txt", Folder + "\\alpha.txt", false) });
    }

    private sealed class InlineInvoker : IUiInvoker
    {
        public Task<bool> InvokeAsync(Func<bool> render) => Task.FromResult(render());
    }

    private sealed class VisibilityPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder) => Visible = true;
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

    private sealed class MemorySink : IAppLogSink
    {
        private readonly object _gate = new();
        private readonly List<AppLogEvent> _events = new();
        public void Emit(AppLogEvent e) { lock (_gate) { _events.Add(e); } }
        public List<AppLogEvent> Snapshot() { lock (_gate) { return new List<AppLogEvent>(_events); } }
    }

    public void Dispose()
    {
        try
        {
            AppLogger.Configure(null, AppLogLevel.Information);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (AppLogger.PendingCount > 0 && DateTime.UtcNow < deadline)
                Thread.Sleep(20);
            AppLogger.ResetCounters();
        }
        catch { }
    }

    private static void EnsureTestApplication() => TestApplication.Ensure();

    /// <summary>Runs <paramref name="work"/> on an STA thread (WPF owners only).</summary>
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
        SearchOrchestrator sessions, SearchPopup popup, SearchSettings? settings = null) =>
        new(
            Dispatcher.CurrentDispatcher,
            new KeyboardHookService(),
            new MouseHookService(),
            new ForegroundWatcherService(),
            new ExplorerContextService(),
            sessions,
            popup,
            settings ?? new SearchSettings());

    private static SearchOrchestrator StartSession(VisibilityPopup popup)
    {
        var orch = new SearchOrchestrator(new InstantSearch(), popup, new InlineInvoker());
        // Instant search + inline invoker render synchronously: the session
        // is active before this returns — no awaits, no races.
        orch.StartSessionAsync(Hwnd, Folder, 'a');
        return orch;
    }

    private static void Click(AppController controller, int x, int y, MouseButton button = MouseButton.Left) =>
        ClickMethod.Invoke(
            controller, new object[] { new MouseClickEvent(x, y, button) });

    private static void Foreground(AppController controller, IntPtr hwnd) =>
        ForegroundMethod.Invoke(controller, new object[] { hwnd });

    [Fact]
    public void Click_WhenIdle_SilentNoOp()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        bool stillIdle = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup());
            Click(controller, 10, 10);
            stillIdle = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(stillIdle);
    }

    [Fact]
    public void Click_OutsidePopup_EndsActiveSession()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        // The real popup stays hidden, so every point hit-tests as outside.
        bool ended = false;
        bool popupHidden = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            using var controller = BuildController(orch, new SearchPopup());
            Click(controller, 5000, 5000);
            ended = !orch.IsSessionActive;
            popupHidden = !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(ended);
        Assert.True(popupHidden);
    }

    [Fact]
    public void Click_WhenLensMenuOpen_KeepsSession()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        // Drives the real menu button: _menuOpen flips synchronously in the
        // click handler, so the guard below is proven, not assumed.
        bool survived = false;
        bool menuWasOpen = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup);
            var button = (Button)popup.FindName("ModeButton")!;
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            menuWasOpen = popup.IsMenuOpen;
            try
            {
                Click(controller, 5000, 5000);
                survived = orch.IsSessionActive;
            }
            finally
            {
                button.ContextMenu.IsOpen = false;
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(menuWasOpen);
        Assert.True(survived);
    }

    [Fact]
    public void Click_RightButtonOutside_KeepsSession()
    {
        // Right-clicks never dismiss (they open context menus, notably the
        // tray icon's own — the button-down lands before any menu opens, so
        // a menu-open guard alone would be too late). A foreign menu still
        // ends the session via the foreground watcher when it takes focus.
        bool survived = false;
        bool popupVisible = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            using var controller = BuildController(orch, new SearchPopup());
            Click(controller, 5000, 5000, MouseButton.Right);
            survived = orch.IsSessionActive;
            popupVisible = sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(survived);
        Assert.True(popupVisible);
    }

    [Fact]
    public void Click_LeftOutsideWhileTrayMenuOpen_KeepsSession()
    {
        // Clicks on our own tray menu (e.g. reaching for Exit) belong to the
        // app being used — same exemption as the lens settings menu.
        bool survived = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            using var controller = BuildController(orch, new SearchPopup());
            var flag = typeof(AppController).GetField(
                "_trayMenuOpen", BindingFlags.NonPublic | BindingFlags.Instance)!;
            try
            {
                flag.SetValue(controller, true);
                Click(controller, 5000, 5000, MouseButton.Left);
                survived = orch.IsSessionActive;
            }
            finally
            {
                flag.SetValue(controller, false);
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(survived);
    }

    [Fact]
    public void Foreground_ForeignWindow_EndsActiveSession()
    {
        // Alt+Tab / taskbar switch: the foreground root is no longer the
        // session window, so the session must end. Pins the controller's
        // foreground path end to end (the watcher's ungated dispatch is
        // covered by ForegroundWatcherTests).
        bool ended = false;
        bool popupHidden = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            using var controller = BuildController(orch, new SearchPopup());
            Foreground(controller, new IntPtr(0x7A11));
            ended = !orch.IsSessionActive;
            popupHidden = !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(ended);
        Assert.True(popupHidden);
    }

    [Fact]
    public void Foreground_WhenIdle_SilentNoOp()
    {
        bool stillIdle = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup());
            Foreground(controller, new IntPtr(0x7A11));
            stillIdle = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(stillIdle);
    }

    [Fact]
    public void Warmup_EnsureWarm_IsNotASession()
    {
        // Idle startup must GPU-warm the HWND without opening a search
        // session (adapter IsVisible stays false; UIA id stays empty).
        bool sessionHidden = false;
        bool adapterHidden = false;
        string id = "unset";
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(), sessionPopup, new InlineInvoker());
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup);
            typeof(AppController).GetMethod(
                    "Warmup", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(controller, null);
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            sessionHidden = !popup.IsSessionVisible && !orch.IsSessionActive;
            adapterHidden = !new SearchPopupAdapter(popup).IsVisible;
            id = AutomationProperties.GetAutomationId(popup);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(sessionHidden);
        Assert.True(adapterHidden);
        Assert.True(string.IsNullOrEmpty(id), $"id=[{id}]");
    }

    [Fact]
    public void TrayAndLens_StartOnLogin_MatchShortcutFile()
    {
        // Read-only: both menus paint from the Startup-folder file. This
        // never toggles the real shortcut (tests must not write shell:startup).
        bool trayMatches = false;
        bool lensMatches = false;
        string diag = string.Empty;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(), sessionPopup, new InlineInvoker());
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup);
            var tray = (System.Windows.Forms.NotifyIcon)typeof(AppController)
                .GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(controller)!;
            var item = tray.ContextMenuStrip!.Items
                .OfType<System.Windows.Forms.ToolStripMenuItem>()
                .First(i => i.Name == "StartOnLogin");
            bool fileOn = StartupShortcutService.IsEnabled;
            var pill = (TextBlock)popup.FindName("StartOnLoginPillText")!;
            var menuItem = (System.Windows.Controls.MenuItem)popup.FindName("StartOnLoginItem")!;
            string id = AutomationProperties.GetAutomationId(menuItem);
            trayMatches = item.Checked == fileOn && item.Text == "Start on login";
            lensMatches = pill.Text == (fileOn ? "ON" : "OFF")
                && id == "ExplorerTypeSearch.StartOnLogin";
            diag = $"fileOn={fileOn} checked={item.Checked} pill={pill.Text} id={id}";
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
        Assert.True(trayMatches, diag);
        Assert.True(lensMatches, diag);
    }

    [Fact]
    public void Ctor_NullDispatcher_Throws()
    {
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(), sessionPopup, new InlineInvoker());
            Assert.Throws<ArgumentNullException>(() => new AppController(
                null!,
                new KeyboardHookService(),
                new MouseHookService(),
                new ForegroundWatcherService(),
                new ExplorerContextService(),
                orch,
                new SearchPopup()));
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
    }

    [Fact]
    public void CreateDefault_ThenDispose_WiresGraph()
    {
        // Pins the production composition root (every collaborator wired,
        // settings fail-soft loaded) and the full teardown path. Never
        // calls Start: no global hook is installed by this test.
        bool wired = false;
        RunOnSta(() =>
        {
            using var controller = AppController.CreateDefault(Dispatcher.CurrentDispatcher);
            var host = typeof(AppController)
                .GetField("_host", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(controller);
            wired = controller is not null && host is EverythingHostService;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(wired);
    }
}
