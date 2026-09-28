using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Notepad Open writes the file name and presses Open. Notepad Save writes
/// the file name and presses Save. A folder steps in and does not press
/// the button.
/// </summary>
[Collection("LiveDialogSerial")]
public sealed class FilePickerPlaceLiveTests
{
    [Fact]
    [Trait("Category", "Live")]
    public void NotepadOpen_FileIsHighlighted_AndTheWindowStaysOpen()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ets-place-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string alpha = Path.Combine(folder, "alpha-proof.txt");
        string zulu = Path.Combine(folder, "zulu-other.txt");
        File.WriteAllText(alpha, "x");
        File.WriteAllText(zulu, "y");
        var before = NotepadWindows();
        var beforePids = Process.GetProcessesByName("notepad").Select(p => p.Id).ToHashSet();
        IntPtr notepad = IntPtr.Zero;
        IntPtr dialog = IntPtr.Zero;
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
            notepad = WaitNew(before, TimeSpan.FromSeconds(15));
            Assert.NotEqual(IntPtr.Zero, notepad);
            NativeMethods.GetWindowThreadProcessId(notepad, out uint pid);
            dialog = OpenDialog(notepad, pid, 0x4F, "Open");
            Assert.NotEqual(IntPtr.Zero, dialog);
            var nav = new FileDialogNavigator();
            Assert.True(nav.TryNavigate(dialog, folder), "Could not open the test folder.");
            Assert.True(NativeMethods.IsWindow(dialog));

            Assert.True(nav.TryReserve(dialog));
            Assert.False(nav.TryPlace(dialog, alpha, false), "A second write ran while one was already in progress.");
            Assert.False(nav.TryPlaceReserved(dialog, Path.Combine(folder, "missing-proof.txt"), false));
            Assert.NotEqual("alpha-proof.txt", ReadFileName(dialog));

            Focus(notepad);
            Thread.Sleep(200);
            if (NativeMethods.GetForegroundWindow() == notepad)
            {
                Assert.False(nav.TryPlace(dialog, alpha, false), "A background Open window accepted a file.");
                Assert.NotEqual("alpha-proof.txt", ReadFileName(dialog));
            }

            Focus(dialog);
            IntPtr list = FilePickerProbe.FindItemsView(dialog);
            Focus(list);
            // A letter already sitting in the list must not steer the highlight
            // onto a different file. 'z' alone would choose zulu-other.txt.
            NativeMethods.PostMessage(list, NativeMethods.WM_KEYDOWN, (IntPtr)0x5A, (IntPtr)0x00000001);
            NativeMethods.PostMessage(list, NativeMethods.WM_KEYUP, (IntPtr)0x5A, unchecked((IntPtr)(nint)unchecked((int)0xC0000001)));
            Assert.True(nav.TryPlace(dialog, alpha, false), "Open did not accept the file.");
            Assert.True(
                WaitUntil(
                    () => !NativeMethods.IsWindow(dialog)
                        && Title(notepad).Contains("alpha-proof", StringComparison.OrdinalIgnoreCase),
                    TimeSpan.FromSeconds(6)),
                "Open did not open alpha-proof.txt.");
            Assert.DoesNotContain("zulu-other", Title(notepad), StringComparison.OrdinalIgnoreCase);
            Assert.Equal("x", File.ReadAllText(alpha));
            KillIfNew(notepad, beforePids);
            notepad = IntPtr.Zero;
        }
        finally
        {
            Close(dialog);
            Close(notepad);
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    [Fact]
    [Trait("Category", "Live")]
    public void OwnedOpenDialog_HighlightShowsTheFile_AndAFolderReturnsToTheList()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ets-place-" + Guid.NewGuid().ToString("N"));
        string inner = Path.Combine(folder, "inner");
        Directory.CreateDirectory(inner);
        string alpha = Path.Combine(folder, "alpha-proof.txt");
        File.WriteAllText(alpha, "x");
        IntPtr dialog = IntPtr.Zero;
        Thread? owner = null;
        try
        {
            owner = new Thread(() =>
            {
                using var picker = new System.Windows.Forms.OpenFileDialog
                {
                    InitialDirectory = folder,
                    Title = "Open",
                    CheckFileExists = false,
                    DereferenceLinks = false
                };
                try { picker.ShowDialog(); } catch { }
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.IsBackground = true;
            owner.Start();
            dialog = WaitOwnedDialog(TimeSpan.FromSeconds(10));
            Assert.NotEqual(IntPtr.Zero, dialog);
            var nav = new FileDialogNavigator();
            Focus(dialog);
            Assert.True(nav.TryHighlight(dialog, alpha));
            Assert.True(
                WaitUntil(
                    () => FileNameIs(dialog, "alpha-proof.txt") || SelectionIs(dialog, "alpha-proof.txt"),
                    TimeSpan.FromSeconds(4)),
                "The file list did not show alpha-proof.txt.");
            Assert.Equal("Open", Title(dialog));
            Focus(dialog);
            Assert.True(nav.TryPlace(dialog, inner, true), "The dialog did not step into the folder.");
            Assert.True(
                FilePickerProbe.FocusIsItemsView(dialog),
                "After stepping into a folder the file list did not keep the keyboard.");
            Assert.True(NativeMethods.IsWindow(dialog));
            Assert.Equal("x", File.ReadAllText(alpha));
        }
        finally
        {
            Close(dialog);
            try { owner?.Join(TimeSpan.FromSeconds(3)); } catch { }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    /// <summary>
    /// Up/Down regression: two back-to-back highlight paints (the popup
    /// moving from one row to the next) must each land in the dialog list —
    /// the second move must not leave the first file showing. Serialized
    /// through <see cref="FileDialogNavigator.ApplyHighlight"/> completion,
    /// exactly like the production mirror queue (which never starts the
    /// next row until the paint reports finished).
    /// </summary>
    [Fact]
    [Trait("Category", "Live")]
    public void OwnedOpenDialog_ConsecutiveHighlightsFollowEachMove()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ets-place-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string alpha = Path.Combine(folder, "alpha-proof.txt");
        string beta = Path.Combine(folder, "beta-proof.txt");
        File.WriteAllText(alpha, "x");
        File.WriteAllText(beta, "y");
        IntPtr dialog = IntPtr.Zero;
        Thread? owner = null;
        try
        {
            owner = new Thread(() =>
            {
                using var picker = new System.Windows.Forms.OpenFileDialog
                {
                    InitialDirectory = folder,
                    Title = "Open",
                    CheckFileExists = false,
                    DereferenceLinks = false
                };
                try { picker.ShowDialog(); } catch { }
            });
            owner.SetApartmentState(ApartmentState.STA);
            owner.IsBackground = true;
            owner.Start();
            dialog = WaitOwnedDialog(TimeSpan.FromSeconds(10));
            Assert.NotEqual(IntPtr.Zero, dialog);
            var nav = new FileDialogNavigator();
            Focus(dialog);
            using (var painted = new ManualResetEventSlim())
            {
                nav.ApplyHighlight(dialog, alpha, () => painted.Set());
                Assert.True(painted.Wait(TimeSpan.FromSeconds(10)), "The first paint never finished.");
            }
            Assert.True(
                WaitUntil(
                    () => FileNameIs(dialog, "alpha-proof.txt") || SelectionIs(dialog, "alpha-proof.txt"),
                    TimeSpan.FromSeconds(4)),
                "The file list did not show alpha-proof.txt.");
            using (var painted = new ManualResetEventSlim())
            {
                nav.ApplyHighlight(dialog, beta, () => painted.Set());
                Assert.True(painted.Wait(TimeSpan.FromSeconds(10)), "The second paint never finished.");
            }
            Assert.True(
                WaitUntil(
                    () => FileNameIs(dialog, "beta-proof.txt") || SelectionIs(dialog, "beta-proof.txt"),
                    TimeSpan.FromSeconds(4)),
                "The file list did not follow the move to beta-proof.txt.");
            Assert.Equal("Open", Title(dialog));
            Assert.True(NativeMethods.IsWindow(dialog));
        }
        finally
        {
            Close(dialog);
            try { owner?.Join(TimeSpan.FromSeconds(3)); } catch { }
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    [Fact]
    [Trait("Category", "Live")]
    public void NotepadSave_FileNameIsWritten_AndAFolderLeavesItAlone()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ets-place-" + Guid.NewGuid().ToString("N"));
        string inner = Path.Combine(folder, "inner");
        Directory.CreateDirectory(inner);
        string alpha = Path.Combine(folder, "alpha-proof.txt");
        File.WriteAllText(alpha, "x");
        var before = NotepadWindows();
        var beforePids = Process.GetProcessesByName("notepad").Select(p => p.Id).ToHashSet();
        IntPtr notepad = IntPtr.Zero;
        IntPtr dialog = IntPtr.Zero;
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = true });
            notepad = WaitNew(before, TimeSpan.FromSeconds(15));
            Assert.NotEqual(IntPtr.Zero, notepad);
            NativeMethods.GetWindowThreadProcessId(notepad, out uint pid);
            dialog = OpenDialog(notepad, pid, 0x53, "Save");
            Assert.NotEqual(IntPtr.Zero, dialog);
            var nav = new FileDialogNavigator();
            Focus(dialog);
            Assert.True(nav.TryNavigate(dialog, folder), "Could not open the test folder in Save.");
            Focus(dialog);
            Assert.True(nav.TryPlace(dialog, inner, true), "Save did not step into the folder.");
            Assert.True(
                FilePickerProbe.FocusIsItemsView(dialog),
                "After stepping into a folder the file list did not keep the keyboard.");
            Assert.Contains("inner", ReadToolbar(dialog), StringComparison.OrdinalIgnoreCase);
            Assert.True(NativeMethods.IsWindow(dialog));
            Assert.Equal(IntPtr.Zero, WaitExtraWindow(pid, notepad, dialog, TimeSpan.FromMilliseconds(400)));

            Focus(dialog);
            Assert.True(nav.TryPlace(dialog, alpha, false), "Save did not accept the file.");
            IntPtr confirm = WaitExtraWindow(pid, notepad, dialog, TimeSpan.FromSeconds(5));
            if (confirm != IntPtr.Zero)
                Decline(confirm);
            Assert.True(
                confirm != IntPtr.Zero || !NativeMethods.IsWindow(dialog),
                "Save did not press the button.");
            Assert.Equal("x", File.ReadAllText(alpha));
            KillIfNew(notepad, beforePids);
            notepad = IntPtr.Zero;
        }
        finally
        {
            Close(dialog);
            Close(notepad);
            try { Directory.Delete(folder, true); } catch { }
        }
    }

    private static IntPtr WaitOwnedDialog(TimeSpan timeout)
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
                if (!Title(hwnd).Contains("Open", StringComparison.OrdinalIgnoreCase))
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

    private static IntPtr OpenDialog(IntPtr notepad, uint pid, byte chord, string titlePart)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            Focus(notepad);
            Thread.Sleep(300);
            keybd_event(0x11, 0, 0, UIntPtr.Zero);
            keybd_event(chord, 0, 0, UIntPtr.Zero);
            keybd_event(chord, 0, 2, UIntPtr.Zero);
            keybd_event(0x11, 0, 2, UIntPtr.Zero);
            IntPtr dialog = WaitDialog(pid, titlePart, TimeSpan.FromSeconds(4));
            if (dialog != IntPtr.Zero)
                return dialog;
        }
        return IntPtr.Zero;
    }

    private static bool FileNameIs(IntPtr dialog, string name) =>
        string.Equals(ReadFileName(dialog), name, StringComparison.OrdinalIgnoreCase);

    private static bool SelectionIs(IntPtr dialog, string name)
    {
        try
        {
            IntPtr list = FilePickerProbe.FindItemsView(dialog);
            if (list == IntPtr.Zero)
                return false;
            AutomationElement? view = AutomationElement.FromHandle(list);
            if (view is null
                || !view.TryGetCurrentPattern(SelectionPattern.Pattern, out object? pattern)
                || pattern is not SelectionPattern selection)
                return false;
            foreach (AutomationElement item in selection.Current.GetSelection())
            {
                if (DialogListHighlight.ItemNameMatches(item.Current.Name, name))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool WaitUntil(Func<bool> ready, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            if (ready())
                return true;
            Thread.Sleep(40);
        }
        return ready();
    }

    private static string ReadFileName(IntPtr dialog)
    {
        IntPtr edit = Find(dialog, NativeMethods.DialogFileNameControlId, "Edit");
        if (edit == IntPtr.Zero)
            edit = Find(dialog, NativeMethods.DialogAddressBandId, "Edit");
        return ReadText(edit);
    }

    private static string ReadToolbar(IntPtr dialog) =>
        ReadText(Find(dialog, NativeMethods.DialogAddressBandId, "ToolbarWindow32"));

    private static string ReadText(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return string.Empty;
        var sb = new StringBuilder(1024);
        NativeMethods.SendMessageText(hwnd, NativeMethods.WM_GETTEXT, (IntPtr)sb.Capacity, sb);
        return sb.ToString();
    }

    private static IntPtr Find(IntPtr parent, int id, string className)
    {
        IntPtr found = IntPtr.Zero;
        if (parent == IntPtr.Zero)
            return found;
        NativeMethods.EnumChildWindows(parent, (hwnd, _) =>
        {
            if (found == IntPtr.Zero && NativeMethods.GetDlgCtrlID(hwnd) == id && ClassOf(hwnd) == className)
                found = hwnd;
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static void KillIfNew(IntPtr notepad, HashSet<int> beforePids)
    {
        NativeMethods.GetWindowThreadProcessId(notepad, out uint pid);
        if (pid != 0 && !beforePids.Contains((int)pid))
        {
            try { Process.GetProcessById((int)pid).Kill(); } catch { }
        }
    }

    private static List<IntPtr> NotepadWindows()
    {
        var list = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd) && ClassOf(hwnd) == "Notepad")
                list.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static IntPtr WaitNew(List<IntPtr> before, TimeSpan timeout)
    {
        var known = before.ToHashSet();
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            foreach (IntPtr hwnd in NotepadWindows())
            {
                if (!known.Contains(hwnd))
                    return hwnd;
            }
            Thread.Sleep(100);
        }
        return IntPtr.Zero;
    }

    // A Save of a file that is already there asks before replacing it. That
    // question is another window of Notepad, not the Save window itself.
    private static IntPtr WaitExtraWindow(uint pid, IntPtr notepad, IntPtr saveDialog, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow.Add(timeout);
        while (DateTime.UtcNow < deadline)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || hwnd == notepad || hwnd == saveDialog)
                    return true;
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint owner);
                if (owner != pid)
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

    private static IntPtr WaitDialog(uint pid, string titlePart, TimeSpan timeout)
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
                if (owner != pid || Title(hwnd).Contains('?'))
                    return true;
                if (!Title(hwnd).Contains(titlePart, StringComparison.OrdinalIgnoreCase))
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

    private static void Focus(IntPtr hwnd)
    {
        uint current = NativeMethods.GetCurrentThreadId();
        uint owner = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
        uint foreground = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
        NativeMethods.AttachThreadInput(current, foreground, true);
        NativeMethods.AttachThreadInput(current, owner, true);
        try
        {
            NativeMethods.SetForegroundWindow(hwnd);
            NativeMethods.SetFocus(hwnd);
        }
        finally
        {
            NativeMethods.AttachThreadInput(current, owner, false);
            NativeMethods.AttachThreadInput(current, foreground, false);
        }
    }

    // No on a classic message box, and the same No on a task dialog.
    private static void Decline(IntPtr question)
    {
        IntPtr no = NativeMethods.GetDlgItem(question, 7);
        if (no != IntPtr.Zero)
            PostMessage(no, NativeMethods.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
        PostMessage(question, 0x0466, (IntPtr)7, IntPtr.Zero);
    }

    private static void Close(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
            PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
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

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
