using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Enter in a file-picker search asks the dialog navigator to place the
/// choice and then ends the search. It does not open the file. A missing
/// file changes nothing. The log never contains the file name.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FilePickerPlaceControllerTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0xF11E);

    public void Dispose() => TestTeardown.DrainLogger();

    [Fact]
    public void GoneWindow_RefusesBeforeAnyWrite()
    {
        var nav = new FileDialogNavigator();
        Assert.False(nav.TryReserve(IntPtr.Zero));
        Assert.False(nav.TryPlace(IntPtr.Zero, @"C:\no\such\file.txt", false));
        Assert.False(nav.TryPlace(new IntPtr(0x7FFF0001), @"C:\no\such\file.txt", true));
    }

    [Fact]
    public void FilePicker_ExistingFile_PlacesAndEndsTheSearch()
    {
        Run(fileExists: true, isFolder: false, kind: SearchSessionKind.FilePicker, expectPlace: true);
    }

    [Fact]
    public void FilePicker_MissingFile_PlacesNothingAndEndsTheSearch()
    {
        Run(fileExists: false, isFolder: false, kind: SearchSessionKind.FilePicker, expectPlace: false);
    }

    [Fact]
    public void FilePicker_Folder_PlacesTheFolder()
    {
        Run(fileExists: true, isFolder: true, kind: SearchSessionKind.FilePicker, expectPlace: true);
    }

    [Fact]
    public void Explorer_MissingFile_DoesNotPlaceInADialog()
    {
        Run(fileExists: false, isFolder: false, kind: SearchSessionKind.Explorer, expectPlace: false);
    }

    [Fact]
    public void FilePicker_SlowPlace_DoesNotCloseTheNextSearch()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                string folder = Path.Combine(Path.GetTempPath(), "ets-place-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                string target = Path.Combine(folder, "alpha.txt");
                File.WriteAllText(target, "x");
                var nav = new SlowPlaceNavigator();
                var orch = new SearchOrchestrator(
                    new InstantSearch(@"C:\Work", "a.txt"), new PlacePopup(), new InlineInvoker());
                AppController? controller = null;
                try
                {
                    orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: SearchSessionKind.FilePicker)
                        .GetAwaiter().GetResult();
                    long first = orch.ActiveSessionId;
                    controller = new AppController(
                        Dispatcher.CurrentDispatcher,
                        new KeyboardHookService(),
                        new MouseHookService(),
                        new ForegroundWatcherService(),
                        new ExplorerContextService(),
                        orch,
                        new SearchPopup(),
                        dialogNavigator: nav,
                        persistSettings: () => { });
                    typeof(AppController).GetMethod(
                        "ActivateResult",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                        .Invoke(controller, new object[] { new SearchResult("alpha.txt", target, false) });
                    Assert.True(nav.Entered.Wait(TimeSpan.FromSeconds(3)));
                    orch.CancelSession(SessionEndReasons.Esc);
                    orch.StartSessionAsync(Hwnd, @"C:\Work", 'b', kind: SearchSessionKind.FilePicker)
                        .GetAwaiter().GetResult();
                    long second = orch.ActiveSessionId;
                    Assert.NotEqual(first, second);
                    nav.Release.Set();
                    for (int i = 0; i < 10; i++)
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Assert.True(orch.IsSessionActive);
                    Assert.Equal(second, orch.ActiveSessionId);
                }
                finally
                {
                    nav.Release.Set();
                    controller?.Dispose();
                    try { Directory.Delete(folder, true); } catch { }
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "The place test hung.");
        if (error is not null)
            throw error;
    }

    private static void Run(bool fileExists, bool isFolder, SearchSessionKind kind, bool expectPlace)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                string token = "ets-place-" + Guid.NewGuid().ToString("N");
                string folder = Path.Combine(Path.GetTempPath(), token);
                Directory.CreateDirectory(folder);
                string target = isFolder ? folder : Path.Combine(folder, token + ".txt");
                if (fileExists && !isFolder)
                    File.WriteAllText(target, "x");
                if (!fileExists)
                    target = Path.Combine(folder, token + "-missing.txt");
                var sink = new MemorySink();
                AppLogger.Configure(sink, AppLogLevel.Information);
                var nav = new RecordingPlaceNavigator();
                var orch = new SearchOrchestrator(new InstantSearch(@"C:\Work", "a.txt"), new PlacePopup(), new InlineInvoker());
                AppController? controller = null;
                try
                {
                    orch.StartSessionAsync(Hwnd, @"C:\Work", 'a', kind: kind).GetAwaiter().GetResult();
                    controller = new AppController(
                        Dispatcher.CurrentDispatcher,
                        new KeyboardHookService(),
                        new MouseHookService(),
                        new ForegroundWatcherService(),
                        new ExplorerContextService(),
                        orch,
                        new SearchPopup(),
                        dialogNavigator: nav,
                        persistSettings: () => { });
                    var result = new SearchResult(Path.GetFileName(target), target, isFolder);
                    typeof(AppController).GetMethod("ActivateResult", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                        .Invoke(controller, new object[] { result });
                    if (expectPlace)
                    {
                        Assert.True(nav.Placed.Wait(TimeSpan.FromSeconds(3)), "The choice was not placed.");
                        var deadline = DateTime.UtcNow.AddSeconds(3);
                        while (orch.IsSessionActive && DateTime.UtcNow < deadline)
                        {
                            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                            Thread.Sleep(20);
                        }
                    }
                    Assert.False(orch.IsSessionActive);
                    Assert.Equal(expectPlace ? 1 : 0, nav.Calls);
                    if (expectPlace)
                    {
                        Assert.Equal(target, nav.Path);
                        Assert.Equal(isFolder, nav.IsFolder);
                    }
                    var drain = DateTime.UtcNow.AddSeconds(2);
                    while (AppLogger.PendingCount > 0 && DateTime.UtcNow < drain)
                        Thread.Sleep(20);
                    foreach (AppLogEvent e in sink.Snapshot())
                        Assert.DoesNotContain(token, e.Detail, StringComparison.OrdinalIgnoreCase);
                }
                finally
                {
                    controller?.Dispose();
                    try { Directory.Delete(folder, true); } catch { }
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "The place test hung.");
        if (error is not null)
            throw error;
    }

    private sealed class PlacePopup : ISearchPopup
    {
        public bool IsVisible => false;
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

    private sealed class RecordingPlaceNavigator : IFileDialogNavigator
    {
        public readonly ManualResetEventSlim Placed = new(false);
        public int Calls;
        public string Path = string.Empty;
        public bool IsFolder;
        public bool TryNavigate(IntPtr dialogHwnd, string folder) => false;
        public string ReadAddressFingerprint(IntPtr dialogHwnd) => "none";
        public bool TryReserve(IntPtr dialogHwnd) => dialogHwnd != IntPtr.Zero;
        public bool TryPlaceReserved(IntPtr dialogHwnd, string fullPath, bool isFolder)
        {
            Calls++;
            Path = fullPath;
            IsFolder = isFolder;
            Placed.Set();
            return true;
        }
    }

    private sealed class SlowPlaceNavigator : IFileDialogNavigator
    {
        public readonly ManualResetEventSlim Entered = new(false);
        public readonly ManualResetEventSlim Release = new(false);
        public bool TryNavigate(IntPtr dialogHwnd, string folder) => false;
        public string ReadAddressFingerprint(IntPtr dialogHwnd) => "none";
        public bool TryReserve(IntPtr dialogHwnd) => dialogHwnd != IntPtr.Zero;
        public bool TryPlaceReserved(IntPtr dialogHwnd, string fullPath, bool isFolder)
        {
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(5));
            return true;
        }
    }
}
