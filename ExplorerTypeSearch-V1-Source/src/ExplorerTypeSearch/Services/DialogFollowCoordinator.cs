using System.Windows.Threading;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Window-probe seam for dialog folder-follow. Production is
/// <see cref="LiveDialogFollowProbe"/> (same Win32/COM reads the
/// controller used inline). Tests substitute a fake so Observe/idle/steer
/// stay deterministic without a live Explorer window.
/// </summary>
public interface IDialogFollowProbe
{
    IntPtr GetForegroundRoot(IntPtr hwnd);
    string RootClassOf(IntPtr hwnd);
    string TryResolveFolder(IntPtr hwnd);
    bool IsShellWindow(IntPtr hwnd);
    IntPtr GetForegroundWindow();
    string OwningProcessName(IntPtr hwnd);
}

/// <summary>
/// Production <see cref="IDialogFollowProbe"/>: the exact reads
/// <c>AppController.TrackDialogFollow</c> used before the extract.
/// Never throws past the inner fail-soft (empty / false / unknown).
/// </summary>
public sealed class LiveDialogFollowProbe : IDialogFollowProbe
{
    public static LiveDialogFollowProbe Instance { get; } = new();

    public IntPtr GetForegroundRoot(IntPtr hwnd) =>
        ExplorerContextService.GetForegroundRoot(hwnd);

    public string RootClassOf(IntPtr hwnd) =>
        ExplorerContextService.RootClassOf(hwnd);

    public string TryResolveFolder(IntPtr hwnd) =>
        ExplorerContextService.TryResolveFolder(hwnd);

    public IntPtr GetForegroundWindow() => NativeMethods.GetForegroundWindow();

    public bool IsShellWindow(IntPtr hwnd)
    {
        try
        {
            return string.Equals(OwningProcessName(hwnd), "explorer", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public string OwningProcessName(IntPtr hwnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0)
                return "unknown";
            using var proc = System.Diagnostics.Process.GetProcessById(unchecked((int)pid));
            return proc.ProcessName;
        }
        catch
        {
            return "unknown";
        }
    }
}

/// <summary>
/// Listary Quick Switch execution: feeds Explorer/dialog foreground
/// observations into <see cref="DialogFolderSyncService"/> and steers a
/// foreground native file dialog back to the last folder on return.
/// Extracted verbatim from <c>AppController</c> so the controller only
/// forwards the event. Navigation is deferred to idle and re-checks the
/// foreground first. Fail-closed throughout. Never throws.
/// </summary>
public sealed class DialogFollowCoordinator
{
    private readonly DialogFolderSyncService _sync;
    private readonly IFileDialogNavigator _navigator;
    private readonly IDialogFollowProbe _probe;
    private readonly Action<Action> _deferIdle;
    private readonly Action<Action> _runOffThread;
    private readonly Func<IntPtr, bool>? _searchOwnsDialog;
    private IntPtr _lastExplorerHwnd;

    public DialogFollowCoordinator(
        DialogFolderSyncService sync,
        IFileDialogNavigator navigator,
        IDialogFollowProbe probe,
        Action<Action> deferIdle,
        Action<Action> runOffThread,
        Func<IntPtr, bool>? searchOwnsDialog = null)
    {
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        _navigator = navigator ?? throw new ArgumentNullException(nameof(navigator));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _deferIdle = deferIdle ?? throw new ArgumentNullException(nameof(deferIdle));
        _runOffThread = runOffThread ?? throw new ArgumentNullException(nameof(runOffThread));
        _searchOwnsDialog = searchOwnsDialog;
    }

    /// <summary>
    /// Production wiring: idle on the WPF dispatcher, steer on the pool.
    /// Same timing as the pre-extract controller path.
    /// </summary>
    public static DialogFollowCoordinator ForDispatcher(
        DialogFolderSyncService sync,
        IFileDialogNavigator navigator,
        Dispatcher dispatcher,
        Func<IntPtr, bool>? searchOwnsDialog = null) =>
        new(
            sync,
            navigator,
            LiveDialogFollowProbe.Instance,
            a => dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, a),
            a => { _ = Task.Run(a); },
            searchOwnsDialog);

    public void Observe(IntPtr foregroundHwnd)
    {
        try
        {
            ObserveCore(foregroundHwnd);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("dialog-follow", AppLogger.ErrorCategory(ex));
        }
    }

    private void ObserveCore(IntPtr foregroundHwnd)
    {
        IntPtr root = _probe.GetForegroundRoot(foregroundHwnd);
        if (root == IntPtr.Zero)
            return;
        string rootClass = _probe.RootClassOf(root);
        if (AppLogger.IsEnabled(AppLogLevel.Debug))
            AppLogger.ForegroundMoved(root, rootClass, _probe.OwningProcessName(root));
        // Explorer visit (folder-follow): any window owned by the Windows
        // shell that is backed by a real folder counts — resolved from the
        // EVENT window itself, never from the current foreground (which
        // Win11's Alt+Tab flapping has already moved on from). The visit
        // gate is still "shell-owned + shows a folder". Explorer *frames*
        // (CabinetWClass/ExploreWClass) are also remembered when COM has
        // not published a folder yet, so a later dialog return can retry.
        if (_probe.IsShellWindow(root))
        {
            string folder = _probe.TryResolveFolder(root);
            if (folder.Length != 0 || ExplorerContextClassifier.IsExplorerRootClass(rootClass))
                _lastExplorerHwnd = root;
            if (_sync.NoteExplorerFolder(folder))
                AppLogger.DialogExplorerNoted(AppLogger.FolderId(folder));
            return;
        }
        if (!ExplorerContextClassifier.IsDialogRootClass(rootClass))
            return;
        _sync.NoteDialogSeen(root);
        AppLogger.DialogSeen(root, _probe.OwningProcessName(root));
        // Live folder before the already-synced check: in-window navigation
        // never fired a visit, so last-folder can still name the previous
        // directory. A same-path re-read is a no-op (not a fake return).
        if (_lastExplorerHwnd != IntPtr.Zero)
        {
            string liveNow = _probe.TryResolveFolder(_lastExplorerHwnd);
            if (_sync.RefreshExplorerFolder(liveNow))
                AppLogger.DialogExplorerNoted(AppLogger.FolderId(liveNow));
        }
        bool shouldSync = _sync.ShouldSyncDialog(root, out string target);
        if (!shouldSync)
        {
            string reason = _sync.SyncBlockReason(root);
            // COM can still be a beat behind at this instant. Recheck live
            // at idle when the only block is already-synced; not-return /
            // no-folder stay skipped (Quick Switch is on-return only).
            if (reason != DialogSyncReasons.AlreadySynced || _lastExplorerHwnd == IntPtr.Zero)
            {
                AppLogger.DialogSyncSkipped(reason);
                return;
            }
            target = _sync.LastExplorerFolder;
        }
        IntPtr dialog = root;
        string recordedFolder = target;
        IntPtr explorerHwnd = _lastExplorerHwnd;
        // A search open on this dialog owns the keyboard. Steering now would
        // fight that search and can press Enter into the address bar.
        if (_searchOwnsDialog?.Invoke(dialog) == true)
        {
            AppLogger.DialogSyncSkipped(DialogSyncReasons.SearchActive);
            return;
        }
        // COM half stays on the idle callback (STA-only Shell resolve +
        // foreground re-check); the steering half runs off-thread because
        // IFileDialogNavigator.TryNavigate blocks on bounded move-confirm
        // polls. The dispatcher must never wait on a foreign dialog.
        _deferIdle(() =>
        {
            string targetFolder;
            try
            {
                if (_probe.GetForegroundRoot(_probe.GetForegroundWindow()) != dialog)
                {
                    AppLogger.DialogSyncSkipped(DialogSyncReasons.MovedOn);
                    return;
                }
                string live = _probe.TryResolveFolder(explorerHwnd);
                if (_sync.RefreshExplorerFolder(live))
                    AppLogger.DialogExplorerNoted(AppLogger.FolderId(live));
                if (!_sync.ShouldSyncDialog(dialog, out targetFolder))
                {
                    AppLogger.DialogSyncSkipped(_sync.SyncBlockReason(dialog));
                    return;
                }
                if (targetFolder.Length == 0)
                    targetFolder = live.Length != 0 ? live : recordedFolder;
            }
            catch (Exception ex)
            {
                AppLogger.Unexpected("dialog-follow", AppLogger.ErrorCategory(ex));
                return;
            }
            string folder = targetFolder;
            _runOffThread(() =>
            {
                try
                {
                    // Re-check on the pool: the user can Alt+Tab away in the
                    // gap between idle and this worker. Never send keys to
                    // a background Save dialog (that Enter is Save).
                    if (_probe.GetForegroundRoot(_probe.GetForegroundWindow()) != dialog)
                    {
                        AppLogger.DialogSyncSkipped(DialogSyncReasons.MovedOn);
                        return;
                    }
                    AppLogger.DialogCommitStarted(dialog, AppLogger.FolderId(folder));
                    string before = _navigator.ReadAddressFingerprint(dialog);
                    bool ok = _navigator.TryNavigate(dialog, folder);
                    // Only pin on success: a fail-closed abort (not
                    // foreground, focus never reached the address bar)
                    // must be retryable when the user returns.
                    if (ok)
                    {
                        _sync.MarkSynced(dialog, folder);
                        AppLogger.DialogSynced(AppLogger.FolderId(folder), true);
                        VerifyDialogMoved(dialog, before);
                    }
                    else
                        AppLogger.DialogSyncSkipped(DialogSyncReasons.Unsupported);
                }
                catch (Exception ex)
                {
                    AppLogger.Unexpected("dialog-follow", AppLogger.ErrorCategory(ex));
                }
            });
        });
    }

    /// <summary>
    /// Post-commit truth check (diagnostics): re-reads the picker's address
    /// band ~2s after a dispatched navigation and logs whether it actually
    /// moved (before/after one-way hashes — never paths). Always fire-and-
    /// forget on the threadpool — never the injected idle/steer hooks, so
    /// tests that run steer synchronously are not blocked for 2s.
    /// </summary>
    private void VerifyDialogMoved(IntPtr dialog, string before)
    {
        try
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(2000).ConfigureAwait(false);
                    string after = _navigator.ReadAddressFingerprint(dialog);
                    AppLogger.DialogVerifyResult(before, after);
                }
                catch (Exception ex)
                {
                    AppLogger.Unexpected("dialog-follow", AppLogger.ErrorCategory(ex));
                }
            });
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("dialog-follow", AppLogger.ErrorCategory(ex));
        }
    }
}
