using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the double-tap rule (owner decision 2026-11-11: Ctrl twice opens the
/// Global Search). The load-bearing properties: a fire happens only on a clean
/// second RELEASE, never on a press; a modifier used in a chord
/// (Ctrl+C/Ctrl+V) can never arm or fire; two different modifiers never
/// combine; and a slow second tap never fires. Timestamps are explicit so no
/// wall-clock timing is involved.
/// </summary>
public sealed class DoubleTapDetectorTests
{
    private const int VkControl = 0x11;
    private const int VkShift = 0x10;
    private const int VkA = 0x41;
    private const int VkC = 0x43;

    /// <summary>Milliseconds → stopwatch ticks (the detector's own unit).</summary>
    private static long Ms(int milliseconds) =>
        (long)milliseconds * System.Diagnostics.Stopwatch.Frequency / 1000;

    private static ModifierEvent Down(int vk, int atMs) => new(vk, true, Ms(atMs));
    private static ModifierEvent Up(int vk, int atMs) => new(vk, false, Ms(atMs));

    [Fact]
    public void TwoCleanTaps_InsideTheGap_FireOnTheSecondRelease()
    {
        var detector = new DoubleTapDetector(VkControl);

        Assert.False(detector.Observe(Down(VkControl, 0)));
        Assert.False(detector.Observe(Up(VkControl, 40)));    // armed
        Assert.True(detector.IsArmed);
        Assert.False(detector.Observe(Down(VkControl, 200)));
        Assert.True(detector.Observe(Up(VkControl, 240)));    // FIRES on release
        Assert.False(detector.IsArmed);
    }

    [Fact]
    public void NeverFiresOnAPress()
    {
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        // The second press arms the tap; only the release may fire.
        Assert.False(detector.Observe(Down(VkControl, 200)));
    }

    [Fact]
    public void ChordUse_CtrlPlusC_NeverFires()
    {
        // Ctrl down, C pressed (the modifier was used), Ctrl up — twice.
        var detector = new DoubleTapDetector(VkControl);
        for (int i = 0; i < 2; i++)
        {
            int t = i * 300;
            detector.Observe(Down(VkControl, t));
            detector.OnOtherKeyPressed();               // the C
            Assert.False(detector.Observe(Up(VkControl, t + 40)));
        }
        Assert.False(detector.IsArmed);
    }

    [Fact]
    public void ChordUse_LeavesNoArmedStateBehind()
    {
        // First tap clean (armed), then Ctrl+C: the arm must be dropped so
        // the next lone tap cannot complete a "double" with the stale one.
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        Assert.True(detector.IsArmed);

        detector.Observe(Down(VkControl, 200));
        detector.OnOtherKeyPressed();
        detector.Observe(Up(VkControl, 240));
        Assert.False(detector.IsArmed);

        // A following clean tap must not fire.
        detector.Observe(Down(VkControl, 300));
        Assert.False(detector.Observe(Up(VkControl, 340)));
        Assert.True(detector.IsArmed); // it only armed once, no fire
    }

    [Fact]
    public void SlowSecondTap_DoesNotFire()
    {
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        detector.Observe(Down(VkControl, 1000));   // 960 ms after the release
        Assert.False(detector.Observe(Up(VkControl, 1040)));
    }

    [Theory]
    [InlineData(500, 40)]   // long first hold
    [InlineData(40, 500)]   // long second hold
    public void HeldShift_IsNotATap(int firstHoldMs, int secondHoldMs)
    {
        var detector = new DoubleTapDetector(VkShift);
        detector.Observe(Down(VkShift, 0));
        detector.Observe(Down(VkShift, firstHoldMs - 10));   // auto-repeat must not restart the hold
        detector.Observe(Up(VkShift, firstHoldMs));
        int second = firstHoldMs + 100;
        detector.Observe(Down(VkShift, second));
        Assert.False(detector.Observe(Up(VkShift, second + secondHoldMs)));
    }

    [Theory]
    [InlineData(1, 1, 2, 2)]   // Shift+letter twice
    [InlineData(0, 0, 1, 1)]   // letter between the taps
    [InlineData(0, 0, 0, 1)]   // letter during the second hold only
    public void SwallowedLetter_NeverFires(long up1, long gap, long down2, long up2)
    {
        // The typing hook ate the letter, so only its running count tells.
        var detector = new DoubleTapDetector(VkShift);
        detector.SyncSwallowedKeys(0);
        detector.Observe(Down(VkShift, 0));
        detector.SyncSwallowedKeys(up1);
        detector.Observe(Up(VkShift, 80));
        detector.SyncSwallowedKeys(gap);
        detector.SyncSwallowedKeys(down2);
        detector.Observe(Down(VkShift, 200));
        detector.SyncSwallowedKeys(up2);
        Assert.False(detector.Observe(Up(VkShift, 280)));
    }

    [Fact]
    public void EarlierSwallowedLetters_DoNotBlockACleanDoubleTap()
    {
        var detector = new DoubleTapDetector(VkShift);
        detector.SyncSwallowedKeys(7);
        detector.Observe(Down(VkShift, 0));
        detector.SyncSwallowedKeys(7);
        detector.Observe(Up(VkShift, 80));
        detector.SyncSwallowedKeys(7);
        detector.Observe(Down(VkShift, 200));
        detector.SyncSwallowedKeys(7);
        Assert.True(detector.Observe(Up(VkShift, 280)));
    }

    [Fact]
    public void TwoDifferentModifiers_DoNotCombine()
    {
        var detector = new DoubleTapDetector(VkControl);
        // A Shift double tap never fires a Ctrl detector.
        detector.Observe(Down(VkShift, 0));
        Assert.False(detector.Observe(Up(VkShift, 40)));
        detector.Observe(Down(VkShift, 100));
        Assert.False(detector.Observe(Up(VkShift, 140)));
        Assert.False(detector.IsArmed);
    }

    [Fact]
    public void OtherModifierTapBetweenCleanCtrlTaps_DoesNotBreakThePair()
    {
        // Spec: the disqualifier is a key pressed WHILE Ctrl is held. A Shift
        // tap in the gap is a separate gesture and leaves the Ctrl pair clean.
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        detector.Observe(Down(VkShift, 100));
        detector.Observe(Up(VkShift, 140));
        detector.Observe(Down(VkControl, 200));
        Assert.True(detector.Observe(Up(VkControl, 240)));
    }

    [Fact]
    public void OtherModifierHeldDuringTap_DisqualifiesIt()
    {
        // Ctrl+Shift tapped together is a Shift/Ctrl chord, never a Ctrl tap.
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.OnOtherModifierHeld();
        Assert.False(detector.Observe(Up(VkControl, 40)));
        Assert.False(detector.IsArmed);
    }

    [Fact]
    public void KeyDownRepeatedWithoutRelease_IsNotATap()
    {
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Down(VkControl, 10));   // auto-repeat
        Assert.False(detector.Observe(Up(VkControl, 40)));   // one tap only
        detector.Observe(Down(VkControl, 100));
        Assert.True(detector.Observe(Up(VkControl, 140)));
    }

    [Fact]
    public void Reset_DropsTheArmedState()
    {
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        detector.Reset();
        Assert.False(detector.IsArmed);
        detector.Observe(Down(VkControl, 100));
        Assert.False(detector.Observe(Up(VkControl, 140)));
    }

    [Fact]
    public void ZeroOrNegativeGap_FallsBackToTheSpecGap()
    {
        // A hand-edited settings file must not make every keystroke fire.
        var detector = new DoubleTapDetector(VkControl, gapMs: 0);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        detector.Observe(Down(VkControl, 300));      // inside the 400 ms default
        Assert.True(detector.Observe(Up(VkControl, 340)));
    }

    [Fact]
    public void UnrelatedKeyBetweenTaps_ClearsTheArm()
    {
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        detector.OnOtherKeyPressed();     // a plain 'A' typed between taps
        Assert.False(detector.IsArmed);
        detector.Observe(Down(VkControl, 200));
        Assert.False(detector.Observe(Up(VkControl, 240)));
    }

    [Fact]
    public void LiveKeyValues_AreTheWindowsModifierCodes()
    {
        Assert.Equal(0x11, ShortcutGesture.VkControl);
        Assert.Equal(0x10, ShortcutGesture.VkShift);
        Assert.Equal(0x12, ShortcutGesture.VkMenu);
        Assert.Equal(0x11, new DoubleTapDetector(VkControl).ModifierVirtualKey);
    }

    [Fact]
    public void FireIsNotSticky_TwoTapsFireOnce()
    {
        var detector = new DoubleTapDetector(VkControl);
        detector.Observe(Down(VkControl, 0));
        detector.Observe(Up(VkControl, 40));
        detector.Observe(Down(VkControl, 120));
        Assert.True(detector.Observe(Up(VkControl, 160)));
        // A third tap alone must not fire again (needs a fresh partner).
        detector.Observe(Down(VkControl, 260));
        Assert.False(detector.Observe(Up(VkControl, 300)));
    }

    [Fact]
    public void SideSpecificCtrlTaps_AfterHookNormalization_Fire()
    {
        // A WH_KEYBOARD_LL callback reports VK_LCONTROL (0xA2) for the left
        // Ctrl key — never VK_CONTROL (0x11). The hook normalizes before the
        // detector sees the event; this pins the full pair so a regression in
        // either half makes Global Search shortcut silently dead again.
        var detector = new DoubleTapDetector(VkControl);
        int left = ShortcutGesture.NormalizeModifierVirtualKey(0xA2);
        int right = ShortcutGesture.NormalizeModifierVirtualKey(0xA3);

        detector.Observe(Down(left, 0));
        detector.Observe(Up(left, 40));
        Assert.True(detector.IsArmed);
        detector.Observe(Down(right, 200));
        Assert.True(detector.Observe(Up(right, 240)));
    }
}
