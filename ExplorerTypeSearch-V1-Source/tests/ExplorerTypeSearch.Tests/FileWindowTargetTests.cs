using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// After Alt+Tab the program is in front and its Open or Save window is
/// still on screen. The folder panel follows that window. The keyboard
/// listener must follow it too, or a letter in the file list never opens
/// search. A different program and a plain message box stay off.
/// </summary>
public sealed class FileWindowTargetTests
{
    private static readonly IntPtr App = new(0xA11);
    private static readonly IntPtr Explorer = new(0xE22);
    private static readonly IntPtr Dialog = new(0xD1A);
    private static readonly IntPtr MessageBox = new(0xB0C);

    [Fact]
    public void DialogInFront_IsTheFileWindow_AndDoesNotLookForAPopup()
    {
        int popups = 0;
        IntPtr found = FileWindowTarget.Resolve(
            Dialog,
            "#32770",
            ownProcess: false,
            hwnd => hwnd == Dialog,
            _ =>
            {
                popups++;
                return IntPtr.Zero;
            });

        Assert.Equal(Dialog, found);
        Assert.Equal(0, popups);
    }

    [Fact]
    public void ExplorerInFront_DoesNotLookForAPopup()
    {
        int popups = 0;
        IntPtr found = FileWindowTarget.Resolve(
            Explorer,
            "CabinetWClass",
            ownProcess: false,
            _ => false,
            _ =>
            {
                popups++;
                return Dialog;
            });

        Assert.Equal(Explorer, found);
        Assert.Equal(0, popups);
    }

    [Fact]
    public void OwningProgramInFront_FollowsItsOpenFileWindow()
    {
        IntPtr found = FileWindowTarget.Resolve(
            App,
            "Notepad",
            ownProcess: false,
            hwnd => hwnd == Dialog,
            hwnd => hwnd == App ? Dialog : IntPtr.Zero);

        Assert.Equal(Dialog, found);
    }

    [Fact]
    public void MessageBoxPopup_StaysOff()
    {
        Assert.Equal(
            IntPtr.Zero,
            FileWindowTarget.Resolve(
                App,
                "Notepad",
                ownProcess: false,
                _ => false,
                _ => MessageBox));
    }

    [Fact]
    public void UnrelatedProgram_StaysOff()
    {
        Assert.Equal(
            IntPtr.Zero,
            FileWindowTarget.Resolve(App, "Chrome_WidgetWin_1", ownProcess: false, _ => false, _ => IntPtr.Zero));
    }

    [Fact]
    public void EnabledPopup_IsTheOpenFileWindow_NotTheProgram_NotAMessageBox()
    {
        Assert.True(FileWindowTarget.IsEnabledPopup(App, Dialog, hwnd => hwnd == App ? Dialog : IntPtr.Zero));
        Assert.False(FileWindowTarget.IsEnabledPopup(App, App, _ => App));
        Assert.False(FileWindowTarget.IsEnabledPopup(App, Dialog, _ => MessageBox));
        Assert.False(FileWindowTarget.IsEnabledPopup(App, Dialog, null));
        Assert.False(FileWindowTarget.IsEnabledPopup(
            App, Dialog, _ => throw new InvalidOperationException("popup")));
    }

    [Fact]
    public void OwnMenu_StaysOn_WithoutAPopup()
    {
        int popups = 0;
        IntPtr found = FileWindowTarget.Resolve(
            App,
            "HwndWrapper",
            ownProcess: true,
            _ => false,
            _ =>
            {
                popups++;
                return Dialog;
            });

        Assert.Equal(App, found);
        Assert.Equal(0, popups);
    }
}
