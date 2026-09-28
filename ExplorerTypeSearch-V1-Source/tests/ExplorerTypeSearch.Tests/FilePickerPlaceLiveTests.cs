using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Live proof on an Open window OWNED BY THIS PROCESS (a WinForms
/// OpenFileDialog on an STA thread): highlighting shows the file, a folder
/// steps in, and consecutive highlights each land. The dialog is ours, so
/// nothing here sends a keystroke to another application and no foreground
/// theft can reach the owner's desktop beyond this dialog itself.
/// <para/>
/// Replaces the former Notepad-driven tests (2026-09-28): they typed real
/// Ctrl+O / Ctrl+S keystrokes system-wide, which could land in whatever
/// application the owner had focused — the "tests make other apps weird"
/// report. Their contracts are already pinned headlessly by
/// <see cref="DialogPlacePolicyTests"/> (refuse/commit/navigate),
/// <see cref="FilePickerPlaceControllerTests"/> (orchestration) and the
/// baseline gates in <see cref="FileDialogNavigatorTests"/>.
/// </summary>
[Collection("LiveDialogSerial")]
public sealed class FilePickerPlaceLiveTests
{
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
}
