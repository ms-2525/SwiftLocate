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
    /// <summary>Move the caret inside the query text. <see cref="KeyDecision.MoveDelta"/> is a <see cref="TextCaretMove"/>.</summary>
    MoveCaret,
    /// <summary>
    /// Delete the character after the caret, or the selection. Open/Save
    /// (FilePicker) sessions only — there is no file to delete from a picker,
    /// so Delete behaves like a text box. An Explorer session routes plain
    /// Delete to <see cref="DeleteSelected"/> instead (FR-011b).
    /// </summary>
    DeleteChar,
    /// <summary>Kept so a result-list jump can still be requested. Home and End now move the caret.</summary>
    SelectFirst,
    /// <summary>Kept so a result-list jump can still be requested. Home and End now move the caret.</summary>
    SelectLast,
    /// <summary>
    /// Exact Ctrl+A while active: select the query text (standard textbox
    /// behavior — the next printable replaces it). The hook swallows it so
    /// Explorer cannot mass-select files underneath the popup.
    /// </summary>
    SelectQuery,
    /// <summary>
    /// Exact Ctrl+Backspace while active: word-wise backward deletion
    /// (standard textbox behavior; <see cref="KeyDecision.MoveDelta"/> -1 =
    /// eat the word LEFT of the query end). Ctrl+Delete is NOT a chord
    /// (native Explorer no-op — <see cref="Ignore"/>, removed from the query
    /// box 2026-09-13); the +1 forward shape stays in the model but is
    /// unreachable via dispatch. The hook swallows the owned chord so
    /// Explorer cannot act on it mid-session.
    /// </summary>
    DeleteWord,
    /// <summary>
    /// Unmodified Left/Right while active: collapse an active query
    /// selection (standard textbox behavior), otherwise a silent no-op. The
    /// hook swallows these so Explorer's native focus/selection cannot move
    /// underneath the popup; the query text itself is never altered by them
    /// (the drawn caret always sits at the end — the query is append-only;
    /// Backspace is the sole editing key). Delete is NOT here: it deletes the selected FILE
    /// (see <see cref="DeleteSelected"/>).
    /// </summary>
    ClearQuerySelection,
    /// <summary>
    /// Unmodified Delete (or Shift+Delete) in an EXPLORER session: delete the
    /// popup's highlighted file or folder via the native-equivalent Shell
    /// delete — recycle normally, permanent with Shift
    /// (<see cref="KeyDecision.Permanent"/>). Never edits query text. An
    /// Open/Save picker session routes to
    /// <see cref="DeleteChar"/> instead (files are never deleted from a
    /// picker). The hook swallows it for timing control (the trailing
    /// selection mirror lags ~80ms, so true passthrough could delete the
    /// wrong file); the orchestrator deletes the popup's own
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
public sealed record KeyDecision(KeyIntent Intent, char Character = '\0', int MoveDelta = 0, bool Permanent = false, bool Extend = false);

/// <summary>
/// Closed reason vocabulary for <see cref="KeyDispatchPolicy.IgnoreReason"/>
/// (logged by <c>AppLogger.KeyIgnored</c>): WHY an ignored keystroke never
/// became session work. Key families only — never characters or codes.
/// </summary>
public static class KeyIgnoreReasons
{
    /// <summary>Any Ctrl/Alt/Win held (press-time or live sample): native passthrough.</summary>
    public const string Modified = "modified";
    /// <summary>Unmodified arrows/Home/End: navigation, no text.</summary>
    public const string Nav = "nav";
    /// <summary>Unmodified Enter/Backspace/Delete while idle: nothing to commit or edit.</summary>
    public const string Edit = "edit";
    /// <summary>Anything else non-printable (Tab, F-keys, PgUp/PgDn, …).</summary>
    public const string Other = "other";
    /// <summary>
    /// Fail-fast tripwire: printable + unmodified must StartSession/AppendQuery
    /// via <see cref="KeyDispatchPolicy.Decide"/>, never Ignore. If this ever
    /// logs, routing has a hole.
    /// </summary>
    public const string PrintableIgnored = "printable-ignored";
}

/// <summary>
/// Pure keyboard-routing table for a search session (BRD FR-011/FR-012/FR-014,
/// US-03; TDD §6 state machine + §7.3 modified keys). Extracted verbatim from
/// <c>AppController.HandleKey</c> so the branchy part exists exactly once and
/// is unit-testable without Explorer/COM/keyboard state: the caller supplies
/// the already-classified context outcome (FileList gate + rebind applied),
/// the already-translated key, and the session kind (where the search runs).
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
        (char? Character, bool IsPrintable, bool IsModified) translated,
        SearchSessionKind kind = SearchSessionKind.Explorer)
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

        if (TryCaretMove(key, modified, out var caretMove))
            return caretMove;

        // Active session: exact Ctrl+A (Ctrl only — Alt/Win variants keep
        // native behavior) selects the query text. Checked from the
        // press-time modifier snapshot: Translate reports Ctrl-held keys as
        // merely "modified" without saying which modifier. Idle Ctrl+A falls
        // through to Ignore below (native Explorer select-all preserved).
        if (key.VirtualKey == KeyOwnershipPolicy.VkA && key.Ctrl && !key.Alt && !key.Win)
            return new KeyDecision(KeyIntent.SelectQuery);

        // Delete is a CONTEXT action (owner decision 2026-09-28). Explorer:
        // the highlighted FILE or folder is deleted (recycle; Shift+Delete =
        // permanent via the press-time flag) and the query text is never
        // touched — FR-011b; the hook swallows it for timing control.
        // Open/Save (FilePicker): there is no file to delete from a picker,
        // so Delete edits the query text like a text box. Ctrl+Delete is NOT
        // owned (native no-op — never edits text, FR-011a); Alt/Win chords
        // and an ambiguous modified state keep native behavior (Ignore).
        if (key.IsDelete)
            return key.Alt || key.Win || key.Ctrl || (modified && !key.Ctrl)
                ? new KeyDecision(KeyIntent.Ignore)
                : kind == SearchSessionKind.FilePicker
                    ? new KeyDecision(KeyIntent.DeleteChar)
                    : new KeyDecision(KeyIntent.DeleteSelected, Permanent: key.Shift);

        // Active session: unmodified printable extends the query.
        if (translated.IsPrintable && !modified && translated.Character.HasValue)
            return new KeyDecision(KeyIntent.AppendQuery, translated.Character.Value);

        // All other function/navigation keys (Tab/PgUp/PgDn/F-keys…):
        // TDD §7.3 "ignored in V1" — fail-safe default.
        return new KeyDecision(KeyIntent.Ignore);
    }

    /// <summary>
    /// WHY a keystroke routed to <see cref="KeyIntent.Ignore"/> never became
    /// session work — the attribution behind <c>AppLogger.KeyIgnored</c>.
    /// Pure over the same inputs as <see cref="Decide"/>: the modified check
    /// mirrors Decide's press-time-OR-live rule, the families mirror its
    /// branch order. Returns a <see cref="KeyIgnoreReasons"/> token only —
    /// never the character or key code.
    /// </summary>
    public static string IgnoreReason(
        KeyboardEvent key,
        (char? Character, bool IsPrintable, bool IsModified) translated)
    {
        if (translated.IsModified || key.Ctrl || key.Alt || key.Win)
            return KeyIgnoreReasons.Modified;
        if (key.IsUp || key.IsDown || key.IsLeft || key.IsRight || key.IsHome || key.IsEnd)
            return KeyIgnoreReasons.Nav;
        if (key.IsEnter || key.IsBackspace || key.IsDelete)
            return KeyIgnoreReasons.Edit;
        if (translated.IsPrintable && translated.Character.HasValue)
            return KeyIgnoreReasons.PrintableIgnored;
        return KeyIgnoreReasons.Other;
    }

    private static bool TryCaretMove(KeyboardEvent key, bool modified, out KeyDecision decision)
    {
        decision = new KeyDecision(KeyIntent.Ignore);
        if (!(key.IsLeft || key.IsRight || key.IsHome || key.IsEnd))
            return false;
        if (key.Alt || key.Win || (modified && !key.Ctrl))
            return true;
        TextCaretMove move = key.IsHome ? TextCaretMove.Home
            : key.IsEnd ? TextCaretMove.End
            : key.IsLeft ? (key.Ctrl ? TextCaretMove.WordLeft : TextCaretMove.Left)
            : key.Ctrl ? TextCaretMove.WordRight : TextCaretMove.Right;
        decision = new KeyDecision(KeyIntent.MoveCaret, MoveDelta: (int)move, Extend: key.Shift);
        return true;
    }
}
