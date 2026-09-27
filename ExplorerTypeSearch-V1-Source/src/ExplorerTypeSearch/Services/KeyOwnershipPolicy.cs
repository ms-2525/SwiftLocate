namespace ExplorerTypeSearch.Services;

/// <summary>
/// One physical key press as seen by the hook: virtual-key code plus the
/// Ctrl/Alt/Win modifier state at press time. Shift is deliberately ABSENT:
/// per TDD §7.3 Shift only produces uppercase/symbol characters and never
/// disqualifies session ownership.
/// </summary>
public readonly record struct KeyPress(int VirtualKey, bool Ctrl, bool Alt, bool Win);

/// <summary>
/// What the hook does with a key while (or without) an active session.
/// </summary>
public enum KeyOwnership
{
    /// <summary>Dispatch to the session tracker AND pass to Explorer untouched.</summary>
    PassThrough,
    /// <summary>
    /// Dispatch to the session AND swallow (return 1): Explorer must not
    /// also act on this key. Reserved for keys whose native Explorer action
    /// would corrupt session state.
    /// </summary>
    SessionOwned,
}

/// <summary>
/// Explicit keyboard ownership contract for a search session (BRD FR-011/
/// FR-012/FR-014, US-03; TDD §6 state machine + §7.3 modified keys).
/// Pure function over (key, sessionActive) — fully unit-testable, no
/// UIA/COM/Everything. Fail-safe default is <see cref="KeyOwnership.PassThrough"/>:
/// a key is swallowed ONLY by an explicit rule below, never merely because
/// a session happens to exist.
/// </summary>
public static class KeyOwnershipPolicy
{
    public const int VkReturn = 0x0D;
    public const int VkBack = 0x08;
    public const int VkSpace = 0x20;
    public const int VkHome = 0x24;
    public const int VkEnd = 0x23;
    public const int VkLeft = 0x25;
    public const int VkUp = 0x26;
    public const int VkRight = 0x27;
    public const int VkDown = 0x28;
    public const int VkDelete = 0x2E;
    public const int VkA = 0x41;

    /// <summary>
    /// Virtual keys that can produce a typed character (letters, digits,
    /// numpad, space, OEM punctuation) plus the session navigation/edit keys
    /// whose native Explorer action would visibly fight the popup: Up/Down
    /// move native focus away from our selection; Left/Right move it too
    /// (and would desync the mirrored selection); Delete would destroy the
    /// focused item mid-session. The hook thread cannot call ToUnicode, so
    /// this vk-range table is the hook-side proxy for "typing/editing"; the
    /// dispatcher-side Translate makes the final printable call and ignores
    /// anything that turns out non-printable. Deliberately EXCLUDED: Tab
    /// (traps focus if swallowed), PgUp/PgDn/Insert (residual — focus moves
    /// stay inside the list, folder and focus never leave), function keys,
    /// and all modified keys except the exact Ctrl text-editing chords owned
    /// by rule 2 in Decide (Ctrl+A/Ctrl+Backspace), not by this
    /// range table). Home/End are owned by an explicit switch case in Decide
    /// (rule 5b), not by this table — they are jump keys, not typing keys.
    /// </summary>
    public static bool IsSessionTypingKey(int vk)
    {
        if (vk is VkUp or VkDown or VkDelete or VkLeft or VkRight)
            return true;
        if (vk == VkSpace)
            return true;
        if (vk is >= 0x30 and <= 0x39) // 0-9
            return true;
        if (vk is >= 0x41 and <= 0x5A) // A-Z
            return true;
        if (vk is >= 0x60 and <= 0x6F) // numpad digits + operators
            return true;
        if (vk is >= 0xBA and <= 0xC0) // OEM ; : = , - . / `
            return true;
        if (vk is >= 0xDB and <= 0xDF) // OEM [ \ ] ' (+8)
            return true;
        if (vk == 0xE2) // OEM 102 (<> on EU layouts)
            return true;
        return false;
    }

    /// <summary>
    /// Ownership rules (order load-bearing):
    /// 1. No session → pass everything (an idle hook must never swallow).
    ///    NOTE: the FIRST keystroke of a session always passes through —
    ///    the hook cannot know the context is a FileList before the
    ///    dispatcher classifies it, and swallowing blindly would eat
    ///    keystrokes typed into the address bar/search box/rename dialogs.
    ///    One initial native jump is the accepted price; the popup's own
    ///    selection stays authoritative (Enter always opens OUR row) and
    ///    every later keystroke is owned.
    /// 2. Exact Ctrl+A / Ctrl+Backspace (Ctrl only, no Alt/Win)
    ///    while active → SESSION-OWNED: the owned text-editing chords. Native
    ///    Ctrl+A would mass-select every file in Explorer while the popup
    ///    shows its own selection (the "two selectors" bug in a new form);
    ///    instead the session selects its query text (standard textbox
    ///    behavior — typing replaces it). Native Ctrl+Backspace has
    ///    no useful FileList meaning mid-session and must not reach Explorer
    ///    while the session edits its own query text instead. Ctrl+Delete is
    ///    deliberately NOT owned (native Explorer no-op — passes through and
    ///    the dispatcher Ignores it, so it never edits the query). All OTHER
    ///    Ctrl/Alt/Win chords pass (Alt+Enter Properties, Ctrl+C,
    ///    Win-keys, Alt+Up parent-nav, …). Shift stays transparent per §7.3
    ///    (Shift+Delete arrives as plain Delete and takes the file-delete
    ///    path with the press-time Shift flag).
    /// 3. Remaining Ctrl/Alt/Win held → pass everything.
    /// 4. Unmodified Enter/Backspace while active → SESSION-OWNED (native
    ///    Enter would double-activate; native Backspace navigates to the
    ///    parent folder, diverging Explorer from the session's folder
    ///    snapshot so the next query searches the WRONG folder).
    /// 5. Unmodified typing/editing keys (printable proxy + Up/Down/Left/
    ///    Right) while active → SESSION-OWNED. Native type-ahead moves
    ///    Explorer's selection on EVERY keystroke, visibly fighting the
    ///    popup's selection (the reported "two selectors" bug); native
    ///    arrows likewise (Left/Right would desync the mirrored selection).
    ///    The old "harmless" rationale was wrong and is revoked.
    /// 5b. Unmodified Home/End while active → SESSION-OWNED: they jump to
    ///    the FIRST/LAST result of OUR list (owner requirement 2026-09-10).
    ///    Native Home/End would slam Explorer's focus to the first/last
    ///    FILE, tearing the mirrored selection away from the popup.
    ///    Modified Home/End (Ctrl+Home select-all-to-top, …) keep native
    ///    behavior via rule 3.
    /// 6. Unmodified Delete (and Shift+Delete, which arrives as Delete —
    ///    Shift is transparent) while active → SESSION-OWNED for timing
    ///    control: the dispatcher deletes the popup's OWN highlighted result
    ///    via the native-equivalent Shell delete (recycle, Shift = permanent)
    ///    instead of passing the key to Explorer. True passthrough would race
    ///    the ~80ms trailing selection mirror and could delete the wrong
    ///    file; swallowing-then-deleting guarantees the right file.
    /// 7. Everything else (Esc, Tab, PgUp/PgDn, F-keys…) → PASS. Esc is
    ///    convergent in Explorer (both sides cancel — swallowing buys
    ///    nothing). An Open or Save search is the exception, and it is NOT
    ///    decided here: <see cref="FilePickerKeyGate"/> swallows that Esc
    ///    because the dialog would otherwise close.
    /// </summary>
    public static KeyOwnership Decide(KeyPress key, bool sessionActive)
    {
        if (!sessionActive)
            return KeyOwnership.PassThrough;
        // The owned text-editing chords (rule 2): exact Ctrl+A (query select)
        // and exact Ctrl+Backspace (word-wise backward deletion). Ctrl+Delete
        // is NOT owned (native no-op). Every other Ctrl/Alt/Win combination
        // falls through to rule 3 (pass).
        if (key is { Ctrl: true, Alt: false, Win: false, VirtualKey: VkA or VkBack or VkDelete or VkLeft or VkRight or VkHome or VkEnd })
            return KeyOwnership.SessionOwned;
        if (key.Ctrl || key.Alt || key.Win)
            return KeyOwnership.PassThrough;
        return key.VirtualKey switch
        {
            VkReturn => KeyOwnership.SessionOwned,
            VkBack => KeyOwnership.SessionOwned,
            VkHome => KeyOwnership.SessionOwned,
            VkEnd => KeyOwnership.SessionOwned,
            _ => IsSessionTypingKey(key.VirtualKey)
                ? KeyOwnership.SessionOwned
                : KeyOwnership.PassThrough,
        };
    }
}
