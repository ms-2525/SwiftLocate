using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace ExplorerTypeSearch.Services;

public static class ExplorerSelectionService
{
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

    public static void OpenPath(string fullPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = fullPath,
            UseShellExecute = true
        });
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
/// later. Tests substitute a recording fake and observe the orchestrator's
/// immediate call — this merging lives strictly inside the production sync.
/// STA-only like all Shell COM: the timer fires on the owning dispatcher.
/// Never throws.</summary>
public sealed class ShellSelectionSync : ISelectionSync, IDisposable
{
    private static readonly TimeSpan MergeWindow = TimeSpan.FromMilliseconds(80);

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private readonly object _gate = new();
    private IntPtr _hwnd;
    private string _path = string.Empty;
    private bool _disposed;

    public ShellSelectionSync() : this(DefaultDispatcher()) { }

    public ShellSelectionSync(Dispatcher? dispatcher)
    {
        _dispatcher = dispatcher ?? DefaultDispatcher();
        _timer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = MergeWindow
        };
        _timer.Tick += (_, _) => Flush();
    }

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
            return;
        try { ExplorerSelectionService.TrySyncSelection(hwnd, path); } catch { }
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
