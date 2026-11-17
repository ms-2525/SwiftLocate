using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

public static class ExplorerSelectionService
{
    /// <summary>
    /// Puts keyboard focus back into the session window's file list after a
    /// Shell delete (log-proven 2026-09-13: the confirm dialog parks focus
    /// on the CabinetWClass frame, the DUIViewWndClassName host DirectUIHWND,
    /// or the nav-pane tree — none of those classify as FileList, so typing
    /// starts no search until the user clicks). Best-effort, never throws,
    /// no selection change — focus only.
    /// Fail-closed: the session window is still the foreground root; a
    /// SHELLDLL_DefView items view exists. Cross-thread focus uses a bounded
    /// attach-act-detach (finally-detached). STA-preferred (COM UIActivate);
    /// the dispatcher qualifies. Must run off the hook thread.
    /// </summary>
    public static bool TryRefocusFileList(IntPtr explorerHwnd)
    {
        try
        {
            if (explorerHwnd == IntPtr.Zero || !NativeMethods.IsWindow(explorerHwnd))
                return false;
            if (NativeMethods.GetRootWindow(NativeMethods.GetForegroundWindow()) != explorerHwnd)
                return false;
            uint explorerTid = NativeMethods.GetWindowThreadProcessId(explorerHwnd, out _);
            if (explorerTid == 0)
                return false;
            IntPtr list = ResolveItemsView(explorerHwnd, IntPtr.Zero);
            if (list == IntPtr.Zero)
                return false;
            ActivateAndFocus(explorerHwnd, explorerTid, list);
            var after = new NativeMethods.GUITHREADINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
            };
            return NativeMethods.GetGUIThreadInfo(explorerTid, ref after) && after.hwndFocus == list;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Settles keyboard focus into the file list after a Shell delete.
    /// Why a loop, not one shot: log-proven 2026-09-13 — Explorer runs a
    /// deferred focus restore after the confirm dialog that stomps a
    /// synchronous repair. Polls briefly (~1.5s max, 100ms steps) until
    /// the items view owns focus. Hands-off when the user left the window
    /// or is in a text/dialog surface; frame / host DirectUIHWND / nav-pane
    /// / nowhere are steered (those are Explorer's restore limbo, not a
    /// user click). Prefers the live SHELLDLL_DefView items view over a
    /// stale pre-delete HWND (the view is often recreated after a delete).
    /// Stays on the caller's sync context (COM UIActivate is STA). Never
    /// throws.
    /// </summary>
    public static async Task<bool> SettleFileListFocusAsync(IntPtr explorerHwnd, IntPtr preferredList)
    {
        const int MaxRounds = 15;
        const int StepMs = 100;
        try
        {
            if (explorerHwnd == IntPtr.Zero || !NativeMethods.IsWindow(explorerHwnd))
                return false;
            for (int round = 0; round < MaxRounds; round++)
            {
                if (round > 0)
                    await Task.Delay(StepMs).ConfigureAwait(true);
                IntPtr foregroundRoot = NativeMethods.GetRootWindow(NativeMethods.GetForegroundWindow());
                uint explorerTid = NativeMethods.GetWindowThreadProcessId(explorerHwnd, out _);
                if (explorerTid == 0)
                    return false;
                var info = new NativeMethods.GUITHREADINFO
                {
                    cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
                };
                if (!NativeMethods.GetGUIThreadInfo(explorerTid, ref info))
                    return false;
                IntPtr target = ResolveItemsView(explorerHwnd, preferredList);
                var decision = FileListFocusPolicy.Decide(
                    explorerHwnd, foregroundRoot, info.hwndFocus,
                    ChildClassOf(info.hwndFocus), target);
                if (decision == FileListFocusPolicy.Steer.Done)
                    return true;
                if (decision == FileListFocusPolicy.Steer.HandsOff || target == IntPtr.Zero)
                    return false;
                ActivateAndFocus(explorerHwnd, explorerTid, target);
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Window class of <paramref name="hwnd"/> ("none"/"unknown" when unreadable). Never throws.</summary>
    private static string ChildClassOf(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return "none";
            var sb = new StringBuilder(64);
            return NativeMethods.GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "unknown";
        }
        catch
        {
            return "unknown";
        }
    }

    /// <summary>
    /// COM UIActivate on the visible tab's shell view, then attach-act-detach
    /// SetFocus on that view's items HWND (fallback: <paramref name="target"/>).
    /// Never throws.
    /// </summary>
    private static void ActivateAndFocus(IntPtr explorerHwnd, uint explorerTid, IntPtr target)
    {
        IntPtr list = target;
        try
        {
            if (ShellWindowLocator.TryActivateActiveView(explorerHwnd, out IntPtr defView)
                && defView != IntPtr.Zero)
            {
                IntPtr fromView = FindItemsView(defView);
                if (fromView != IntPtr.Zero)
                    list = fromView;
            }
        }
        catch { }
        FocusOnce(explorerTid, list);
    }

    /// <summary>One bounded attach-act-detach focus put. Never throws.</summary>
    private static void FocusOnce(uint explorerTid, IntPtr target)
    {
        uint ourTid = NativeMethods.GetCurrentThreadId();
        bool attached = false;
        try
        {
            attached = NativeMethods.AttachThreadInput(ourTid, explorerTid, true);
            NativeMethods.SetFocus(target);
        }
        catch { }
        finally
        {
            try { if (attached) NativeMethods.AttachThreadInput(ourTid, explorerTid, false); } catch { }
        }
    }

    /// <summary>
    /// Live items-view HWND under the frame (SHELLDLL_DefView child), else
    /// a still-alive pre-delete HWND. Never the first DirectUIHWND in
    /// z-order (that's the DUIViewWndClassName host). Lookup only — does
    /// not steal focus. Zero when none. Never throws.
    /// </summary>
    private static IntPtr ResolveItemsView(IntPtr explorerHwnd, IntPtr preferredList)
    {
        IntPtr found = FindItemsView(explorerHwnd);
        if (found != IntPtr.Zero)
            return found;
        if (preferredList != IntPtr.Zero && NativeMethods.IsWindow(preferredList))
            return preferredList;
        return IntPtr.Zero;
    }

    /// <summary>
    /// Visible DirectUIHWND/SysListView32 whose parent is SHELLDLL_DefView
    /// under <paramref name="root"/>. Zero when none. Never throws.
    /// </summary>
    private static IntPtr FindItemsView(IntPtr root)
    {
        try
        {
            var nodes = new List<FileListFocusPolicy.ChildWindow>();
            NativeMethods.EnumChildWindows(root, (child, _) =>
            {
                try
                {
                    var clsBuf = new StringBuilder(64);
                    if (NativeMethods.GetClassName(child, clsBuf, clsBuf.Capacity) == 0)
                        return true;
                    string cls = clsBuf.ToString();
                    IntPtr parent = NativeMethods.GetParent(child);
                    var parentBuf = new StringBuilder(64);
                    string parentCls = parent != IntPtr.Zero
                        && NativeMethods.GetClassName(parent, parentBuf, parentBuf.Capacity) > 0
                        ? parentBuf.ToString()
                        : string.Empty;
                    nodes.Add(new FileListFocusPolicy.ChildWindow(
                        child, cls, parentCls, NativeMethods.IsWindowVisible(child)));
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return FileListFocusPolicy.PickItemsView(nodes);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Navigates the EXISTING Explorer session window to a folder (TDD §13:
    /// prefer the existing window, avoid duplicates, preserve context).
    /// Returns false when the window is gone or COM navigation fails —
    /// callers fall back to <see cref="OpenPath"/>. Must run on an STA thread
    /// (the WPF dispatcher qualifies); never call from the hook thread.
    /// </summary>
    public static bool TryNavigateExistingWindow(IntPtr explorerHwnd, string folderPath)
    {
        if (explorerHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return false;

        // Window lookup lives in ShellWindowLocator (single owner); only the
        // Navigate action is local.
        return ShellWindowLocator.UseSessionWindow(explorerHwnd, window =>
        {
            window.Navigate(folderPath);
            return true;
        }, false);
    }

    /// <summary>
    /// Brings forward the Explorer window already showing exactly
    /// <paramref name="folder"/> instead of opening a duplicate
    /// (docs/Open-Folder-Focus-Logic.md). True only when that window is the
    /// foreground window afterwards; false means the caller opens a new
    /// window, today's behaviour. A minimised window is restored first. The
    /// window is never navigated, moved or resized. STA-preferred (Shell COM,
    /// like <see cref="TryNavigateExistingWindow"/>); the dispatcher qualifies.
    /// Never throws.
    /// </summary>
    public static bool TryFocusExistingFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return false;
        try
        {
            if (!ShellWindowLocator.TryFindFolderWindow(folder, out IntPtr hwnd)
                || hwnd == IntPtr.Zero
                || !NativeMethods.IsWindow(hwnd))
            {
                return false;
            }

            return BringToFront(
                hwnd,
                NativeMethods.IsIconic,
                h => NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE),
                NativeMethods.GetForegroundWindow,
                NativeMethods.SetForegroundWindow,
                h => NativeMethods.SwitchToThisWindow(h, true),
                Thread.Sleep);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>How long a late activation may take to land (Logic Sheet: ~120 ms).</summary>
    internal const int FocusPollMs = 120;

    private const int FocusPollStepMs = 10;

    /// <summary>
    /// The verified focus primitive (docs/Open-Folder-Focus-Logic.md): restore
    /// a minimised window, then <c>SetForegroundWindow</c>; if that did not
    /// land, the taskbar's own <c>SwitchToThisWindow</c>, then poll the
    /// foreground for up to <see cref="FocusPollMs"/>. True only when the
    /// target is actually in front — a refused or late-failing handover falls
    /// back to a new window instead of closing Global Search onto nothing.
    /// The primitives are passed in so the rule is tested without a desktop.
    /// </summary>
    internal static bool BringToFront(
        IntPtr hwnd,
        Func<IntPtr, bool> isIconic,
        Action<IntPtr> restore,
        Func<IntPtr> foreground,
        Func<IntPtr, bool> setForeground,
        Action<IntPtr> switchTo,
        Action<int> sleep)
    {
        if (isIconic(hwnd))
            restore(hwnd);
        // Already in front: nothing to hand over.
        if (foreground() == hwnd)
            return true;
        // We are the foreground process when Enter is pressed, so the normal
        // activation call is allowed.
        if (setForeground(hwnd) && foreground() == hwnd)
            return true;
        switchTo(hwnd);
        for (int waited = 0; ; waited += FocusPollStepMs)
        {
            if (foreground() == hwnd)
                return true;
            if (waited >= FocusPollMs)
                return false;
            sleep(FocusPollStepMs);
        }
    }

    /// <summary>
    /// Mirrors one result into Explorer's NATIVE selection in the SAME
    /// window (no new window, no activation): the popup and Explorer share
    /// one selection, Listary-style. Best-effort: returns false (never
    /// throws) when the window is gone, the item vanished, or COM fails —
    /// the popup stays authoritative either way. Must run on an STA thread
    /// (the WPF dispatcher qualifies); never call from the hook thread.
    /// Mechanism (verified live 2026-09-10): Shell FolderView
    /// <c>SelectItem(ParseName(name), SELECT|DESELECTOTHERS|ENSUREVISIBLE|
    /// FOCUSED)</c> — exclusive select + focus + scroll into view, no
    /// virtualization pitfalls (data-level, not UIA-level).
    /// </summary>
    public static bool TrySyncSelection(IntPtr explorerHwnd, string fullPath)
    {
        if (explorerHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(fullPath))
            return false;

        string name = Path.GetFileName(
            fullPath.AsSpan().TrimEnd([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar])).ToString();
        if (string.IsNullOrEmpty(name))
            return false;
        // Single existence probe: the old File.Exists + Directory.Exists pair
        // cost two syscalls on the UI thread per render and per move.
        if (!Path.Exists(fullPath))
            return false;

        // Window lookup lives in ShellWindowLocator (single owner); only the
        // FolderView select action is local.
        return ShellWindowLocator.UseSessionWindow(explorerHwnd, window =>
        {
            dynamic view = window.Document;
            dynamic? item = null;
            try
            {
                item = view.Folder.ParseName(name);
                if (item is null) return false;
                // SVSI_SELECT(1)|DESELECTOTHERS(4)|ENSUREVISIBLE(8)|FOCUSED(16).
                view.SelectItem(item, 29);
                return true;
            }
            finally
            {
                try { Marshal.FinalReleaseComObject(view); } catch { }
                try { if (item is not null) Marshal.FinalReleaseComObject(item); } catch { }
            }
        }, false);
    }

    /// <summary>
    /// Last-resort fallback: asks a NEW Explorer window to reveal the target
    /// (<c>explorer.exe /select</c>). Used only when both in-place paths fail
    /// (gone window / COM navigation error): the primary path
    /// (<see cref="TryNavigateExistingWindow"/>) preserves the session
    /// window, so a new window here means in-place was impossible — opening
    /// one is correct, not a context break. <paramref name="explorerHwnd"/>
    /// is the session window the primaries tried (kept for correlation and
    /// any future HWND-scoped fallback); it is intentionally not passed to
    /// the new process. Must run off the hook thread like all activation.
    /// </summary>
    public static void SelectInExplorer(IntPtr explorerHwnd, string fullPath)
    {
        _ = explorerHwnd; // Session window the primaries tried; intentionally unused here (see contract).
        string args = "/select,\"" + fullPath + "\"";
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = args,
            UseShellExecute = true
        });
    }

    /// <summary>
    /// The Shell command that opens <paramref name="fullPath"/>: a DIRECTORY is
    /// opened by Explorer itself, everything else through the Shell's default
    /// action. Pure decision, so the rule can be pinned without launching
    /// anything. Never throws.
    /// </summary>
    /// <remarks>
    /// A directory is never handed to <see cref="Process.Start(ProcessStartInfo)"/>
    /// as the file name. ShellExecuteEx resolves a name it cannot run by
    /// appending registered executable extensions, so passing
    /// <c>…\Visual Studio\publish</c> ran <c>…\Visual Studio\publish.cmd</c>
    /// instead of opening the folder (owner report 2026-11-15). Explorer has no
    /// such resolution: it opens exactly the folder it is given.
    /// </remarks>
    public static (string FileName, string Arguments) OpenCommand(string? fullPath)
    {
        string path = (fullPath ?? string.Empty).Trim();
        if (path.Length != 0 && Directory.Exists(path))
            return ("explorer.exe", "\"" + path + "\"");
        return (path, string.Empty);
    }

    /// <summary>
    /// Opens one path with the Shell: a folder in Explorer, a file with its
    /// default app (see <see cref="OpenCommand"/>).
    /// </summary>
    public static void OpenPath(string fullPath)
    {
        (string fileName, string arguments) = OpenCommand(fullPath);
        var start = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = true
        };
        if (arguments.Length != 0)
            start.Arguments = arguments;
        Process.Start(start);
    }
}

/// <summary>
/// Selection-mirror boundary: best-effort native select of one result in
/// the session window. Production implementation is
/// <see cref="ShellSelectionSync"/> (Shell COM, STA-only); tests substitute
/// a recording fake to prove the orchestrator mirrors after every render
/// and every move — and never on stale/empty renders.
/// </summary>
public interface ISelectionSync
{
    /// <summary>Selects <paramref name="fullPath"/> in <paramref name="hwnd"/>. Never throws.</summary>
    bool TrySelect(IntPtr hwnd, string fullPath);

    /// <summary>
    /// Drops a pending trailing mirror (if any) so session end never waits
    /// behind a queued Shell-COM round trip. Default no-op so test fakes
    /// keep compiling untouched.
    /// </summary>
    void CancelPending() { }
}

/// <summary>Production <see cref="ISelectionSync"/> over <see cref="ExplorerSelectionService"/>.
/// Trailing-merge debounce: holding Up/Down fires dozens of moves per second
/// and each mirror is a slow Shell-COM round trip (spin up Shell.Application,
/// enumerate windows, ParseName + SelectItem) plus a disk probe — all on the
/// WPF dispatcher. Doing that synchronously per keystroke queues seconds of
/// blocked UI behind the hook's BeginInvoke backlog (the popup freezes while
/// Explorer, updated out-of-proc, visibly keeps moving). So this accepts each
/// request in O(1) (fast validation only) and runs the COM for the LATEST
/// highlight once, ~80ms after the burst ends. The popup stays authoritative
/// (Enter opens the popup's own selection, never Explorer's), so a deferred
/// mirror cannot mis-activate; the worst case is Explorer catching up a beat
/// later. A move that arrives while that update is still running is kept and
/// applied after it, one quiet window later: the older update must not paint
/// last, or the last row or two the user stopped on never appear in Explorer.
/// The mirror reports when its paint has finished. Explorer finishes before
/// the call returns. An Open/Save list paints on its own thread and reports
/// later — the next row waits for that report, which is the same rule.
/// Tests substitute a recording fake and observe the orchestrator's
/// immediate call — this merging lives strictly inside the production sync.
/// The timer fires on the owning dispatcher. Never throws.</summary>
public sealed class ShellSelectionSync : ISelectionSync, IDisposable
{
    private static readonly TimeSpan MergeWindow = TimeSpan.FromMilliseconds(80);

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private readonly SelectionMirrorWork _mirror;
    private readonly object _gate = new();
    private IntPtr _hwnd;
    private string _path = string.Empty;
    private int _mirroring;
    private bool _disposed;

    public ShellSelectionSync() : this(DefaultDispatcher()) { }

    public ShellSelectionSync(Dispatcher? dispatcher) : this(dispatcher, (Action<IntPtr, string>?)null) { }

    /// <summary>
    /// <paramref name="mirror"/> replaces the Explorer update and is finished
    /// when it returns. Tests use it to prove a slow update does not leave
    /// an older file in place. Production passes null and updates Explorer.
    /// </summary>
    internal ShellSelectionSync(Dispatcher? dispatcher, Action<IntPtr, string>? mirror)
        : this(dispatcher, mirror is null ? null : Adapt(mirror))
    {
    }

    /// <summary>
    /// <paramref name="mirror"/> replaces the paint. Call the completion
    /// when the paint has finished, including when it finishes after this
    /// delegate returns. A newer row is held until that call.
    /// </summary>
    internal ShellSelectionSync(Dispatcher? dispatcher, SelectionMirrorWork? mirror)
    {
        _dispatcher = dispatcher ?? DefaultDispatcher();
        _mirror = mirror ?? PaintExplorer;
        _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = MergeWindow
        };
        _timer.Tick += (_, _) => Flush();
    }

    private static void PaintExplorer(IntPtr hwnd, string path, Func<bool> superseded, Action completed)
    {
        bool ok = false;
        try { ok = ExplorerSelectionService.TrySyncSelection(hwnd, path); }
        catch { ok = false; }
        finally
        {
            try { AppLogger.SelectionPainted(hwnd, SelectionPaintKinds.Explorer, ok); } catch { }
            Signal(completed);
        }
    }

    private static SelectionMirrorWork Adapt(Action<IntPtr, string> mirror) =>
        (hwnd, path, superseded, completed) =>
        {
            try { mirror(hwnd, path); }
            finally { Signal(completed); }
        };

    private static Dispatcher DefaultDispatcher()
    {
        try { return System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher; }
        catch { return Dispatcher.CurrentDispatcher; }
    }

    public bool TrySelect(IntPtr hwnd, string fullPath)
    {
        // Fast synchronous validation only (no COM, throttled disk probe):
        // preserves the fail-closed contract (bogus input → false, no timer).
        try
        {
            if (hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(fullPath))
                return false;
            if (!Path.Exists(fullPath))
                return false;
        }
        catch
        {
            return false;
        }

        lock (_gate)
        {
            _hwnd = hwnd;
            _path = fullPath;
        }
        // Restart the merge window: a burst of moves pays exactly one COM
        // call for its final highlight instead of one per keystroke.
        try
        {
            if (_dispatcher.CheckAccess())
            {
                _timer.Stop();
                _timer.Start();
            }
            else
            {
                _dispatcher.BeginInvoke(() => { _timer.Stop(); _timer.Start(); });
            }
        }
        catch
        {
            // Dispatcher gone (shutdown): nothing left to mirror into.
        }
        return true;
    }

    private void Flush()
    {
        // A later arrow can ask for a mirror while this one is still
        // painting. Leave the newer path stored. The running paint rearms
        // when IT finishes, not when this method returns: an Open/Save
        // paint outlives the call, and finishing early let the previous
        // file cover the last row.
        if (Interlocked.CompareExchange(ref _mirroring, 1, 0) != 0)
            return;

        IntPtr hwnd;
        string path;
        try { _timer.Stop(); } catch { }
        lock (_gate)
        {
            hwnd = _hwnd;
            path = _path;
            _hwnd = IntPtr.Zero;
            _path = string.Empty;
        }
        if (_disposed || hwnd == IntPtr.Zero || path.Length == 0)
        {
            Interlocked.Exchange(ref _mirroring, 0);
            return;
        }

        var finished = 0;
        void Finish()
        {
            if (Interlocked.Exchange(ref finished, 1) != 0)
                return;
            Interlocked.Exchange(ref _mirroring, 0);
            Rearm();
        }

        try { _mirror(hwnd, path, () => Superseded(path, hwnd), Finish); }
        catch { Finish(); }
    }

    /// <summary>
    /// True when a newer request is waiting for a DIFFERENT choice (or a
    /// different window): the running paint may abandon its remaining work
    /// at once. Safe by construction — the queue never starts the next
    /// paint before this one reports finished, so an abandoned paint can
    /// never cover the newest row. A wait for the same row is not
    /// supersession: restarting identical work would only slow the
    /// highlight down.
    /// </summary>
    private bool Superseded(string path, IntPtr hwnd)
    {
        try
        {
            lock (_gate)
            {
                if (_path.Length == 0)
                    return false;
                return _hwnd != hwnd
                    || !string.Equals(_path, path, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch
        {
            return false;
        }
    }

    private static void Signal(Action? completed)
    {
        try { completed?.Invoke(); } catch { }
    }

    /// <summary>
    /// Starts one quiet window for a file chosen while a mirror was running.
    /// Posted so it is not lost inside the timer tick that Shell COM pumped.
    /// </summary>
    private void Rearm()
    {
        try
        {
            if (_dispatcher.CheckAccess())
                ArmTimerIfPending();
            else
                _dispatcher.BeginInvoke(ArmTimerIfPending);
        }
        catch { }
    }

    private void ArmTimerIfPending()
    {
        try
        {
            bool pending;
            lock (_gate)
                pending = !_disposed && _path.Length != 0;
            if (!pending)
                return;
            _timer.Stop();
            _timer.Start();
        }
        catch { }
    }

    /// <summary>
    /// Drops the pending trailing mirror (see <see
    /// cref="ISelectionSync.CancelPending"/>): called on session end so Esc
    /// never queues behind a slow Shell-COM round trip. Never throws.
    /// </summary>
    public void CancelPending()
    {
        try
        {
            lock (_gate)
            {
                _hwnd = IntPtr.Zero;
                _path = string.Empty;
            }
            if (_dispatcher.CheckAccess())
                _timer.Stop();
            else
                _dispatcher.BeginInvoke(new Action(() => _timer.Stop()));
        }
        catch { }
    }

    public void Dispose()
    {
        _disposed = true;
        try
        {
            if (_dispatcher.CheckAccess())
                _timer.Stop();
            else
                _dispatcher.BeginInvoke(new Action(() => _timer.Stop()));
        }
        catch { }
    }
}

/// <summary>
/// Paints one highlighted path. Call <paramref name="completed"/> when the
/// paint has finished, even if that is after the delegate returns.
/// <paramref name="superseded"/> turns true once a newer, different choice
/// waits in the queue: the paint may then abandon its remaining work at
/// once — it never touches the target again after <paramref name="completed"/>.
/// </summary>
internal delegate void SelectionMirrorWork(IntPtr hwnd, string path, Func<bool> superseded, Action completed);

/// <summary>
/// One selection mirror for File Explorer and for an Open or Save window.
/// Both wait in <see cref="ShellSelectionSync"/>. Explorer then paints with
/// Shell <c>SelectItem</c>. An Open or Save window is not in Shell.Windows,
/// so the same wait paints through <see cref="IFileDialogNavigator"/> instead.
/// Never throws.
/// </summary>
public sealed class SessionSelectionSync : ISelectionSync, IDisposable
{
    private readonly ShellSelectionSync _shell;

    public SessionSelectionSync(Dispatcher dispatcher, IFileDialogNavigator dialogs)
        : this(dispatcher, dialogs, null)
    {
    }

    /// <summary>
    /// <paramref name="isDialog"/> overrides the window-class check. Tests
    /// pass a fixed answer so they do not need a real Open dialog.
    /// </summary>
    internal SessionSelectionSync(
        Dispatcher dispatcher,
        IFileDialogNavigator dialogs,
        Func<IntPtr, bool>? isDialog)
    {
        if (dialogs is null)
            throw new ArgumentNullException(nameof(dialogs));
        var route = isDialog ?? IsDialog;
        // A dialog paint can take a while (UIA find/realize/scroll on a
        // foreign window), so it receives the queue's superseded predicate
        // and abandons obsolete work as soon as a newer choice waits. The
        // Explorer COM select is one quick call and ignores it.
        _shell = new ShellSelectionSync(dispatcher, (hwnd, path, superseded, done) =>
        {
            if (!route(hwnd))
            {
                try { ExplorerSelectionService.TrySyncSelection(hwnd, path); }
                finally { Signal(done); }
                return;
            }

            try { dialogs.ApplyHighlight(hwnd, path, superseded, done); }
            catch { Signal(done); }
        });
    }

    public bool TrySelect(IntPtr hwnd, string fullPath)
    {
        try { return _shell.TrySelect(hwnd, fullPath); }
        catch { return false; }
    }

    public void CancelPending()
    {
        try { _shell.CancelPending(); } catch { }
    }

    public void Dispose() => _shell.Dispose();

    private static void Signal(Action? completed)
    {
        try { completed?.Invoke(); } catch { }
    }

    private static bool IsDialog(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return false;
            var cls = new StringBuilder(32);
            if (NativeMethods.GetClassName(hwnd, cls, cls.Capacity) <= 0)
                return false;
            return ExplorerContextClassifier.IsDialogRootClass(cls.ToString());
        }
        catch
        {
            return false;
        }
    }
}
