using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins docs/Open-Folder-Focus-Logic.md §6: only a visible, normal, single-tab
/// Explorer window showing exactly that folder is reused; every other case
/// answers "open a new window". Literal answers only, no COM, no Win32.
/// </summary>
public sealed class FolderWindowFocusTests
{
    private static readonly IntPtr Foreground = (IntPtr)111;
    private static readonly IntPtr Other = (IntPtr)222;
    private static readonly IntPtr Third = (IntPtr)333;

    private static FolderWindowFocus.Candidate Window(
        IntPtr hwnd,
        string path,
        bool isExplorerFrame = true,
        int tabCount = 1,
        int rowCount = 1,
        bool hasMoreTabsTitle = false,
        bool isVisible = true,
        bool isMinimised = false) =>
        new(hwnd, path, isExplorerFrame, tabCount, rowCount, hasMoreTabsTitle, isVisible, isMinimised);

    // ---- Same folder (examples 2, 3, 10) ----

    [Theory]
    [InlineData(@"D:\Work\GST", @"D:\Work\GST", true)]           // exact
    [InlineData(@"d:\work\gst", @"D:\Work\GST", true)]           // capitals
    [InlineData(@"D:\Work\GST\", @"D:\Work\GST", true)]          // trailing backslash
    [InlineData(@"D:\", @"d:/", true)]                           // drive root
    [InlineData(@"\\server\share\GST\", @"\\server\share\GST", true)] // network path
    [InlineData(@"D:\Work", @"D:\Work\GST", false)]              // parent vs child
    [InlineData(@"D:\Work\GST2", @"D:\Work\GST", false)]         // similar name
    [InlineData(@"Z:\GST", @"\\server\share\GST", false)]        // mapped vs UNC
    [InlineData("", @"D:\Work\GST", false)]                      // blank
    [InlineData(null, @"D:\Work\GST", false)]                    // null
    [InlineData(@"Work\GST", @"D:\Work\GST", false)]             // relative name
    public void SameFolder_IgnoresCaseAndTrailingSeparator_Only(string? left, string? right, bool expected) =>
        Assert.Equal(expected, FolderWindowFocus.SameFolder(left, right));

    // ---- Which window to bring forward (examples 1 to 11) ----

    [Fact]
    public void ExactFolder_InASingleTabWindow_ComesForward() =>
        Assert.Equal(Other, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST")], Foreground));

    [Fact]
    public void SameFolderInDifferentCapitalsAndTrailingSlash_ComesForward() =>
        Assert.Equal(Other, FolderWindowFocus.Choose(
            @"D:\Work\GST\", [Window(Other, @"d:\work\gst")], Foreground));

    [Fact]
    public void ParentFolderOpen_ChildOpened_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work")], Foreground));

    [Fact]
    public void ForegroundWindowWins_WhenItShowsTheFolder() =>
        Assert.Equal(Foreground, FolderWindowFocus.Choose(
            @"D:\Work\GST",
            [Window(Other, @"D:\Work\GST"), Window(Foreground, @"D:\Work\GST")],
            Foreground));

    [Fact]
    public void FirstNonMinimisedWindowWins_WhenNoMatchIsForeground() =>
        Assert.Equal(Third, FolderWindowFocus.Choose(
            @"D:\Work\GST",
            [Window(Other, @"D:\Work\GST", isMinimised: true), Window(Third, @"D:\Work\GST")],
            Foreground));

    [Fact]
    public void TwoTabWindow_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST", tabCount: 2)], Foreground));

    [Fact]
    public void TwoShellRowsForOneWindow_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST", rowCount: 2)], Foreground));

    [Fact]
    public void MoreTabsTitle_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST", hasMoreTabsTitle: true)], Foreground));

    [Fact]
    public void NotAnExplorerFrame_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST", isExplorerFrame: false)], Foreground));

    [Fact]
    public void InvisibleWindow_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST", isVisible: false)], Foreground));

    [Fact]
    public void OnlyAMinimisedMatch_StillComesForward() =>
        Assert.Equal(Other, FolderWindowFocus.Choose(
            @"D:\Work\GST", [Window(Other, @"D:\Work\GST", isMinimised: true)], Foreground));

    [Fact]
    public void SamePlaceUnderAnotherName_OpensANewWindow() =>
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"\\server\share\GST", [Window(Other, @"Z:\GST")], Foreground));

    [Fact]
    public void NoTargetOrNoCandidates_OpensANewWindow()
    {
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            "", [Window(Other, @"D:\Work\GST")], Foreground));
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", null, Foreground));
        Assert.Equal(IntPtr.Zero, FolderWindowFocus.Choose(
            @"D:\Work\GST", [], Foreground));
    }
}
