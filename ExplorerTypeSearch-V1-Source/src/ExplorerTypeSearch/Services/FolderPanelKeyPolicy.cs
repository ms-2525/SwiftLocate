namespace ExplorerTypeSearch.Services;

/// <summary>
/// What the folder panel does with a key while it owns the keyboard.
/// </summary>
public enum FolderPanelKeyAction
{
    /// <summary>Not the panel's: route exactly as today.</summary>
    PassThrough,
    /// <summary>Append the typed character to the panel query.</summary>
    AppendChar,
    /// <summary>
    /// Delete the last character before the caret. Swallowed even when the
    /// line is empty, so the file-name box never sees Backspace.
    /// </summary>
    BackspaceQuery,
    /// <summary>Delete the character after the caret, or the selection.</summary>
    DeleteChar,
    /// <summary>Move the caret one character left. Shift extends the selection.</summary>
    MoveLeft,
    /// <summary>Move the caret one character right. Shift extends the selection.</summary>
    MoveRight,
    /// <summary>Move the caret to the start of the line.</summary>
    MoveHome,
    /// <summary>Move the caret to the end of the line.</summary>
    MoveEnd,
    /// <summary>Move the caret to the previous word.</summary>
    MoveWordLeft,
    /// <summary>Move the caret to the next word.</summary>
    MoveWordRight,
    /// <summary>Select the whole line.</summary>
    SelectAll,
    /// <summary>Delete the word before the caret.</summary>
    DeleteWordBackward,
    /// <summary>Delete the word after the caret.</summary>
    DeleteWordForward,
    /// <summary>Move the panel highlight up (no rows yet: safe no-op).</summary>
    MoveUp,
    /// <summary>Move the panel highlight down (no rows yet: safe no-op).</summary>
    MoveDown,
    /// <summary>Act on the highlight (no rows yet: safe no-op).</summary>
    Confirm,
    /// <summary>Clear the typed text (Esc with text); keeps the keyboard.</summary>
    ClearText,
    /// <summary>
    /// Cancel the add-favourite prompt (Esc while it is open). Keeps the
    /// keyboard; the query text is untouched.
    /// </summary>
    CancelEditor,
    /// <summary>
    /// Delete the last character of the add-favourite prompt (unmodified
    /// Backspace while it is open). The dialog must never see Backspace
    /// here — it would navigate to the parent folder mid-typing.
    /// </summary>
    EditorBackspace,
    /// <summary>
    /// Clear the add-favourite prompt (unmodified or Shift Delete while it
    /// is open; the drawn caret stays at the end, so Delete clears all).
    /// The dialog must never see
    /// Delete here — Shift+Delete would permanently delete the focused file.
    /// </summary>
    EditorClearAll,
    /// <summary>
    /// Paste the clipboard text into the add-favourite prompt (exact Ctrl+V
    /// while it is open). Never outside the prompt.
    /// </summary>
    PasteFromClipboard,
    /// <summary>
    /// Hand the keyboard back (Esc on empty text). The key itself still
    /// routes as today — notably a native Esc still reaches the dialog.
    /// </summary>
    Release,
}

/// <summary>
/// Pure routing table for the folder panel's keyboard ownership (spec:
/// only a mouse click into the panel's search bar gives the panel the
/// keyboard; Up/Down move, Enter acts, Esc clears text first then hands
/// back; everything else routes exactly as today). Mirrors the
/// <see cref="KeyOwnershipPolicy"/> split: the hook side decides on the
/// vk-range proxy (<see cref="KeyOwnershipPolicy.IsSessionTypingKey"/> — the
/// one typing-key owner, never re-declared here) and the dispatcher side
/// makes the final printable call from <c>Translate()</c>. The dispatcher
/// composes <see cref="DecideWithoutText"/> then <see cref="DecideChar"/>
/// directly (it samples <c>Translate()</c> only when it must) — no combined
/// helper exists in production to drift from. Fail-safe default is
/// <see cref="FolderPanelKeyAction.PassThrough"/>: a key is consumed ONLY
/// by an explicit rule below. Never throws.
/// </summary>
public static class FolderPanelKeyPolicy
{
    /// <summary>Esc has no session-policy constant (sessions never own it); defined here.</summary>
    public const int VkEscape = 0x1B;

    /// <summary>Paste chord (exact Ctrl+V, the only modified key the panel owns).</summary>
    public const int VkV = 0x56;

    /// <summary>
    /// Dispatcher-side vk decision (no <c>Translate()</c>): Esc/Up/Down/Enter
    /// and every key that can never be a character. Returns null when the key
    /// could be a typed character — the caller must sample
    /// <c>Translate()</c> once and finish with <see cref="DecideChar"/>.
    /// Keeps <c>ToUnicode</c> (dead-key disturbing) off keys the panel will
    /// ignore, same rule as the session fast path. Never throws.
    /// </summary>
    public static FolderPanelKeyAction? DecideWithoutText(
        bool ownsKeyboard, bool hasText, KeyboardEvent e, bool editorOpen = false)
    {
        try
        {
            if (!ownsKeyboard)
                return FolderPanelKeyAction.PassThrough;
            // The open add-favourite prompt owns Esc (cancel), exact Ctrl+V
            // (paste), and unmodified/Shift Backspace + Delete (edit its own
            // text) ahead of everything below.
            if (editorOpen && e.IsEscape && !e.Ctrl && !e.Alt && !e.Win)
                return FolderPanelKeyAction.CancelEditor;
            if (editorOpen && e is { Ctrl: true, Alt: false, Win: false } && e.VirtualKey == VkV)
                return FolderPanelKeyAction.PasteFromClipboard;
            if (TryTextKey(e.VirtualKey, e.Ctrl, e.Alt, e.Win, editorOpen, out var textKey))
                return textKey;
            // Modified keys keep native behavior (Ctrl+C, Alt+Enter, Win…).
            // Press-time modifiers, same as the session policy.
            if (e.Ctrl || e.Alt || e.Win)
                return FolderPanelKeyAction.PassThrough;
            if (e.IsEscape)
                return hasText ? FolderPanelKeyAction.ClearText : FolderPanelKeyAction.Release;
            if (e.IsUp)
                return FolderPanelKeyAction.MoveUp;
            if (e.IsDown)
                return FolderPanelKeyAction.MoveDown;
            if (e.IsEnter)
                return FolderPanelKeyAction.Confirm;
            if (KeyOwnershipPolicy.IsSessionTypingKey(e.VirtualKey))
                return null;
            return FolderPanelKeyAction.PassThrough;
        }
        catch
        {
            return FolderPanelKeyAction.PassThrough;
        }
    }

    /// <summary>
    /// Finishes a null <see cref="DecideWithoutText"/> with one
    /// <c>Translate()</c> sample: printable unmodified characters append,
    /// anything else passes. Never throws.
    /// </summary>
    public static FolderPanelKeyAction DecideChar(
        (char? Character, bool IsPrintable, bool IsModified) translated)
    {
        try
        {
            if (translated.IsPrintable && translated.Character.HasValue && !translated.IsModified)
                return FolderPanelKeyAction.AppendChar;
            return FolderPanelKeyAction.PassThrough;
        }
        catch
        {
            return FolderPanelKeyAction.PassThrough;
        }
    }

    /// <summary>
    /// Hook-side decision (vk proxy): true means swallow. Esc on empty text
    /// deliberately passes — the dialog keeps its native Esc (close/end) and
    /// the dispatcher still hands the keyboard back via
    /// <see cref="FolderPanelKeyAction.Release"/>. An open editor swallows
    /// Esc (cancel), exact Ctrl+V (paste), and unmodified/Shift
    /// Backspace/Delete (edit its own text) ahead of the pass rules.
    /// </summary>
    public static FolderPanelKeyAction DecideOnHook(
        KeyPress key, bool ownsKeyboard, bool hasText, bool editorOpen = false)
    {
        try
        {
            if (!ownsKeyboard)
                return FolderPanelKeyAction.PassThrough;
            if (editorOpen && key.VirtualKey == VkEscape && !key.Ctrl && !key.Alt && !key.Win)
                return FolderPanelKeyAction.CancelEditor;
            if (editorOpen && key is { Ctrl: true, Alt: false, Win: false, VirtualKey: VkV })
                return FolderPanelKeyAction.PasteFromClipboard;
            if (TryTextKey(key.VirtualKey, key.Ctrl, key.Alt, key.Win, editorOpen, out var textKey))
                return textKey;
            if (key.Ctrl || key.Alt || key.Win)
                return FolderPanelKeyAction.PassThrough;
            return key.VirtualKey switch
            {
                KeyOwnershipPolicy.VkUp => FolderPanelKeyAction.MoveUp,
                KeyOwnershipPolicy.VkDown => FolderPanelKeyAction.MoveDown,
                KeyOwnershipPolicy.VkReturn => FolderPanelKeyAction.Confirm,
                VkEscape => hasText
                    ? FolderPanelKeyAction.ClearText
                    : FolderPanelKeyAction.PassThrough,
                _ => KeyOwnershipPolicy.IsSessionTypingKey(key.VirtualKey)
                    ? FolderPanelKeyAction.AppendChar
                    : FolderPanelKeyAction.PassThrough,
            };
        }
        catch
        {
            return FolderPanelKeyAction.PassThrough;
        }
    }

    /// <summary>
    /// Text-editing keys for whichever line is open. Alt and Win stay with
    /// the dialog. Shift does not change the action; the controller reads
    /// it when it moves the caret.
    /// </summary>
    private static bool TryTextKey(
        int vk, bool ctrl, bool alt, bool win, bool editorOpen, out FolderPanelKeyAction action)
    {
        action = FolderPanelKeyAction.PassThrough;
        if (alt || win)
            return false;
        if (ctrl)
        {
            action = vk switch
            {
                KeyOwnershipPolicy.VkA => FolderPanelKeyAction.SelectAll,
                KeyOwnershipPolicy.VkBack => FolderPanelKeyAction.DeleteWordBackward,
                KeyOwnershipPolicy.VkDelete => FolderPanelKeyAction.DeleteWordForward,
                KeyOwnershipPolicy.VkLeft => FolderPanelKeyAction.MoveWordLeft,
                KeyOwnershipPolicy.VkRight => FolderPanelKeyAction.MoveWordRight,
                KeyOwnershipPolicy.VkHome => FolderPanelKeyAction.MoveHome,
                KeyOwnershipPolicy.VkEnd => FolderPanelKeyAction.MoveEnd,
                _ => FolderPanelKeyAction.PassThrough,
            };
            return action != FolderPanelKeyAction.PassThrough;
        }
        action = vk switch
        {
            KeyOwnershipPolicy.VkBack => editorOpen
                ? FolderPanelKeyAction.EditorBackspace
                : FolderPanelKeyAction.BackspaceQuery,
            // The add-favourite line draws its caret at the end, so Delete has
            // nothing to the right; it clears the whole line instead (spec:
            // "Delete clears the add line"). The filter line keeps the
            // forward-delete behaviour.
            KeyOwnershipPolicy.VkDelete => editorOpen
                ? FolderPanelKeyAction.EditorClearAll
                : FolderPanelKeyAction.DeleteChar,
            KeyOwnershipPolicy.VkLeft => FolderPanelKeyAction.MoveLeft,
            KeyOwnershipPolicy.VkRight => FolderPanelKeyAction.MoveRight,
            KeyOwnershipPolicy.VkHome => FolderPanelKeyAction.MoveHome,
            KeyOwnershipPolicy.VkEnd => FolderPanelKeyAction.MoveEnd,
            _ => FolderPanelKeyAction.PassThrough,
        };
        return action != FolderPanelKeyAction.PassThrough;
    }
}
