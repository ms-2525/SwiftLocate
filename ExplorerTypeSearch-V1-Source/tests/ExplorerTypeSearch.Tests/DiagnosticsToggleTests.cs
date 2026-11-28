using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Diagnostics lens-menu row: a session-only log-level switch (OFF always at
/// startup) that lifts the live level to Debug while a flaky Explorer window
/// is reproduced, then drops back — no Dev-exe swap, no restart. Same STA
/// render-test precedent as the folder-panel row (real popup, hidden).
/// </summary>
[Collection("LoggerSerial")]
public sealed class DiagnosticsToggleTests : IDisposable
{
    private static readonly MethodInfo ToggleMethod =
        typeof(AppController).GetMethod(
            "ToggleDiagnostics", BindingFlags.NonPublic | BindingFlags.Instance)!;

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

    private static AppController BuildController(SearchPopup popup) =>
        new(
            Dispatcher.CurrentDispatcher,
            new KeyboardHookService(),
            new MouseHookService(),
            new ForegroundWatcherService(),
            new ExplorerContextService(),
            new SearchOrchestrator(
                new InstantSearch(@"C:\Diag", "alpha.txt"), new RecordingPopup(), new InlineInvoker()),
            popup,
            new SearchSettings(),
            persistSettings: () => { }); // never write the owner's real settings.json

    private sealed class RecordingPopup : ISearchPopup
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

    [Fact]
    public void Row_ExistsAfterFolderPanel_WithStableIds_AndPaintsWithoutRaising()
    {
        string diag = string.Empty;
        RunOnSta(() =>
        {
            SearchPopup? popup = null;
            try
            {
                AppLogger.MinimumLevel = AppLogLevel.Information;
                popup = new SearchPopup();
                var row = (MenuItem)popup.FindName("DiagnosticsItem")!;
                var pill = (TextBlock)popup.FindName("DiagnosticsPillText")!;
                var subtitle = (TextBlock)popup.FindName("DiagnosticsSubtitle")!;
                diag = $"row={AutomationProperties.GetAutomationId(row)} pill={AutomationProperties.GetAutomationId(pill)}";
                if (AutomationProperties.GetAutomationId(row) != "ExplorerTypeSearch.DiagnosticsMenu"
                    || AutomationProperties.GetAutomationId(pill) != "ExplorerTypeSearch.DiagnosticsToggle")
                    throw new InvalidOperationException(diag);
                if (!row.StaysOpenOnClick)
                    throw new InvalidOperationException("Diagnostics row must stay open on click");

                var menu = ((Button)popup.FindName("ModeButton")!).ContextMenu;
                int folderAt = -1, diagAt = -1, featuresAt = -1;
                for (int i = 0; i < menu.Items.Count; i++)
                {
                    if (menu.Items[i] is MenuItem item)
                    {
                        if (item.Name == "FolderPanelItem")
                            folderAt = i;
                        if (item.Name == "FeaturesItem")
                            featuresAt = i;
                        if (item.Name == "DiagnosticsItem")
                            diagAt = i;
                    }
                }
                diag = $"folderAt={folderAt} featuresAt={featuresAt} diagAt={diagAt}";
                // Display group (Folder panel) leads; Diagnostics opens the
                // System group after a divider following Features.
                if (folderAt < 0 || featuresAt < 0 || diagAt != featuresAt + 2
                    || menu.Items[featuresAt + 1] is not System.Windows.Controls.Separator)
                    throw new InvalidOperationException(diag);

                int raises = 0;
                popup.DiagnosticsToggled += (_, _) => raises++;
                popup.SetDiagnosticsEnabled(false);
                diag = $"off pill={pill.Text} sub={subtitle.Text} raises={raises}";
                if (pill.Text != "OFF" || !subtitle.Text.Contains("Turn on to log") || raises != 0)
                    throw new InvalidOperationException(diag);
                popup.SetDiagnosticsEnabled(true);
                diag = $"on pill={pill.Text} sub={subtitle.Text} raises={raises}";
                if (pill.Text != "ON" || !subtitle.Text.Contains("turn off after") || raises != 0)
                    throw new InvalidOperationException(diag);

                row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (raises != 1)
                    throw new InvalidOperationException($"click raises={raises}");
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void Toggle_FlipsLiveLevel_BothWays_AndRepaintsPill()
    {
        string diag = string.Empty;
        RunOnSta(() =>
        {
            SearchPopup? popup = null;
            try
            {
                AppLogger.MinimumLevel = AppLogLevel.Information;
                popup = new SearchPopup();
                using var controller = BuildController(popup);
                var pill = (TextBlock)popup.FindName("DiagnosticsPillText")!;
                diag = $"start level={AppLogger.MinimumLevel} pill={pill.Text}";
                if (AppLogger.MinimumLevel != AppLogLevel.Information || pill.Text != "OFF")
                    throw new InvalidOperationException(diag);

                ToggleMethod.Invoke(controller, null);
                diag = $"on level={AppLogger.MinimumLevel} pill={pill.Text}";
                if (AppLogger.MinimumLevel != AppLogLevel.Debug || pill.Text != "ON")
                    throw new InvalidOperationException(diag);

                ToggleMethod.Invoke(controller, null);
                diag = $"off level={AppLogger.MinimumLevel} pill={pill.Text}";
                if (AppLogger.MinimumLevel != AppLogLevel.Information || pill.Text != "OFF")
                    throw new InvalidOperationException(diag);
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }

    [Fact]
    public void MenuOpening_RepaintsFromLiveLevel()
    {
        // The pill is a view of AppLogger.MinimumLevel, re-read on every
        // menu open — a level changed anywhere cannot strand a stale pill.
        string diag = string.Empty;
        RunOnSta(() =>
        {
            SearchPopup? popup = null;
            try
            {
                AppLogger.MinimumLevel = AppLogLevel.Information;
                popup = new SearchPopup();
                using var controller = BuildController(popup);
                var pill = (TextBlock)popup.FindName("DiagnosticsPillText")!;
                AppLogger.MinimumLevel = AppLogLevel.Debug;
                popup.OpenOptionsMenu();
                try
                {
                    diag = $"level={AppLogger.MinimumLevel} pill={pill.Text}";
                    if (pill.Text != "ON")
                        throw new InvalidOperationException(diag);
                }
                finally
                {
                    try { popup.CloseMenu(); } catch { }
                }
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        }, out var error);

        Assert.True(error is null, $"error=[{error}] diag=[{diag}]");
    }
}
