using System.IO;
using System.Windows.Threading;
using System.Drawing;
using System.Windows.Forms;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;

namespace ExplorerTypeSearch;

public sealed class AppController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly KeyboardHookService _keyboard;
    private readonly MouseHookService _mouse;
    private readonly ForegroundWatcherService _foreground;
    private readonly ExplorerContextService _explorer;
    private readonly SearchOrchestrator _sessions;
    private readonly SearchPopup _popup;
    private readonly SearchSettings _settings;
    // Listary Quick Switch parity (dialog folder-follow): last-Explorer-folder
    // state + the Win32 navigator that steers native file dialogs. The service
    // owns the state, the policy owns the decision, the controller only feeds
    // observations (foreground + FileList keystrokes) and executes.
    private readonly DialogFolderSyncService _dialogSync;
    private readonly IFileDialogNavigator _dialogNavigator;
    // Last Explorer frame (CabinetWClass/ExploreWClass, or any shell window
    // that already resolved a folder). Read for the window's LIVE folder on
    // dialog return and at idle commit: tab switches and same-window
    // navigation fire no foreground event, and a brand-new frame can miss
    // the first COM publish. Remember the HWND even when that first resolve
    // is empty so the dialog path can retry. Never remember tray/XAML
    // staging islands. Decision state stays in DialogFolderSyncService.
    private IntPtr _lastExplorerHwnd;
    private readonly NotifyIcon _tray;
    // Product icon backing the tray. Owned (disposed with the controller)
    // unless the load fell back to the shared system icon, which must never
    // be disposed.
    private readonly Icon _trayIcon;
    private readonly bool _ownsTrayIcon;
    // True while the tray context menu is open. Right-clicking the tray icon
    // must not end the session: the menu is our own app, not attention loss
    // (reported live: opening it hid the search box). Tracked via the menu's
    // own Opened/Closed events — never via foreground heuristics.
    private bool _trayMenuOpen;
    private readonly ToolStripMenuItem _startOnLoginItem;
    private readonly IEverythingHost _host;

    public AppController(
        Dispatcher dispatcher,
        KeyboardHookService keyboard,
        MouseHookService mouse,
        ForegroundWatcherService foreground,
        ExplorerContextService explorer,
        SearchOrchestrator sessions,
        SearchPopup popup,
        SearchSettings? settings = null,
        DialogFolderSyncService? dialogSync = null,
        IFileDialogNavigator? dialogNavigator = null,
        IEverythingHost? host = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
        _mouse = mouse ?? throw new ArgumentNullException(nameof(mouse));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _explorer = explorer ?? throw new ArgumentNullException(nameof(explorer));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _popup = popup ?? throw new ArgumentNullException(nameof(popup));
        _settings = settings ?? new SearchSettings();
        _dialogSync = dialogSync ?? new DialogFolderSyncService();
        _dialogNavigator = dialogNavigator ?? new FileDialogNavigator();
        _host = host ?? EverythingHostService.AlwaysReady;

        _trayIcon = LoadProductIcon(out _ownsTrayIcon);
        _tray = new NotifyIcon
        {
            Icon = _trayIcon,
            Visible = true,
            Text = "SwiftLocate"
        };
        var menu = new ContextMenuStrip();
        _startOnLoginItem = new ToolStripMenuItem("Start on login")
        {
            Name = "StartOnLogin",
        };
        _startOnLoginItem.Click += (_, _) => ToggleStartOnLogin();
        menu.Items.Add(_startOnLoginItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => System.Windows.Application.Current.Shutdown());
        // Re-read the shortcut file every time the menu opens: the file is
        // the tick's source of truth, so a hand-delete via shell:startup
        // cannot leave a stale check.
        menu.Opening += (_, _) => SyncStartOnLoginUi();
        menu.Opened += (_, _) => _trayMenuOpen = true;
        menu.Closed += (_, _) => _trayMenuOpen = false;
        _tray.ContextMenuStrip = menu;

        _popup.ResultActivated += (_, result) => ActivateResult(result);
        // Match-mode menu (concrete popup — the ISearchPopup seam stays
        // untouched): reflect the persisted mode, then persist + re-search
        // on every change. Fire-and-forget like the other session entries.
        _popup.SetMatchMode(_settings.MatchMode);
        _popup.MatchModeChanged += (_, mode) =>
        {
            if (mode == _settings.MatchMode)
                return;
            _settings.MatchMode = mode;
            _settings.Save();
            _ = _sessions.RefreshAsync();
        };
        // Result-limit menu (same concrete-popup rule as the match mode:
        // the ISearchPopup seam stays untouched). Paint the persisted limit,
        // then persist + re-search on every change. The popup repaints from
        // the clamped setting afterwards so the pill can never lie.
        _popup.SetMaxResults(_settings.MaxResults);
        _popup.MaxResultsChanged += (_, value) =>
        {
            int clamped = SearchSettings.ClampMaxResults(value);
            if (clamped == _settings.MaxResults)
            {
                _popup.SetMaxResults(clamped);
                return;
            }
            _settings.MaxResults = clamped;
            _settings.Save();
            _popup.SetMaxResults(_settings.MaxResults);
            _ = _sessions.RefreshAsync();
        };
        // Popup-size menu (same concrete-popup rule as the match mode:
        // the ISearchPopup seam stays untouched). Paint the persisted scale,
        // then persist + apply live on every change. Pure view: no re-search
        // (there is nothing to re-query — only pixels moved). The popup
        // repaints from the normalized setting afterwards so the pill can
        // never lie. 100% is today's exact tree.
        _popup.SetPopupScale(_settings.PopupScale);
        _popup.PopupSizeChanged += (_, scale) =>
        {
            double normalized = SearchSettings.NormalizePopupScale(scale);
            if (normalized == _settings.PopupScale)
            {
                _popup.SetPopupScale(normalized);
                return;
            }
            _settings.PopupScale = normalized;
            _settings.Save();
            _popup.SetPopupScale(_settings.PopupScale);
        };
        // Start-on-login is NOT a settings.json key: the Startup-folder
        // shortcut is the source of truth (same rule as the tray tick).
        _popup.StartOnLoginMenuOpening += (_, _) =>
        {
            SyncStartOnLoginUi();
            SyncEverythingStatusUi();
        };
        _popup.StartOnLoginClicked += (_, _) => ToggleStartOnLogin();
        SyncStartOnLoginUi();
        SyncEverythingStatusUi();
    }

    /// <summary>
    /// Flip the Startup-folder shortcut, then paint both menus from the
    /// file that actually exists — a failed write must never leave the
    /// tick / ON pill lying.
    /// </summary>
    private void ToggleStartOnLogin()
    {
        StartupShortcutService.Toggle();
        SyncStartOnLoginUi();
    }

    private void SyncStartOnLoginUi()
    {
        bool on = StartupShortcutService.IsEnabled;
        _startOnLoginItem.Checked = on;
        _popup.SetStartOnLogin(on);
    }

    /// <summary>
    /// Paint lens + Everything row from the host. Probe only — never starts
    /// a process (start is EnsureRunning on launch / typed search).
    /// </summary>
    private void SyncEverythingStatusUi()
    {
        try
        {
            _popup.SetEverythingStatus(_host.Probe());
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            _popup.SetEverythingStatus(EverythingHostStatus.NotInstalled);
        }
    }

    /// <summary>
    /// Loads the product icon (embedded <c>assets/app.ico</c>) for the tray.
    /// Fail-soft to the generic system icon: a missing resource must never
    /// break startup — the tray still works, just with a plainer glyph.
    /// Embedded resource: the tray never depends on a loose file next to
    /// the exe (folder publish is the ship form; single-file is banned).
    /// </summary>
    private static Icon LoadProductIcon(out bool owned)
    {
        try
        {
            using var stream = typeof(AppController).Assembly
                .GetManifestResourceStream("SwiftLocate.assets.app.ico");
            if (stream is not null)
            {
                owned = true;
                return new Icon(stream);
            }
        }
        catch { }
        owned = false;
        return SystemIcons.Application;
    }

    /// <summary>
    /// Production composition root: wires the real hooks, context service,
    /// popup, and orchestrator (Everything search + popup adapter +
    /// dispatcher invoker + shell selection mirror). All construction lives
    /// here so the instance constructor only declares its collaborators
    /// (tests build <see cref="AppController"/> directly with substitutes).
    /// </summary>
    public static AppController CreateDefault(Dispatcher dispatcher)
    {
        var popup = new SearchPopup();
        var settings = SearchSettings.Load();
        var host = new EverythingHostService();
        return new AppController(
            dispatcher,
            new KeyboardHookService(),
            new MouseHookService(),
            new ForegroundWatcherService(),
            new ExplorerContextService(),
            new SearchOrchestrator(
                new EverythingSearchService(),
                new SearchPopupAdapter(popup),
                new DispatcherUiInvoker(dispatcher),
                new ShellSelectionSync(dispatcher),
                settings,
                host),
            popup,
            settings,
            host: host);
    }

    public void Start()
    {
        // Non-blocking dispatch by contract: the hook thread only enqueues
        // to the dispatcher and returns; classification/COM/search/UI all
        // happen in HandleKey on the dispatcher. Session-owned keys
        // (unmodified typing keys + Up/Down/Delete/Enter/Backspace while a
        // session is active — see KeyOwnershipPolicy) are additionally
        // swallowed so Explorer's native type-ahead/selection cannot fight
        // the popup mid-session. The hook callback itself makes ZERO logger
        // calls (it must stay O(1) with no I/O).
        try
        {
            // Send priority (200ms budget): keystrokes jump ahead of queued
            // Normal renders/mirrors instead of waiting behind them — input
            // always wins, and the stale-guard drops superseded renders when
            // the queue drains. Esc-to-hidden (400-750ms log-proven waits)
            // and second-keystroke appends were paying that queue.
            _keyboard.Start(
                e => _dispatcher.BeginInvoke(DispatcherPriority.Send, () => HandleKey(e)),
                press => KeyOwnershipPolicy.Decide(press, _sessions.IsSessionActive) == KeyOwnership.SessionOwned);
            AppLogger.HookInstalled();
        }
        catch (Exception ex)
        {
            // TDD §15: fail startup with a clear diagnostic. Log first (the
            // throw still fails fast so a dead hook can never run silent).
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            throw;
        }

        // Session dismissal (owner requirement: a session is keyboard-driven;
        // ANY attention shift ends it) plus dialog folder-follow (which must
        // observe foreground moves with NO session active — the common case).
        // Both watchers are observe-only event sources with the same
        // non-blocking contract as the keyboard hook: O(1) capture on the
        // system thread, decisions here on the dispatcher. The mouse hook
        // stays session-gated (clicks only dismiss); the foreground watcher
        // is deliberately UNGATED — HandleForeground self-guards dismissal
        // with IsSessionActive, while folder-follow needs every move.
        // Install failures fail startup fast for the same reason
        // as the keyboard hook — a session that cannot be dismissed would go
        // silently stale. Typing is unaffected: no keystroke dismisses (see
        // SessionDismissalPolicy), only foreground moves and button-downs
        // outside the popup do.
        try
        {
            _mouse.Start(
                e => _dispatcher.BeginInvoke(() => HandleMouseClick(e)),
                () => _sessions.IsSessionActive);
            _foreground.Start(
                hwnd => _dispatcher.BeginInvoke(() => HandleForeground(hwnd)));
        }
        catch (Exception ex)
        {
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            // The keyboard hook above is already installed: remove it before
            // failing fast so a half-started controller never leaves a live
            // global hook behind. Dispose never throws past this point.
            try { _keyboard.Dispose(); } catch { }
            throw;
        }

        // Idle warmup (best-effort, never throws): first WPF Show is
        // 500-800ms log-proven (session.start→popup.show on a fresh process
        // vs ~4ms when the HWND stays composited). EnsureWarm keeps that
        // HWND off-screen instead of Hide-and-rebuild. Shell COM, screens,
        // and common icons pay here too. Explorer-focus re-arms the same
        // path so a pause in a live Explorer window does not go cold.
        try
        {
            _dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle, new Action(Warmup));
        }
        catch { }

        // One-shot Everything start (silent, no popup). Never blocks Start:
        // wait-for-IPC runs on a worker. A failed start stays fail-soft —
        // SwiftLocate remains in the tray. No further checks after this:
        // per the owner policy the host is probed here at startup and again
        // only on the lens menu (user looking) or after a proven query
        // failure — never per keystroke or per foreground move.
        try
        {
            var host = _host;
            var popup = _popup;
            var dispatcher = _dispatcher;
            _ = Task.Run(async () =>
            {
                try
                {
                    var status = await host.EnsureRunningAsync(
                        EverythingStartTrigger.Launch, CancellationToken.None)
                        .ConfigureAwait(false);
                    // Paint the outcome directly (no second Probe): this is
                    // still the startup check, not a new one.
                    try
                    {
                        _ = dispatcher.BeginInvoke(new Action(() =>
                        {
                            try { popup.SetEverythingStatus(status); } catch { }
                        }));
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
                }
            });
        }
        catch { }
    }

    /// <summary>
    /// Pays the first-session cold bills at idle (see <c>Start</c>). Leaves
    /// the popup GPU-warm off-screen (no taskbar, no focus steal, no UIA
    /// id) so the first real ShowFor skips HWND creation, D3D rebuild, and
    /// template inflation. Then spins up Shell COM, the WinForms screen
    /// cache, and the common icon set. Every step is individually guarded:
    /// a failed warmup must never break startup, it only means the first
    /// keystroke stays as slow as before.
    /// </summary>
    private void Warmup()
    {
        // Timed (one app.warmup line per process): a failed/skipped warmup
        // leaves the first keystroke paying the 500-800ms cold D3D rebuild,
        // which alone blows the 200ms keypress→pixels budget.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool ok = true;
        try
        {
            try { _popup.EnsureWarm(); } catch { ok = false; }
            try { _ = System.Windows.Forms.Screen.AllScreens.Length; } catch { }
            try { ShellWindowLocator.Warmup(); } catch { }
            try { SystemFileIcons.Warmup(); } catch { }
        }
        finally
        {
            try
            {
                sw.Stop();
                AppLogger.WarmupDone(sw.ElapsedMilliseconds, ok);
            }
            catch { }
        }
    }

    /// <summary>
    /// Foreground changed while a session may be active (Alt+Tab, taskbar
    /// switch, Win/Start, dialogs, lock). Ends the session unless the new
    /// foreground root IS our own chrome. GA_ROOT resolution first: the
    /// raw handle is often a child (DirectUIHWND) of the session window.
    /// Clicks anywhere inside the search app never dismiss: our own popup
    /// becoming foreground, the lens settings menu (a separate window
    /// outside the popup rect) taking foreground while open, the Features
    /// readme pop, and the tray menu all belong to the session being used —
    /// not attention loss. Own-chrome is recognized by PROCESS (any
    /// top-level window owned by us), never by the menu-open flags: the old
    /// unconditional <c>IsMenuOpen</c> / tray guards suppressed EVERY
    /// dismissal while a menu was open, so Alt+Tab or click-away with the
    /// lens menu showing stranded the session (the menu auto-closed but the
    /// missed dismissal never re-fired).
    /// </summary>
    private void HandleForeground(IntPtr foregroundHwnd)
    {
        // Dialog folder-follow runs for EVERY foreground change, session or
        // not — the common case (picker open, no typing anywhere) has no
        // search session at all. Observe-only here; navigation is deferred to
        // ApplicationIdle and re-verified there. Never affects dismissal below.
        try { TrackDialogFollow(foregroundHwnd); } catch { }
        try { WarmForExplorer(foregroundHwnd); } catch { }
        if (!_sessions.IsSessionActive)
            return;
        IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
        // Own chrome foreground is interacting with the search app,
        // never attention leaving it (popup, lens menu, Features pop,
        // tray menu — all our PID).
        if (_popup.IsOwnWindow(root))
            return;
        if (IsOwnProcessWindow(root))
            return;
        if (SessionDismissalPolicy.ShouldDismissOnForeground(
                true, _sessions.SessionHwnd, root))
        {
            _sessions.ForegroundLost();
            try { _popup.CloseMenu(); } catch { }
        }
    }

    /// <summary>
    /// True when <paramref name="hwnd"/> (GA_ROOT-resolved inside) belongs
    /// to this process — i.e. our own popup, lens menu, Features pop, or
    /// tray menu. Used for dismissal only: any such foreground / click is
    /// interacting with the search app, never attention loss. Zero or
    /// unreadable resolves to false (fail-safe toward closing). Never throws.
    /// </summary>
    private static bool IsOwnProcessWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return false;
            IntPtr root = ExplorerContextService.GetForegroundRoot(hwnd);
            if (root == IntPtr.Zero)
                root = hwnd;
            NativeMethods.GetWindowThreadProcessId(root, out uint pid);
            if (pid == 0)
                return false;
            return pid == (uint)Environment.ProcessId;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when the screen point lands on our own chrome (lens menu,
    /// Features pop, tray menu — anything our PID owns). Resolved via
    /// <c>WindowFromPoint</c> + <see cref="IsOwnProcessWindow"/> in physical
    /// pixels (the same space as the mouse hook). Unresolvable reads as
    /// false so the session ends rather than going stale. Never throws.
    /// </summary>
    private static bool IsClickOnOwnChrome(int x, int y)
    {
        try
        {
            IntPtr hwnd = NativeMethods.WindowFromPoint(
                new NativeMethods.POINT { X = x, Y = y });
            if (hwnd == IntPtr.Zero)
                return false;
            return IsOwnProcessWindow(hwnd);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Cheap keep-alive: when an Explorer frame is focused and no session
    /// is live, re-arm the off-screen popup so the first letter does not pay
    /// a cold D3D/IPC bill. ALSO primes the fast-start folder cache (200ms
    /// budget): full classification runs here — off any keystroke — so the
    /// next first keystroke can skip its own 150-650ms UIA walk + Shell COM.
    /// No-op while a session, our own chrome, or a non-Explorer window is in
    /// front. Never throws. Deliberately NO host Probe here (owner policy:
    /// checked at startup + on error only) — the one IPC ping per foreground
    /// move was pure repeated cost.
    /// </summary>
    private void WarmForExplorer(IntPtr foregroundHwnd)
    {
        if (_sessions.IsSessionActive)
            return;
        if (_trayMenuOpen || _popup.IsMenuOpen)
            return;
        IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
        if (root == IntPtr.Zero || _popup.IsOwnWindow(root))
            return;
        string rootClass = ExplorerContextService.RootClassOf(root);
        if (!ExplorerContextClassifier.IsExplorerRootClass(rootClass))
            return;
        try { _popup.EnsureWarm(); } catch { }
        try { _explorer.PrimeFromForeground(root); } catch { }
    }

    /// <summary>
    /// Listary Quick Switch parity (dialog folder-follow): feeds Explorer
    /// folder visits into <see cref="DialogFolderSyncService"/> and steers a
    /// foreground native file dialog back to the last folder on return.
    /// Observe-only on this path: classification + state only. Navigation is
    /// deferred to ApplicationIdle (the dialog may still be painting) and
    /// re-checks the foreground first, so a user who already moved on never
    /// gets a background dialog steered from under another app. Fail-closed
    /// throughout — any doubt logs one Debug line and skips.
    /// </summary>
    private void TrackDialogFollow(IntPtr foregroundHwnd)
    {
        IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
        if (root == IntPtr.Zero)
            return;
        string rootClass = ExplorerContextService.RootClassOf(root);
        if (AppLogger.IsEnabled(AppLogLevel.Debug))
            AppLogger.ForegroundMoved(root, rootClass, OwningProcessName(root));
        // Explorer visit (folder-follow): any window owned by the Windows
        // shell that is backed by a real folder counts — resolved from the
        // EVENT window itself, never from the current foreground (which
        // Win11's Alt+Tab flapping has already moved on from). The visit
        // gate is still "shell-owned + shows a folder". Explorer *frames*
        // (CabinetWClass/ExploreWClass) are also remembered when COM has
        // not published a folder yet, so a later dialog return can retry.
        if (IsShellWindow(root))
        {
            string folder = ExplorerContextService.TryResolveFolder(root);
            if (folder.Length != 0 || ExplorerContextClassifier.IsExplorerRootClass(rootClass))
                _lastExplorerHwnd = root;
            if (_dialogSync.NoteExplorerFolder(folder))
                AppLogger.DialogExplorerNoted(AppLogger.FolderId(folder));
            return;
        }
        if (!ExplorerContextClassifier.IsDialogRootClass(rootClass))
            return;
        _dialogSync.NoteDialogSeen(root);
        AppLogger.DialogSeen(root, OwningProcessName(root));
        // Live folder before the already-synced check: in-window navigation
        // never fired a visit, so last-folder can still name the previous
        // directory. A same-path re-read is a no-op (not a fake return).
        if (_lastExplorerHwnd != IntPtr.Zero)
        {
            string liveNow = ExplorerContextService.TryResolveFolder(_lastExplorerHwnd);
            if (_dialogSync.RefreshExplorerFolder(liveNow))
                AppLogger.DialogExplorerNoted(AppLogger.FolderId(liveNow));
        }
        bool shouldSync = _dialogSync.ShouldSyncDialog(root, out string target);
        if (!shouldSync)
        {
            string reason = _dialogSync.SyncBlockReason(root);
            // COM can still be a beat behind at this instant. Recheck live
            // at idle when the only block is already-synced; not-return /
            // no-folder stay skipped (Quick Switch is on-return only).
            if (reason != DialogSyncReasons.AlreadySynced || _lastExplorerHwnd == IntPtr.Zero)
            {
                AppLogger.DialogSyncSkipped(reason);
                return;
            }
            target = _dialogSync.LastExplorerFolder;
        }
        IntPtr dialog = root;
        string recordedFolder = target;
        IntPtr explorerHwnd = _lastExplorerHwnd;
        // COM half stays on the dispatcher (STA-only Shell resolve +
        // foreground re-check); the steering half runs on the pool because
        // IFileDialogNavigator.TryNavigate blocks on bounded move-confirm
        // polls (pure Win32 sends, thread-agnostic). The dispatcher must
        // never wait on a foreign dialog.
        _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            string targetFolder;
            try
            {
                if (ExplorerContextService.GetForegroundRoot(NativeMethods.GetForegroundWindow()) != dialog)
                {
                    AppLogger.DialogSyncSkipped(DialogSyncReasons.MovedOn);
                    return;
                }
                string live = ExplorerContextService.TryResolveFolder(explorerHwnd);
                if (_dialogSync.RefreshExplorerFolder(live))
                    AppLogger.DialogExplorerNoted(AppLogger.FolderId(live));
                if (!_dialogSync.ShouldSyncDialog(dialog, out targetFolder))
                {
                    AppLogger.DialogSyncSkipped(_dialogSync.SyncBlockReason(dialog));
                    return;
                }
                if (targetFolder.Length == 0)
                    targetFolder = live.Length != 0 ? live : recordedFolder;
            }
            catch
            {
                return;
            }
            string folder = targetFolder;
            _ = Task.Run(() =>
            {
                try
                {
                    // Re-check on the pool: the user can Alt+Tab away in the
                    // gap between idle and this worker. Never send keys to
                    // a background Save dialog (that Enter is Save).
                    if (ExplorerContextService.GetForegroundRoot(NativeMethods.GetForegroundWindow()) != dialog)
                    {
                        AppLogger.DialogSyncSkipped(DialogSyncReasons.MovedOn);
                        return;
                    }
                    AppLogger.DialogCommitStarted(dialog, AppLogger.FolderId(folder));
                    string before = _dialogNavigator.ReadAddressFingerprint(dialog);
                    bool ok = _dialogNavigator.TryNavigate(dialog, folder);
                    // Only pin on success: a fail-closed abort (not
                    // foreground, focus never reached the address bar)
                    // must be retryable when the user returns.
                    if (ok)
                    {
                        _dialogSync.MarkSynced(dialog, folder);
                        AppLogger.DialogSynced(AppLogger.FolderId(folder), true);
                        VerifyDialogMoved(dialog, before);
                    }
                    else
                        AppLogger.DialogSyncSkipped(DialogSyncReasons.Unsupported);
                }
                catch { }
            });
        }));
    }

    /// <summary>
    /// True when <paramref name="hwnd"/> belongs to the Windows shell process
    /// (Explorer frames of any class, taskbar, desktop — the folder-resolve
    /// gate after this decides which ones show a folder). Never throws.
    /// </summary>
    private static bool IsShellWindow(IntPtr hwnd)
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

    /// <summary>
    /// Owning process name for a dialog HWND (folder-follow diagnostics: tells
    /// a standard picker from a custom one). Product name only, sanitized at
    /// the log boundary; "unknown" when unreadable. Never throws.
    /// </summary>
    private static string OwningProcessName(IntPtr hwnd)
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

    /// <summary>
    /// Post-commit truth check (diagnostics): re-reads the picker's address
    /// band ~2s after a dispatched navigation and logs whether it actually
    /// moved (before/after one-way hashes — never paths). Fire-and-forget on
    /// the threadpool: cross-thread sends are synchronous and safe, and every
    /// failure (app exiting, dialog closed) just skips the line. Never throws.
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
                    string after = _dialogNavigator.ReadAddressFingerprint(dialog);
                    AppLogger.DialogVerifyResult(before, after);
                }
                catch { }
            });
        }
        catch { }
    }

    /// <summary>
    /// Mouse button pressed while a session may be active. LEFT button
    /// outside the popup AND outside our own chrome ends the session (the
    /// click commits attention elsewhere); clicks INSIDE the popup never
    /// reach here (the view reports them as inside, and its own handlers
    /// select/double-click), and clicks on our own chrome (lens settings
    /// menu, Features pop, tray menu — all our PID via <see
    /// cref="IsClickOnOwnChrome"/>) belong to an open session being
    /// configured, so they must not dismiss it. Wheel events never arrive
    /// here — the hook does not dispatch them.
    /// Non-left buttons (right/middle/X) NEVER dismiss: they open context
    /// menus rather than committing focus — notably the tray icon's own
    /// right-click, which must leave the session alone (the button-down lands
    /// before the menu opens, so a menu-open guard alone would be too late).
    /// A foreign context menu still ends the session moments later when it
    /// takes foreground (see HandleForeground); ours is exempted there via
    /// the own-process check. The old unconditional IsMenuOpen / tray guards
    /// suppressed EVERY outside click while a menu was open — the low-level
    /// hook fires before WPF auto-closes the menu, so click-away closed the
    /// menu but the missed dismissal never re-fired and the session stuck.
    /// </summary>
    private void HandleMouseClick(MouseClickEvent e)
    {
        if (!_sessions.IsSessionActive)
            return;
        if (e.Button != MouseButton.Left)
            return;
        if (_popup.ContainsPhysicalPoint(e.X, e.Y))
            return;
        // Own-chrome clicks (lens menu picks, tray menu picks, Features
        // reading) belong to the session being used — not attention loss.
        if (IsClickOnOwnChrome(e.X, e.Y))
            return;
        if (SessionDismissalPolicy.ShouldDismissOnClick(true, false))
        {
            _sessions.OutsideClick();
            try { _popup.CloseMenu(); } catch { }
        }
    }

    private void HandleKey(KeyboardEvent e)
    {
        // Hook-thread press stamp (0 = unknown/synthetic): threaded into
        // session start/end below so log.md carries keypress→pixels latency.
        // session.start→popup.show alone understates perceived show/hide by
        // omitting hook→dispatch wait, classification, ShowFor, and the async
        // first frame — the user-measured ~1s lives in those gaps.
        long hookTimestamp = e.HookTimestamp;
        // Queue-wait split (Debug): keypress→HandleKey-entry, so the head
        // divides into dispatcher wait (here) vs classification (keyMs on
        // session.start). Only with a real hook stamp — synthetic/test keys
        // carry 0 and stay silent.
        if (hookTimestamp > 0)
            AppLogger.KeyDispatchWait(AppLogger.KeyMs(hookTimestamp));
        // ESC FAST PATH (hide budget): an unmodified Esc with a live session
        // ends it with ZERO verification — no ToUnicode, no policy routing,
        // no UIA focus read, no Shell COM. Dismissal is correct wherever
        // focus sits (a switched window means the session must die anyway),
        // and the old route paid the 250ms-TTL UIA focus read on EVERY Esc —
        // 400-890ms log-proven Esc→hidden while the queue wait was ~2ms.
        // Modified Esc (Ctrl/Alt/Win at PRESS time) is untouched: it falls
        // through to the normal path exactly as before, preserving Start-menu
        // and window-cycling behavior. Idle Esc is a silent no-op inside.
        if (_sessions.IsSessionActive && e.IsEscape && !e.Ctrl && !e.Alt && !e.Win)
        {
            _sessions.Escape(hookTimestamp);
            return;
        }
        // Fast path: active session + handled (non-Ignore) key + window
        // triple still bound → reuse the folder snapshot, skipping the
        // UIA ancestor-walk + Shell-COM folder resolution that costs 100s
        // of ms on EVERY keystroke. This is what makes the popup appear
        // instantly while typing. ANY doubt (window switched, folder
        // navigated, focus left the file list, capture failed) falls
        // through to the slow verified path below — the fast path can only
        // skip work, never change a decision.
        // NOTE: Translate (ToUnicode) runs ONLY here and on the FileList
        // slow path — never for idle/background keystrokes. ToUnicode can
        // disturb dead-key state, so calling it for keys we will ignore
        // (e.g. typing in Notepad) would be a real regression.
        (char? Character, bool IsPrintable, bool IsModified)? translated = null;
        if (_sessions.IsSessionActive)
        {
            translated = e.Translate();
            var fast = KeyDispatchPolicy.Decide(true, e, translated.Value);
            // Captured once: the continuity triple for the verify below AND
            // the session binding if this key starts/continues work (one UIA
            // read instead of two).
            var bindingNow = _explorer.CaptureWindowBinding();
            // HWND pre-check first (hang guard 2026-09-12): two Win32 reads.
            // A window switch skips CaptureWindowBinding's UIA read entirely
            // and falls to the slow verified path below; same-window bursts
            // reuse the focus-class read inside the capture (250ms TTL).
            if (fast.Intent != KeyIntent.Ignore &&
                ExplorerContextService.IsSameWindow(
                    _sessions.SessionHwnd,
                    ExplorerContextService.GetForegroundRoot(NativeMethods.GetForegroundWindow())) &&
                _sessions.IsBoundToWindow(bindingNow) &&
                _sessions.FolderBinding is string boundFolder)
            {
                ExecuteDecision(fast, _sessions.SessionHwnd, boundFolder, hookTimestamp, bindingNow);
                return;
            }
        }

        // SLOW VERIFIED PATH — fail-safe gate: intercept ONLY in a confident
        // FileList context. Any other state dismisses an active session and
        // passes the key through untouched (the hook passes everything
        // except session-owned keys).
        // PRIMED FAST START first (200ms budget): the foreground watcher
        // already paid full classification (UIA walk + Shell COM, 150-650ms
        // log-proven) off the keystroke path. Hit reuses it on three fresh
        // cheap reads; miss falls through to the full verify below. Either
        // way hwnd/folder/binding are freshly established here, never older
        // than this keystroke.
        IntPtr hwnd;
        string folder;
        SessionWindowBinding binding;
        if (!_explorer.TryGetPrimedFileList(out hwnd, out folder, out binding))
        {
            if (_explorer.ClassifyActiveContext(out hwnd, out folder) != ExplorerContextKind.FileList)
            {
                _sessions.ContextLost();
                return;
            }
            binding = _explorer.CaptureWindowBinding();
        }
        // Folder visit for dialog folder-follow (covers Ctrl+S-style flows
        // where the dialog opens without an Explorer foreground event in
        // between). The per-keystroke fast path above skips this (same folder,
        // already noted on the slow path that started the session).
        _dialogSync.NoteExplorerFolder(folder);

        // TDD §6: a session is bound to one HWND + folder snapshot. A
        // keystroke classified FileList in a DIFFERENT window/folder ends the
        // old session (context) so it cannot keep searching the old folder;
        // a printable below then rebinds by starting a fresh session in the
        // new context (INACTIVE/rebind). Previously the old binding was kept
        // silently — the session searched a folder the user had left.
        if (_sessions.IsSessionActive && !_sessions.IsBoundTo(hwnd, folder))
            _sessions.ContextLost();

        // Routing table lives in ONE pure place (KeyDispatchPolicy,
        // unit-tested): this adapter only executes the decided intent.
        // Translate stays here on the dispatcher (never on the hook thread),
        // and only on the FileList path, exactly as before. Reuses the
        // single Translate from the fast path when present: one ToUnicode
        // per keystroke (a second call would re-sample live modifiers AND
        // risk double-consuming dead-key state for the same press). The
        // sample stays valid across ContextLost above — it describes the
        // keystroke, not the session.
        var decision = KeyDispatchPolicy.Decide(
            _sessions.IsSessionActive, e, translated ?? e.Translate());
        ExecuteDecision(decision, hwnd, folder, hookTimestamp, binding);
    }

    /// <summary>
    /// Executes one routing decision. Shared by the fast path (bound HWND +
    /// folder snapshot, no reclassification) and the slow path (freshly
    /// classified HWND + folder). Session start additionally captures the
    /// window triple that later fast paths must match.
    /// <paramref name="hookTimestamp"/> is the press-time hook stamp, passed
    /// to session start/end for keypress→pixels log timing (0 = unknown).
    /// <paramref name="binding"/> is the continuity triple captured for this
    /// keystroke (primed or fresh) — passed in so session start never pays a
    /// second UIA read on the critical path.
    /// </summary>
    private void ExecuteDecision(KeyDecision decision, IntPtr hwnd, string folder, long hookTimestamp, SessionWindowBinding binding)
    {
        switch (decision.Intent)
        {
            // Session consumes UNMODIFIED Esc only: modified Esc (Ctrl+Esc Start
            // menu, Alt+Esc window cycling) keeps native behavior and the session
            // ignores it (the context gate ends the session on the next key).
            // Escape() is a silent no-op when idle, so idle Esc routes here too.
            case KeyIntent.Escape:
                _sessions.Escape(hookTimestamp);
                return;

            // IsSessionActive exactly tracks popup visibility (sole show path =
            // StartSessionAsync, sole hide path = CancelSession).
            case KeyIntent.StartSession:
                // Fire-and-forget: failures surface on the popup + logs inside.
                // Captures the window triple so later fast paths can verify
                // the session is still in the same window/folder/focus.
                _ = _sessions.StartSessionAsync(
                    hwnd, folder, decision.Character, binding, hookTimestamp);
                return;

            // Session consumes UNMODIFIED Backspace only (BRD FR-011: edit the
            // query; the session NEVER ends from Backspace — an emptied query
            // parks in "Type to search" and typing resumes). The hook
            // swallows it while a session is active so Explorer cannot
            // navigate to the parent folder mid-session (folder-snapshot
            // divergence). Modified Backspace keeps native behavior and the
            // session ignores it — EXCEPT exact Ctrl+Backspace, which routes
            // to DeleteWord (word-wise deletion) below.
            case KeyIntent.Backspace:
                _ = _sessions.BackspaceAsync();
                return;

            // Session consumes UNMODIFIED Enter only (ENTER-001: open the
            // selection immediately; the hook swallows it so Explorer does not
            // also natively activate the focused item). Modified Enter (Alt+Enter
            // Properties, Ctrl+Enter, …) keeps native behavior untouched.
            case KeyIntent.ActivateSelected:
                _sessions.ActivateSelected();
                return;

            // Unmodified Up/Down move OUR selection (TDD ACTIVE/selection-changed).
            // The hook swallows them while a session is active so Explorer's
            // native focus stops fighting the popup's selection (the reported
            // "two selectors" bug). Modified Up/Down (notably Alt+Up
            // parent-nav) keep native behavior and are ignored.
            case KeyIntent.MoveSelection:
                _sessions.MoveSelection(decision.MoveDelta);
                return;

            // Unmodified Home/End while active: jump to the first/last of
            // OUR results (the hook swallows them so Explorer's native focus
            // cannot slam to the first/last file). Modified/idle variants
            // route to Ignore (native behavior preserved).
            case KeyIntent.SelectFirst:
                _sessions.SelectFirst();
                return;

            case KeyIntent.SelectLast:
                _sessions.SelectLast();
                return;

            // Exact Ctrl+A while active: select the query text (the hook
            // swallows it so Explorer cannot mass-select files underneath).
            // Idle Ctrl+A routes to Ignore (native select-all preserved).
            case KeyIntent.SelectQuery:
                _sessions.SelectQuery();
                return;

            // Unmodified Left/Right/Delete while active: collapse an active
            // query selection, else silent no-op (the hook swallows them so
            // Explorer's native focus/selection cannot fight the popup).
            // Exact Ctrl+Backspace / Ctrl+Delete instead delete one word.
            case KeyIntent.ClearQuerySelection:
                _sessions.ClearQuerySelection();
                return;

            // Exact Ctrl+Backspace (direction -1) / Ctrl+Delete (+1) while
            // active: word-wise query deletion (the hook swallows both).
            case KeyIntent.DeleteWord:
                _ = _sessions.DeleteWordAsync(decision.MoveDelta);
                return;

            case KeyIntent.AppendQuery:
                _ = _sessions.AppendQueryAsync(decision.Character);
                return;
        }
    }

    private void ActivateResult(SearchResult result)
    {
        // ENTER = open immediately (ENTER-001 fixed). Folders navigate the
        // existing session window (TDD §13); files open via ShellExecute;
        // explorer.exe /select is strictly the last resort. Stale results
        // (path vanished) never launch anything. The session always ends.
        // Diagnostics carry the session ID (no paths/names — bools + enums).
        // Only the popup's CURRENT contents can reach here: stale lists are
        // never delivered to the popup (orchestrator guards), so Enter can
        // only ever activate the latest rendered results.
        var sessionId = _sessions.ActiveSessionId;
        var hwnd = _sessions.SessionHwnd;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            bool exists = result.IsFolder
                ? Directory.Exists(result.FullPath)
                : File.Exists(result.FullPath);
            var primary = ActivationPolicy.Primary(result.IsFolder, hwnd != IntPtr.Zero);
            AppLogger.ActivationDecision(sessionId, primary.ToString(), result.IsFolder, exists);
            if (!exists)
                return;

            if (primary == ActivationAction.NavigateInExistingWindow
                && ExplorerSelectionService.TryNavigateExistingWindow(hwnd, result.FullPath))
            {
                AppLogger.ActivationSuccess(sessionId, primary.ToString(), sw.ElapsedMilliseconds);
                return;
            }

            string actionTaken = ActivationAction.OpenWithShell.ToString();
            try
            {
                ExplorerSelectionService.OpenPath(result.FullPath);
                AppLogger.ActivationSuccess(sessionId, actionTaken, sw.ElapsedMilliseconds);
                return;
            }
            catch (Exception ex)
            {
                // Fall through to the policy's last resort.
                actionTaken = ActivationPolicy.Fallback().ToString();
                AppLogger.ActivationFallback(sessionId, actionTaken, AppLogger.ErrorCategory(ex));
            }

            if (ActivationPolicy.Fallback() == ActivationAction.RevealWithSelect)
            {
                try
                {
                    ExplorerSelectionService.SelectInExplorer(hwnd, result.FullPath);
                    AppLogger.ActivationSuccess(sessionId, actionTaken, sw.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    AppLogger.ActivationFailed(sessionId, actionTaken, AppLogger.ErrorCategory(ex));
                    throw;
                }
            }
        }
        finally
        {
            _sessions.CancelSession(SessionEndReasons.Activated);
        }
    }

    public void Dispose()
    {
        _sessions.Dispose();
        _keyboard.Dispose();
        _mouse.Dispose();
        _foreground.Dispose();
        AppLogger.HookRemoved();
        _popup.Close();
        _tray.Visible = false;
        _tray.Dispose();
        if (_ownsTrayIcon)
        {
            try { _trayIcon.Dispose(); } catch { }
        }
    }
}
