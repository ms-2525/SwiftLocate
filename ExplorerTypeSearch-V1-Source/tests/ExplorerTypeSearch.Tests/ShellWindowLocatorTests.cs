using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Win11 Explorer tabs share one frame HWND and enumerate as one Shell
/// window each. <see cref="ShellWindowLocator.TitleMatchesTab"/> is the
/// pure pick among those tabs (visible tab = frame title matches
/// LocationName, including "Name and N more tab(s) - File Explorer").
/// The folder path still comes from LocationURL — this matcher never
/// infers a path from the title (TDD §8.3).
/// </summary>
public sealed class ShellWindowLocatorTests
{
    [Theory]
    [InlineData("Downloads - File Explorer", "Downloads", true)]
    [InlineData("Downloads", "Downloads", true)]
    [InlineData("pictures - File Explorer", "Pictures", true)]
    [InlineData("Local Disk (C:) - File Explorer", "Local Disk (C:)", true)]
    [InlineData("Documents - File Explorer", "Doc", false)]
    [InlineData("Documents - File Explorer", "Downloads", false)]
    [InlineData("Downloads - File Explorer", "Download", false)]
    [InlineData("", "Downloads", false)]
    [InlineData("Downloads - File Explorer", "", false)]
    [InlineData(null, "Downloads", false)]
    [InlineData("Downloads", null, false)]
    [InlineData("Pictures \u2013 File Explorer", "Pictures", true)]
    [InlineData("Pictures \u2014 File Explorer", "Pictures", true)]
    [InlineData("This PC and 1 more tab - File Explorer", "This PC", true)]
    [InlineData("Downloads and 2 more tabs - File Explorer", "Downloads", true)]
    [InlineData("Downloads and 1 more tab - File Explorer", "Downloads", true)]
    [InlineData("Downloads and 1 more tab", "Downloads", true)]
    [InlineData("Downloads and 1 more tab - File Explorer", "Download", false)]
    [InlineData("This PC and 1 more tab - File Explorer", "Downloads", false)]
    [InlineData("Documents and 1 more tab - File Explorer", "Doc", false)]
    [InlineData("Doc and 1 more tab - File Explorer", "Documents", false)]
    [InlineData("Local Disk (C:) and 1 more tab - File Explorer", "Local Disk (C:)", true)]
    [InlineData("Downloads extra", "Downloads", false)]
    [InlineData("Q3 - final - File Explorer", "Q3", false)]
    [InlineData("Q3 - final - File Explorer", "Q3 - final", true)]
    [InlineData("Q3 \u2013 final \u2013 File Explorer", "Q3", false)]
    [InlineData("Q3 \u2013 final \u2013 File Explorer", "Q3 \u2013 final", true)]
    public void TitleMatchesTab_PicksVisibleTabName(
        string? title, string? locationName, bool expected)
    {
        Assert.Equal(expected, ShellWindowLocator.TitleMatchesTab(title, locationName));
    }

    [Theory]
    [InlineData(
        @"C:\Work\Client FY 2025-26\25-26 and 1 more tab - File Explorer",
        "25-26",
        @"C:\Work\Client FY 2025-26\25-26",
        true)]
    [InlineData(
        @"C:\Work\Client FY 2025-26\25-26 and 1 more tab - File Explorer",
        "2025-26",
        @"C:\Work\Other Mill\2025-26",
        false)]
    [InlineData(
        @"C:\Work\Reports - File Explorer",
        "Reports",
        @"C:\Work\Reports",
        true)]
    [InlineData(
        @"C:\Work\Reports - File Explorer",
        "Other",
        @"C:\Work\Reports-old",
        false)]
    public void TitleMatchesVisibleTab_FullPathTitle_PicksThatFolder(
        string title, string locationName, string folderPath, bool expected)
    {
        Assert.Equal(expected, ShellWindowLocator.TitleMatchesVisibleTab(title, locationName, folderPath));
    }

    [Theory]
    [InlineData("Downloads and 1 more tab - File Explorer", true)]
    [InlineData("Downloads and 2 more tabs - File Explorer", true)]
    [InlineData("This PC and 10 more tabs - File Explorer", true)]
    [InlineData("Downloads and 1 more tab", true)]
    [InlineData("Pictures \u2013 and 1 more tab \u2013 File Explorer", true)]
    [InlineData("Downloads - File Explorer", false)]
    [InlineData("This PC", false)]
    [InlineData("Q3 - final - File Explorer", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TitleHasMoreTabs_DetectsTheExplorerClause(string? title, bool expected)
    {
        Assert.Equal(expected, ShellWindowLocator.TitleHasMoreTabs(title));
    }

    [Fact]
    public void TryFolderFromActiveView_Null_ReturnsEmpty_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(string.Empty, ShellWindowLocator.TryFolderFromActiveView(null)));
        Assert.Null(exception);
    }

    [Fact]
    public void TryFolderFromDefView_Zero_ReturnsEmpty_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(string.Empty, ShellWindowLocator.TryFolderFromDefView(IntPtr.Zero)));
        Assert.Null(exception);
    }

    [Fact]
    public void TryActivateActiveView_ZeroHwnd_False_NeverThrows()
    {
        var exception = Record.Exception(() =>
        {
            Assert.False(ShellWindowLocator.TryActivateActiveView(IntPtr.Zero, out IntPtr view));
            Assert.Equal(IntPtr.Zero, view);
        });
        Assert.Null(exception);
    }

    [Fact]
    public void TryActivateActiveView_BogusHwnd_False_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(ShellWindowLocator.TryActivateActiveView(new IntPtr(0x1234), out _)));
        Assert.Null(exception);
    }

    [Fact]
    public void UseSessionWindow_ZeroHwnd_ReturnsNoMatch_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal("none", ShellWindowLocator.UseSessionWindow(
                IntPtr.Zero, _ => "hit", "none")));
        Assert.Null(exception);
    }
}
