namespace ExplorerTypeSearch.Services;

/// <summary>
/// Popup-view boundary. Production implementation wraps the real WPF
/// <c>SearchPopup</c> (see <c>UI.SearchPopupAdapter</c>). Tests substitute a
/// recording fake to prove stale results can never mutate the visible list:
/// the fake records every <see cref="SetResults"/> call so tests can assert
/// a superseded request's list was never delivered.
/// </summary>
public interface ISearchPopup
{
    /// <summary>
    /// User-visible session (ShowFor until Hide). A GPU-warm off-screen
    /// HWND is not visible here — the adapter maps this to
    /// <c>SearchPopup.IsSessionVisible</c>, never <c>Window.IsVisible</c>.
    /// </summary>
    bool IsVisible { get; }
    /// <summary>
    /// Shows the popup for a session. <paramref name="hookTimestamp"/> is the
    /// hook-thread <c>Stopwatch</c> stamp of the starting keystroke (0 = unknown):
    /// the real popup arms a one-shot first-frame tick so <c>log.md</c> records
    /// keypress→pixels, not just keypress→<c>Show()</c>-returned. Fakes ignore it.
    /// <paramref name="sessionId"/> correlates that first-frame line (0 = none).
    /// </summary>
    void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0);

    /// <summary>
    /// Open or Save session. The list stays at the right of the dialog's
    /// monitor, resting on the taskbar, at that monitor's DPI. The dialog
    /// rectangle is not used. A fake that does not override this gets
    /// <see cref="ShowFor"/>.
    /// </summary>
    void ShowForFilePicker(IntPtr dialogHwnd, string folder, long hookTimestamp = 0, long sessionId = 0)
        => ShowFor(dialogHwnd, folder, hookTimestamp, sessionId);
    void SetQuery(string query);

    /// <summary>
    /// Places the drawn caret and selection on the query line. A fake that
    /// does not override this leaves the text where <see cref="SetQuery"/>
    /// put it. The real popup paints the caret at <paramref name="caret"/>.
    /// </summary>
    void SetQueryCaret(int caret, int selectionStart, int selectionLength) { }
    void SetSearching(bool searching);

    /// <summary>
    /// Delivers one rendered result list. <paramref name="query"/> is the
    /// query that produced it (the render guard guarantees it equals the
    /// live query): the view highlights the matched substring of each
    /// filename in the match color (see <c>MatchHighlighter</c>). Carried explicitly —
    /// never re-read from popup state — so a superseded list can never be
    /// highlighted against the wrong query.
    /// </summary>
    /// <param name="truncated">True when more ranked hits existed than were
    /// delivered: the view then says "Showing the top N" instead of
    /// "N results". Never inferred from list length (exactly-N and
    /// more-than-N are different).</param>
    void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false);
    void SetError(string message);
    void Hide();
    void MoveSelection(int delta);

    /// <summary>
    /// Jump to the FIRST result (Home, BRD FR-013). Silent no-op on an
    /// empty list. The orchestrator mirrors the new highlight afterwards,
    /// exactly like <see cref="MoveSelection"/>.
    /// </summary>
    void SelectFirst();

    /// <summary>
    /// Jump to the LAST result (End, BRD FR-013). Silent no-op on an
    /// empty list. Mirrored afterwards, like <see cref="MoveSelection"/>.
    /// </summary>
    void SelectLast();

    void ActivateSelected();

    /// <summary>
    /// Currently highlighted result, null when the list is empty. The
    /// orchestrator mirrors this into Explorer's native selection after
    /// every render and every move, so popup and Explorer share ONE
    /// selection (Listary behavior). Read synchronously on the UI thread.
    /// </summary>
    SearchResult? SelectedResult { get; }

    /// <summary>
    /// Physical-pixel hit test (see the real popup's
    /// <c>ContainsPhysicalPoint</c>): true when the point lands inside the
    /// popup, false while hidden or when geometry is unresolvable (fail-safe
    /// toward dismissal). The controller uses this for the outside-click
    /// rule — clicks inside keep the session (the popup's own handlers
    /// select/activate), clicks outside end it.
    /// </summary>
    bool ContainsScreenPoint(int x, int y);

    /// <summary>
    /// Query-text selection highlight (Ctrl+A, BRD FR-021): true shows the
    /// query as selected, false clears it. Purely visual — the query STRING
    /// still flows through <see cref="SetQuery"/>; the orchestrator owns
    /// what selection MEANS (replace-on-type). Read synchronously on the UI
    /// thread, like every other member.
    /// </summary>
    void SetQuerySelection(bool selected);

    /// <summary>
    /// Parked empty-query state (Backspace-to-empty, BRD FR-011): the list
    /// is cleared WITHOUT the "No match found" error styling, and the
    /// status invites typing. Distinct from <see cref="SetResults"/>-empty
    /// (a searched query with zero hits) — an empty query was never
    /// searched, so "no match" would be a lie.
    /// </summary>
    void ShowEmptyQuery();

    /// <summary>
    /// Engine-missing / failed-start card + footer. Distinct from
    /// <see cref="SetError"/> ("Search error") and
    /// <see cref="ShowEmptyQuery"/> ("Type to search"). The sentence is
    /// owned by <c>EverythingHostService.UnavailableSentence</c>.
    /// </summary>
    void ShowEngineUnavailable();

    /// <summary>
    /// Paints the lens colour and the Everything menu row.
    /// The popup does not locate, start, or call IPC — the host owns status.
    /// </summary>
    void SetEverythingStatus(EverythingHostStatus status);
}

/// <summary>
/// Lens/tray chrome the controller paints and listens to. Distinct from
/// <see cref="ISearchPopup"/> (session list/query). Production
/// <c>SearchPopup</c> implements both; the adapter covers only the session
/// seam. Extra members must not appear on <see cref="ISearchPopup"/> —
/// orchestrator fakes would be forced to implement chrome they never use.
/// </summary>
public interface ISearchPopupChrome
{
    event EventHandler<SearchResult>? ResultActivated;
    event EventHandler<SearchMatchMode>? MatchModeChanged;
    event EventHandler<int>? MaxResultsChanged;
    event EventHandler<double>? PopupSizeChanged;
    /// <summary>
    /// Raised once when the user finishes a top-border drag: carries the new
    /// base height in DIPs at 100% (already normalized). The controller
    /// persists it; the popup never touches the file (same split as
    /// <see cref="PopupSizeChanged"/>).
    /// </summary>
    event EventHandler<double>? PopupHeightChanged;
    event EventHandler? StartOnLoginMenuOpening;
    event EventHandler? StartOnLoginClicked;

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    event EventHandler? SubfoldersToggled;
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>
    /// Folder-panel row. The popup only paints and raises the click.
    /// The controller flips the saved choice and shows/hides the panel.
    /// </summary>
    event EventHandler? FolderPanelToggled;

    /// <summary>
    /// Global Search row. The popup only paints and raises the click; the
    /// controller opens Global Search's own settings page (where the master
    /// switch lives). Never toggles anything from the lens menu.
    /// </summary>
    event EventHandler? GlobalSearchClicked;

    /// <summary>
    /// Diagnostics row. The popup only paints and raises the click.
    /// The controller flips the live log level (session-only: a restart
    /// always resets to Information) and repaints the pill.
    /// </summary>
    event EventHandler? DiagnosticsToggled;

    /// <summary>
    /// Raised when the user clicks the Everything row (owner decision
    /// 2026-09-15: the row is the fast repair action; 2026-09-16: a stopped
    /// engine also starts from this click). The popup only dispatches; the
    /// controller probes the host, then restarts a running engine or starts
    /// a stopped one, painting <see cref="ShowEngineRestarting"/> /
    /// <see cref="ShowEngineStarting"/>.
    /// </summary>
    event EventHandler? EverythingRestartClicked;

    void SetMatchMode(SearchMatchMode mode);
    void SetMaxResults(int value);
    void SetPopupScale(double scale);
    /// <summary>
    /// Applies the persisted base height in DIPs at 100% (user-dragged, or
    /// the <c>PopupHeight</c> theme token when never dragged). The view
    /// multiplies by the current scale and re-anchors the live session with
    /// the same rule that showed it. Never throws.
    /// </summary>
    void SetPopupBaseHeight(double baseHeightDip);
    void SetStartOnLogin(bool enabled);

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    void SetIncludeSubfolders(bool enabled, double share);
    // SUBFOLDER-EXT: end — delete with the Subfolder feature
    void SetFolderPanelEnabled(bool enabled);
    /// <summary>
    /// Paints the Global Search row (master switch state + gesture label).
    /// The row itself never flips the switch — it opens Global Search's settings
    /// page, where the switch lives. Never throws.
    /// </summary>
    void SetGlobalSearch(bool enabled, string shortcutLabel);
    /// <summary>
    /// Paints the Diagnostics row from the live log level (Debug = ON).
    /// Session-only: never persisted, so a restart always repaints OFF.
    /// </summary>
    void SetDiagnosticsEnabled(bool enabled);
    void SetEverythingStatus(EverythingHostStatus status);

    /// <summary>
    /// Opens the lens options menu from the folder panel's lens button.
    /// Same menu instance the search popup's lens button owns — the panel
    /// only dispatches, never owns menu rows. Anchored to the mouse cursor
    /// (the click is on the panel, not the popup) so it works even while the
    /// search popup is hidden. Never throws.
    /// </summary>
    void OpenOptionsMenu();

    /// <summary>
    /// Restart feedback (owner decision 2026-09-15): paints the transient
    /// "Restarting Everything…" sentence in the footer and, when the list is
    /// empty, on the idle/no-match card. The controller paints this BEFORE
    /// the restart so it is visible while the engine is down; the refresh
    /// after a successful restart repaints the footer. Rows are never
    /// touched.
    /// </summary>
    void ShowEngineRestarting();

    /// <summary>
    /// Start feedback (owner decision 2026-09-16): same transient paint shape
    /// as <see cref="ShowEngineRestarting"/> with "Starting Everything…",
    /// for the row click that starts a stopped engine.
    /// </summary>
    void ShowEngineStarting();

    void EnsureWarm();

    /// <summary>
    /// System-attention return (sleep/hibernate resume, unlock, display
    /// change): drop stale placement state and re-arm the off-screen warm
    /// window from scratch, so the next keystroke paints on the CURRENT
    /// monitor instead of a pre-sleep rectangle. Never throws. A live session
    /// is the controller's to end first (<c>ForegroundLost</c>); while one is
    /// visible this is a no-op.
    /// </summary>
    void RecoverAfterResume() { }

    bool IsOwnWindow(IntPtr hwnd);
    bool IsMenuOpen { get; }
    void CloseMenu();
    bool ContainsPhysicalPoint(int x, int y);
    void Close();
}
