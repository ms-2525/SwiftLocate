using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Proves the folder read on Notepad's Open window. The shell chain returns
/// empty across processes; the address band returns the folder Notepad is
/// showing. The file-name box is not eligible. Nothing here starts a search.
/// </summary>
[Collection("LiveDialogSerial")]
public sealed class FilePickerProbeLiveTests
{
    [Fact]
    [Trait("Category", "Live")]
    public void NotepadOpen_AddressBandIsTheShownFolder_FileNameBoxIsNotEligible()
    {
        var before = Process.GetProcessesByName("notepad").Select(p => p.Id).ToHashSet();
        string folder = Path.Combine(Path.GetTempPath(), "ets-picker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        IntPtr notepad = IntPtr.Zero;
        IntPtr dialog = IntPtr.Zero;
        uint notepadPid = 0;
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
            notepad = WaitForNotepad(before, TimeSpan.FromSeconds(15));
            Assert.True(notepad != IntPtr.Zero, "Notepad did not appear.");
            NativeMethods.GetWindowThreadProcessId(notepad, out notepadPid);
            Focus(notepad);
            SendCtrlO();
            dialog = WaitForDialog(notepadPid, TimeSpan.FromSeconds(10));
            Assert.True(dialog != IntPtr.Zero, "Notepad Open window did not appear.");
            var bandDeadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < bandDeadline && !FileDialogNavigator.HasAddressBand(dialog))
                Thread.Sleep(50);
            Assert.True(FileDialogNavigator.HasAddressBand(dialog), "Open window has no address band.");

            FilePickerFacts beforeList = FilePickerProbe.Observe(dialog);
            Assert.False(beforeList.FocusReadable && FilePickerEligibility.IsFileListFocus(
                beforeList.FocusControlId, beforeList.FocusClass, beforeList.FocusParentClass),
                "The file-name box must not count as the file list. Focus class="
                + beforeList.FocusClass + " id=" + beforeList.FocusControlId);
            Assert.False(FilePickerEligibility.IsEligible(beforeList));

            Assert.True(new FileDialogNavigator().TryNavigate(dialog, folder),
                "Could not move Notepad's Open window to the test folder.");
            Assert.True(NativeMethods.IsWindow(dialog), "The Open window closed while moving.");

            string read = string.Empty;
            var deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline)
            {
                read = FilePickerFolder.TryRead(dialog);
                if (string.Equals(read, folder, StringComparison.OrdinalIgnoreCase))
                    break;
                Thread.Sleep(100);
            }
            Assert.Equal(folder, read, ignoreCase: true);

            IntPtr defView = FindClass(dialog, "SHELLDLL_DefView");
            Assert.Equal(string.Empty, ShellWindowLocator.TryFolderFromDefView(defView));

            IntPtr list = FilePickerProbe.FindItemsView(dialog);
            Assert.NotEqual(IntPtr.Zero, list);
            Focus(list);
            FilePickerFacts onList = default;
            deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                onList = FilePickerProbe.Observe(dialog);
                if (FilePickerEligibility.IsEligible(onList))
                    break;
                Thread.Sleep(50);
            }
            Assert.True(FilePickerEligibility.IsEligible(onList),
                "File list was not eligible. class=" + onList.FocusClass
                + " parent=" + onList.FocusParentClass
                + " id=" + onList.FocusControlId
                + " kind=" + onList.Kind
                + " band=" + onList.AddressBandPresent);
            Assert.True(NativeMethods.IsWindow(dialog), "The Open window closed.");
        }
        finally
        {
            CloseDialog(dialog);
            if (notepadPid != 0)
            {
                try { Process.GetProcessById((int)notepadPid).Kill(); } catch { }
            }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    private static void Focus(IntPtr hwnd)
    {
        uint current = NativeMethods.GetCurrentThreadId();
        uint owner = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
        uint foreground = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
        NativeMethods.AttachThreadInput(current, foreground, true);
        NativeMethods.AttachThreadInput(current, owner, true);
        try
        {
            SetForegroundWindow(hwnd);
            NativeMethods.SetFocus(hwnd);
        }
        finally
        {
            NativeMethods.AttachThreadInput(current, owner, false);
            NativeMethods.AttachThreadInput(current, foreground, false);
        }
    }

    private static void SendCtrlO()
    {
        keybd_event(0x11, 0, 0, UIntPtr.Zero);
        keybd_event(0x4F, 0, 0, UIntPtr.Zero);
        keybd_event(0x4F, 0, 2, UIntPtr.Zero);
        keybd_event(0x11, 0, 2, UIntPtr.Zero);
    }

    private static IntPtr WaitForNotepad(HashSet<int> before, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || ClassOf(hwnd) != "Notepad")
                    return true;
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                if (before.Contains((int)pid))
                    return true;
                found = hwnd;
                return false;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero)
                return found;
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }

    private static IntPtr WaitForDialog(uint pid, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || ClassOf(hwnd) != "#32770")
                    return true;
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint owner);
                if (owner != pid)
                    return true;
                found = hwnd;
                return false;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero)
                return found;
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }

    private static IntPtr FindClass(IntPtr parent, string className)
    {
        IntPtr found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(parent, (hwnd, _) =>
        {
            if (found == IntPtr.Zero && ClassOf(hwnd) == className)
                found = hwnd;
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void CloseDialog(IntPtr dialog)
    {
        if (dialog == IntPtr.Zero)
            return;
        try
        {
            PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var cls = new StringBuilder(256);
        return GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
