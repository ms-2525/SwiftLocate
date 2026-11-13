using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the shortcut gesture contract (owner decisions 2026-11-11): the
/// default is Ctrl twice, the owner can change it to another double tap or a
/// chord, invalid/refused text falls back to the default, and the saved
/// spelling always round-trips. Expectations are hard-coded literals from
/// docs/Global-Search-Spec.md — never computed with the same rules.
/// </summary>
public sealed class ShortcutGestureTests
{
    // ---- default / parsing ----

    [Fact]
    public void Default_IsCtrlTwice()
    {
        Assert.Equal("double-ctrl", ShortcutGesture.DefaultText);
        Assert.Equal("double-ctrl", ShortcutGesture.Default.ToSaved());
        Assert.Equal("Ctrl Ctrl", ShortcutGesture.Default.ToDisplay());
        Assert.True(ShortcutGesture.Default.IsValid());
        Assert.True(ShortcutGesture.Default.IsDoubleTap);
        Assert.True(ShortcutGesture.Default.IsDoubleControl);
    }

    [Theory]
    [InlineData("double-ctrl", "Ctrl Ctrl")]
    [InlineData("double-shift", "Shift Shift")]
    [InlineData("double-alt", "Alt Alt")]
    [InlineData("ctrl+alt+space", "Ctrl + Alt + Space")]
    [InlineData("win+shift+f", "Win + Shift + F")]
    [InlineData("ctrl+f2", "Ctrl + F2")]
    public void Parse_SavedSpelling_RoundTrips(string saved, string display)
    {
        ShortcutGesture gesture = ShortcutGesture.Parse(saved);
        Assert.True(gesture.IsValid());
        Assert.Equal(saved, gesture.ToSaved());
        Assert.Equal(display, gesture.ToDisplay());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("garbage")]
    [InlineData("ctrl")]              // lone modifier
    [InlineData("a")]                 // bare key
    [InlineData("ctrl+shift")]        // modifiers only
    [InlineData("ctrl+alt+delete")]   // refused by Windows
    [InlineData("alt+f4")]            // refused
    [InlineData("win+l")]             // refused
    [InlineData("ctrl+unknownkey")]
    [InlineData("ctrl+ctrl+a")]       // two modifiers + key = ambiguous
    public void InvalidOrRefusedText_FallsBackToCtrlTwice(string? saved)
    {
        ShortcutGesture gesture = ShortcutGesture.Parse(saved);
        Assert.Equal("double-ctrl", gesture.ToSaved());
        Assert.True(gesture.IsValid());
    }

    [Fact]
    public void ModifierMask_And_FinalKey_ForAChord()
    {
        ShortcutGesture gesture = ShortcutGesture.Parse("ctrl+alt+space");
        Assert.Equal(0x0002 | 0x0001, gesture.ModifierMask()); // MOD_CONTROL | MOD_ALT
        Assert.Equal(0x20, gesture.FinalVirtualKey());

        ShortcutGesture tap = ShortcutGesture.Default;
        Assert.Equal(0, tap.ModifierMask());
        Assert.Equal(0, tap.FinalVirtualKey());
    }

    // ---- recorder capture ----

    [Fact]
    public void FromCapture_ModifiersPlusKey_MakesAChord()
    {
        ShortcutGesture? gesture = ShortcutGesture.FromCapture(["ctrl", "alt"], 0x20);
        Assert.NotNull(gesture);
        Assert.Equal("ctrl+alt+space", gesture!.ToSaved());
        Assert.Equal("Ctrl + Alt + Space", gesture.ToDisplay());
        Assert.False(gesture.IsDoubleTap);
    }

    [Fact]
    public void FromCapture_NoModifier_IsRejected()
    {
        Assert.Null(ShortcutGesture.FromCapture(Array.Empty<string>(), 0x41));
    }

    [Fact]
    public void FromCapture_RefusedChord_IsRejected()
    {
        Assert.Null(ShortcutGesture.FromCapture(["ctrl", "alt"], 0x2E)); // Ctrl+Alt+Delete
        Assert.Null(ShortcutGesture.FromCapture(["alt"], 0x73));         // Alt+F4
    }

    [Fact]
    public void FromCapture_UnknownFinalKey_IsRejected()
    {
        Assert.Null(ShortcutGesture.FromCapture(["ctrl"], 0x00));
        Assert.Null(ShortcutGesture.FromCapture(["ctrl"], 0xFF));
    }

    // ---- key naming ----

    [Theory]
    [InlineData(0x41, "a")]
    [InlineData(0x5A, "z")]
    [InlineData(0x30, "0")]
    [InlineData(0x39, "9")]
    [InlineData(0x20, "space")]
    [InlineData(0x0D, "enter")]
    [InlineData(0x70, "f1")]
    [InlineData(0x87, "f24")]
    [InlineData(0xBD, "-")]
    public void KeyWordOf_MatchesVirtualKey(int vk, string word)
    {
        Assert.Equal(word, ShortcutGesture.KeyWordOf(vk));
        Assert.Equal(vk, ShortcutGesture.VirtualKeyOf(word));
    }

    [Theory]
    [InlineData("ctrl")]
    [InlineData("alt")]
    [InlineData("shift")]
    [InlineData("win")]
    public void ModifierWords_AreRecognised(string word)
    {
        Assert.True(ShortcutGesture.IsModifier(word));
        Assert.True(ShortcutGesture.IsModifier(word.ToUpperInvariant()));
        Assert.False(ShortcutGesture.IsModifier("space"));
    }

    [Theory]
    [InlineData(0xA2, 0x11)] // VK_LCONTROL → VK_CONTROL
    [InlineData(0xA3, 0x11)] // VK_RCONTROL → VK_CONTROL
    [InlineData(0xA0, 0x10)] // VK_LSHIFT → VK_SHIFT
    [InlineData(0xA1, 0x10)] // VK_RSHIFT → VK_SHIFT
    [InlineData(0xA4, 0x12)] // VK_LMENU → VK_MENU
    [InlineData(0xA5, 0x12)] // VK_RMENU → VK_MENU
    [InlineData(0x11, 0x11)] // already generic: unchanged
    [InlineData(0x5B, 0x5B)] // Win keys are not side-specific here
    [InlineData(0x41, 0x41)] // ordinary keys untouched
    public void NormalizeModifierVirtualKey_MapsHookSideCodes(int input, int expected)
    {
        Assert.Equal(expected, ShortcutGesture.NormalizeModifierVirtualKey(input));
    }
}
