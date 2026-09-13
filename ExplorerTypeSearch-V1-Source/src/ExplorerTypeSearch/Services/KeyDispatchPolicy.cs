namespace ExplorerTypeSearch.Services;

/// <summary>
/// What the dispatcher should do with one classified FileList keystroke.
/// Terminal decision — the caller (<c>AppController.HandleKey</c>) executes it.
/// </summary>
public enum KeyIntent
{
    /// <summary>Pass through untouched; session state unchanged.</summary>
    Ignore,
    /// <summary>First printable while idle: open a session for this character.</summary>
    StartSession,
    /// <summary>Printable while active: extend the query.</summary>
    AppendQuery,
    /// <summary>Unmodified Backspace while active: shorten the query.</summary>
    Backspace,
    /// <summary>Unmodified Esc: end the session (silent no-op when idle).</summary>
    Escape,
    /// <summary>Unmodified Enter while active: open the selection.</summary>
    ActivateSelected,
    /// <summary>Unmodified Up/Down while active: move our selection.</summary>
    MoveSelection,
    /// <summary>
    /// Unmodified Home while active: jump to the FIRST result of our list
    /// (owner requirement 2026-09-10). The hook swallows it so Explorer's
    /// native focus cannot slam to the first file and tear the mirrored
    /// selection away from the popup.
    /// </summary>
    SelectFirst,
    /// <summary>
    /// Unmodified End while active: jump to the LAST result of our list
    /// (owner requirement 2026-09-10). Swallowed for the same reason as
    /// <see cref="SelectFirst"/>.
    /// </summary>
    SelectLast,
    /// <summary>
    /// Exact Ctrl+A while active: select the query text (standard textbox
    /// behavior — the next printable replaces it). The hook swallows it so
    /// Explorer cannot mass-select files underneath the popup.
    /// </summary>
    SelectQuery,
    /// <summary>
    /// Exact Ctrl+Backspace / Ctrl+Delete while active: word-wise deletion
    /// (standard textbox behavior). <see cref="KeyDecision.MoveDelta"/> carries
    /// the direction: -1 = backward (eat the word LEFT of the query end),
    /// +1 = forward (eat the word RIGHT of the query start — there is no
    /// caret model, so the two chords consume from opposite ends). The hook
    /// swallows both so Explorer cannot act on them mid-session.
    /// </summary>
    DeleteWord,
    /// <summary>
    /// Unmodified Left/Right while active: collapse an active query
    /// selection (standard textbox behavior), otherwise a silent no-op. The
    /// hook swallows these so Explorer's native focus/selection cannot move
    /// underneath the popup; the query text itself is never altered by them
    /// (no caret model exists — the query is append-only; Backspace is the
    /// sole editing key). Delete is NOT here: it deletes the selected FILE
    /// (see <see cref="DeleteSelected"/>).
    /// </summary>
    ClearQuerySelection,
    /// <summary>
    /// Unmodified Delete (or Shift+Delete) while active: delete the popup's
    /// highlighted result via the native-equivalent Shell delete — recycle
    /// normally, permanent with Shift (<see cref="KeyDecision.Permanent"/>).
    /// Never edits query text. The hook swallows it for timing control (the
    /// trailing selection mirror lags ~80ms, so true passthrough could delete
    /// the wrong file); the orchestrator deletes the popup's own
    /// <c>SelectedResult</c> path, then refreshes. Ctrl+Delete is NOT here:
    /// native Explorer Ctrl+Delete is a no-op, so it routes to
    /// <see cref="Ignore"/> (removed from the query box entirely).
    /// </summary>
    DeleteSelected,
}

/// <summary>
/// One routing decision. <see cref="Character"/> carries the typed character
/// for session/append intents; <see cref="MoveDelta"/> carries -1/+1 for
/// moves (MoveSelection) and word-deletion direction (DeleteWord);
/// <see cref="Permanent"/> marks Shift+Delete (permanent file delete) on
/// <see cref="KeyIntent.DeleteSelected"/> — false is plain Delete (recycle).
/// </summary>
public sealed record KeyDecision(KeyIntent Intent, char Character = '\0', int MoveDelta = 0, bool Permanent = false);

/// <summary>
/// Pure keyboard-routing table for a search session (BRD FR-011/FR-012/FR-014,
/// US-03; TDD §6 state machine + §7.3 modified keys). Extracted verbatim from
/// <c>AppController.HandleKey</c> so the branchy part exists exactly once and
/// is unit-testable without Explorer/COM/keyboard state: the caller supplies
/// the already-classified context outcome (FileList gate + rebind applied) and
/// the already-translated key.
/// Contract mirrors <see cref="KeyOwnershipPolicy"/>: all modified keys
/// pass through untouched EXCEPT exact Ctrl+A while active (query select —
/// see KeyIntent.SelectQuery) and exact Ctrl+Backspace while active
/// (word-wise backward deletion — see KeyIntent.DeleteWord); Ctrl+Delete is
/// deliberately NOT owned (native Explorer no-op, removed from the query
/// box); printables pass natively (type-ahead focus
/// moves are harmless — our selection is independent); Esc is convergent (both sides
/// cancel, swallowing buys nothing, so idle Esc still routes to
/// <see cref="KeyIntent.Escape"/> which is a silent no-op when idle).
/// "Modified" is the press-time snapshot OR the live Translate sample:
/// dispatch runs async, so a chord released before its queued event runs
/// must still read as modified (never as a plain keystroke).
/// </summary>
public static class KeyDispatchPolicy
{
    public static KeyDecision Decide(
        bool sessionActive,
        KeyboardEvent key,
        (char? Character, bool IsPrintable, bool IsModified) translated)
    {
        // Effective modifier state: press-time snapshot OR live sample.
        // Dispatch runs async (BeginInvoke) while Translate() samples Ctrl/
        // Alt/Win LIVE — so a Ctrl+C whose Ctrl is released before the queued
        // event runs would misread as a plain 'c' and wrongly start/extend a
        // session (reported live). The hook's press-time snapshot is immune
        // to that race, so either source reporting held means held. (The
        // exact-chord branches below already read the snapshot; this extends
        // the same truth to every modified check.)
        bool modified = translated.IsModified || key.Ctrl || key.Alt || key.Win;

        // Session consumes UNMODIFIED Esc only (convergent cancel).
        if (key.IsEscape)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.Escape);

        // Idle: only an unmodified printable starts a session.
        if (!sessionActive)
        {
            if (translated.IsPrintable && !modified && translated.Character.HasValue)
                return new KeyDecision(KeyIntent.StartSession, translated.Character.Value);
            return new KeyDecision(KeyIntent.Ignore);
        }

        // Active session: exact Ctrl+Backspace (Ctrl only — Alt/Win
        // variants keep native behavior) deletes one word backward
        // (DeleteWord carries -1). Checked BEFORE the plain Backspace branch
        // below, which Ignores all modified keys. Ctrl+Delete is NOT owned:
        // native Explorer treats it as a no-op and it must never edit the
        // query — it falls through to Ignore below. Idle falls through to
        // Ignore (native behavior preserved).
        if (key.IsBackspace && key.Ctrl && !key.Alt && !key.Win)
            return new KeyDecision(
                KeyIntent.DeleteWord, MoveDelta: -1);

        // Active session: unmodified Backspace edits (empty-query end is owned
        // by the orchestrator); modified Backspace keeps native behavior.
        if (key.IsBackspace)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.Backspace);

        // Active session: unmodified Enter opens immediately (ENTER-001).
        if (key.IsEnter)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.ActivateSelected);

        // Active session: unmodified Up/Down move OUR selection (native focus
        // movement passes through harmlessly alongside).
        if (key.IsUp)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.MoveSelection, MoveDelta: -1);
        if (key.IsDown)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.MoveSelection, MoveDelta: 1);

        // Active session: unmodified Home/End jump to the first/last result
        // of OUR list (the hook swallows them while active). Modified
        // variants (Ctrl+Home, …) and idle presses keep native behavior.
        // Empty list: the popup no-ops (SelectFirst/Last are idempotent).
        if (key.IsHome)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.SelectFirst);
        if (key.IsEnd)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.SelectLast);

        // Active session: exact Ctrl+A (Ctrl only — Alt/Win variants keep
        // native behavior) selects the query text. Checked from the
        // press-time modifier snapshot: Translate reports Ctrl-held keys as
        // merely "modified" without saying which modifier. Idle Ctrl+A falls
        // through to Ignore below (native Explorer select-all preserved).
        if (key.VirtualKey == KeyOwnershipPolicy.VkA && key.Ctrl && !key.Alt && !key.Win)
            return new KeyDecision(KeyIntent.SelectQuery);

        // Active session: unmodified Delete deletes the highlighted FILE
        // (recycle; Shift+Delete = permanent via the press-time Shift flag).
        // Never edits query text. Modified variants (Ctrl+Delete native
        // no-op, Alt/Win chords) keep native behavior via Ignore. There is
        // no caret: Delete is a file action, not a text action.
        if (key.IsDelete)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.DeleteSelected, Permanent: key.Shift);

        // Active session: unmodified Left/Right collapse an active
        // query selection, else silent no-op (ClearQuerySelection is
        // idempotent — the orchestrator ignores it when nothing is
        // selected). Modified variants keep native behavior. There is no
        // caret: arrows never move one — swallowing exists ONLY so
        // Explorer's native focus/selection stops fighting the popup's
        // (the "two selectors" bug).
        if (key.IsLeft || key.IsRight)
            return modified
                ? new KeyDecision(KeyIntent.Ignore)
                : new KeyDecision(KeyIntent.ClearQuerySelection);

        // Active session: unmodified printable extends the query.
        if (translated.IsPrintable && !modified && translated.Character.HasValue)
            return new KeyDecision(KeyIntent.AppendQuery, translated.Character.Value);

        // All other function/navigation keys (Tab/PgUp/PgDn/F-keys…):
        // TDD §7.3 "ignored in V1" — fail-safe default.
        return new KeyDecision(KeyIntent.Ignore);
    }
}
