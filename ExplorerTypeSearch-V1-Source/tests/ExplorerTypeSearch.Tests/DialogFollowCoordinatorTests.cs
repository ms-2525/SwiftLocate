using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Dialog-follow execution (see <see cref="DialogFollowCoordinator"/>):
/// Observe feeds the existing <see cref="DialogFolderSyncService"/>, idle
/// re-checks foreground, and steer runs only on a confirmed return.
/// Immediate hooks (no dispatcher / no pool) keep this deterministic.
/// Live Win32 stays in <see cref="FileDialogNavigatorTests"/>.
/// </summary>
[Collection("LoggerSerial")]
public sealed class DialogFollowCoordinatorTests : IDisposable
{
    private static readonly IntPtr Dialog = new(0xD1A6);
    private static readonly IntPtr Explorer = new(0xE001);

    public void Dispose() => TestTeardown.DrainLogger();

    private static string ExistingFolder() =>
        Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static DialogFollowCoordinator Build(
        DialogFolderSyncService sync,
        RecordingNavigator nav,
        FakeProbe probe) =>
        new(sync, nav, probe, a => a(), a => a());

    [Fact]
    public void DialogThenExplorerThenDialog_NavigatesOnce()
    {
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = true };
        var probe = FakeProbe.ExplorerAndDialog(ExistingFolder());
        var coord = Build(sync, nav, probe);

        coord.Observe(Dialog);
        Assert.Empty(nav.Navigations);

        probe.Foreground = Explorer;
        coord.Observe(Explorer);
        Assert.Empty(nav.Navigations);

        probe.Foreground = Dialog;
        coord.Observe(Dialog);

        Assert.Single(nav.Navigations);
        Assert.Equal(Dialog, nav.Navigations[0].Hwnd);
        Assert.Equal(ExistingFolder(), nav.Navigations[0].Folder);
        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.AlreadySynced, sync.SyncBlockReason(Dialog));
    }

    [Fact]
    public void UserMovedOn_AtIdle_SkipsNavigate()
    {
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = true };
        var probe = FakeProbe.ExplorerAndDialog(ExistingFolder());
        var coord = Build(sync, nav, probe);

        coord.Observe(Dialog);
        probe.Foreground = Explorer;
        coord.Observe(Explorer);
        // Idle re-check sees a different foreground than the dialog.
        probe.Foreground = Explorer;
        coord.Observe(Dialog);

        Assert.Empty(nav.Navigations);
    }

    [Fact]
    public void AlreadySynced_SecondReturn_DoesNotNavigateAgain()
    {
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = true };
        var probe = FakeProbe.ExplorerAndDialog(ExistingFolder());
        var coord = Build(sync, nav, probe);

        coord.Observe(Dialog);
        probe.Foreground = Explorer;
        coord.Observe(Explorer);
        probe.Foreground = Dialog;
        coord.Observe(Dialog);
        Assert.Single(nav.Navigations);

        coord.Observe(Dialog);
        Assert.Single(nav.Navigations);
    }

    [Fact]
    public void NavigateFailed_DoesNotMarkSynced_Retryable()
    {
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = false };
        var probe = FakeProbe.ExplorerAndDialog(ExistingFolder());
        var coord = Build(sync, nav, probe);

        coord.Observe(Dialog);
        probe.Foreground = Explorer;
        coord.Observe(Explorer);
        probe.Foreground = Dialog;
        coord.Observe(Dialog);

        Assert.Single(nav.Navigations);
        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(ExistingFolder(), target);
    }

    [Fact]
    public void ExplorerFirst_DialogAfter_NotAReturn_NoNavigate()
    {
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = true };
        var probe = FakeProbe.ExplorerAndDialog(ExistingFolder());
        var coord = Build(sync, nav, probe);

        probe.Foreground = Explorer;
        coord.Observe(Explorer);
        probe.Foreground = Dialog;
        coord.Observe(Dialog);

        Assert.Empty(nav.Navigations);
    }

    [Fact]
    public void ZeroHwnd_IsIgnored_NeverNavigates()
    {
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = true };
        var probe = new FakeProbe();
        var coord = Build(sync, nav, probe);

        var exception = Record.Exception(() => coord.Observe(IntPtr.Zero));
        Assert.Null(exception);
        Assert.Empty(nav.Navigations);
    }

    [Fact]
    public void ProbeThrow_OnIdle_LogsUnexpected_DoesNotNavigate()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var sync = new DialogFolderSyncService();
        var nav = new RecordingNavigator { Result = true };
        var probe = FakeProbe.ExplorerAndDialog(ExistingFolder());
        var coord = Build(sync, nav, probe);

        coord.Observe(Dialog);
        probe.Foreground = Explorer;
        coord.Observe(Explorer);
        probe.ThrowOnForegroundRoot = new InvalidOperationException("boom");
        probe.Foreground = Dialog;
        coord.Observe(Dialog);

        Assert.Empty(nav.Navigations);
        var deadline = DateTime.UtcNow.AddSeconds(2);
        List<AppLogEvent> events;
        do
        {
            events = sink.Snapshot();
            if (events.Any(e => e.Event == AppLogEvents.Unexpected && e.Detail.Contains("dialog-follow")))
                break;
            Thread.Sleep(20);
        } while (DateTime.UtcNow < deadline);
        Assert.Contains(events, e =>
            e.Event == AppLogEvents.Unexpected && e.Detail.Contains("dialog-follow"));
    }

    private sealed class RecordingNavigator : IFileDialogNavigator
    {
        public bool Result { get; set; }
        public List<(IntPtr Hwnd, string Folder)> Navigations { get; } = new();
        public bool TryNavigate(IntPtr dialogHwnd, string folder)
        {
            Navigations.Add((dialogHwnd, folder));
            return Result;
        }
        public string ReadAddressFingerprint(IntPtr dialogHwnd) => "fp";
    }

    private sealed class FakeProbe : IDialogFollowProbe
    {
        public IntPtr Foreground;
        public Exception? ThrowOnForegroundRoot;
        public Dictionary<IntPtr, string> Class { get; } = new();
        public Dictionary<IntPtr, string> Folder { get; } = new();
        public HashSet<IntPtr> Shell { get; } = new();

        public static FakeProbe ExplorerAndDialog(string folder)
        {
            var p = new FakeProbe { Foreground = Dialog };
            p.Class[Dialog] = "#32770";
            p.Class[Explorer] = "CabinetWClass";
            p.Folder[Explorer] = folder;
            p.Shell.Add(Explorer);
            return p;
        }

        public IntPtr GetForegroundRoot(IntPtr hwnd)
        {
            if (ThrowOnForegroundRoot is not null)
                throw ThrowOnForegroundRoot;
            return hwnd;
        }

        public string RootClassOf(IntPtr hwnd) =>
            Class.TryGetValue(hwnd, out string? c) ? c : string.Empty;

        public string TryResolveFolder(IntPtr hwnd) =>
            Folder.TryGetValue(hwnd, out string? f) ? f : string.Empty;

        public bool IsShellWindow(IntPtr hwnd) => Shell.Contains(hwnd);

        public IntPtr GetForegroundWindow() => Foreground;

        public string OwningProcessName(IntPtr hwnd) =>
            Shell.Contains(hwnd) ? "explorer" : "host";
    }
}
