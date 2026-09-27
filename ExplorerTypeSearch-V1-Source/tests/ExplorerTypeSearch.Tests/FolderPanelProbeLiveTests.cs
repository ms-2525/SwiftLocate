using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Live proof for the folder-panel picker gate: a real Open window (common
/// item dialog with the address band) places the panel; a plain "Refresh
/// Report" message box (unknown #32770, no address band — the Excel shape
/// that used to show the panel over it) does not. Nothing here opens files
/// or presses Open/Save.
/// </summary>
[Collection("LiveDialogSerial")]
public sealed class FolderPanelProbeLiveTests
{
    [Fact]
    [Trait("Category", "Live")]
    public void RefreshReportBox_UnknownKindWithoutAddressBand_IsNotAPicker()
    {
        IntPtr box = IntPtr.Zero;
        Thread? owner = null;
        try
        {
            owner = new Thread(() => MessageBoxW(
                IntPtr.Zero,
                "POWER QUERY REFRESH REPORT",
                "Refresh Report",
                MbOk | MbIconInformation));
            owner.SetApartmentState(ApartmentState.STA);
            owner.IsBackground = true;
            owner.Start();
            box = WaitOwnedDialog("Refresh Report", TimeSpan.FromSeconds(10));
            Assert.NotEqual(IntPtr.Zero, box);
            // The bug shape: a dialog the picker classifier does not know,
            // with no common-item address band.
            Assert.Equal("#32770", ExplorerContextService.RootClassOf(box));
            Assert.Equal(FileDialogKind.Unknown, FileDialogNavigator.ReadKind(box));
            Assert.False(FileDialogNavigator.HasAddressBand(box));

            Assert.Null(LiveFolderPanelProbe.Instance.TryGetPlacement(box));
        }
        finally
        {
            Close(box);
            try { owner?.Join(TimeSpan.FromSeconds(3)); } catch { }
        }
    }

    [Fact]
    [Trait("Category", "Live")]
    public void OwnedOpenDialog_WithTheAddressBand_PlacesThePanel()
    {
        IntPtr dialog = IntPtr.Zero;
        Thread? owner = null;
        try
        {
            owner = new Thread(() =>
            {
                using var picker = new System.Windows.Forms.OpenFileDialog
                {
                    Title = "Open",
                    CheckFileExists = false,
                    DereferenceLinks = false
                };
                try { picker.ShowDialog(); } catch { }
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.IsBackground = true;
            owner.Start();
            dialog = WaitOwnedDialog("Open", TimeSpan.FromSeconds(10));
            Assert.NotEqual(IntPtr.Zero, dialog);
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !FileDialogNavigator.HasAddressBand(dialog))
                Thread.Sleep(50);
            Assert.True(FileDialogNavigator.HasAddressBand(dialog), "Open window has no address band.");

            FolderPanelPlacement? placement = LiveFolderPanelProbe.Instance.TryGetPlacement(dialog);
            Assert.NotNull(placement);
            Assert.Equal(dialog, placement!.Value.DialogHwnd);
            Assert.True(placement.Value.WorkRightPx > placement.Value.WorkLeftPx);
            Assert.True(placement.Value.WorkBottomPx > placement.Value.WorkTopPx);
            Assert.True(placement.Value.MonitorScale > 0);

            // Alt+Tab back lands on the program that owns the file window.
            // The file window stays on screen, so the panel still belongs there.
            IntPtr ownerWindow = GetWindow(dialog, GwOwner);
            Assert.NotEqual(IntPtr.Zero, ownerWindow);
            Assert.NotEqual(dialog, ownerWindow);
            FolderPanelPlacement? viaOwner = LiveFolderPanelProbe.Instance.TryGetPlacement(ownerWindow);
            Assert.NotNull(viaOwner);
            Assert.Equal(dialog, viaOwner!.Value.DialogHwnd);
        }
        finally
        {
            Close(dialog);
            try { owner?.Join(TimeSpan.FromSeconds(3)); } catch { }
        }
    }

    private static IntPtr WaitOwnedDialog(string titlePart, TimeSpan timeout)
    {
        using var self = Process.GetCurrentProcess();
        uint pid = (uint)self.Id;
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || ClassOf(hwnd) != "#32770")
                    return true;
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint owner);
                if (owner != pid || Title(hwnd).Contains('?'))
                    return true;
                if (!Title(hwnd).Contains(titlePart, StringComparison.OrdinalIgnoreCase))
                    return true;
                found = hwnd;
                return false;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero)
                return found;
            Thread.Sleep(50);
        }
        return IntPtr.Zero;
    }

    private static void Close(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
            NativeMethods.PostMessage(hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);
    }

    private static string Title(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        return GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
    }

    private const uint WmClose = 0x0010;
    private const uint GwOwner = 4;

    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    private const uint MbOk = 0x0;
    private const uint MbIconInformation = 0x40;

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);
}
