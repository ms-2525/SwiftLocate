using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// AppController adapter contract: the controller owns no decisions (routing
/// lives in the pure policies, covered elsewhere) but it owns two guards the
/// policies cannot see — idle clicks never dismiss, and clicks on our own
/// chrome (lens menu, Features pop, tray menu — recognized by owning PID via
/// WindowFromPoint, never by menu-open flags) never dismiss — plus the
/// production composition root (<c>CreateDefault</c>). The click entry point is private by necessity (its
/// only production caller is the global mouse hook, which can never run in a
/// test), so these tests invoke it via reflection; the menu-open case drives
/// the REAL popup menu so the chrome recognition is proven, not assumed.
/// Fixture shape mirrors the dismissal/query suites (shared fakes from
/// TestFakes plus a local visibility popup + LoggerSerial); the real <c>SearchPopup</c> lives on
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

    private static readonly MethodInfo KeyMethod =
        typeof(AppController).GetMethod(
            "HandleKey", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static readonly MethodInfo SwallowMethod =
        typeof(AppController).GetMethod(
            "ShouldSwallowOnHookThread", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private sealed class VisibilityPopup : ISearchPopup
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

    public void Dispose()
    {
        TestTeardown.DrainLogger();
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
        SearchOrchestrator sessions, SearchPopup popup, SearchSettings? settings = null,
        IEverythingHost? host = null,
        Func<IntPtr, int, int, bool>? fileTypeClick = null) =>
        new(
            Dispatcher.CurrentDispatcher,
            new KeyboardHookService(),
            new MouseHookService(),
            new ForegroundWatcherService(),
            new ExplorerContextService(),
            sessions,
            popup,
            settings ?? new SearchSettings(),
            host: host,
            fileTypeClick: fileTypeClick,
            persistSettings: () => { }); // never write the owner's real settings.json

    private static SearchOrchestrator StartSession(VisibilityPopup popup)
    {
        var orch = new SearchOrchestrator(new InstantSearch(Folder, "alpha.txt"), popup, new InlineInvoker());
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

    private static void Key(AppController controller, KeyboardEvent e) =>
        KeyMethod.Invoke(controller, new object[] { e });

    private static bool Swallow(AppController controller) =>
        (bool)SwallowMethod.Invoke(
            controller, new object[] { new KeyPress(0x41, false, false, false) })!;

    [Fact]
    public void Key_ActiveSessionUnmodifiedEsc_EndsSessionWithoutVerification()
    {
        // ESC FAST PATH: an unmodified Esc with a live session ends it with
        // zero verification (no UIA/COM) — the session dies and the popup
        // hides on the same call.
        bool ended = false;
        bool popupHidden = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            using var controller = BuildController(orch, new SearchPopup());
            Key(controller, KeyboardEvent.FromVirtualKey(0x1B));
            ended = !orch.IsSessionActive;
            popupHidden = !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(ended);
        Assert.True(popupHidden);
    }

    [Fact]
    public void Key_MenuOpen_Esc_ClosesMenuOnly_AndKeepsTheSession()
    {
        // Menu-first Esc: the open lens menu closes, the live search (and
        // its popup) survives. Boundary: menu closed + Esc still ends the
        // session (pinned by Key_ActiveSessionUnmodifiedEsc above).
        bool menuClosed = false;
        bool sessionKept = false;
        bool popupKept = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup);
            try
            {
                popup.OpenOptionsMenu();
                if (!popup.IsMenuOpen)
                    throw new InvalidOperationException("menu did not open");
                Key(controller, KeyboardEvent.FromVirtualKey(0x1B));
                menuClosed = !popup.IsMenuOpen;
                sessionKept = orch.IsSessionActive;
                popupKept = sessionPopup.Visible;
            }
            finally
            {
                try { popup.CloseMenu(); } catch { }
                try { popup.Close(); } catch { }
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(menuClosed, "Esc did not close the lens menu.");
        Assert.True(sessionKept, "Esc with the menu open ended the session.");
        Assert.True(popupKept, "Esc with the menu open hid the search popup.");
    }

    [Fact]
    public void Key_FilePickerMenuOpen_Esc_Swallowed_AndKeepsSessionAndDialog()
    {
        // File-picker Esc with the menu open: the hook swallows (the dialog
        // never sees Cancel) and the dispatcher closes the menu only — the
        // session survives so the dialog stays exactly where it was.
        bool swallowed = false;
        bool menuClosed = false;
        bool sessionKept = false;
        bool hadForeground = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup);
            try
            {
                IntPtr root = TestForeground.Root();
                hadForeground = root != IntPtr.Zero;
                if (!hadForeground)
                    return;
                orch.StartSessionAsync(root, Folder, 'a', kind: SearchSessionKind.FilePicker);
                popup.OpenOptionsMenu();
                if (!popup.IsMenuOpen)
                    throw new InvalidOperationException("menu did not open");
                // Foreground belongs to the menu (own PID) here, never the
                // dialog — the old foreground-gated read passed Esc through.
                swallowed = SwallowKey(controller, 0x1B);
                Key(controller, KeyboardEvent.FromVirtualKey(0x1B));
                menuClosed = !popup.IsMenuOpen;
                sessionKept = orch.IsSessionActive;
            }
            finally
            {
                try { popup.CloseMenu(); } catch { }
                try { popup.Close(); } catch { }
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(hadForeground, "The test needs a foreground window to prove the menu Esc swallow.");
        Assert.True(swallowed, "Menu-open Esc reached the file dialog (Cancel).");
        Assert.True(menuClosed, "Esc did not close the lens menu.");
        Assert.True(sessionKept, "Esc with the menu open ended the picker session.");
    }

    [Fact]
    public void Key_IdleStampedEsc_StaysSilentAndIdle()
    {
        // Idle Esc (even with a real hook timestamp) never starts anything,
        // never shows anything, never throws — whatever the live foreground
        // window happens to be during the run.
        bool stillIdle = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup());
            Key(controller, KeyboardEvent.FromVirtualKey(0x1B, hookTimestamp: Stopwatch.GetTimestamp()));
            stillIdle = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(stillIdle);
    }

    [Fact]
    public void HookSwallow_IdleOrOffWindow_FailsOpen()
    {
        // F-006 closure: the hook's swallow predicate must pass the key
        // through when no session is active AND when the session's window is
        // not the foreground root. A window switch (dialog/app takes
        // foreground) races the queued dismissal, so the first keystrokes in
        // the newly focused window must never be eaten. The live same-window
        // swallow case needs a real global hook + real foreground window:
        // owner E2E, like every hook behaviour (see HookLifecycleTests).
        bool idleSwallow = true;
        bool offWindowSwallow = true;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup());
            idleSwallow = Swallow(controller);
            // Session bound to a handle that cannot be the live foreground
            // root: the gate must fail open (pass through), never swallow.
            orch.StartSessionAsync(new IntPtr(0xDEADBEEF), Folder, 'a');
            offWindowSwallow = Swallow(controller);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.False(idleSwallow);
        Assert.False(offWindowSwallow);
    }

    [Fact]
    public void HookSwallow_FilePickerEsc_IsKeptFromTheDialog()
    {
        // Explorer Esc still passes (Explorer already cancels type-ahead).
        // The same Esc during an Open/Save search is swallowed, because the
        // dialog would close. The session is bound to whatever window is in
        // front during the test so the foreground gate can agree.
        bool idleEsc = true;
        bool explorerEsc = true;
        bool pickerEsc = false;
        bool hadForeground = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            using var controller = BuildController(orch, new SearchPopup());
            idleEsc = SwallowKey(controller, 0x1B);
            IntPtr root = TestForeground.Root();
            hadForeground = root != IntPtr.Zero;
            if (!hadForeground)
                return;
            orch.StartSessionAsync(root, Folder, 'a');
            explorerEsc = SwallowKey(controller, 0x1B);
            orch.CancelSession(SessionEndReasons.Esc);
            orch.StartSessionAsync(root, Folder, 'a', kind: SearchSessionKind.FilePicker);
            pickerEsc = SwallowKey(controller, 0x1B);
            orch.CancelSession(SessionEndReasons.Esc);
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.False(idleEsc);
        Assert.True(hadForeground, "The test needs a foreground window to prove Esc is swallowed.");
        Assert.False(explorerEsc);
        Assert.True(pickerEsc);
    }

    private static bool SwallowKey(AppController controller, int virtualKey) =>
        (bool)SwallowMethod.Invoke(
            controller, new object[] { new KeyPress(virtualKey, false, false, false) })!;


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
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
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
    public void Click_WhenLensMenuOpen_OutsideClick_EndsSession()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        // Drives the real menu button: _menuOpen flips synchronously in the
        // click handler. Click-away while the menu shows must still end the
        // session (the hook fires before WPF auto-closes the menu — the old
        // unconditional IsMenuOpen guard stranded it). Menu-interior clicks
        // stay exempt via own-PID chrome recognition (pinned by the
        // foreground own-chrome test below).
        bool ended = false;
        bool menuWasOpen = false;
        bool menuClosed = false;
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
                ended = !orch.IsSessionActive;
                menuClosed = !popup.IsMenuOpen;
            }
            finally
            {
                button.ContextMenu.IsOpen = false;
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(menuWasOpen);
        Assert.True(ended);
        Assert.True(menuClosed, "dismissal must close the orphan lens menu");
    }

    [Theory]
    [InlineData(true, true, false)]   // own chrome is never attention loss
    [InlineData(true, false, true)]   // a foreign dialog ends the session
    [InlineData(false, true, false)]  // not a dialog
    [InlineData(false, false, false)]
    public void IsAttentionLoss_OwnChromeIsNeverAttentionLoss(
        bool isDialog, bool ownProcess, bool expected)
    {
        // The branch that ends a live session on a key when the foreground is
        // not a picker. Own chrome (lens menu, Features card, Snippets page,
        // own Browse picker) must leave the session alone; a foreign dialog
        // still ends it. The real foreground-window case is owner E2E, like
        // every hook/foreground behaviour.
        Assert.Equal(expected, AppController.IsAttentionLoss(isDialog, ownProcess));
    }

    [Fact]
    public void Click_OnTheFileTypeBox_KeepsTheSearch_OtherClicksCloseIt()
    {
        bool kept = false;
        bool ended = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            orch.StartSessionAsync(Hwnd, Folder, 'a', kind: SearchSessionKind.FilePicker);
            using var controller = BuildController(
                orch, new SearchPopup(), fileTypeClick: (_, x, _) => x == 42);
            Click(controller, 42, 10);
            kept = orch.IsSessionActive && sessionPopup.Visible;
            Click(controller, 9, 9);
            ended = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(kept);
        Assert.True(ended);
    }

    [Fact]
    public void Click_WhileExplorerSearchIsOpen_StillClosesIt()
    {
        bool ended = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            using var controller = BuildController(
                orch, new SearchPopup(), fileTypeClick: (_, _, _) => true);
            Click(controller, 42, 10);
            ended = !orch.IsSessionActive && !sessionPopup.Visible;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(ended);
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
    public void Click_LeftOutsideWhileTrayMenuOpen_EndsSession()
    {
        // Click-away with the tray menu open still ends the session: only
        // clicks landing on our own chrome (own PID via WindowFromPoint)
        // are exempt — a foreign point dismisses even though the menu flag
        // is set (same stuck-session shape as the lens menu).
        bool ended = false;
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
                ended = !orch.IsSessionActive;
            }
            finally
            {
                flag.SetValue(controller, false);
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(ended);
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
    public void Foreground_WhenLensMenuOpen_Foreign_EndsSession()
    {
        // Alt+Tab with the lens menu showing must still end the session:
        // only own-chrome foreground (our PID) is exempt — a foreign root
        // dismisses even though the menu flag is set (the stuck-session bug).
        bool ended = false;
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
                Foreground(controller, new IntPtr(0x7A11));
                ended = !orch.IsSessionActive;
            }
            finally
            {
                button.ContextMenu.IsOpen = false;
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(menuWasOpen);
        Assert.True(ended);
    }

    [Fact]
    public void Foreground_OwnPopupHandle_KeepsSession()
    {
        // Our own popup taking foreground is interacting with the search
        // app, never attention loss — session survives (lens menu open or
        // not; here without the menu, the menu-open variant is covered by
        // the chrome-PID path in production).
        bool survived = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = StartSession(sessionPopup);
            var popup = new SearchPopup();
            using var controller = BuildController(orch, popup);
            IntPtr own = new System.Windows.Interop.WindowInteropHelper(popup).EnsureHandle();
            Foreground(controller, own);
            survived = orch.IsSessionActive;
        }, out var error);

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(survived);
    }

    [Fact]
    public void Foreground_WhenIdle_SilentNoOp()
    {
        bool stillIdle = false;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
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
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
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
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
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
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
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

    /// <summary>
    /// Everything-row restart wiring (owner decision 2026-09-15): the popup
    /// only dispatches; the controller checks the host probe, paints the
    /// transient restart sentence first (visible while the engine is down)
    /// and asks the HOST once. No session is required and no process is
    /// started from here.
    /// </summary>
    [Fact]
    public void Restart_EverythingRowClick_RestartsOnce_AndPaintsFeedback()
    {
        bool restarted = false;
        bool painted = false;
        bool menuClosed = false;
        string diag = string.Empty;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            var popup = new SearchPopup();
            var host = new RecordingHost();
            using var controller = BuildController(orch, popup, host: host);

            var item = (MenuItem)popup.FindName("EverythingStatusItem")!;
            var status = (TextBlock)popup.FindName("StatusText")!;
            // Prod path: the lens menu only exists while the popup is shown.
            popup.ShowFor(IntPtr.Zero, "C:\\");
            host.RestartGate = new TaskCompletionSource<bool>();
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            painted = status.Text == "Restarting Everything…";
            host.RestartGate.SetResult(true);
            for (int i = 0; i < 5; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

            restarted = host.Restarts == 1;
            menuClosed = !popup.IsMenuOpen;
            diag = $"restarts={host.Restarts} during=[{painted}] status=[{status.Text}] menuOpen={popup.IsMenuOpen}";
            painted = painted && status.Text != "Restarting Everything…";
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
        Assert.True(restarted, diag);
        Assert.True(painted, diag);
        Assert.True(menuClosed, diag);
    }

    /// <summary>
    /// Stopped engine click (owner decision 2026-09-16): the controller
    /// paints "Starting…" first, then starts the engine once through the
    /// explicit Menu trigger. A missing engine is the dead-click case
    /// (separate test).
    /// </summary>
    [Fact]
    public void Start_NotRunning_StartsOnce_AndPaintsFeedback()
    {
        bool started = false;
        bool painted = false;
        string diag = string.Empty;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            var popup = new SearchPopup();
            var host = new RecordingHost { ProbeStatus = EverythingHostStatus.InstalledStopped };
            using var controller = BuildController(orch, popup, host: host);

            var item = (MenuItem)popup.FindName("EverythingStatusItem")!;
            var status = (TextBlock)popup.FindName("StatusText")!;
            popup.ShowFor(IntPtr.Zero, "C:\\");
            host.StartGate = new TaskCompletionSource<EverythingHostStatus>();
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            painted = status.Text == "Starting Everything…";
            host.StartGate.SetResult(EverythingHostStatus.Running);
            for (int i = 0; i < 5; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

            started = host.Ensures == 1 && host.Restarts == 0;
            diag = $"ensures={host.Ensures} restarts={host.Restarts} during=[{painted}] status=[{status.Text}]";
            painted = painted && status.Text != "Starting Everything…";
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
        Assert.True(started, diag);
        Assert.True(painted, diag);
    }

    /// <summary>
    /// Missing engine click: a dead click — nothing to start, no paint, the
    /// host is never asked (the row already reads "Not installed · Need x64").
    /// </summary>
    [Fact]
    public void Start_NotInstalled_NoFeedback_NoHostAsk()
    {
        bool asked = false;
        bool painted = false;
        string diag = string.Empty;
        RunOnSta(() =>
        {
            var sessionPopup = new VisibilityPopup();
            using var orch = new SearchOrchestrator(
                new InstantSearch(Folder, "alpha.txt"), sessionPopup, new InlineInvoker());
            var popup = new SearchPopup();
            var host = new RecordingHost { ProbeStatus = EverythingHostStatus.NotInstalled };
            using var controller = BuildController(orch, popup, host: host);

            var item = (MenuItem)popup.FindName("EverythingStatusItem")!;
            var status = (TextBlock)popup.FindName("StatusText")!;
            popup.ShowFor(IntPtr.Zero, "C:\\");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            asked = host.Ensures == 1 || host.Restarts == 1;
            painted = status.Text.Contains("Starting", StringComparison.Ordinal)
                || status.Text.Contains("Restarting", StringComparison.Ordinal);
            diag = $"ensures={host.Ensures} restarts={host.Restarts} status=[{status.Text}]";
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
        Assert.False(asked, diag);
        Assert.False(painted, diag);
    }

    /// <summary>Host double: records restart/start asks, answers from a switch.</summary>
    private sealed class RecordingHost : IEverythingHost
    {
        public int Restarts;
        public int Ensures;
        public bool RestartAccepted = true;
        public EverythingHostStatus ProbeStatus = EverythingHostStatus.Running;
        public TaskCompletionSource<bool>? RestartGate;
        public TaskCompletionSource<EverythingHostStatus>? StartGate;

        public EverythingHostStatus Probe() => ProbeStatus;

        public Task<EverythingHostStatus> EnsureRunningAsync(
            EverythingStartTrigger trigger, CancellationToken cancellationToken)
        {
            Ensures++;
            return StartGate is null
                ? Task.FromResult(EverythingHostStatus.Running)
                : StartGate.Task;
        }

        public Task<bool> RestartAsync()
        {
            Restarts++;
            return RestartGate is null
                ? Task.FromResult(RestartAccepted)
                : RestartGate.Task;
        }
    }

    [Fact]
    public void CreateDefault_ThenDispose_WiresGraph()
    {
        // Pins the production composition root (every collaborator wired,
        // settings fail-soft loaded) and the full teardown path. Never
        // calls Start: no global hook is installed by this test.
        bool wired = false;
        // CreateDefault applies the owner's saved keyword pair to the process-
        // wide static; put it back so no later test sees a changed pair.
        var savedKeywords = SearchKindWords.Current;
        Exception? error;
        try
        {
            RunOnSta(() =>
            {
                using var controller = AppController.CreateDefault(Dispatcher.CurrentDispatcher);
                var host = typeof(AppController)
                    .GetField("_host", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(controller);
                wired = controller is not null && host is EverythingHostService;
            }, out error);
        }
        finally
        {
            SearchKindWords.Apply(savedKeywords);
        }

        Assert.True(error is null, $"error=[{error}]");
        Assert.True(wired);
    }
}
