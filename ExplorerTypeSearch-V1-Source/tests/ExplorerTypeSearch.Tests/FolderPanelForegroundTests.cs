using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The panel stays up while an Open or Save window is on screen, including
/// after Alt+Tab returns to the program that owns that window. A different
/// program, a plain message box, and a broken window read hide it.
/// </summary>
public sealed class FolderPanelForegroundTests
{
    private static readonly IntPtr App = new(0xA11);
    private static readonly IntPtr Dialog = new(0xD1A);
    private static readonly IntPtr MessageBox = new(0xB0C);

    [Fact]
    public void DialogInFront_IsTheFileWindow_AndDoesNotLookForAPopup()
    {
        int popups = 0;
        IntPtr resolved = FolderPanelForeground.Resolve(
            Dialog,
            hwnd => hwnd == Dialog,
            _ =>
            {
                popups++;
                return IntPtr.Zero;
            });

        Assert.Equal(Dialog, resolved);
        Assert.Equal(0, popups);
    }

    [Fact]
    public void OwningProgramInFront_FollowsItsOpenFileWindow()
    {
        IntPtr resolved = FolderPanelForeground.Resolve(
            App,
            hwnd => hwnd == Dialog,
            hwnd => hwnd == App ? Dialog : IntPtr.Zero);

        Assert.Equal(Dialog, resolved);
    }

    [Fact]
    public void UnrelatedWindow_Hides()
    {
        Assert.Equal(IntPtr.Zero, FolderPanelForeground.Resolve(App, _ => false, _ => IntPtr.Zero));
    }

    [Fact]
    public void NoWindow_Hides()
    {
        Assert.Equal(
            IntPtr.Zero,
            FolderPanelForeground.Resolve(IntPtr.Zero, _ => true, _ => Dialog));
    }

    [Fact]
    public void MessageBoxPopup_Hides()
    {
        Assert.Equal(
            IntPtr.Zero,
            FolderPanelForeground.Resolve(App, _ => false, _ => MessageBox));
    }

    [Fact]
    public void PopupThatIsTheSameWindow_Hides()
    {
        Assert.Equal(
            IntPtr.Zero,
            FolderPanelForeground.Resolve(App, hwnd => hwnd == Dialog, _ => App));
    }

    [Fact]
    public void MissingPopupReader_Hides()
    {
        Assert.Equal(IntPtr.Zero, FolderPanelForeground.Resolve(App, _ => false, null));
    }

    [Fact]
    public void NextLook_PrefersTheWindowActuallyInFront()
    {
        Assert.Equal(App, FolderPanelForeground.NextLook(Dialog, App));
    }

    [Fact]
    public void NextLook_WithoutALiveWindow_KeepsTheReportedOne()
    {
        Assert.Equal(Dialog, FolderPanelForeground.NextLook(Dialog, IntPtr.Zero));
    }

    [Fact]
    public void BrokenWindowRead_Hides()
    {
        Assert.Equal(
            IntPtr.Zero,
            FolderPanelForeground.Resolve(App, _ => throw new InvalidOperationException("class"), _ => Dialog));
        Assert.Equal(
            IntPtr.Zero,
            FolderPanelForeground.Resolve(App, _ => false, _ => throw new InvalidOperationException("popup")));
    }
}
