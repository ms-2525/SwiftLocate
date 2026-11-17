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
/// The one exception is <c>OpenCommand</c>, the pure decision behind
/// <c>OpenPath</c>: it is pinned here because getting it wrong launched a
/// script instead of opening a folder (owner report 2026-11-15).
/// </summary>
public sealed class ExplorerSelectionValidationTests
{
    [Fact]
    public void SelectionPaintedDetail_FormatsHwndKindAndOutcome()
    {
        // Pure formatter pin: asserting through the process-global static
        // sink flakes by construction (parallel suites steal and drain it),
        // so the exact line the owner reads in log.md is pinned here and
        // the one-line Enqueue calls in PaintExplorer + ApplyHighlight follow
        // the 50+ siblings. Painted-vs-never is the whole diagnostic: ok=
        // False after a move means the dialog kept the old file.
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=True",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, true));
        Assert.Equal(
            "hwnd=0x1234;kind=explorer;ok=False",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Explorer, false));
    }

    [Fact]
    public void SelectionPaintedDetail_FormatsMissReason_AndRejectsUnknown()
    {
        // Miss attribution: not-found (no UIA row to click) vs not-shown
        // (clicked, verify never saw it) vs not-ready (never attempted) vs
        // superseded (a newer choice took over; the paint stopped early).
        // Unknown values fall back to the plain shape — the closed
        // vocabulary is structural, so a caller typo cannot smuggle text
        // into the log stream.
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=False;miss=not-found",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, false, SelectionPaintMiss.NotFound));
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=False;miss=not-shown",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, false, SelectionPaintMiss.NotShown));
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=False;miss=not-ready",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, false, SelectionPaintMiss.NotReady));
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=False;miss=superseded",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, false, SelectionPaintMiss.Superseded));
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=True",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, true, string.Empty));
        Assert.Equal(
            "hwnd=0x1234;kind=dialog;ok=False",
            AppLogger.SelectionPaintedDetail(new IntPtr(0x1234), SelectionPaintKinds.Dialog, false, "typo-value"));
    }

    [Fact]
    public void OpenCommand_OpensAFolderAsAFolder_EvenBesideASameNamedScript()
    {
        // Owner report 2026-11-15: clicking the History row for
        // C:\…\Visual Studio\publish ran C:\…\Visual Studio\publish.cmd and
        // never opened the folder. ShellExecuteEx resolves a name it cannot
        // run by appending registered executable extensions, so a directory
        // must never be handed to it as the file name (reproduced on this
        // machine before the fix). Explorer is told the folder instead.
        string root = Path.Combine(
            Path.GetTempPath(), "ets-open-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "publish");
        string script = Path.Combine(root, "publish.cmd");
        Directory.CreateDirectory(folder);
        File.WriteAllText(script, "@echo ran");
        try
        {
            (string FileName, string Arguments) dir =
                ExplorerSelectionService.OpenCommand(folder);
            Assert.Equal("explorer.exe", dir.FileName);
            Assert.Equal("\"" + folder + "\"", dir.Arguments);

            // A file still opens through its own path — the Shell picks the app.
            (string FileName, string Arguments) file =
                ExplorerSelectionService.OpenCommand(script);
            Assert.Equal(script, file.FileName);
            Assert.Equal(string.Empty, file.Arguments);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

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

    [Fact]
    public void Dialog_SlowHighlight_LastFileIsTheOneThatStays()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string last = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => true);
                var hwnd = new IntPtr(0x32770);
                Assert.True(sync.TrySelect(hwnd, first));
                Assert.True(PumpUntil(() => dialog.Started.Count >= 1, TimeSpan.FromSeconds(2)));
                Assert.True(sync.TrySelect(hwnd, last));
                Pump(TimeSpan.FromMilliseconds(200));
                Assert.False(dialog.Overlapped);
                Assert.Equal(new[] { first }, dialog.Started);
                dialog.FinishOpen();
                Pump(TimeSpan.FromMilliseconds(250));
                Assert.False(dialog.Overlapped);
                Assert.Equal(new[] { first, last }, dialog.Started);
            }
            finally
            {
                dialog.FinishOpen();
                TryDelete(first);
                TryDelete(last);
            }
        });
    }

    [Fact]
    public void Dialog_Burst_HighlightsOnlyTheLastFile()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string middle = Path.GetTempFileName();
            string last = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => true);
                var hwnd = new IntPtr(0x72);
                Assert.True(sync.TrySelect(hwnd, first));
                Assert.True(sync.TrySelect(hwnd, middle));
                Assert.True(sync.TrySelect(hwnd, last));
                Assert.True(PumpUntil(() => dialog.Started.Count >= 1, TimeSpan.FromSeconds(2)));
                Pump(TimeSpan.FromMilliseconds(250));
                Assert.Equal(new[] { last }, dialog.Started);
            }
            finally
            {
                dialog.FinishOpen();
                TryDelete(first);
                TryDelete(middle);
                TryDelete(last);
            }
        });
    }

    [Fact]
    public void Dialog_CancelDuringSlowHighlight_DoesNotApplyTheNewerFile()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string newer = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => true);
                var hwnd = new IntPtr(0x73);
                Assert.True(sync.TrySelect(hwnd, first));
                Assert.True(PumpUntil(() => dialog.Started.Count >= 1, TimeSpan.FromSeconds(2)));
                Assert.True(sync.TrySelect(hwnd, newer));
                sync.CancelPending();
                dialog.FinishOpen();
                Pump(TimeSpan.FromMilliseconds(250));
                Assert.Equal(new[] { first }, dialog.Started);
            }
            finally
            {
                dialog.FinishOpen();
                TryDelete(first);
                TryDelete(newer);
            }
        });
    }

    [Fact]
    public void ExplorerWindow_DoesNotPaintTheDialogList()
    {
        RunOnSta(dispatcher =>
        {
            string file = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => false);
                Assert.True(sync.TrySelect(new IntPtr(0x11), file));
                Pump(TimeSpan.FromMilliseconds(200));
                Assert.Empty(dialog.Started);
            }
            finally
            {
                TryDelete(file);
            }
        });
    }

    [Fact]
    public void Dialog_BlankOrMissingTarget_DoesNotPaint()
    {
        RunOnSta(dispatcher =>
        {
            string file = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => true);
                Assert.False(sync.TrySelect(IntPtr.Zero, file));
                Assert.False(sync.TrySelect(new IntPtr(0x74), "   "));
                Assert.False(sync.TrySelect(
                    new IntPtr(0x74),
                    Path.Combine(Path.GetTempPath(), "ets-sync-missing-" + Guid.NewGuid().ToString("N"))));
                Pump(TimeSpan.FromMilliseconds(200));
                Assert.Empty(dialog.Started);
            }
            finally
            {
                TryDelete(file);
            }
        });
    }

    [Fact]
    public void Dialog_NewerDifferentChoice_SupersedesTheRunningPaint()
    {
        RunOnSta(dispatcher =>
        {
            string first = Path.GetTempFileName();
            string last = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => true);
                var hwnd = new IntPtr(0x76);
                Assert.True(sync.TrySelect(hwnd, first));
                Assert.True(PumpUntil(() => dialog.Started.Count >= 1, TimeSpan.FromSeconds(2)));
                Func<bool> predicate = dialog.LastSuperseded!;
                Assert.NotNull(predicate);
                Assert.False(predicate()); // nothing newer is waiting

                // A newer, DIFFERENT choice arrives: the running paint must
                // be told to abandon its remaining work at once — the felt
                // 2 s was an obsolete miss burning its full confirm/fallback
                // budget while the newest row waited for the queue.
                Assert.True(sync.TrySelect(hwnd, last));
                Assert.True(predicate());
            }
            finally
            {
                dialog.FinishOpen();
                TryDelete(first);
                TryDelete(last);
            }
        });
    }

    [Fact]
    public void Dialog_SameChoiceWhilePainting_IsNotSupersession()
    {
        RunOnSta(dispatcher =>
        {
            string file = Path.GetTempFileName();
            var dialog = new HoldingDialogHighlight();
            try
            {
                using var sync = new SessionSelectionSync(dispatcher, dialog, _ => true);
                var hwnd = new IntPtr(0x77);
                Assert.True(sync.TrySelect(hwnd, file));
                Assert.True(PumpUntil(() => dialog.Started.Count >= 1, TimeSpan.FromSeconds(2)));
                Func<bool> predicate = dialog.LastSuperseded!;

                // The same row asked again is identical work: the running
                // paint keeps its budget instead of restarting from zero.
                Assert.True(sync.TrySelect(hwnd, file));
                Assert.False(predicate());
            }
            finally
            {
                dialog.FinishOpen();
                TryDelete(file);
            }
        });
    }

    [Fact]
    public void ApplyHighlight_GoneWindow_StillFinishes()
    {
        string file = Path.GetTempFileName();
        try
        {
            var finished = false;
            new FileDialogNavigator().ApplyHighlight(
                IntPtr.Zero, file, static () => false, () => finished = true);
            Assert.True(finished);
            Assert.False(new FileDialogNavigator().TryHighlight(IntPtr.Zero, file));
            Assert.False(new FileDialogNavigator().TryHighlight(new IntPtr(0x75), " "));
        }
        finally
        {
            TryDelete(file);
        }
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

    /// <summary>
    /// Stands in for the Open/Save list. The first paint stays open until
    /// <see cref="FinishOpen"/>, the way a slow file-list update does.
    /// <see cref="LastSuperseded"/> is the predicate the shared queue
    /// handed the newest paint, so a test can ask whether a newer choice
    /// has taken over.
    /// </summary>
    private sealed class HoldingDialogHighlight : IFileDialogNavigator
    {
        private Action? _open;

        public List<string> Started { get; } = new();

        public bool Overlapped { get; private set; }

        public Func<bool>? LastSuperseded { get; private set; }

        public bool TryNavigate(IntPtr dialogHwnd, string folder) => false;

        public string ReadAddressFingerprint(IntPtr dialogHwnd) => "none";

        public void ApplyHighlight(
            IntPtr dialogHwnd, string fullPath, Func<bool> superseded, Action completed)
        {
            LastSuperseded = superseded;
            if (_open is not null)
                Overlapped = true;
            Started.Add(fullPath);
            if (Started.Count == 1)
                _open = completed;
            else
                completed();
        }

        public void FinishOpen()
        {
            Action? done = _open;
            _open = null;
            done?.Invoke();
        }
    }
}
