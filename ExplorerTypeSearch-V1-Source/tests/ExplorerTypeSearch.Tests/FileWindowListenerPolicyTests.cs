using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The listener is on for File Explorer, for a dialog (Open, Save, Select
/// Folder, and any other plain dialog — a message box still cannot start a
/// search), and for our own menu. It is off for every other program.
/// </summary>
public sealed class FileWindowListenerPolicyTests
{
    [Theory]
    [InlineData("CabinetWClass", false, true)]
    [InlineData("ExploreWClass", false, true)]
    [InlineData("cabinetwclass", false, true)]
    [InlineData("#32770", false, true)]
    [InlineData("Chrome_WidgetWin_1", false, false)]
    [InlineData("Progman", false, false)]
    [InlineData("", false, false)]
    [InlineData(null, false, false)]
    [InlineData("Chrome_WidgetWin_1", true, true)]
    [InlineData(null, true, true)]
    public void ShouldListen_MatchesTheWindowInFront(string? rootClass, bool ownProcess, bool listen) =>
        Assert.Equal(listen, FileWindowListenerPolicy.ShouldListen(rootClass, ownProcess));
}
