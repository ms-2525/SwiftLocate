using System.ComponentModel;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Tray-menu mirrors of the lens toggles: the tray is the only chrome
/// reachable when no session (and no popup) is showing. Same STA precedent
/// as the render suites (real popup, real controller, recording persist so
/// no test ever touches the owner's settings.json or Startup folder).
/// </summary>
[Collection("LoggerSerial")]
public sealed class TrayMenuTests : IDisposable
{
    public void Dispose()
    {
        TestTeardown.DrainLogger();
    }

    private static void EnsureTestApplication() => TestApplication.Ensure();

    private sealed class Ctx
    {
        public AppController Controller = null!;
        public SearchPopup Popup = null!;
        public System.Windows.Forms.ContextMenuStrip Menu = null!;
        public int[] Writes = new int[1];
    }

    private static void RunOnSta(Action<Ctx> work, out Exception? error)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            Ctx? ctx = null;
            try
            {
                EnsureTestApplication();
                AppLogger.MinimumLevel = AppLogLevel.Information;
                var popup = new SearchPopup();
                var settings = new SearchSettings();
                var writes = new int[1];
                var controller = new AppController(
                    Dispatcher.CurrentDispatcher,
                    new KeyboardHookService(),
                    new MouseHookService(),
                    new ForegroundWatcherService(),
                    new ExplorerContextService(),
                    new SearchOrchestrator(
                        new InstantSearch(@"C:\Tray", "alpha.txt"), new DeadPopup(), new InlineInvoker()),
                    popup,
                    settings,
                    persistSettings: () => writes[0]++);
                var tray = (System.Windows.Forms.NotifyIcon)typeof(AppController)
                    .GetField("_tray", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(controller)!;
                ctx = new Ctx
                {
                    Controller = controller,
                    Popup = popup,
                    Menu = tray.ContextMenuStrip!,
                    Writes = writes,
                };
                work(ctx);
            }
            catch (Exception ex)
            {
                captured = ex;
            }
            finally
            {
                try { ctx?.Controller.Dispose(); } catch { }
                try { ctx?.Popup.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        bool joined = thread.Join(TimeSpan.FromSeconds(15));
        error = !joined ? new TimeoutException("STA work hung.") : captured;
    }

    private sealed class DeadPopup : ISearchPopup
    {
        public bool Visible => false;
        bool ISearchPopup.IsVisible => false;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0) { }
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public void SetQuerySelection(bool selected) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false) { }
        public void SetError(string message) { }
        public void Hide() { }
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => null;
        public bool ContainsScreenPoint(int x, int y) => false;
    }

    private static System.Windows.Forms.ToolStripMenuItem Item(Ctx ctx, string name)
    {
        var found = ctx.Menu.Items.Find(name, searchAllChildren: false);
        if (found.Length != 1 || found[0] is not System.Windows.Forms.ToolStripMenuItem item)
            throw new InvalidOperationException($"tray item missing: {name}");
        return item;
    }

    private static void RaiseOpening(Ctx ctx)
    {
        typeof(System.Windows.Forms.ContextMenuStrip)
            .GetMethod("OnOpening", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(ctx.Menu, new object[] { new CancelEventArgs() });
    }

    [Fact]
    public void Tray_HasDiagnosticsFolderPanelAndStartOnLoginRows()
    {
        string diag = string.Empty;
        RunOnSta(ctx =>
        {
            var names = new List<string>();
            foreach (System.Windows.Forms.ToolStripItem i in ctx.Menu.Items)
                names.Add(i.Name + "=" + i.Text);
            diag = string.Join(" | ", names);
            if (Item(ctx, "StartOnLogin").Text != "Start on login")
                throw new InvalidOperationException(diag);
            if (Item(ctx, "FolderPanel").Text != "Folder panel")
                throw new InvalidOperationException(diag);
            if (Item(ctx, "GlobalSearch").Text != "Global Search")
                throw new InvalidOperationException(diag);
            if (Item(ctx, "Diagnostics").Text != "Diagnostics")
                throw new InvalidOperationException(diag);
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void Tray_HasSnippetsPageRow_AfterGlobalSearch()
    {
        string diag = string.Empty;
        RunOnSta(ctx =>
        {
            var names = new List<string>();
            foreach (System.Windows.Forms.ToolStripItem i in ctx.Menu.Items)
                names.Add(i.Name + "=" + i.Text);
            diag = string.Join(" | ", names);

            var snippets = Item(ctx, "Snippets");
            if (snippets.Text != "Snippets…")
                throw new InvalidOperationException(diag);
            if (snippets.Checked)
                throw new InvalidOperationException(diag);

            int search = ctx.Menu.Items.IndexOf(Item(ctx, "GlobalSearch"));
            int snippetsAt = ctx.Menu.Items.IndexOf(snippets);
            int diagnostics = ctx.Menu.Items.IndexOf(Item(ctx, "Diagnostics"));
            diag += $" positions search={search} snippets={snippetsAt} diagnostics={diagnostics}";
            if (search >= snippetsAt || snippetsAt >= diagnostics)
                throw new InvalidOperationException(diag);

            // No controller is wired in this test: the click must be a safe no-op.
            snippets.PerformClick();
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void Tray_DiagnosticsClick_FlipsLevelAndTick_BothWays()
    {
        string diag = string.Empty;
        RunOnSta(ctx =>
        {
            var item = Item(ctx, "Diagnostics");
            diag = $"start level={AppLogger.MinimumLevel} checked={item.Checked}";
            if (AppLogger.MinimumLevel != AppLogLevel.Information || item.Checked)
                throw new InvalidOperationException(diag);

            item.PerformClick();
            diag = $"on level={AppLogger.MinimumLevel} checked={item.Checked}";
            if (AppLogger.MinimumLevel != AppLogLevel.Debug || !item.Checked)
                throw new InvalidOperationException(diag);

            item.PerformClick();
            diag = $"off level={AppLogger.MinimumLevel} checked={item.Checked}";
            if (AppLogger.MinimumLevel != AppLogLevel.Information || item.Checked)
                throw new InvalidOperationException(diag);
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void Tray_FolderPanelClick_FlipsSavedSwitchAndTick_ThroughTheWriteFunnel()
    {
        string diag = string.Empty;
        RunOnSta(ctx =>
        {
            var item = Item(ctx, "FolderPanel");
            var settings = (SearchSettings)typeof(AppController)
                .GetField("_settings", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(ctx.Controller)!;
            diag = $"start enabled={settings.FolderPanel.Enabled} checked={item.Checked}";
            if (settings.FolderPanel.Enabled || item.Checked)
                throw new InvalidOperationException(diag);

            int before = ctx.Writes[0];
            item.PerformClick();
            diag = $"on enabled={settings.FolderPanel.Enabled} checked={item.Checked}";
            if (!settings.FolderPanel.Enabled || !item.Checked)
                throw new InvalidOperationException(diag);

            item.PerformClick();
            diag = $"off enabled={settings.FolderPanel.Enabled} checked={item.Checked} writes={ctx.Writes[0] - before}";
            if (settings.FolderPanel.Enabled || item.Checked)
                throw new InvalidOperationException(diag);
            // Both flips went through the controller's single write funnel
            // (recording stub — the real settings.json is untouched).
            if (ctx.Writes[0] - before != 2)
                throw new InvalidOperationException(diag);
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void Tray_GlobalSearchClick_FlipsSavedSwitchAndTick_ThroughTheWriteFunnel()
    {
        string diag = string.Empty;
        RunOnSta(ctx =>
        {
            var item = Item(ctx, "GlobalSearch");
            var settings = (SearchSettings)typeof(AppController)
                .GetField("_settings", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(ctx.Controller)!;
            diag = $"start enabled={settings.GlobalSearch.Enabled} checked={item.Checked}";
            if (!settings.GlobalSearch.Enabled || !item.Checked)
                throw new InvalidOperationException(diag);

            int before = ctx.Writes[0];
            item.PerformClick();
            diag = $"off enabled={settings.GlobalSearch.Enabled} checked={item.Checked}";
            if (settings.GlobalSearch.Enabled || item.Checked)
                throw new InvalidOperationException(diag);

            item.PerformClick();
            diag = $"on enabled={settings.GlobalSearch.Enabled} checked={item.Checked} writes={ctx.Writes[0] - before}";
            if (!settings.GlobalSearch.Enabled || !item.Checked)
                throw new InvalidOperationException(diag);
            if (ctx.Writes[0] - before != 2)
                throw new InvalidOperationException(diag);
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void Tray_Opening_ResyncsTicks_FromLiveSources()
    {
        string diag = string.Empty;
        RunOnSta(ctx =>
        {
            var diagItem = Item(ctx, "Diagnostics");
            var panelItem = Item(ctx, "FolderPanel");
            var searchItem = Item(ctx, "GlobalSearch");
            var settings = (SearchSettings)typeof(AppController)
                .GetField("_settings", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(ctx.Controller)!;

            // Drift every tick away from its sources, then open the menu.
            AppLogger.MinimumLevel = AppLogLevel.Debug;
            settings.FolderPanel.Enabled = true;
            settings.GlobalSearch.Enabled = false;
            RaiseOpening(ctx);
            diag = $"diag={diagItem.Checked} panel={panelItem.Checked} search={searchItem.Checked}";
            if (!diagItem.Checked || !panelItem.Checked || searchItem.Checked)
                throw new InvalidOperationException(diag);

            AppLogger.MinimumLevel = AppLogLevel.Information;
            settings.FolderPanel.Enabled = false;
            settings.GlobalSearch.Enabled = true;
            RaiseOpening(ctx);
            diag = $"diag={diagItem.Checked} panel={panelItem.Checked} search={searchItem.Checked}";
            if (diagItem.Checked || panelItem.Checked || !searchItem.Checked)
                throw new InvalidOperationException(diag);
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }
}
