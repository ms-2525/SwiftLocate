using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The Snippets typing buffer treats Shift as transparent (rule 5): the
/// canonical <c>@gm@</c> trigger needs Shift for its last character, so a
/// Shift key-down must never clear the tail. Every other non-printable key
/// still clears it in <see cref="Services.SnippetExpander"/>.
/// </summary>
public sealed class SnippetExpanderTests
{
    [Theory]
    [InlineData(0x10, true)]  // VK_SHIFT
    [InlineData(0xA0, true)]  // VK_LSHIFT
    [InlineData(0xA1, true)]  // VK_RSHIFT
    [InlineData(0x41, false)] // 'A'
    [InlineData(0x08, false)] // Backspace
    [InlineData(0x11, false)] // Ctrl
    public void IsShiftKey_PinsTheTransparentModifier(int virtualKey, bool expected) =>
        Assert.Equal(expected, Services.SnippetExpander.IsShiftKey(virtualKey));
}
