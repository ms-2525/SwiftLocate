using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Esc in an Open or Save search must not reach the dialog. The dialog
/// treats Esc as Cancel and would close. Explorer search still passes Esc.
/// </summary>
public sealed class FilePickerKeyGateTests
{
    private const int VkEscape = 0x1B;
    private const int VkA = 0x41;

    [Theory]
    [InlineData(false, SearchSessionKind.FilePicker, VkEscape, false, false, false, true, false)]
    [InlineData(false, SearchSessionKind.Explorer, VkEscape, false, false, false, true, false)]
    [InlineData(true, SearchSessionKind.Explorer, VkEscape, false, false, false, true, false)]
    [InlineData(true, SearchSessionKind.Explorer, VkEscape, false, false, false, false, false)]
    [InlineData(true, SearchSessionKind.FilePicker, VkEscape, false, false, false, false, false)]
    [InlineData(true, SearchSessionKind.FilePicker, VkEscape, false, false, false, true, true)]
    [InlineData(true, SearchSessionKind.FilePicker, VkEscape, true, false, false, true, false)]
    [InlineData(true, SearchSessionKind.FilePicker, VkEscape, false, true, false, true, false)]
    [InlineData(true, SearchSessionKind.FilePicker, VkEscape, false, false, true, true, false)]
    [InlineData(true, SearchSessionKind.FilePicker, VkA, false, false, false, true, false)]
    [InlineData(true, SearchSessionKind.FilePicker, VkA, true, true, true, false, false)]
    public void SwallowEscape_OnlyForAnOpenSearchInFront(
        bool sessionActive,
        SearchSessionKind kind,
        int virtualKey,
        bool ctrl,
        bool alt,
        bool win,
        bool dialogIsForeground,
        bool swallow)
    {
        var press = new KeyPress(virtualKey, ctrl, alt, win);
        Assert.Equal(
            swallow,
            FilePickerKeyGate.SwallowEscape(sessionActive, kind, press, dialogIsForeground));
    }
}
