using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the ENTER-001 contract: ENTER opens immediately; folders prefer the
/// existing window; explorer.exe /select is strictly the last resort.
/// A regression to /select-first must fail here before reaching users.
/// </summary>
public sealed class ActivationPolicyTests
{
    [Fact]
    public void Primary_FolderWithLiveWindow_NavigatesInPlace()
    {
        Assert.Equal(ActivationAction.NavigateInExistingWindow,
            ActivationPolicy.Primary(isFolder: true, haveSessionWindow: true));
    }

    [Fact]
    public void Primary_FolderWithoutWindow_OpensWithShell()
    {
        Assert.Equal(ActivationAction.OpenWithShell,
            ActivationPolicy.Primary(isFolder: true, haveSessionWindow: false));
    }

    [Fact]
    public void Primary_File_OpensWithShellEvenWithLiveWindow()
    {
        Assert.Equal(ActivationAction.OpenWithShell,
            ActivationPolicy.Primary(isFolder: false, haveSessionWindow: true));
    }

    [Fact]
    public void Primary_FileWithoutWindow_OpensWithShell()
    {
        Assert.Equal(ActivationAction.OpenWithShell,
            ActivationPolicy.Primary(isFolder: false, haveSessionWindow: false));
    }

    [Fact]
    public void Fallback_IsAlwaysRevealWithSelect()
    {
        Assert.Equal(ActivationAction.RevealWithSelect, ActivationPolicy.Fallback());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void FilePicker_EnterPlacesInTheDialog(bool folder, bool window)
    {
        ActivationAction action = ActivationPolicy.Primary(folder, window, SearchSessionKind.FilePicker);
        Assert.Equal(ActivationAction.PlaceInDialog, action);
        Assert.NotEqual(ActivationAction.OpenWithShell, action);
        Assert.NotEqual(ActivationAction.NavigateInExistingWindow, action);
        Assert.NotEqual(ActivationAction.RevealWithSelect, action);
    }

    [Fact]
    public void Contract_SelectIsNeverPrimary()
    {
        // Exhaustive: no input combination may route to /select first.
        foreach (bool folder in new[] { false, true })
        foreach (bool window in new[] { false, true })
            Assert.NotEqual(ActivationAction.RevealWithSelect,
                ActivationPolicy.Primary(folder, window));
    }
}
