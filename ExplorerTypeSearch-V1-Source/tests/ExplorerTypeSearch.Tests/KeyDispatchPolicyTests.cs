using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the pure <see cref="KeyDispatchPolicy"/> routing table: every keystroke
/// class the dispatcher can see maps to exactly one intent, and modified keys
/// are never consumed. Mirrors <c>AppController.HandleKey</c> branch-for-branch;
/// any routing change here must change the policy first, never the adapter.
/// </summary>
public sealed class KeyDispatchPolicyTests
{
    private static KeyboardEvent Key(int vk) => KeyboardEvent.FromVirtualKey(vk);

    private static KeyboardEvent PlainPrintable() => new(0x41, false, false, false, false, false);

    private static (char? Character, bool IsPrintable, bool IsModified) Print(char c) => (c, true, false);

    private static (char? Character, bool IsPrintable, bool IsModified) NonPrint() => (null, false, false);

    private static (char? Character, bool IsPrintable, bool IsModified) Modified() => (null, false, true);

    [Fact]
    public void Idle_Printable_StartsSessionCarryingCharacter()
    {
        var d = KeyDispatchPolicy.Decide(false, PlainPrintable(), Print('k'));

        Assert.Equal(KeyIntent.StartSession, d.Intent);
        Assert.Equal('k', d.Character);
    }

    [Theory]
    [InlineData('*')]
    [InlineData('?')]
    public void Active_StarAndQuestion_AppendToQuery(char wildcard)
    {
        // Shift is transparent for printables (TDD §7.3): Shift+8 / Shift+/
        // must extend the query so Everything can see * and ?.
        var d = KeyDispatchPolicy.Decide(true, PlainPrintable(), Print(wildcard));

        Assert.Equal(KeyIntent.AppendQuery, d.Intent);
        Assert.Equal(wildcard, d.Character);
    }

    [Fact]
    public void Idle_PrintableModified_Ignores()
    {
        var d = KeyDispatchPolicy.Decide(false, PlainPrintable(), (null, false, true));

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(false, 0x43, true, false, false)]  // idle Ctrl+C released early
    [InlineData(true, 0x43, true, false, false)]   // active Ctrl+C released early
    [InlineData(false, 0x58, true, false, false)]  // idle Ctrl+X released early
    [InlineData(true, 0x56, true, false, false)]   // active Ctrl+V released early
    [InlineData(false, 0x43, false, true, false)]  // Alt+C released early
    [InlineData(true, 0x43, false, false, true)]   // Win+C released early
    public void ChordReleasedBeforeDispatch_StillReadsAsModified(
        bool active, int vk, bool ctrl, bool alt, bool win)
    {
        // Race: the hook snapshots Ctrl/Alt/Win at press time, but Translate
        // samples them LIVE on the dispatcher. A chord (Ctrl+C/X/V, …) whose
        // modifier is lifted before the queued event runs arrives as a plain
        // printable — it must still be ignored, never start/extend a session
        // (reported live: copy/cut/paste opened the search on C/X/V).
        var e = KeyboardEvent.FromVirtualKey(vk, ctrl: ctrl, alt: alt, win: win);
        var d = KeyDispatchPolicy.Decide(active, e, ((char)vk, true, false));

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(true, 0x0D)] // active Ctrl+Enter released early must not activate
    [InlineData(false, 0x1B)] // idle Ctrl+Esc released early must not cancel
    public void SpecialKeyReleasedBeforeDispatch_StillReadsAsModified(bool active, int vk)
    {
        // Same race for non-printables: press-time Ctrl held, live sample
        // already released (Translate reports plain non-printable).
        var e = KeyboardEvent.FromVirtualKey(vk, ctrl: true);
        var d = KeyDispatchPolicy.Decide(active, e, (null, false, false));

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Fact]
    public void Active_CtrlBackspaceReleasedBeforeDispatch_StillDeletesWord()
    {
        // Press-time truth cuts both ways: an owned chord (exact
        // Ctrl+Backspace) released before dispatch must keep its owned
        // meaning, not degrade to plain Backspace.
        var e = KeyboardEvent.FromVirtualKey(0x08, ctrl: true);
        var d = KeyDispatchPolicy.Decide(true, e, (null, false, false));

        Assert.Equal(KeyIntent.DeleteWord, d.Intent);
        Assert.Equal(-1, d.MoveDelta);
    }

    [Fact]
    public void Idle_NonPrintable_Ignores()
    {
        var d = KeyDispatchPolicy.Decide(false, Key(0x70), NonPrint());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Fact]
    public void Idle_EscapeUnmodified_RoutesEscape_ConvergentCancel()
    {
        var d = KeyDispatchPolicy.Decide(false, Key(0x1B), NonPrint());

        Assert.Equal(KeyIntent.Escape, d.Intent);
    }

    [Fact]
    public void Active_EscapeUnmodified_RoutesEscape()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x1B), NonPrint());

        Assert.Equal(KeyIntent.Escape, d.Intent);
    }

    [Theory]
    [InlineData(0x1B)]
    [InlineData(0x08)]
    [InlineData(0x0D)]
    [InlineData(0x26)]
    [InlineData(0x28)]
    public void Idle_SpecialKeyModified_AlwaysIgnores(int vk)
    {
        var d = KeyDispatchPolicy.Decide(false, Key(vk), Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x08)]
    [InlineData(0x0D)]
    [InlineData(0x26)]
    [InlineData(0x28)]
    public void Idle_SpecialKeyUnmodified_DoesNothing(int vk)
    {
        var d = KeyDispatchPolicy.Decide(false, Key(vk), NonPrint());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Fact]
    public void Active_Printable_AppendsCarryingCharacter()
    {
        var d = KeyDispatchPolicy.Decide(true, PlainPrintable(), Print('z'));

        Assert.Equal(KeyIntent.AppendQuery, d.Intent);
        Assert.Equal('z', d.Character);
    }

    [Fact]
    public void Active_Backspace_RoutesBackspace()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x08), NonPrint());

        Assert.Equal(KeyIntent.Backspace, d.Intent);
    }

    [Fact]
    public void Active_Enter_RoutesActivate()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x0D), NonPrint());

        Assert.Equal(KeyIntent.ActivateSelected, d.Intent);
    }

    [Fact]
    public void Active_Up_MovesUpOne()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x26), NonPrint());

        Assert.Equal(KeyIntent.MoveSelection, d.Intent);
        Assert.Equal(-1, d.MoveDelta);
    }

    [Fact]
    public void Active_Down_MovesDownOne()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x28), NonPrint());

        Assert.Equal(KeyIntent.MoveSelection, d.Intent);
        Assert.Equal(1, d.MoveDelta);
    }

    [Fact]
    public void Active_Home_RoutesSelectFirst()
    {
        // Unmodified Home jumps to the first of OUR results
        // (hook-swallowed, so Explorer's focus cannot slam to the first
        // file). The popup no-ops on an empty list; the decision stays
        // stateless.
        var d = KeyDispatchPolicy.Decide(true, Key(0x24), NonPrint());

        Assert.Equal(KeyIntent.MoveCaret, d.Intent);
        Assert.Equal((int)TextCaretMove.Home, d.MoveDelta);
    }

    [Fact]
    public void Active_End_MovesCaretToTheEnd()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x23), NonPrint());

        Assert.Equal(KeyIntent.MoveCaret, d.Intent);
        Assert.Equal((int)TextCaretMove.End, d.MoveDelta);
    }

    [Theory]
    [InlineData(false, 0x24, false, false, false)] // idle Home: native
    [InlineData(false, 0x23, false, false, false)] // idle End: native
    public void HomeEnd_ModifiedOrIdle_Ignores(bool active, int vk, bool ctrl, bool alt, bool win)
    {
        var e = KeyboardEvent.FromVirtualKey(vk, ctrl: ctrl, alt: alt, win: win);
        // The translated input must agree with the key's modifier snapshot:
        // production Translate() reports IsModified whenever Ctrl/Alt/Win is
        // held, so a ctrl-held Home arrives as Modified, never NonPrint.
        var translated = (ctrl || alt || win) ? Modified() : NonPrint();
        var d = KeyDispatchPolicy.Decide(active, e, translated);

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x1B)]
    [InlineData(0x08)]
    [InlineData(0x0D)]
    [InlineData(0x26)]
    [InlineData(0x28)]
    public void Active_SpecialKeyModified_AlwaysIgnores(int vk)
    {
        var d = KeyDispatchPolicy.Decide(true, Key(vk), Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Fact]
    public void Active_FunctionKey_IgnoredPerTddV1()
    {
        var d = KeyDispatchPolicy.Decide(true, Key(0x7A), NonPrint());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Fact]
    public void Active_ExplorerDelete_RoutesDeleteSelected_Recycle()
    {
        // FR-011b: in an Explorer session Delete never edits text — it
        // deletes the popup's highlighted file or folder (recycle).
        var d = KeyDispatchPolicy.Decide(true, Key(0x2E), NonPrint());

        Assert.Equal(KeyIntent.DeleteSelected, d.Intent);
        Assert.False(d.Permanent);
    }

    [Fact]
    public void Active_ExplorerShiftDelete_RoutesDeleteSelected_Permanent()
    {
        // Shift arrives on the press-time flag (TDD §7.3: transparent
        // elsewhere) and marks the permanent variant.
        var e = KeyboardEvent.FromVirtualKey(0x2E, shift: true);
        var d = KeyDispatchPolicy.Decide(true, e, NonPrint());

        Assert.Equal(KeyIntent.DeleteSelected, d.Intent);
        Assert.True(d.Permanent);
    }

    [Fact]
    public void Active_FilePickerDelete_EditsTheQueryText()
    {
        // Owner decision 2026-09-28: a picker session must never delete a
        // file, so Delete edits the query text like a text box.
        var d = KeyDispatchPolicy.Decide(
            true, Key(0x2E), NonPrint(), SearchSessionKind.FilePicker);

        Assert.Equal(KeyIntent.DeleteChar, d.Intent);
        Assert.False(d.Permanent);
    }

    [Fact]
    public void Active_FilePickerShiftDelete_AlsoEditsTheQueryText()
    {
        var e = KeyboardEvent.FromVirtualKey(0x2E, shift: true);
        var d = KeyDispatchPolicy.Decide(
            true, e, NonPrint(), SearchSessionKind.FilePicker);

        Assert.Equal(KeyIntent.DeleteChar, d.Intent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PrintableWithoutCharacter_FailSafeIgnore(bool active)
    {
        var d = KeyDispatchPolicy.Decide(active, PlainPrintable(), (null, true, false));

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    private static KeyboardEvent CtrlA() => KeyboardEvent.FromVirtualKey(0x41, ctrl: true);

    [Fact]
    public void Active_CtrlA_RoutesSelectQuery()
    {
        // Exact Ctrl+A while active selects the query (hook-swallowed, so
        // Explorer cannot mass-select). Translate reports it merely as
        // "modified" — the decision reads the press-time snapshot.
        var d = KeyDispatchPolicy.Decide(true, CtrlA(), Modified());

        Assert.Equal(KeyIntent.SelectQuery, d.Intent);
    }

    [Fact]
    public void Idle_CtrlA_Ignores_NativeSelectAllPreserved()
    {
        var d = KeyDispatchPolicy.Decide(false, CtrlA(), Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(true, false)]   // Ctrl+Alt+A: Properties-style chords pass
    [InlineData(false, true)]   // Ctrl+Win+A: system chords pass
    [InlineData(true, true)]    // Ctrl+Alt+Win+A passes
    public void Active_CtrlAWithAltOrWin_Ignores(bool alt, bool win)
    {
        var e = KeyboardEvent.FromVirtualKey(0x41, ctrl: true, alt: alt, win: win);
        var d = KeyDispatchPolicy.Decide(true, e, Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Fact]
    public void Active_PlainA_StillAppends_NotSelectQuery()
    {
        // Unmodified A must keep appending (the rule is the exact chord).
        var d = KeyDispatchPolicy.Decide(true, Key(0x41), Print('a'));

        Assert.Equal(KeyIntent.AppendQuery, d.Intent);
    }

    [Fact]
    public void Active_ExactCtrlBackspace_RoutesDeleteWordBackward()
    {
        // Exact Ctrl+Backspace while active deletes the word left of the
        // query end (standard textbox behavior). Translate reports it merely
        // as "modified" — the decision reads the press-time snapshot.
        var e = KeyboardEvent.FromVirtualKey(0x08, ctrl: true);
        var d = KeyDispatchPolicy.Decide(true, e, Modified());

        Assert.Equal(KeyIntent.DeleteWord, d.Intent);
        Assert.Equal(-1, d.MoveDelta);
    }

    [Fact]
    public void Active_ExactCtrlDelete_Ignores_NativeNoOp()
    {
        // Ctrl+Delete was removed from the query box (owner requirement
        // 2026-09-13): native Explorer treats it as a no-op, so the
        // dispatcher Ignores it — it must never delete a query word, in any
        // session kind.
        var e = KeyboardEvent.FromVirtualKey(0x2E, ctrl: true);
        var d = KeyDispatchPolicy.Decide(true, e, Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x25)] // Left
    [InlineData(0x27)] // Right
    public void Active_EditingKey_ClearsQuerySelection(int vk)
    {
        // Owned editing keys never dismiss and never edit text: they
        // collapse an active query selection, else silent no-op. (The
        // orchestrator no-ops when nothing is selected; the decision stays
        // stateless. Delete is NOT here — it deletes the FILE.)
        var d = KeyDispatchPolicy.Decide(true, Key(vk), NonPrint());

        Assert.Equal(KeyIntent.MoveCaret, d.Intent);
    }

    [Theory]
    [InlineData(0x25, (int)TextCaretMove.WordLeft)]
    [InlineData(0x27, (int)TextCaretMove.WordRight)]
    public void Active_CtrlArrow_MovesByWord(int vk, int move)
    {
        var e = KeyboardEvent.FromVirtualKey(vk, ctrl: true);
        var d = KeyDispatchPolicy.Decide(true, e, Modified());

        Assert.Equal(KeyIntent.MoveCaret, d.Intent);
        Assert.Equal(move, d.MoveDelta);
    }

    [Fact]
    public void Active_AltLeft_StillIgnored()
    {
        var e = KeyboardEvent.FromVirtualKey(0x25, alt: true);
        var d = KeyDispatchPolicy.Decide(true, e, Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x70)]
    public void Active_EditingKeyModified_Ignores(int vk)
    {
        var d = KeyDispatchPolicy.Decide(true, Key(vk), Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x25)] // Left
    [InlineData(0x27)] // Right
    public void Active_ShiftEditingKey_BehavesAsPlainKey(int vk)
    {
        // Shift is transparent (TDD §7.3): press-time Shift must still take
        // the unmodified Left/Right path, never Ignore-as-modified.
        var e = KeyboardEvent.FromVirtualKey(vk, shift: true);
        var d = KeyDispatchPolicy.Decide(true, e, NonPrint());

        Assert.Equal(KeyIntent.MoveCaret, d.Intent);
        Assert.True(d.Extend);
    }

    [Theory]
    [InlineData(0x0D, KeyIntent.ActivateSelected)]
    [InlineData(0x1B, KeyIntent.Escape)]
    [InlineData(0x08, KeyIntent.Backspace)]
    [InlineData(0x24, KeyIntent.MoveCaret)]
    public void Active_ShiftSpecialKey_StillUnmodifiedIntent(int vk, KeyIntent intent)
    {
        var e = KeyboardEvent.FromVirtualKey(vk, shift: true);
        var d = KeyDispatchPolicy.Decide(true, e, NonPrint());

        Assert.Equal(intent, d.Intent);
    }

    [Fact]
    public void Active_CtrlAltBackspace_Ignores_NotDeleteWord()
    {
        var e = KeyboardEvent.FromVirtualKey(0x08, ctrl: true, alt: true);
        var d = KeyDispatchPolicy.Decide(true, e, Modified());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x25)]
    [InlineData(0x27)]
    [InlineData(0x2E)]
    [InlineData(0x08)]
    public void Idle_EditingKey_Ignores_NativeBehaviorPreserved(int vk)
    {
        // No session: arrows/Backspace/Delete belong to Explorer entirely.
        var d = KeyDispatchPolicy.Decide(false, Key(vk), NonPrint());

        Assert.Equal(KeyIntent.Ignore, d.Intent);
    }

    [Theory]
    [InlineData(0x43, true, false, false)]   // Ctrl+C released early still reads modified
    [InlineData(0x26, false, true, false)]   // Alt+Up: modifier wins over nav family
    [InlineData(0x1B, true, false, false)]   // Ctrl+Esc: modified cancel keeps native behavior
    public void IgnoreReason_ModifiedKeys_ReportModified(int vk, bool ctrl, bool alt, bool win)
    {
        var e = KeyboardEvent.FromVirtualKey(vk, ctrl: ctrl, alt: alt, win: win);

        Assert.Equal(KeyIgnoreReasons.Modified, KeyDispatchPolicy.IgnoreReason(e, NonPrint()));
    }

    [Theory]
    [InlineData(0x25)] // Left
    [InlineData(0x26)] // Up
    [InlineData(0x27)] // Right
    [InlineData(0x28)] // Down
    [InlineData(0x24)] // Home
    [InlineData(0x23)] // End
    public void IgnoreReason_NavigationKeys_ReportNav(int vk)
    {
        Assert.Equal(KeyIgnoreReasons.Nav, KeyDispatchPolicy.IgnoreReason(Key(vk), NonPrint()));
    }

    [Theory]
    [InlineData(0x0D)] // idle Enter: nothing to open
    [InlineData(0x08)] // idle Backspace: nothing to shorten
    [InlineData(0x2E)] // idle Delete: nothing to delete
    public void IgnoreReason_IdleCommitOrEditKeys_ReportEdit(int vk)
    {
        Assert.Equal(KeyIgnoreReasons.Edit, KeyDispatchPolicy.IgnoreReason(Key(vk), NonPrint()));
    }

    [Theory]
    [InlineData(0x09)] // Tab
    [InlineData(0x70)] // F1
    [InlineData(0x21)] // PgUp
    public void IgnoreReason_OtherNonPrintables_ReportOther(int vk)
    {
        Assert.Equal(KeyIgnoreReasons.Other, KeyDispatchPolicy.IgnoreReason(Key(vk), NonPrint()));
    }

    [Fact]
    public void IgnoreReason_PrintableUnmodified_ReportsTripwire()
    {
        // Unreachable through Decide (printable + unmodified starts/appends);
        // if it ever logs, routing has a hole — Fail Fast, not silence.
        Assert.Equal(
            KeyIgnoreReasons.PrintableIgnored,
            KeyDispatchPolicy.IgnoreReason(PlainPrintable(), Print('h')));
    }
}
