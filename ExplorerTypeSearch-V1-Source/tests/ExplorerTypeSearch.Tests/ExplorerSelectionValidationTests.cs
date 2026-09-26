using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Fail-closed validation of <see cref="ExplorerSelectionService"/>: calls that
/// cannot name a live Explorer window or an existing folder must return false
/// without throwing and without side effects. Process-launching paths
/// (<c>OpenPath</c>, <c>SelectInExplorer</c>) are deliberately NOT covered
/// here — they would open real windows; the live activation harness owns them.
/// </summary>
public sealed class ExplorerSelectionValidationTests
{
    [Fact]
    public void TryNavigate_ZeroHwnd_ReturnsFalse()
    {
        Assert.False(ExplorerSelectionService.TryNavigateExistingWindow(
            IntPtr.Zero, Path.GetTempPath()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TryNavigate_BlankPath_ReturnsFalse(string path)
    {
        Assert.False(ExplorerSelectionService.TryNavigateExistingWindow(
            new IntPtr(0x1234), path));
    }

    [Fact]
    public void TryNavigate_MissingFolder_ReturnsFalse()
    {
        string missing = Path.Combine(
            Path.GetTempPath(), "ets-missing-" + Guid.NewGuid().ToString("N"));

        Assert.False(ExplorerSelectionService.TryNavigateExistingWindow(
            new IntPtr(0x1234), missing));
    }

    [Fact]
    public void TrySyncSelection_ZeroHwnd_ReturnsFalse()
    {
        Assert.False(ExplorerSelectionService.TrySyncSelection(
            IntPtr.Zero, Path.GetTempPath()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void TrySyncSelection_BlankPath_ReturnsFalse(string path)
    {
        Assert.False(ExplorerSelectionService.TrySyncSelection(
            new IntPtr(0x1234), path));
    }

    [Fact]
    public void TrySyncSelection_MissingFile_ReturnsFalseWithoutTouchingExplorer()
    {
        // Stale result (deleted between render and mirror) must fail closed:
        // a bogus HWND + missing path returns false instead of throwing or
        // selecting anything.
        string missing = Path.Combine(
            Path.GetTempPath(), "ets-sync-missing-" + Guid.NewGuid().ToString("N") + ".txt");

        Assert.False(ExplorerSelectionService.TrySyncSelection(
            new IntPtr(0x1234), missing));
    }

    [Fact]
    public void TrySyncSelection_BogusHwndExistingFile_ReturnsFalse()
    {
        // Real temp file (exists) but no such Explorer window: COM lookup
        // finds nothing → false, no throw, no side effects.
        string file = Path.GetTempFileName();
        try
        {
            Assert.False(ExplorerSelectionService.TrySyncSelection(
                new IntPtr(0x1234), file));
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    [Fact]
    public void ShellSync_ZeroHwnd_ReturnsFalseWithoutArming()
    {
        // Fail-closed without touching COM or the timer: zero HWND.
        using var sync = new ShellSelectionSync();
        Assert.False(sync.TrySelect(IntPtr.Zero, "C:\\x.txt"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ShellSync_BlankPath_ReturnsFalseWithoutArming(string path)
    {
        using var sync = new ShellSelectionSync();
        Assert.False(sync.TrySelect(new IntPtr(0x1234), path));
    }

    [Fact]
    public void ShellSync_MissingFile_ReturnsFalseWithoutArming()
    {
        string missing = Path.Combine(
            Path.GetTempPath(), "ets-sync-missing-" + Guid.NewGuid().ToString("N") + ".txt");
        using var sync = new ShellSelectionSync();
        Assert.False(sync.TrySelect(new IntPtr(0x1234), missing));
    }

    [Fact]
    public void ShellSync_ValidInput_AcceptsThenDisposeBeforeTick_NeverThrows()
    {
        // Accept is O(1) validation + timer arm (no COM yet); disposing
        // before the 80ms merge window means no COM ever fires — the burst
        // path is pinned without a live Explorer window.
        string file = Path.GetTempFileName();
        try
        {
            using var sync = new ShellSelectionSync();
            Assert.True(sync.TrySelect(new IntPtr(0x1234), file));
            sync.CancelPending();
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    [Fact]
    public void SlowMirror_FileChosenWhileItRuns_IsTheOneThatStays()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string second = Path.GetTempFileName();
            var seen = new List<string>();
            try
            {
                ShellSelectionSync? sync = null;
                sync = new ShellSelectionSync(dispatcher, (hwnd, path) =>
                {
                    if (path == first)
                    {
                        Assert.True(sync!.TrySelect(hwnd, second));
                        // Shell COM pumps messages. A nested update used to
                        // finish, then the older update painted last.
                        Pump(TimeSpan.FromMilliseconds(150));
                    }
                    seen.Add(path);
                });
                Assert.True(sync.TrySelect(new IntPtr(0x51), first));
                Assert.True(PumpUntil(() => seen.Count >= 1, TimeSpan.FromSeconds(2)));
                Pump(TimeSpan.FromMilliseconds(250));
                Assert.Equal(second, seen[^1]);
            }
            finally
            {
                TryDelete(first);
                TryDelete(second);
            }
        });
    }

    [Fact]
    public void BurstInsideTheQuietWindow_MirrorsOnlyTheLastFile()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string middle = Path.GetTempFileName();
            string last = Path.GetTempFileName();
            var seen = new List<string>();
            try
            {
                using var sync = new ShellSelectionSync(dispatcher, (_, path) => seen.Add(path));
                var hwnd = new IntPtr(0x52);
                Assert.True(sync.TrySelect(hwnd, first));
                Assert.True(sync.TrySelect(hwnd, middle));
                Assert.True(sync.TrySelect(hwnd, last));
                Assert.True(PumpUntil(() => seen.Count >= 1, TimeSpan.FromSeconds(2)));
                Pump(TimeSpan.FromMilliseconds(250));
                Assert.Equal(new[] { last }, seen);
            }
            finally
            {
                TryDelete(first);
                TryDelete(middle);
                TryDelete(last);
            }
        });
    }

    [Fact]
    public void CancelDuringSlowMirror_DoesNotApplyTheNewerFile()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string second = Path.GetTempFileName();
            var seen = new List<string>();
            try
            {
                ShellSelectionSync? sync = null;
                sync = new ShellSelectionSync(dispatcher, (hwnd, path) =>
                {
                    if (path == first)
                    {
                        Assert.True(sync!.TrySelect(hwnd, second));
                        sync.CancelPending();
                        Pump(TimeSpan.FromMilliseconds(150));
                    }
                    seen.Add(path);
                });
                Assert.True(sync.TrySelect(new IntPtr(0x53), first));
                Assert.True(PumpUntil(() => seen.Count >= 1, TimeSpan.FromSeconds(2)));
                Pump(TimeSpan.FromMilliseconds(250));
                Assert.Equal(new[] { first }, seen);
            }
            finally
            {
                TryDelete(first);
                TryDelete(second);
            }
        });
    }

    private static void RunOnSta(Action<Dispatcher> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                body(dispatcher);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(8)), "Selection thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    private static bool PumpUntil(Func<bool> ready, TimeSpan timeout)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (ready())
                return true;
            Pump(TimeSpan.FromMilliseconds(30));
        }
        return ready();
    }

    private static void Pump(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var wake = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher)
        {
            Interval = duration,
        };
        wake.Tick += (_, _) =>
        {
            wake.Stop();
            frame.Continue = false;
        };
        wake.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }
}
