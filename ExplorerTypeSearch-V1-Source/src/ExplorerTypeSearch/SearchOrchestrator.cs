using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch;

/// <summary>
/// Search-session orchestrator: owns the session binding (HWND + folder +
/// query), the monotonic request authority, per-request cancellation, and
/// the two stale-result guards. Extracted verbatim from AppController so the
/// async ordering logic exists exactly once and is drivable with a fake
/// <see cref="ISearchService"/>: production wires the real Everything
/// service + WPF popup + dispatcher; tests wire gated fakes that force
/// adversarial completion order (older request finishing after newer).
///
/// User-level invariant enforced here:
/// a result belonging to an older query/request/folder context can NEVER
/// replace the result belonging to the currently active query/session.
///
/// Guard 1 (post-await): after the search completes, a cancelled token or a
/// superseded request ID discards the outcome before touching the UI.
/// Guard 2 (render-guard, on the UI thread): re-checks visibility, currency,
/// HWND binding, and query text immediately before mutating the popup, so a
/// request that went stale between completion and render still cannot draw.
/// </summary>
public sealed class SearchOrchestrator : IDisposable
{
    private readonly ISearchService _search;
    private readonly ISearchPopup _popup;
    private readonly IUiInvoker _ui;
    // Selection mirror (nullable = disabled): after every successful render
    // and every selection move, the popup's highlighted result is also
    // selected natively in the session window, so popup and Explorer share
    // ONE selection. Best-effort and silent — the popup stays authoritative
    // whether mirroring works or not.
    private readonly ISelectionSync? _sync;
    // User match preference (AND/OR words). Read live on every dispatch so
    // a menu toggle applies immediately; defaults to AND when the caller
    // passes none (all existing tests construct without it).
    private readonly SearchSettings _settings;
    // Everything x64 host (status + one-shot start). Default AlwaysReady so
    // existing tests keep the pre-host search path; production wires the
    // real EverythingHostService from CreateDefault.
    private readonly IEverythingHost _host;
    // Shell delete boundary (Delete / Shift+Delete on the highlighted
    // result). Default is the real Shell service; tests inject a recording
    // fake. Production wires nothing — CreateDefault relies on the default.
    private readonly IFileDeleter _deleter;
    // File-picker accepted item kinds (folder pick → folders only; otherwise
    // the file-type box caption). Null in tests and for Explorer: every file
    // is shown. Production is DialogFileType.ReadFilter. Never called for Explorer.
    private readonly Func<IntPtr, DialogFileTypeFilter>? _fileTypeFilter;
    // Open-folder read, painted before Everything answers. Null in tests
    // so a fake folder path is never enumerated on the machine. Production
    // passes DirectFolderListing.Read.
    private readonly Func<string, ParsedSearch, DialogFileTypeFilter, SearchMatchMode, IReadOnlyList<SearchResult>>? _openFolder;

    private TextLineEditor _line = TextLineEditor.Empty;
    private string? _folder;
    private IntPtr _hwnd;
    // Query-text selection (Ctrl+A, BRD FR-021): while set, the popup
    // highlights the query and the next printable REPLACES it (standard
    // textbox behavior); Backspace clears it into the parked empty state
    // (the session stays parked, P1-01). Independent of result selection — moving through
    // results never disturbs it. Reset on start/cancel/replace.

    // Window-identity triple for the per-keystroke fast path (see
    // SessionWindowBinding): captured at session start, cleared on cancel.
    private SessionWindowBinding _windowBinding;
    private CancellationTokenSource? _searchCts;
    private readonly SearchRequestTracker _requests = new();
    // True exactly while a search session is active (set at session start,
    // cleared in CancelSession — the sole popup-hide path). Read by the hook
    // thread (via IsSessionActive) to decide key ownership; hence volatile.
    private volatile bool _sessionActive;
    // 0 = Explorer, 1 = FilePicker. Written before _sessionActive becomes
    // true and cleared after it becomes false, so a hook read of an active
    // session always sees the kind that started it.
    private volatile int _kindRaw;
    private string _dialogFingerprint = string.Empty;
    // Monotonic session authority for log correlation: every session mints
    // one ID; all query/popup/activation events in its lifetime carry it,
    // so a session reads as one story in the log. Request IDs (per query)
    // come from _requests. Interlocked: written on dispatcher/test thread,
    // hook reads the active flag only.
    private long _sessionSeq;
    private long _activeSessionId;
    private bool _disposed;
    // Engine-down latch (perf: the host is checked ONLY at app start by the
    // controller and here on this latch — never per keystroke while healthy).
    // Set when a fetch proves the engine is down (IPC failure + Ensure still
    // not Running); cleared on any success. While set, the next dispatch
    // retries Ensure once ("when I see the error") instead of searching blind.
    private bool _engineDown;
    // Optimistic-render base: the last AUTHORITATIVE list (rows + query +
    // folder + truncation). An extending keystroke re-shapes THIS list
    // synchronously for instant text, then the engine replaces it ~100ms
    // later. Written only on successful renders, cleared on session
    // start/end — never from optimistic paints, so every keystroke filters
    // from authority, never from a previous approximation.
    private IReadOnlyList<SearchResult> _lastRows = Array.Empty<SearchResult>();
    private string _lastRowsQuery = string.Empty;
    private string? _lastRowsFolder;
    private bool _lastTruncated;
    // File-type identity of the last painted list, and of the search now in
    // flight. Empty means every file. A change skips the optimistic paint
    // so a PDF list is not reshaped as if it were already "All files".
    private string _lastRowsTypeKey = string.Empty;
    private string _dispatchedTypeKey = string.Empty;
    // Request whose Everything result has already painted. A late folder
    // read must not replace that list.
    private long _authoritativeRequestId;
    // Request whose open-folder rows are already on screen. An Everything
    // failure must not clear those rows.
    private long _diskShownRequestId;

    /// <summary>The in-flight open-folder paint. Tests await it. Production ignores it.</summary>
    internal Task OpenFolderPaint { get; private set; } = Task.CompletedTask;

    public SearchOrchestrator(
        ISearchService search, ISearchPopup popup, IUiInvoker ui,
        ISelectionSync? sync = null, SearchSettings? settings = null,
        IEverythingHost? host = null, IFileDeleter? deleter = null,
        Func<IntPtr, DialogFileTypeFilter>? fileTypeFilter = null,
        Func<string, ParsedSearch, DialogFileTypeFilter, SearchMatchMode, IReadOnlyList<SearchResult>>? openFolder = null)
    {
        _search = search ?? throw new ArgumentNullException(nameof(search));
        _popup = popup ?? throw new ArgumentNullException(nameof(popup));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _sync = sync;
        _settings = settings ?? new SearchSettings();
        _host = host ?? EverythingHostService.AlwaysReady;
        _deleter = deleter ?? new FileDeletionService();
        _fileTypeFilter = fileTypeFilter;
        _openFolder = openFolder;
    }

    /// <summary>True exactly while a session is active. Hook-thread safe.</summary>
    public bool IsSessionActive => _sessionActive;

    /// <summary>Session HWND for folder activation. Zero when idle.</summary>
    public IntPtr SessionHwnd => _hwnd;

    /// <summary>Explorer or file picker. Explorer when idle. Hook-thread safe.</summary>
    public SearchSessionKind SessionKind => (SearchSessionKind)_kindRaw;

    /// <summary>
    /// Address-band fingerprint captured when a file-picker session started.
    /// Empty for Explorer sessions. A change means the dialog changed folder.
    /// </summary>
    public string DialogFingerprint => _dialogFingerprint;

    /// <summary>Active session ID for activation logging. Zero when idle.</summary>
    public long ActiveSessionId => _activeSessionId;

    /// <summary>
    /// Effective visible result limit, read live from <see cref="SearchSettings"/>
    /// (never cached) so a lens-menu change applies on the next dispatch —
    /// the same live-read rule as the match mode. Always inside
    /// [<see cref="SearchSettings.MinMaxResults"/>,
    /// <see cref="SearchSettings.MaxMaxResults"/>] (clamped here as well as
    /// in the setting, so a hand-constructed out-of-range value can never
    /// widen or collapse the list).
    /// </summary>
    public int EffectiveMaxResults => SearchSettings.ClampMaxResults(_settings.MaxResults);

    /// <summary>
    /// Include subfolders gives the open folder and the subfolders each
    /// their own full limit. A file-picker search stays one list.
    /// </summary>
    private bool SeparateSubfolderSlots =>
        _kindRaw != (int)SearchSessionKind.FilePicker
        && _settings.Subfolders.IncludeSubfolders;

    /// <summary>Rows to ask for. One list still fetches one extra so "top N" can light.</summary>
    private int DispatchFetchCount =>
        SeparateSubfolderSlots ? EffectiveMaxResults : EffectiveMaxResults + 1;

    /// <summary>Rows the popup may keep. Two groups may show both full limits.</summary>
    private int DispatchShownCap =>
        SeparateSubfolderSlots ? EffectiveMaxResults * 2 : EffectiveMaxResults;

    /// <summary>
    /// True when a session is active AND bound to this HWND + folder (TDD §6
    /// invariant: a session is always bound to one HWND and one folder
    /// snapshot). The controller ends + rebinds the session when this is
    /// false for the classified context.
    /// </summary>
    public bool IsBoundTo(IntPtr hwnd, string folder) =>
        _sessionActive && hwnd == _hwnd &&
        string.Equals(folder, _folder, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Fast-path binding check: true when a session is active AND the
    /// freshly captured window triple still matches the session-start
    /// triple. Lets the controller skip full classification per keystroke.
    /// </summary>
    public bool IsBoundToWindow(SessionWindowBinding current) =>
        _sessionActive && _windowBinding.Matches(current);

    /// <summary>Session-start window triple. Default (matches nothing) when idle.</summary>
    public SessionWindowBinding WindowBinding => _windowBinding;

    /// <summary>Bound folder snapshot for the fast path. Null when idle.</summary>
    public string? FolderBinding => _sessionActive ? _folder : null;

    /// <summary>
    /// Starts a session on the first printable keystroke. Caller guarantees
    /// no session is active. Returns the search execution task so tests can
    /// await it deterministically; production discards it (fire-and-forget —
    /// all failures are caught inside and reported on the popup, exactly as
    /// the pre-seam async-void RunSearch behaved).
    /// </summary>
    public Task StartSessionAsync(
        IntPtr hwnd, string folder, char firstChar,
        SessionWindowBinding binding = default, long hookTimestamp = 0,
        SearchSessionKind kind = SearchSessionKind.Explorer,
        string? dialogFingerprint = null)
    {
        _hwnd = hwnd;
        _folder = folder;
        _windowBinding = binding;
        _dialogFingerprint = dialogFingerprint ?? string.Empty;
        _kindRaw = (int)kind;
        _line = TextLineEditor.FromEnd(firstChar.ToString());
        _sessionActive = true;
        _activeSessionId = Interlocked.Increment(ref _sessionSeq);
        // Fresh session, no authoritative base yet: the first query paints
        // via skeleton + engine, later keystrokes via the optimistic base.
        _lastRows = Array.Empty<SearchResult>();
        _lastRowsQuery = string.Empty;
        _lastRowsFolder = null;
        _lastTruncated = false;
        _lastRowsTypeKey = string.Empty;
        _dispatchedTypeKey = string.Empty;
        // keyMs here = hook→dispatcher→classification: the unlogged head of
        // perceived show latency (the slow verified path costs 100s of ms).
        long keyToStartMs = AppLogger.KeyMs(hookTimestamp);
        string contextName = kind == SearchSessionKind.FilePicker
            ? nameof(SearchSessionKind.FilePicker)
            : nameof(ExplorerContextKind.FileList);
        AppLogger.SessionStart(_activeSessionId, contextName, hwnd, keyToStartMs);
        if (kind == SearchSessionKind.FilePicker)
            _popup.ShowForFilePicker(hwnd, folder, hookTimestamp, _activeSessionId);
        else
            _popup.ShowFor(hwnd, folder, hookTimestamp, _activeSessionId);
        // No host Probe here (perf): the controller checks once at startup
        // and the error path below re-checks only after a proven failure.
        // The lens keeps its startup paint until a render updates it.
        // keyMs here = keypress→Show()-returned (dispatch cost). The FIRST
        // presented frame lands later (async WPF render, cold D3D) and is
        // logged separately as popup.firstframe — THAT is the perceived show.
        AppLogger.PopupShow(_activeSessionId, hwnd, AppLogger.KeyMs(hookTimestamp));
        return DispatchAsync();
    }

    /// <summary>Appends a printable character and re-searches. When the query
    /// text is selected (Ctrl+A), the character REPLACES the whole query
    /// instead (standard textbox behavior).</summary>
    public Task AppendQueryAsync(char ch)
    {
        if (!_sessionActive)
            return Task.CompletedTask;
        _line = _line.Insert(ch);
        return DispatchAsync();
    }

    /// <summary>
    /// Ctrl+A while active (BRD FR-021): selects the query text in the
    /// popup. Silent no-op when idle or the query is empty (nothing to
    /// select). Logs the swallowed chord for ownership auditing, like the
    /// other session-owned keys.
    /// </summary>
    public void SelectQuery()
    {
        if (!_sessionActive || _line.Text.Length == 0)
            return;
        AppLogger.KeyOwned(_activeSessionId, KeyOwnershipPolicy.VkA);
        _line = _line.SelectAll();
        PublishQuery();
    }

    /// <summary>
    /// Session Backspace (BRD FR-011: edit the query; the session NEVER ends
    /// from Backspace — not even at empty: an emptied query parks the popup
    /// in its "Type to search" idle state and the next printable resumes
    /// searching). Logs the swallowed key for ownership auditing.
    /// In-flight requests from the longer query are cancelled/invalidated
    /// by the park; any late completion is further rejected by the render
    /// guard on query mismatch.
    /// </summary>
    public Task BackspaceAsync()
    {
        // Idle Backspace is fully silent (the key passes natively; the
        // hidden popup must not be touched on every system-wide press).
        if (!_sessionActive)
            return Task.CompletedTask;

        AppLogger.KeyOwned(_activeSessionId, KeyOwnershipPolicy.VkBack);

        var next = _line.Backspace();
        if (next.Text.Length == 0)
        {
            ParkEmptyQuery();
            return Task.CompletedTask;
        }
        if (next.Text == _line.Text && next.Caret == _line.Caret)
            return Task.CompletedTask;
        _line = next;
        return DispatchAsync();
    }

    /// <summary>
    /// Delete in an Open/Save (FilePicker) session: removes the character
    /// after the caret (or the selection) from the query text. It never
    /// removes a file — an Explorer session routes Delete to
    /// <see cref="DeleteSelectedAsync"/> instead (FR-011b).
    /// </summary>
    public Task DeleteCharAsync()
    {
        if (!_sessionActive)
            return Task.CompletedTask;
        AppLogger.KeyOwned(_activeSessionId, KeyOwnershipPolicy.VkDelete);
        var next = _line.Delete();
        if (next.Text.Length == 0)
        {
            if (_line.Text.Length == 0)
                return Task.CompletedTask;
            ParkEmptyQuery();
            return Task.CompletedTask;
        }
        if (next.Text == _line.Text && next.Caret == _line.Caret)
            return Task.CompletedTask;
        _line = next;
        return DispatchAsync();
    }

    /// <summary>Moves the caret inside the query. Does not search again.</summary>
    public void MoveCaret(TextCaretMove move, bool extend)
    {
        if (!_sessionActive)
            return;
        _line = _line.Move(move, extend);
        PublishQuery();
    }

    /// <summary>
    /// Exact Ctrl+Backspace while active (BRD FR-011 word chord): deletes one
    /// word backward — eats the word LEFT of the query end ("annual report" →
    /// "annual "). Ctrl+Delete is deliberately NOT a query chord (native
    /// Explorer no-op — the dispatcher Ignores it). A fully-selected or
    /// single-word query clears entirely. Like Backspace, NEVER ends the
    /// session: an emptied query parks in "Type to search" and typing
    /// resumes. Logs the swallowed chord for ownership auditing. In-flight
    /// requests from the longer query are cancelled/invalidated by the park;
    /// any late completion is further rejected by the render guard on query
    /// mismatch. <paramref name="direction"/> is kept for the shared
    /// word-deletion shape (-1 backward; +1 forward now unreachable via
    /// dispatch but harmless).
    /// </summary>
    public Task DeleteWordAsync(int direction)
    {
        // Idle is fully silent (the chords pass natively; the hidden popup
        // must not be touched on every system-wide press).
        if (!_sessionActive)
            return Task.CompletedTask;

        AppLogger.KeyOwned(
            _activeSessionId,
            direction < 0 ? KeyOwnershipPolicy.VkBack : KeyOwnershipPolicy.VkDelete);

        var next = direction < 0 ? _line.DeleteWordBackward() : _line.DeleteWordForward();
        if (next.Text.Length == 0)
        {
            if (_line.Text.Length == 0)
                return Task.CompletedTask;
            ParkEmptyQuery();
            return Task.CompletedTask;
        }
        _line = next;
        return DispatchAsync();
    }

    /// <summary>
    /// Parks an emptied query in the "Type to search" idle state without
    /// ending the session (BRD FR-011). Single owner for the six
    /// empty-query sites (Backspace/DeleteWord × selected/empty/emptied):
    /// first invalidates in-flight requests (cancel + tracker bump, same
    /// rule as <see cref="CancelSession"/> — the orphaned fetch must not
    /// hold the SDK gate, and its staleness is explicit even before the
    /// render-guard query check rejects any late completion), then clears
    /// a dangling query selection only when one is set (so idle park
    /// calls never touch selection state), then resets the query and parks
    /// the popup. Callers guarantee a session is active.
    /// </summary>
    private void PublishQuery()
    {
        _popup.SetQuery(_line.Text);
        bool all = _line.Text.Length > 0
            && _line.SelectionStart == 0
            && _line.SelectionLength == _line.Text.Length;
        _popup.SetQuerySelection(all);
        _popup.SetQueryCaret(_line.Caret, _line.SelectionStart, _line.SelectionLength);
    }

    private void ParkEmptyQuery()
    {
        _searchCts?.Cancel();
        _requests.Next(); // Invalidate any in-flight request so it cannot render.
        _line = TextLineEditor.Empty;
        _popup.SetQuerySelection(false);
        _popup.SetQuery(string.Empty);
        _popup.SetQueryCaret(0, 0, 0);
        _popup.ShowEmptyQuery();
    }

    /// <summary>
    /// Left/Right while active (BRD FR-011 editing keys): collapse an
    /// active query selection, else a silent no-op. Never alters query text,
    /// never ends the session, never throws when idle. (Delete is NOT here:
    /// it deletes the highlighted FILE via <see cref="DeleteSelectedAsync"/>.)
    /// </summary>
    public void ClearQuerySelection()
    {
        if (!_sessionActive || !_line.HasSelection)
            return;
        _line = _line.Collapse();
        PublishQuery();
    }

    /// <summary>
    /// Unmodified Delete (or Shift+Delete) while active: deletes the popup's
    /// highlighted result via the native-equivalent Shell delete —
    /// <paramref name="permanent"/> false recycles, true permanently deletes.
    /// Right-file guarantee: the target is the popup's OWN
    /// <c>SelectedResult</c> path (synchronously read on the UI thread),
    /// never Explorer's native focus (which trails ~80ms behind the mirror)
    /// — the race that true key-passthrough could never close. Never edits
    /// query text. Ends the session FIRST (popup hides) so the Shell confirm
    /// dialog takes focus and answers Enter/Esc immediately — there is no
    /// re-query afterwards (owner requirement: Delete closes the search).
    /// Silent no-op when idle, on an empty list, when the target vanished,
    /// or when the target is no longer a direct child of the bound folder
    /// (stale-list belt-and-braces; those keep/refresh the live session).
    /// Runs on the dispatcher (STA for the Shell call), like every other
    /// session entry point. Async only for the post-delete focus settle
    /// (bounded non-blocking delays — the dispatcher stays responsive).
    /// </summary>
    public async Task DeleteSelectedAsync(bool permanent)
    {
        // Idle Delete is fully silent (the key passes natively; the hidden
        // popup must not be touched on every system-wide press).
        if (!_sessionActive)
            return;
        // A file picker is for choosing a file. Delete must not remove one.
        if (_kindRaw == (int)SearchSessionKind.FilePicker)
            return;

        AppLogger.KeyOwned(_activeSessionId, KeyOwnershipPolicy.VkDelete);

        var sessionId = _activeSessionId;
        var hwnd = _hwnd;
        var folder = _folder;
        var selected = _popup.SelectedResult;
        if (selected is null || hwnd == IntPtr.Zero || folder is null)
            return;

        string target = selected.FullPath;
        string action = permanent ? "permanent" : "recycle";
        bool exists = Path.Exists(target);
        AppLogger.DeletionDecision(sessionId, action, selected.IsFolder, exists);
        if (!exists)
        {
            await DispatchAsync().ConfigureAwait(false); // Ghost row: re-query so it vanishes.
            return;
        }

        // Stale-list guard for a destructive action: the target must still
        // sit inside the session's bound folder snapshot — a direct child, or
        // a deeper row from Include subfolders (audit 17/11/2026: a deeper
        // row was refused silently, the highlight jumped to row 0, and a
        // second Delete then recycled a different file).
        try
        {
            string? dir = Path.GetDirectoryName(
                target.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            string bound = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string? parent = dir?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            bool inside = parent is not null
                && (string.Equals(parent, bound, StringComparison.OrdinalIgnoreCase)
                    || parent.StartsWith(bound + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (!inside)
            {
                AppLogger.DeletionFailed(sessionId, action, "stale");
                await DispatchAsync().ConfigureAwait(false);
                return;
            }
        }
        catch
        {
            AppLogger.DeletionFailed(sessionId, action, "argument");
            return;
        }

        // Close the search FIRST: the popup hides (sole hide path, which also
        // drops any queued trailing mirror) so the Shell confirm dialog that
        // follows takes foreground focus instead of fighting our topmost
        // popup. Snapshots above carry everything the delete needs — no
        // session state is read past this point. The before/after focus lines
        // diagnose "Explorer didn't come back" without changing behavior.
        IntPtr focusBefore = NativeMethods.GetForegroundWindow();
        var (focusCtrlBefore, focusClassBefore) = FocusedControl();
        AppLogger.DeletionFocus(sessionId, "before", focusBefore, OwnerProcessName(focusBefore), focusCtrlBefore, focusClassBefore);
        CancelSession(SessionEndReasons.Deleted);

        var sw = Stopwatch.StartNew();
        FileDeletionOutcome outcome;
        try
        {
            outcome = _deleter.Delete(hwnd, target, permanent);
        }
        catch
        {
            outcome = FileDeletionOutcome.Failed;
        }
        sw.Stop();
        IntPtr focusAfter = NativeMethods.GetForegroundWindow();
        var (focusCtrlAfter, focusClassAfter) = FocusedControl();
        AppLogger.DeletionFocus(sessionId, "after", focusAfter, OwnerProcessName(focusAfter), focusCtrlAfter, focusClassAfter);

        switch (outcome)
        {
            case FileDeletionOutcome.Deleted:
                AppLogger.DeletionSuccess(sessionId, action, sw.ElapsedMilliseconds);
                break;
            case FileDeletionOutcome.Cancelled:
                break;
            default:
                AppLogger.DeletionFailed(sessionId, action, "shell");
                break;
        }

        // Focus repair (any outcome — cancel closes the dialog the same
        // way): bounded settle on this dispatcher (COM UIActivate is STA).
        // Explorer parks on the frame, the DUIViewWndClassName host, or the
        // nav-pane tree; none of those is FileList. The settle steers only
        // those limbo states onto the SHELLDLL_DefView items view and hands
        // off if the user moved to a text control or another window.
        try
        {
            await ExplorerSelectionService.SettleFileListFocusAsync(hwnd, focusCtrlBefore);
            IntPtr focusFixed = NativeMethods.GetForegroundWindow();
            var (fixedCtrl, fixedClass) = FocusedControl();
            AppLogger.DeletionFocus(sessionId, "refocus", focusFixed, OwnerProcessName(focusFixed), fixedCtrl, fixedClass);
        }
        catch { }
    }

    /// <summary>Session Esc: ends the session. Silent when idle.</summary>
    public void Escape(long hookTimestamp = 0) => CancelSession(SessionEndReasons.Esc, hookTimestamp);

    /// <summary>Non-FileList classification: ends the session. Silent when idle.</summary>
    public void ContextLost() => CancelSession(SessionEndReasons.ContextLost);

    /// <summary>
    /// Foreground moved to another window (Alt+Tab, taskbar, Win/Start,
    /// dialog): ends the session. Silent when idle. Raised by the
    /// foreground watcher via the controller — never by keystrokes (those
    /// keep the rebind path through ContextLost).
    /// </summary>
    public void ForegroundLost() => CancelSession(SessionEndReasons.ForegroundLost);

    /// <summary>
    /// Mouse button pressed outside the popup: ends the session. Silent when
    /// idle. Clicks INSIDE the popup never reach here (the view reports
    /// them as inside, and its own handlers select/activate).
    /// </summary>
    public void OutsideClick() => CancelSession(SessionEndReasons.OutsideClick);

    public void MoveSelection(int delta)
    {
        // Idle moves are silent no-ops: the hidden popup must never be
        // touched (a stale highlight could otherwise linger for the next
        // session). The controller routes moves only while active; this
        // guard makes the contract explicit at the owning boundary.
        if (!_sessionActive)
            return;
        _popup.MoveSelection(delta);
        TrySyncSelected(_hwnd, _activeSessionId, _popup.SelectedResult);
    }

    /// <summary>
    /// Home key (BRD FR-013): jump to the first result and mirror it into
    /// Explorer's native selection, exactly like a move. Idle is a silent
    /// no-op that never touches the hidden popup (same guard as
    /// <see cref="MoveSelection"/> — a stale highlight must not linger for
    /// the next session).
    /// </summary>
    public void SelectFirst()
    {
        if (!_sessionActive)
            return;
        _popup.SelectFirst();
        TrySyncSelected(_hwnd, _activeSessionId, _popup.SelectedResult);
    }

    /// <summary>
    /// End key (BRD FR-013): jump to the last result and mirror it, exactly
    /// like a move. Idle is a silent no-op (same guard as
    /// <see cref="MoveSelection"/>).
    /// </summary>
    public void SelectLast()
    {
        if (!_sessionActive)
            return;
        _popup.SelectLast();
        TrySyncSelected(_hwnd, _activeSessionId, _popup.SelectedResult);
    }

    /// <summary>
    /// Mirrors one highlighted result into the session window's native
    /// selection. A direct child selects itself. A deeper row selects the
    /// first folder under the open folder and leaves the window where it
    /// is. Silent no-op when mirroring is disabled, idle, or there
    /// is no selection (empty list); sync failures are logged (Debug, no
    /// names/paths) and never surface — the popup stays authoritative.
    /// Callers must invoke on the UI thread (COM STA), which all call sites
    /// guarantee (post-paint post via IUiInvoker; moves from the dispatcher).
    /// </summary>
    private void TrySyncSelected(IntPtr hwnd, long sessionId, SearchResult? selected)
    {
        if (_sync is null || !_sessionActive || hwnd == IntPtr.Zero || selected is null)
            return;
        // A mirror queued by an older render must never paint into a window
        // this session no longer owns: the session's own HWND is the authority.
        if (hwnd != _hwnd)
            return;
        bool ok = false;
        try
        {
            string path = selected.FullPath;
            // SUBFOLDER-EXT: start — delete with the Subfolder feature
            path = SubfolderMirror.Target(_folder, selected);
            // SUBFOLDER-EXT: end — delete with the Subfolder feature
            ok = _sync.TrySelect(hwnd, path);
        }
        catch
        {
            ok = false;
        }
        AppLogger.SelectionSynced(sessionId, ok);
    }

    /// <summary>
    /// Owning process name for focus-tracing (same pattern as the
    /// controller's dialog diagnostics): product name only, "unknown" when
    /// unreadable. Never throws.
    /// </summary>
    private static string OwnerProcessName(IntPtr hwnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0)
                return "unknown";
            using var proc = Process.GetProcessById(unchecked((int)pid));
            return proc.ProcessName;
        }
        catch
        {
            return "unknown";
        }
    }

    /// <summary>
    /// Focused child control of the foreground thread (which list/edit owns
    /// the keystroke). Read-only <c>GetGUIThreadInfo</c> — no
    /// <c>AttachThreadInput</c>, never throws. Used only by the delete
    /// focus-trace.
    /// </summary>
    private static (IntPtr Hwnd, string Class) FocusedControl()
    {
        try
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            uint tid = NativeMethods.GetWindowThreadProcessId(fg, out _);
            var info = new NativeMethods.GUITHREADINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
            };
            if (tid == 0 || !NativeMethods.GetGUIThreadInfo(tid, ref info) || info.hwndFocus == IntPtr.Zero)
                return (IntPtr.Zero, "none");
            var sb = new StringBuilder(64);
            if (NativeMethods.GetClassName(info.hwndFocus, sb, sb.Capacity) == 0)
                return (info.hwndFocus, "unknown");
            return (info.hwndFocus, sb.ToString());
        }
        catch
        {
            return (IntPtr.Zero, "unknown");
        }
    }

    /// <summary>
    /// Session Enter: activates the popup's current selection. Logs the
    /// swallowed key for ownership auditing. Activation itself acts only on
    /// what the popup currently holds — stale lists are never delivered to
    /// the popup (both guards), so Enter can only ever open current results.
    /// </summary>
    public void ActivateSelected()
    {
        // Idle Enter is fully silent (the key passes natively; a hidden
        // stale list must never activate). Previously the call always
        // forwarded to the popup and only the audit log was gated.
        if (!_sessionActive)
            return;
        // File-picker Enter must reach the popup while the session kind is
        // still FilePicker. The controller places the choice. Cancelling
        // here first would make that path look like Explorer and open the file.
        AppLogger.KeyOwned(_activeSessionId, KeyOwnershipPolicy.VkReturn);
        _popup.ActivateSelected();
    }

    /// <summary>
    /// Remembers a new address-band fingerprint for the open file-picker
    /// session. No-op for Explorer sessions and when idle.
    /// </summary>
    public void NoteDialogFingerprint(string? fingerprint)
    {
        if (_sessionActive && _kindRaw == (int)SearchSessionKind.FilePicker)
            _dialogFingerprint = fingerprint ?? string.Empty;
    }

    /// <summary>
    /// Ends the session and invalidates all in-flight requests (tracker bump
    /// + CTS cancel) so none can render afterwards. The SOLE popup-hide
    /// path, and silent when idle (the context gate calls this on every
    /// non-FileList keystroke).
    /// <paramref name="hookTimestamp"/> is the dismissing keystroke's
    /// hook-thread stamp (0 = not a keystroke: foreground/click/context
    /// paths): keyMs on popup.hide then measures Esc→hidden-call, exposing
    /// dispatcher-queue waits that session.end→popup.hide alone hides.
    /// </summary>
    public void CancelSession(string reason, long hookTimestamp = 0)
    {
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
        _requests.Next(); // Invalidate any in-flight request so it cannot render.
        // Drop a queued selection mirror first: Esc must not wait behind a
        // slow Shell-COM round trip for a highlight nobody will see.
        try { _sync?.CancelPending(); } catch { }
        bool wasActive = _sessionActive;
        long sessionId = _activeSessionId;
        _sessionActive = false;
        _kindRaw = (int)SearchSessionKind.Explorer;
        _dialogFingerprint = string.Empty;
        _activeSessionId = 0;
        _line = TextLineEditor.Empty;
        _folder = null;
        _hwnd = IntPtr.Zero;
        _windowBinding = default;
        // No session, no base: a later session repaints from skeleton, never
        // from this session's rows.
        _lastRows = Array.Empty<SearchResult>();
        _lastRowsQuery = string.Empty;
        _lastRowsFolder = null;
        _lastTruncated = false;
        _lastRowsTypeKey = string.Empty;
        _dispatchedTypeKey = string.Empty;
        _popup.Hide();
        // Log only real session ends: the context gate calls CancelSession on
        // EVERY non-FileList keystroke, which must stay silent when idle.
        if (wasActive)
        {
            AppLogger.SessionEnd(sessionId, reason);
            AppLogger.PopupHide(sessionId, reason, AppLogger.KeyMs(hookTimestamp));
        }
    }

    /// <summary>
    /// Re-runs the current query with current settings (match-mode toggle,
    /// result-limit change). Silent unless a searchable session is live —
    /// <see cref="DispatchAsync"/> already no-ops parked/empty queries.
    /// Fire-and-forget like the other session entry points (failures surface
    /// on the popup inside).
    /// </summary>
    public Task RefreshAsync()
    {
        if (!_sessionActive)
            return Task.CompletedTask;
        return DispatchAsync();
    }

    /// <summary>
    /// Re-runs the open file-picker query when the file-type box changed.
    /// Silent when the box still says the same thing, or no search is open.
    /// </summary>
    public Task RefreshFileTypeAsync()
    {
        if (_disposed || !_sessionActive || _kindRaw != (int)SearchSessionKind.FilePicker)
            return Task.CompletedTask;
        if (string.IsNullOrWhiteSpace(_line.Text))
            return Task.CompletedTask;
        var filter = CaptureFileType();
        if (string.Equals(filter.Key, _dispatchedTypeKey, StringComparison.Ordinal))
            return Task.CompletedTask;
        return DispatchAsync();
    }

    private Task DispatchAsync()
    {
        if (_folder is null || string.IsNullOrWhiteSpace(_line.Text))
            return Task.CompletedTask;
        var filter = CaptureFileType();
        _dispatchedTypeKey = filter.Key;

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = new CancellationTokenSource();
        var token = _searchCts.Token;
        // Monotonic version: only this request may render. Older completions
        // are discarded even if they finish last. No debounce delay is used;
        // serialization lives in the search service, ordering here.
        var requestId = _requests.Next();
        var query = _line.Text;
        var folder = _folder;
        var hwnd = _hwnd;
        // Correlation snapshot: the session may end while this request is in
        // flight; the events below must still carry the originating IDs.
        var sessionId = _activeSessionId;
        var sw = Stopwatch.StartNew();
        // Sanitized: length + folder hash only — never the query text or path.
        AppLogger.QueryDispatch(sessionId, requestId, query.Length, AppLogger.FolderId(folder));

        PublishQuery();
        // Instant text: an extending keystroke narrows the last authoritative
        // list synchronously (same tick as the typed echo), so result text
        // moves WITH the keypress; the engine fetch below replaces it with
        // the authoritative set ~100ms later. Never throws (pure shaping).
        PaintOptimistic(folder, query, sessionId, requestId, filter);
        _popup.SetSearching(true);

        // The open folder is read from Windows. With Include subfolders off,
        // that read IS the result list: Everything is not asked, so the names
        // do not wait on it. With Include subfolders on, the same read shows
        // first and Everything only adds the deeper rows. A wildcard stays
        // with Everything. Tests pass no reader and keep today's engine path.
        ParsedSearch early = EverythingQueryBuilder.Parse(query);
        if (_openFolder is not null && early.CanSearch && !HasWildcard(early) && !SeparateSubfolderSlots)
        {
            Task folderAnswer = CompleteFromFolderAsync(
                folder, query, early, hwnd, sessionId, requestId, sw, token, filter);
            OpenFolderPaint = folderAnswer;
            return folderAnswer;
        }

        Task paint = _openFolder is not null && early.CanSearch && !HasWildcard(early)
            ? PaintOpenFolderAsync(folder, query, early, hwnd, sessionId, requestId, token, filter)
            : Task.CompletedTask;
        OpenFolderPaint = paint;
        _ = paint.ContinueWith(
            t => AppLogger.Unexpected(
                "open-folder", AppLogger.ErrorCategory(t.Exception?.GetBaseException() ?? t.Exception!)),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        // OR fan-out: one single-word SDK call per word, merged + ranked
        // below under the SAME request guards. No OR-query syntax is ever
        // emitted (no parser gamble), and ISearchService never learns the
        // mode. AND — and any single word — stays on the single-call path
        // with byte-identical behavior. A kind word travels with each word.
        // Both kind words list nothing and do not fan out.
        ParsedSearch parsed = early;
        if (!parsed.IsConflict
            && _settings.MatchMode == SearchMatchMode.Or
            && parsed.Words.Count > 1)
        {
            return ExecuteFanOutAsync(
                folder, query, parsed.Kind, parsed.Words, hwnd, sessionId, requestId, sw, token, filter);
        }
        return ExecuteAsync(folder, query, hwnd, sessionId, requestId, sw, token, filter);
    }

    /// <summary>
    /// What the file-picker dialog accepts, read once per search: a folder
    /// pick (Select Folder) accepts folders only; otherwise the file-type
    /// box decides. Explorer, and a picker with no reader, shows every file.
    /// A failed read shows every file.
    /// </summary>
    private DialogFileTypeFilter CaptureFileType()
    {
        if (_kindRaw != (int)SearchSessionKind.FilePicker || _fileTypeFilter is null || _hwnd == IntPtr.Zero)
            return DialogFileTypeFilter.ShowAll;
        try
        {
            return _fileTypeFilter(_hwnd);
        }
        catch
        {
            return DialogFileTypeFilter.ShowAll;
        }
    }

    /// <summary>
    /// Optimistic instant paint (perf: perceived keystroke→text latency).
    /// When the new query strictly EXTENDS the last authoritative query in
    /// the same folder, the authoritative set can only narrow (AND) or keep
    /// every row (OR extension) — so re-shaping the last rendered rows with
    /// the SAME ground-truth predicate paints text synchronously, in the
    /// same UI tick as the typed echo. The engine result replaces it shortly
    /// after under the usual guards. Skipped (old rows stay) when: no base,
    /// folder changed, query shortened/edited (deletions keep stale rows
    /// ~100ms rather than risk a false empty card), a word contains
    /// <c>*</c>/<c>?</c> (Everything owns glob — local reshape would keep
    /// contains-hits), mode payload empty, or nothing still matches (also
    /// no false empty card). Never mirrors the
    /// selection — the authoritative render owns the single post-paint
    /// mirror. Runs on the UI thread like every popup mutation (DispatchAsync
    /// calls it directly). Never throws.
    /// </summary>
    private void PaintOptimistic(
        string folder, string query, long sessionId, long requestId, DialogFileTypeFilter filter)
    {
        try
        {
            // Same currency authority as every other render site: a superseded
            // request must not reshape the list even on the synchronous path.
            if (!_requests.IsCurrent(requestId))
                return;
            // Both kind words list nothing, even when the line got shorter.
            ParsedSearch parsed = EverythingQueryBuilder.Parse(query);
            if (parsed.IsConflict)
            {
                _popup.SetResults(Array.Empty<SearchResult>(), query, false);
                return;
            }
            // A file-type change is not a narrower query. Leave the old rows
            // until the new search paints, instead of pretending they already
            // match the new type.
            if (!string.Equals(filter.Key, _lastRowsTypeKey, StringComparison.Ordinal))
                return;
            if (_lastRows.Count == 0 || _lastRowsQuery.Length == 0)
                return;
            if (!string.Equals(folder, _lastRowsFolder, StringComparison.OrdinalIgnoreCase))
                return;
            if (query.Length <= _lastRowsQuery.Length)
                return;
            if (!query.StartsWith(_lastRowsQuery, StringComparison.OrdinalIgnoreCase))
                return;
            // SUBFOLDER-EXT: start — delete with the Subfolder feature
            foreach (var row in _lastRows)
            {
                if (!string.IsNullOrEmpty(row.RelativeDir))
                    return;
            }
            // SUBFOLDER-EXT: end — delete with the Subfolder feature
            IEnumerable<SearchResult> pool = parsed.Kind switch
            {
                SearchKind.Folders => _lastRows.Where(row => row.IsFolder),
                SearchKind.Files => _lastRows.Where(row => !row.IsFolder),
                _ => _lastRows,
            };
            if (parsed.Words.Count == 0)
            {
                if (parsed.Kind == SearchKind.Any)
                    return;
                var unnamed = SearchResultRanker.ShapeAll(pool, _lastRows.Count);
                if (unnamed.Count == 0)
                    return;
                _popup.SetResults(unnamed, query, _lastTruncated);
                AppLogger.ResultOptimistic(sessionId, requestId, _lastRows.Count, unnamed.Count);
                return;
            }
            // Wildcard matching is Everything's. Re-shaping the last
            // contains-set with Inv* would keep my-invoice and paint it as
            // a glob hit. Leave the previous rows until the engine answers
            // (same as the deletion/no-narrow path above).
            foreach (string word in parsed.Words)
            {
                if (NameMatcher.ContainsWildcard(word))
                    return;
            }
            var optimistic = ShapeForMode(pool, parsed.Words, _settings.MatchMode, _lastRows.Count);
            if (optimistic.Count == 0)
                return;
            _popup.SetResults(optimistic, query, _lastTruncated);
            AppLogger.ResultOptimistic(sessionId, requestId, _lastRows.Count, optimistic.Count);
        }
        catch { }
    }

    /// <summary>
    /// Mode-correct shaping shared by the optimistic paint: single words
    /// take the legacy path, multi-word AND/OR their ranked path — the same
    /// branch the engine dispatch takes, so the instant set agrees with the
    /// authoritative ground truth on every row it shows. The owner's
    /// Best match / Shortest path choice travels here too (owner decision
    /// 2026-11-25): a sorting preference applies to every surface that ranks
    /// the same rows, so the popup and Global Search cannot disagree.
    /// </summary>
    private IReadOnlyList<SearchResult> ShapeForMode(
        IEnumerable<SearchResult> candidates, IReadOnlyList<string> words,
        SearchMatchMode mode, int maxResults) =>
        (mode == SearchMatchMode.Or && words.Count > 1)
            ? SearchResultRanker.Shape(candidates, words, SearchMatchMode.Or, maxResults,
                order: OrderPreference())
            : words.Count == 1
                ? SearchResultRanker.Shape(candidates, words[0], maxResults,
                    order: OrderPreference())
                : SearchResultRanker.Shape(candidates, words, SearchMatchMode.And, maxResults,
                    order: OrderPreference());

    /// <summary>
    /// The owner's Best match / Shortest path choice, read live so a change
    /// on the settings page applies to the next keystroke. Relevance when the
    /// caller supplied no settings (tests, pre-feature files).
    /// </summary>
    private GlobalSearchOrder OrderPreference()
    {
        try { return _settings.GlobalSearch.Order; }
        catch { return GlobalSearchOrder.Relevance; }
    }

    /// <summary>Per-word fetch budget for OR fan-out: matches the service's
    /// internal over-fetch, so merged global ranking loses nothing the
    /// single-call path would have kept (it then caps at the effective
    /// <see cref="EffectiveMaxResults"/>).</summary>
    private const int FanOutPerWordCap = 100;

    /// <summary>
    /// Explorer uses the composed search (subfolders when the switch is on).
    /// A file picker always asks for direct children only.
    /// </summary>
    private async Task<IReadOnlyList<SearchResult>> SearchBoundAsync(
        string folder, string text, int maxResults, DialogFileTypeFilter filter,
        CancellationToken cancellationToken)
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        if (parsed.IsConflict)
            return Array.Empty<SearchResult>();

        Task<IReadOnlyList<SearchResult>> pending;
        GlobalSearchOrder order = OrderPreference();
        if (_kindRaw == (int)SearchSessionKind.FilePicker
            && _search is SubfolderSearchDecorator picker)
        {
            pending = filter.Restricts
                ? picker.SearchDirectTypedAsync(
                    folder, text, maxResults, filter.QueryGroup!, order, cancellationToken)
                : picker.SearchDirectAsync(folder, text, maxResults, order, cancellationToken);
        }
        else if (filter.Restricts)
        {
            pending = _search.SearchInFolderAsync(
                folder, text, maxResults, filter.QueryGroup!, order, cancellationToken);
        }
        else
        {
            pending = _search.SearchAsync(folder, text, maxResults, order, cancellationToken);
        }

        var rows = await pending.ConfigureAwait(false);
        return filter.Keep(parsed.Keep(rows));
    }

    private static bool HasWildcard(ParsedSearch parsed)
    {
        foreach (string word in parsed.Words)
        {
            if (NameMatcher.ContainsWildcard(word))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The open folder is the whole answer. Reads it, paints it, and does
    /// not ask Everything. An empty read is a real "no match".
    /// </summary>
    private async Task CompleteFromFolderAsync(
        string folder, string query, ParsedSearch parsed, IntPtr hwnd,
        long sessionId, long requestId, Stopwatch sw, CancellationToken token,
        DialogFileTypeFilter filter)
    {
        IReadOnlyList<SearchResult> raw;
        var fetchSw = Stopwatch.StartNew();
        try
        {
            SearchMatchMode mode = _settings.MatchMode;
            raw = await Task.Run(
                () => _openFolder!(folder, parsed, filter, mode), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            AppLogger.QueryCancelled(sessionId, requestId);
            return;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("open-folder", AppLogger.ErrorCategory(ex));
            return;
        }

        if (token.IsCancellationRequested || !_requests.IsCurrent(requestId))
        {
            AppLogger.QueryCancelled(sessionId, requestId);
            return;
        }

        IReadOnlyList<SearchResult> shaped = parsed.Words.Count == 0
            ? SearchResultRanker.ShapeParsed(raw, parsed, EffectiveMaxResults, OrderPreference())
            : ShapeForMode(raw, parsed.Words, _settings.MatchMode, EffectiveMaxResults);
        var (shown, truncated) = SearchResultRanker.Cap(shaped, DispatchShownCap);
        fetchSw.Stop();
        AppLogger.QueryFetch(sessionId, requestId, fetchSw.ElapsedMilliseconds);
        bool rendered = await RenderResultsAsync(
            shown, truncated, query, hwnd, sessionId, requestId, filter.Key).ConfigureAwait(false);
        if (!rendered)
        {
            AppLogger.ResultStale(sessionId, requestId, "render-guard");
            return;
        }
        AppLogger.QueryComplete(sessionId, requestId, shown.Count, sw.ElapsedMilliseconds);
    }

    /// <summary>
    /// Paints names read from the open folder without waiting for Everything.
    /// A late read never replaces the Everything list for this same keystroke.
    /// Deeper rows already shown stay until that list arrives. Never throws.
    /// </summary>
    private async Task PaintOpenFolderAsync(
        string folder, string query, ParsedSearch parsed, IntPtr hwnd,
        long sessionId, long requestId, CancellationToken token, DialogFileTypeFilter filter)
    {
        foreach (string word in parsed.Words)
        {
            if (NameMatcher.ContainsWildcard(word))
                return;
        }

        IReadOnlyList<SearchResult> raw;
        try
        {
            SearchMatchMode mode = _settings.MatchMode;
            raw = await Task.Run(
                () => _openFolder!(folder, parsed, filter, mode), token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("open-folder", AppLogger.ErrorCategory(ex));
            return;
        }

        if (token.IsCancellationRequested)
            return;

        IReadOnlyList<SearchResult> direct = parsed.Words.Count == 0
            ? SearchResultRanker.ShapeParsed(raw, parsed, EffectiveMaxResults, OrderPreference())
            : ShapeForMode(raw, parsed.Words, _settings.MatchMode, EffectiveMaxResults);

        SearchResult? top = null;
        bool painted = await _ui.InvokeAsync(() =>
        {
            if (!IsCurrentRender(requestId, hwnd, query))
                return false;
            IEnumerable<SearchResult> deeper = _lastRows.Where(row => !string.IsNullOrEmpty(row.RelativeDir));
            IReadOnlyList<SearchResult> previous = parsed.Words.Count == 0
                ? SearchResultRanker.ShapeParsed(deeper, parsed, DispatchShownCap, OrderPreference())
                : ShapeForMode(deeper, parsed.Words, _settings.MatchMode, DispatchShownCap);
            IReadOnlyList<SearchResult>? composed = EarlyDiskPaint.Compose(
                direct, previous, _authoritativeRequestId == requestId, wildcard: false);
            if (composed is null)
                return false;
            var (shown, truncated) = SearchResultRanker.Cap(composed, DispatchShownCap);
            _popup.SetResults(shown, query, truncated);
            _diskShownRequestId = requestId;
            top = shown.Count > 0 ? shown[0] : null;
            return true;
        }).ConfigureAwait(false);

        if (painted)
            _ui.Post(() => TrySyncSelected(hwnd, sessionId, top));
    }

    private Task ExecuteAsync(
        string folder, string query, IntPtr hwnd,
        long sessionId, long requestId, Stopwatch sw, CancellationToken token,
        DialogFileTypeFilter filter) =>
        RunGuardedAsync(
            fetchToken => SearchBoundAsync(
                folder, query, DispatchFetchCount, filter, fetchToken),
            query, hwnd, sessionId, requestId, sw, token, filter.Key);

    /// <summary>
    /// OR-mode fan-out: one single-word SDK call per word (concurrently
    /// dispatched, serialized at the SDK gate like always), merged distinct
    /// by path and ranked globally — under the SAME stale/render guards as
    /// the single-call path, so partial completions can never render.
    /// </summary>
    private Task ExecuteFanOutAsync(
        string folder, string query, SearchKind kind, IReadOnlyList<string> words, IntPtr hwnd,
        long sessionId, long requestId, Stopwatch sw, CancellationToken token,
        DialogFileTypeFilter filter) =>
        RunGuardedAsync(
            async fetchToken =>
            {
                var perWord = await Task.WhenAll(
                    words.Select(word =>
                        SearchBoundAsync(
                            folder, SearchKindWords.Scope(kind, word), FanOutPerWordCap, filter, fetchToken)))
                    .ConfigureAwait(false);
                // SUBFOLDER-EXT: start — delete with the Subfolder feature
                if (SubfolderRanker.HasDeeperRow(perWord))
                {
                    return SubfolderRanker.MergeFanOut(
                        perWord, words, _settings.Subfolders.SubfolderShare,
                        DispatchFetchCount, OrderPreference());
                }
                // SUBFOLDER-EXT: end — delete with the Subfolder feature
                // A wildcard word is not a substring. Ranking must use
                // which SDK list produced the row, not NameMatcher.Matches
                // (that returns true for every name and inverts OR tiers).
                foreach (string word in words)
                {
                    if (NameMatcher.ContainsWildcard(word))
                        return SearchResultRanker.ShapeFromFanOut(
                            perWord, words, DispatchFetchCount);
                }
                return SearchResultRanker.Shape(
                    MergeDistinct(perWord), words, SearchMatchMode.Or,
                    DispatchFetchCount, order: OrderPreference());
            },
            query, hwnd, sessionId, requestId, sw, token, filter.Key);

    /// <summary>
    /// Merges per-word result lists distinct by full path
    /// (case-insensitive). First word wins ties, deterministically in word
    /// order — the ranker re-sorts everything afterwards regardless.
    /// </summary>
    private static IEnumerable<SearchResult> MergeDistinct(
        IReadOnlyList<IReadOnlyList<SearchResult>> perWord)
    {
        var merged = new Dictionary<string, SearchResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var list in perWord)
        {
            foreach (var result in list)
            {
                if (!merged.ContainsKey(result.FullPath))
                    merged[result.FullPath] = result;
            }
        }
        return merged.Values;
    }

    /// <summary>
    /// Shared fetch→stale-guard→render→log pipeline for both search paths.
    /// Host policy (perf): while healthy the engine is NEVER checked — the
    /// fetch goes straight out. <see cref="IEverythingHost.EnsureRunningAsync"/>
    /// runs only on the down latch (a previous proven failure, i.e. "when I
    /// see the error") or after a fetch throws <see
    /// cref="EverythingQueryException"/> (possible IPC death). Statement order
    /// otherwise matches the pre-policy body, so the single-call path keeps
    /// its proven ordering behavior verbatim.
    /// </summary>
    private async Task RunGuardedAsync(
        Func<CancellationToken, Task<IReadOnlyList<SearchResult>>> fetch,
        string query, IntPtr hwnd,
        long sessionId, long requestId, Stopwatch sw, CancellationToken token,
        string typeKey)
    {
        try
        {
            // Retry path: the engine already proved down once. One Ensure —
            // if still down, paint unavailable without searching blind.
            if (_engineDown)
            {
                var retry = await _host.EnsureRunningAsync(
                    EverythingStartTrigger.Search, token).ConfigureAwait(false);
                if (token.IsCancellationRequested || !_requests.IsCurrent(requestId))
                {
                    if (token.IsCancellationRequested)
                        AppLogger.QueryCancelled(sessionId, requestId);
                    else
                        AppLogger.ResultStale(sessionId, requestId, "superseded");
                    return;
                }
                if (retry != EverythingHostStatus.Running)
                {
                    bool painted = await _ui.InvokeAsync(() =>
                    {
                        if (!IsCurrentRender(requestId, hwnd, query))
                            return false;
                        _popup.SetEverythingStatus(retry);
                        if (_diskShownRequestId != requestId)
                            _popup.ShowEngineUnavailable();
                        _popup.SetSearching(false);
                        return true;
                    }).ConfigureAwait(false);
                    if (!painted)
                        AppLogger.ResultStale(sessionId, requestId, "render-guard");
                    return;
                }
                _engineDown = false;
            }

            IReadOnlyList<SearchResult> results;
            var fetchSw = Stopwatch.StartNew();
            try
            {
                results = await fetch(token).ConfigureAwait(false);
            }
            catch (EverythingQueryException)
            {
                // Stale-error rule (same 4-condition currency guard as every
                // other popup mutation): a superseded request that FAILS late
                // must be discarded here — no host recovery for a stale
                // failure, and the render-guard line (not cancelled) just
                // like before.
                bool current = await _ui.InvokeAsync(() =>
                    IsCurrentRender(requestId, hwnd, query)).ConfigureAwait(false);
                if (!current)
                {
                    AppLogger.ResultStale(sessionId, requestId, "render-guard");
                    return;
                }
                var recovered = await _host.EnsureRunningAsync(
                    EverythingStartTrigger.Search, token).ConfigureAwait(false);
                if (recovered != EverythingHostStatus.Running)
                {
                    _engineDown = true;
                    bool painted = await _ui.InvokeAsync(() =>
                    {
                        if (!IsCurrentRender(requestId, hwnd, query))
                            return false;
                        _popup.SetEverythingStatus(recovered);
                        if (_diskShownRequestId != requestId)
                            _popup.ShowEngineUnavailable();
                        _popup.SetSearching(false);
                        return true;
                    }).ConfigureAwait(false);
                    if (!painted)
                        AppLogger.ResultStale(sessionId, requestId, "render-guard");
                    return;
                }
                _engineDown = false;
                // Engine is back: retry the fetch once under the same guards.
                fetchSw.Restart();
                results = await fetch(token).ConfigureAwait(false);
            }

            if (token.IsCancellationRequested || !_requests.IsCurrent(requestId))
            {
                if (token.IsCancellationRequested)
                    AppLogger.QueryCancelled(sessionId, requestId);
                else
                    AppLogger.ResultStale(sessionId, requestId, "superseded");
                return;
            }

            var (shown, truncated) = SearchResultRanker.Cap(
                results, DispatchShownCap);
            fetchSw.Stop();
            AppLogger.QueryFetch(sessionId, requestId, fetchSw.ElapsedMilliseconds);
            bool rendered = await RenderResultsAsync(
                    shown, truncated, query, hwnd, sessionId, requestId, typeKey)
                .ConfigureAwait(false);
            if (!rendered)
            {
                AppLogger.ResultStale(sessionId, requestId, "render-guard");
                return;
            }
            _engineDown = false;
            AppLogger.QueryComplete(sessionId, requestId, shown.Count, sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            AppLogger.QueryCancelled(sessionId, requestId);
        }
        catch (Exception ex)
        {
            // Category + code only: messages may embed paths/queries.
            // Popup mutation hops to the UI thread: continuations above run
            // off-thread (ConfigureAwait(false)), and WPF controls are
            // dispatcher-affine. Pre-seam this ran on the dispatcher via the
            // async-void context; the hop preserves that legality exactly.
            if (ex is EverythingQueryException eq)
                AppLogger.EverythingError(sessionId, requestId, eq.ErrorCode, AppLogger.ErrorCategory(ex));
            else
                AppLogger.Unexpected("search", AppLogger.ErrorCategory(ex));
            string message = ex.Message;
            // Stale-error rule (same 4-condition currency guard as every
            // other popup mutation): a superseded request that FAILS late
            // must not overwrite the current list with "Search error" —
            // discard it and log render-guard, exactly like stale results.
            bool painted = await _ui.InvokeAsync(() =>
            {
                if (!IsCurrentRender(requestId, hwnd, query))
                    return false;
                _popup.SetError(message);
                _popup.SetSearching(false);
                return true;
            }).ConfigureAwait(false);
            if (!painted)
                AppLogger.ResultStale(sessionId, requestId, "render-guard");
        }
    }

    /// <summary>
    /// Render-guard predicate (Guard 2): a request may paint only while the
    /// popup is visible, the request is current, and the HWND/query binding
    /// is unchanged. Single owner: every render site funnels here so no copy
    /// can diverge and let a stale request draw.
    /// </summary>
    private bool IsCurrentRender(long requestId, IntPtr hwnd, string query) =>
        _popup.IsVisible && _requests.IsCurrent(requestId) && hwnd == _hwnd && query == _line.Text;

    /// <summary>
    /// Render-guard callback (Guard 2, on the UI thread): re-checks
    /// visibility, currency, HWND binding, and query text immediately before
    /// mutating the popup, so a request that went stale between completion
    /// and render still cannot draw. Returns whether anything rendered.
    /// Perf: the callback paints ONLY (results + status). The Explorer
    /// selection mirror posts BELOW render priority after the paint, so the
    /// Shell-COM round trip can never hold result-text pixels hostage —
    /// Enter still opens the popup's current selection regardless.
    /// </summary>
    private async Task<bool> RenderResultsAsync(
        IReadOnlyList<SearchResult> results, bool truncated, string query, IntPtr hwnd,
        long sessionId, long requestId, string typeKey)
    {
        bool rendered = await _ui.InvokeAsync(() =>
        {
            if (!IsCurrentRender(requestId, hwnd, query))
                return false;

            _popup.SetResults(results, query, truncated);
            _popup.SetSearching(false);
            _popup.SetEverythingStatus(EverythingHostStatus.Running);
            _authoritativeRequestId = requestId;
            // New authoritative base for the optimistic paint: later
            // extending keystrokes narrow THESE rows instantly.
            _lastRows = results;
            _lastRowsQuery = query;
            _lastRowsFolder = _folder;
            _lastTruncated = truncated;
            _lastRowsTypeKey = typeKey;
            return true;
        }).ConfigureAwait(false);
        if (rendered)
        {
            // Post-paint mirror: the highlighted top row (index 0) follows
            // into Explorer after pixels land, never before.
            _ui.Post(() => TrySyncSelected(hwnd, sessionId, _popup.SelectedResult));
        }
        return rendered;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        // Same invalidation as CancelSession: cancel + drop the CTS so a later
        // park/dispatch can never touch a disposed token source, and bump the
        // tracker so an in-flight request fails the render guard instead of
        // painting into a popup that is about to be closed.
        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
        _requests.Next();
        _sessionActive = false;
        // Production sync owns a dispatcher merge timer (trailing Explorer
        // mirror): stop it so no COM fires after teardown. Fakes are not
        // disposable — the cast is a no-op for them.
        try { (_sync as IDisposable)?.Dispose(); } catch { }
    }
}
