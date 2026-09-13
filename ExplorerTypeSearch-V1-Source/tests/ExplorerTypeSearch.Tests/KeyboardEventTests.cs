using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins <see cref="KeyboardEvent.FromVirtualKey"/> flag mapping (pure,
/// deterministic). <c>Translate()</c> is deliberately NOT covered here: it
/// reads live keyboard state (GetKeyState/ToUnicode), so it belongs to the
/// live UIA harness, not to deterministic unit tests.
/// </summary>
public sealed class KeyboardEventTests
{
    [Theory]
    [InlineData(0x1B, true, false, false, false, false, false, false, false, false, false)]   // Esc
    [InlineData(0x08, false, true, false, false, false, false, false, false, false, false)]   // Backspace
    [InlineData(0x0D, false, false, true, false, false, false, false, false, false, false)]   // Enter
    [InlineData(0x26, false, false, false, true, false, false, false, false, false, false)]   // Up
    [InlineData(0x28, false, false, false, false, true, false, false, false, false, false)]   // Down
    [InlineData(0x25, false, false, false, false, false, true, false, false, false, false)]   // Left
    [InlineData(0x27, false, false, false, false, false, false, true, false, false, false)]   // Right
    [InlineData(0x2E, false, false, false, false, false, false, false, true, false, false)]   // Delete
    [InlineData(0x24, false, false, false, false, false, false, false, false, true, false)]   // Home
    [InlineData(0x23, false, false, false, false, false, false, false, false, false, true)]   // End
    [InlineData(0x41, false, false, false, false, false, false, false, false, false, false)]  // 'A' — no flag
    [InlineData(0x70, false, false, false, false, false, false, false, false, false, false)]  // F1 — no flag
    [InlineData(0x09, false, false, false, false, false, false, false, false, false, false)]  // Tab — no flag
    public void FromVirtualKey_SetsExactlyTheRightFlags(
        int vk, bool esc, bool back, bool enter, bool up, bool down,
        bool left, bool right, bool del, bool home, bool end)
    {
        var e = KeyboardEvent.FromVirtualKey(vk);

        Assert.Equal(vk, e.VirtualKey);
        Assert.Equal(esc, e.IsEscape);
        Assert.Equal(back, e.IsBackspace);
        Assert.Equal(enter, e.IsEnter);
        Assert.Equal(up, e.IsUp);
        Assert.Equal(down, e.IsDown);
        Assert.Equal(left, e.IsLeft);
        Assert.Equal(right, e.IsRight);
        Assert.Equal(del, e.IsDelete);
        Assert.Equal(home, e.IsHome);
        Assert.Equal(end, e.IsEnd);
    }

    [Fact]
    public void FromVirtualKey_CarriesModifierSnapshot()
    {
        var e = KeyboardEvent.FromVirtualKey(0x41, ctrl: true);

        Assert.True(e.Ctrl);
        Assert.False(e.Alt);
        Assert.False(e.Win);
        Assert.Equal(0x41, e.VirtualKey);
    }

    [Fact]
    public void FromVirtualKey_CarriesShift_DefaultsFalse()
    {
        // Shift is press-time truth for Delete vs Shift+Delete (recycle vs
        // permanent); everything else ignores it (TDD §7.3 transparent).
        Assert.False(KeyboardEvent.FromVirtualKey(0x2E).Shift);
        Assert.True(KeyboardEvent.FromVirtualKey(0x2E, shift: true).Shift);
    }
}
