using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the keyboard ownership contract (BRD FR-011/FR-012/FR-014, US-03;
/// TDD §6 state machine + §7.3). Fail-safe default is PassThrough: a key is
/// swallowed ONLY by an explicit rule. Since 2026-09-10 the session owns
/// typing keys while active (native type-ahead visibly fought the popup —
/// the "two selectors" bug — so the old pass-through rationale is revoked).
/// Any new swallowing rule must fail here first.
/// </summary>
public sealed class KeyOwnershipPolicyTests
{
    // Representative virtual keys (must stay in sync with KeyboardEvent flags).
    private const int VkBackspace = 0x08;
    private const int VkTab = 0x09;
    private const int VkReturn = 0x0D;
    private const int VkEscape = 0x1B;
    private const int VkSpace = 0x20;
    private const int VkLeft = 0x25;
    private const int VkUp = 0x26;
    private const int VkRight = 0x27;
    private const int VkDown = 0x28;
    private const int VkDelete = 0x2E;
    private const int Vk0 = 0x30;
    private const int VkA = 0x41;
    private const int VkZ = 0x5A;
    private const int VkNumpad0 = 0x60;
    private const int VkOem1 = 0xBA;
    private const int VkOem3 = 0xC0;
    private const int VkOem4 = 0xDB;
    private const int VkOem7 = 0xDE;
    private const int VkF2 = 0x71;
    private const int VkHome = 0x24;
    private const int VkEnd = 0x23;

    private static readonly int[] AllSampleKeys =
        [VkBackspace, VkTab, VkReturn, VkEscape, VkSpace, VkLeft, VkRight, VkUp, VkDown,
         VkDelete, Vk0, VkA, VkZ, VkNumpad0, VkOem1, VkOem4, VkF2, VkHome, VkEnd];

    [Fact]
    public void IdleHook_NeverOwnsAnyKey()
    {
        // Load-bearing safety property: without a session the hook is purely
        // observational. Exhaust modifiers × sample keys.
        foreach (int vk in AllSampleKeys)
        foreach (bool ctrl in new[] { false, true })
        foreach (bool alt in new[] { false, true })
        foreach (bool win in new[] { false, true })
            Assert.Equal(KeyOwnership.PassThrough,
                KeyOwnershipPolicy.Decide(new KeyPress(vk, ctrl, alt, win), sessionActive: false));
    }

    [Fact]
    public void ActiveSession_OwnsTypingKeys_ExplorerStopsJumping()
    {
        // The reported bug: every printable moved Explorer's native
        // selection, fighting the popup. These must be swallowed now.
        int[] typingKeys =
            [VkSpace, Vk0, VkA, VkZ, VkNumpad0, VkOem1, VkOem3, VkOem4, VkOem7, VkUp, VkDown, VkLeft, VkRight];
        foreach (int vk in typingKeys)
            Assert.Equal(KeyOwnership.SessionOwned,
                KeyOwnershipPolicy.Decide(new KeyPress(vk, false, false, false), true));
    }

    [Fact]
    public void ActiveSession_OwnsEnterBackspaceDelete()
    {
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkReturn, false, false, false), true));
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkBackspace, false, false, false), true));
        // Delete is swallowed for timing control AND dispatched: the
        // orchestrator deletes the popup's own highlighted result via the
        // native-equivalent Shell delete (true passthrough would race the
        // ~80ms mirror and could delete the wrong file).
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkDelete, false, false, false), true));
    }

    [Fact]
    public void ActiveSession_StillPassesNonTypingKeys()
    {
        // Esc (convergent), Tab (would trap focus), remaining residual nav
        // keys (PgUp/PgDn), F-keys pass. Home/End are OWNED (they jump to
        // OUR first/last result) — pinned in the facts below.
        int[] passingKeys = [VkTab, VkEscape, VkF2];
        foreach (int vk in passingKeys)
            Assert.Equal(KeyOwnership.PassThrough,
                KeyOwnershipPolicy.Decide(new KeyPress(vk, false, false, false), true));
    }

    [Fact]
    public void ActiveSession_OwnsHomeEnd_JumpStaysInPopup()
    {
        // Unmodified Home/End jump to OUR first/last result: native
        // Home/End would slam Explorer's focus to the first/last FILE,
        // tearing the mirrored selection away. Modified variants and idle
        // keep native behavior (rule 3 + rule 1).
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkHome, false, false, false), true));
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkEnd, false, false, false), true));
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkHome, Ctrl: true, Alt: false, Win: false), true));
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkEnd, Ctrl: true, Alt: false, Win: false), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkHome, false, false, false), sessionActive: false));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkEnd, false, false, false), sessionActive: false));
    }

    [Fact]
    public void ActiveSession_ModifiedKeysAlwaysPassThrough()
    {
        // Alt+Enter (Properties), Ctrl+Enter, Win+Enter, Alt+Up (parent nav),
        // Ctrl+Z… modified keys keep native behavior, exhaustively — with
        // TWO exceptions: the exact Ctrl text-editing chords (Ctrl+A query
        // select FR-021, Ctrl+Backspace word deletion FR-011),
        // pinned separately below. (Ctrl+Delete is NOT owned: native no-op.)
        bool[][] combos =
        [
            [true, false, false], [false, true, false], [false, false, true],
            [true, true, false], [true, false, true], [false, true, true],
            [true, true, true],
        ];
        foreach (int vk in AllSampleKeys)
        foreach (bool[] m in combos)
        {
            bool isOwnedChord = m[0] && !m[1] && !m[2]
                && vk is VkA or VkBackspace or VkDelete or VkLeft or VkRight or VkHome or VkEnd;
            Assert.Equal(isOwnedChord ? KeyOwnership.SessionOwned : KeyOwnership.PassThrough,
                KeyOwnershipPolicy.Decide(new KeyPress(vk, m[0], m[1], m[2]), sessionActive: true));
        }
    }

    [Fact]
    public void ActiveSession_OwnsExactCtrlA_QuerySelect()
    {
        // The sole owned modified chord: native Ctrl+A would mass-select
        // Explorer files under the popup. Neighboring chords still pass.
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkA, Ctrl: true, Alt: false, Win: false), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkA, Ctrl: true, Alt: true, Win: false), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkA, Ctrl: true, Alt: false, Win: true), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkZ, Ctrl: true, Alt: false, Win: false), true));
    }

    [Fact]
    public void ActiveSession_OwnsExactCtrlBackspace_PassesCtrlDelete()
    {
        // Exact Ctrl+Backspace while active: the session edits its own query
        // text, so the chord must not reach Explorer. Ctrl+Delete is NOT
        // owned (native Explorer no-op — passes through, dispatcher Ignores
        // it, query untouched). Neighboring chords (extra modifiers) and
        // idle still pass.
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkBackspace, Ctrl: true, Alt: false, Win: false), true));
        Assert.Equal(KeyOwnership.SessionOwned,
            KeyOwnershipPolicy.Decide(new KeyPress(VkDelete, Ctrl: true, Alt: false, Win: false), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkBackspace, Ctrl: true, Alt: true, Win: false), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkDelete, Ctrl: true, Alt: false, Win: true), true));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkBackspace, Ctrl: true, Alt: false, Win: false), sessionActive: false));
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkDelete, Ctrl: true, Alt: false, Win: false), sessionActive: false));
    }

    [Fact]
    public void Idle_CtrlA_NeverOwned()
    {
        Assert.Equal(KeyOwnership.PassThrough,
            KeyOwnershipPolicy.Decide(new KeyPress(VkA, Ctrl: true, Alt: false, Win: false), sessionActive: false));
    }

    [Fact]
    public void Contract_OwnedSetIsExactlyTyped()
    {
        // Closed-world assertion: if anyone adds/removes a swallowed key,
        // this test names it. Scans the full 0x00–0xFF vk range,
        // unmodified+active, against LITERAL ranges (not the policy's own
        // helper — that would be tautological).
        var owned = new List<int>();
        for (int vk = 0x00; vk <= 0xFF; vk++)
            if (KeyOwnershipPolicy.Decide(new KeyPress(vk, false, false, false), true)
                == KeyOwnership.SessionOwned)
                owned.Add(vk);

        var expected = new List<int> { VkBackspace, VkReturn, VkSpace, VkUp, VkDown, VkDelete, VkLeft, VkRight, VkHome, VkEnd };
        for (int vk = 0x30; vk <= 0x39; vk++) expected.Add(vk); // 0-9
        for (int vk = 0x41; vk <= 0x5A; vk++) expected.Add(vk); // A-Z
        for (int vk = 0x60; vk <= 0x6F; vk++) expected.Add(vk); // numpad
        for (int vk = 0xBA; vk <= 0xC0; vk++) expected.Add(vk); // OEM block 1
        for (int vk = 0xDB; vk <= 0xDF; vk++) expected.Add(vk); // OEM block 2
        expected.Add(0xE2); // OEM 102
        expected.Sort();
        Assert.Equal(expected, owned);
    }

    [Fact]
    public void VkConstants_MatchKeyboardEventSemantics()
    {
        // Guards against the policy and the hook disagreeing on key codes.
        Assert.Equal(0x0D, KeyOwnershipPolicy.VkReturn);
        Assert.Equal(0x08, KeyOwnershipPolicy.VkBack);
        Assert.Equal(0x41, KeyOwnershipPolicy.VkA);
        Assert.True(KeyboardEvent.FromVirtualKey(0x0D).IsEnter);
        Assert.True(KeyboardEvent.FromVirtualKey(0x08).IsBackspace);
        Assert.False(KeyboardEvent.FromVirtualKey(0x08).IsEnter);
        Assert.False(KeyboardEvent.FromVirtualKey(0x0D).IsBackspace);
        Assert.Equal(0x24, KeyOwnershipPolicy.VkHome);
        Assert.Equal(0x23, KeyOwnershipPolicy.VkEnd);
        Assert.Equal(0x2E, KeyOwnershipPolicy.VkDelete);
    }

    [Theory]
    [InlineData(0x2F, false)]
    [InlineData(0x30, true)]  // '0'
    [InlineData(0x38, true)]  // '8' — Shift+8 produces *
    [InlineData(0x39, true)]  // '9'
    [InlineData(0xBF, true)]  // OEM 2 — Shift+/ produces ?
    [InlineData(0x3A, false)]
    [InlineData(0x40, false)]
    [InlineData(0x5B, false)]
    [InlineData(0xE2, true)]  // OEM 102
    [InlineData(0xE1, false)]
    [InlineData(0xE3, false)]
    public void IsSessionTypingKey_RangeEdges(int vk, bool expected)
    {
        Assert.Equal(expected, KeyOwnershipPolicy.IsSessionTypingKey(vk));
    }
}
