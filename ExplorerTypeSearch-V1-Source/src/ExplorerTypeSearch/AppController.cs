using System.IO;
using System.Windows.Threading;
using System.Drawing;
using System.Windows.Forms;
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
    private readonly NotifyIcon _tray;

    public AppController(
        Dispatcher dispatcher,
        KeyboardHookService keyboard,
        MouseHookService mouse,
        ForegroundWatcherService foreground,
        ExplorerContextService explorer,
        SearchOrchestrator sessions,
        SearchPopup popup)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
        _mouse = mouse ?? throw new ArgumentNullException(nameof(mouse));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _explorer = explorer ?? throw new ArgumentNullException(nameof(explorer));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _popup = popup ?? throw new ArgumentNullException(nameof(popup));

        _tray = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Visible = true,
            Text = "Explorer Type Search"
        };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Exit", null, (_, _) => System.Windows.Application.Current.Shutdown());
        _tray.ContextMenuStrip = menu;

        _popup.ResultActivated += (_, result) => ActivateResult(result);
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
                new ShellSelectionSync()),
            popup);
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
            _keyboard.Start(
                e => _dispatcher.BeginInvoke(() => HandleKey(e)),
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
        // ANY attention shift ends it). Both watchers are observe-only event
        // sources with the same non-blocking contract as the keyboard hook:
        // O(1) capture on the system thread, decisions here on the
        // dispatcher. Install failures fail startup fast for the same reason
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
                hwnd => _dispatcher.BeginInvoke(() => HandleForeground(hwnd)),
                () => _sessions.IsSessionActive);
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
    }

    /// <summary>
    /// Foreground changed while a session may be active (Alt+Tab, taskbar
    /// switch, Win/Start, dialogs, lock). Ends the session unless the new
    /// foreground root IS the session window. GA_ROOT resolution first: the
    /// raw handle is often a child (DirectUIHWND) of the session window.
    /// </summary>
    private void HandleForeground(IntPtr foregroundHwnd)
    {
        if (!_sessions.IsSessionActive)
            return;
        IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
        if (SessionDismissalPolicy.ShouldDismissOnForeground(
                true, _sessions.SessionHwnd, root))
            _sessions.ForegroundLost();
    }

    /// <summary>
    /// Mouse button pressed while a session may be active. Ends the session
    /// unless the press landed inside the popup (inside presses belong to
    /// the popup's own select/double-click handlers). Wheel events never
    /// arrive here — the hook does not dispatch them.
    /// </summary>
    private void HandleMouseClick(MouseClickEvent e)
    {
        if (!_sessions.IsSessionActive)
            return;
        if (SessionDismissalPolicy.ShouldDismissOnClick(
                true, _popup.ContainsPhysicalPoint(e.X, e.Y)))
            _sessions.OutsideClick();
    }

    private void HandleKey(KeyboardEvent e)
    {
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
        if (_sessions.IsSessionActive)
        {
            var translated = e.Translate();
            var fast = KeyDispatchPolicy.Decide(true, e, translated);
            if (fast.Intent != KeyIntent.Ignore &&
                _sessions.IsBoundToWindow(_explorer.CaptureWindowBinding()) &&
                _sessions.FolderBinding is string boundFolder)
            {
                ExecuteDecision(fast, _sessions.SessionHwnd, boundFolder);
                return;
            }
        }

        // SLOW VERIFIED PATH — fail-safe gate: intercept ONLY in a confident
        // FileList context. Any other state dismisses an active session and
        // passes the key through untouched (the hook passes everything
        // except session-owned keys).
        if (_explorer.ClassifyActiveContext(out var hwnd, out var folder) != ExplorerContextKind.FileList)
        {
            _sessions.ContextLost();
            return;
        }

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
        // and only on the FileList path, exactly as before.
        var decision = KeyDispatchPolicy.Decide(
            _sessions.IsSessionActive, e, e.Translate());
        ExecuteDecision(decision, hwnd, folder);
    }

    /// <summary>
    /// Executes one routing decision. Shared by the fast path (bound HWND +
    /// folder snapshot, no reclassification) and the slow path (freshly
    /// classified HWND + folder). Session start additionally captures the
    /// window triple that later fast paths must match.
    /// </summary>
    private void ExecuteDecision(KeyDecision decision, IntPtr hwnd, string folder)
    {
        switch (decision.Intent)
        {
            // Session consumes UNMODIFIED Esc only: modified Esc (Ctrl+Esc Start
            // menu, Alt+Esc window cycling) keeps native behavior and the session
            // ignores it (the context gate ends the session on the next key).
            // Escape() is a silent no-op when idle, so idle Esc routes here too.
            case KeyIntent.Escape:
                _sessions.Escape();
                return;

            // IsSessionActive exactly tracks popup visibility (sole show path =
            // StartSessionAsync, sole hide path = CancelSession).
            case KeyIntent.StartSession:
                // Fire-and-forget: failures surface on the popup + logs inside.
                // Captures the window triple so later fast paths can verify
                // the session is still in the same window/folder/focus.
                _ = _sessions.StartSessionAsync(
                    hwnd, folder, decision.Character, _explorer.CaptureWindowBinding());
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
    }
}
