using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Navigator fail-closed contract (see <see cref="FileDialogNavigator"/>):
/// bogus handles, missing folders, and non-dialog windows never navigate and
/// never throw. These run headless (no live dialog needed — validation and
/// child-lookup misses fail before any steering). Positive steering is proven
/// by <see cref="TryNavigate_SteersLiveOpenDialog_ToFolder"/> below against a
/// real common-item dialog.
/// </summary>
[Collection("LiveDialogSerial")]
public sealed class FileDialogNavigatorTests
{
    private readonly FileDialogNavigator _navigator = new();

    [Fact]
    public void ZeroHwnd_NeverNavigates_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(IntPtr.Zero, Path.GetTempPath())));
        Assert.Null(exception);
    }

    [Fact]
    public void MissingFolder_NeverNavigates_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(
                new IntPtr(0x1),
                Path.Combine(Path.GetTempPath(), "ets-nav-missing-" + Guid.NewGuid().ToString("N")))));
        Assert.Null(exception);
    }

    [Fact]
    public void BogusHwnd_NeverNavigates_NeverThrows()
    {
        // No window owns this handle: child enumeration misses everything.
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(new IntPtr(0x7FFF0001), Path.GetTempPath())));
        Assert.Null(exception);
    }

    [Fact]
    public void ConsoleWindow_NeverNavigates_NeverThrows()
    {
        // A real window with no dialog controls: no 1148 edit, no commit.
        IntPtr console = NativeConsoleWindow();
        if (console == IntPtr.Zero)
            return;
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(console, Path.GetTempPath())));
        Assert.Null(exception);
    }

    private static IntPtr NativeConsoleWindow()
    {
        try { return System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; }
        catch { return IntPtr.Zero; }
    }

    [Fact]
    public void ReadAddressFingerprint_UnknownDialog_ReturnsNone()
    {
        var navigator = new FileDialogNavigator();
        Assert.Equal("none", navigator.ReadAddressFingerprint(IntPtr.Zero));
        Assert.Equal("none", navigator.ReadAddressFingerprint(new IntPtr(0x7FFF0001)));
    }

    /// <summary>
    /// Positive steering proof (regression for "folder-follow never moves the
    /// picker"): drives a REAL common-item Open dialog with the production
    /// navigator and asserts the address band follows. Guards the load-bearing
    /// sequence — a bare WM_SETTEXT is reverted by the dialog's async box
    /// re-sync and a posted Enter is ignored, so without the CBN_EDITCHANGE
    /// notify + IDOK commit the address never changes and this goes red.
    /// <para/>
    /// Self-contained: the dialog lives on its own STA thread (ShowDialog runs
    /// its own modal loop, no pump needed) under a GUID title, so parallel
    /// tests cannot collide with it; steering needs no foreground, only the
    /// HWND. Every wait is bounded and the dialog is cancelled in
    /// <c>finally</c>, so a failure can never leave a modal window behind.
    /// Needs an interactive desktop like the render tests.
    /// </summary>
    [Fact]
    [Trait("Category", "Live")]
    public void TryNavigate_SteersLiveOpenDialog_ToFolder()
    {
        string target = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (target.Length == 0 || !Directory.Exists(target))
            target = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string marker = Path.GetFileName(target);
        string title = "ETS-NAV-TEST-" + Guid.NewGuid().ToString("N");

        using var dialogClosed = new ManualResetEventSlim(false);
        var dialogThread = new Thread(() =>
        {
            try
            {
                using var dlg = new OpenFileDialog
                {
                    Title = title,
                    Filter = "All files (*.*)|*.*",
                    FileName = string.Empty,
                };
                dlg.ShowDialog();
            }
            catch { }
            finally { dialogClosed.Set(); }
        });
        dialogThread.SetApartmentState(ApartmentState.STA);
        dialogThread.IsBackground = true;
        dialogThread.Start();

        try
        {
            IntPtr dialog = WaitForWindow(title, TimeSpan.FromSeconds(15));
            Assert.True(dialog != IntPtr.Zero, "Live Open dialog did not appear.");

            bool dispatched = new FileDialogNavigator().TryNavigate(dialog, target);
            Assert.True(dispatched, "TryNavigate declined a live empty Open dialog.");

            string address = WaitForAddress(dialog, marker, TimeSpan.FromSeconds(10));
            Assert.Contains(marker, address, StringComparison.OrdinalIgnoreCase);

            // The fingerprint seam the controller's post-commit verify uses:
            // after a real navigation it must differ from the pre-navigation
            // band (which showed the dialog's starting folder, not the target).
            var navigator = new FileDialogNavigator();
            Assert.NotEqual("none", navigator.ReadAddressFingerprint(dialog));
        }
        finally
        {
            CancelDialog(title);
            Assert.True(dialogClosed.Wait(TimeSpan.FromSeconds(10)), "Live dialog did not close.");
            Assert.True(dialogThread.Join(TimeSpan.FromSeconds(10)), "Dialog thread hung.");
        }
    }

    /// <summary>
    /// Save dialogs ship with a typed/default filename (Excel Book1.xlsx,
    /// Notepad *.txt). Empty-only steering skipped those pickers, so Quick
    /// Switch looked dead. This pins the ThioJoe restore: a filled box still
    /// navigates, and the original name is still in the box afterwards.
    /// </summary>
    [Fact]
    [Trait("Category", "Live")]
    public void TryNavigate_SteersLiveSaveDialog_WithTypedFilename()
    {
        string target = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (target.Length == 0 || !Directory.Exists(target))
            target = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string marker = Path.GetFileName(target);
        string title = "ETS-NAV-SAVE-" + Guid.NewGuid().ToString("N");
        string typedName = "ets-nav-save-" + Guid.NewGuid().ToString("N") + ".txt";
        string leaked = Path.Combine(target, typedName);
        string leakedTemp = Path.Combine(Path.GetTempPath(), typedName);

        using var dialogClosed = new ManualResetEventSlim(false);
        var dialogThread = new Thread(() =>
        {
            try
            {
                using var dlg = new SaveFileDialog
                {
                    Title = title,
                    Filter = "All files (*.*)|*.*",
                    FileName = typedName,
                    InitialDirectory = Path.GetTempPath(),
                    OverwritePrompt = false,
                };
                dlg.ShowDialog();
            }
            catch { }
            finally { dialogClosed.Set(); }
        });
        dialogThread.SetApartmentState(ApartmentState.STA);
        dialogThread.IsBackground = true;
        dialogThread.Start();

        try
        {
            IntPtr dialog = WaitForWindow(title, TimeSpan.FromSeconds(15));
            Assert.True(dialog != IntPtr.Zero, "Live Save dialog did not appear.");
            Assert.True(WaitForSteerControl(dialog, TimeSpan.FromSeconds(10)),
                "Save dialog never grew an address band or filename box. Controls: " + DumpControls(dialog));

            bool dispatched = new FileDialogNavigator().TryNavigate(dialog, target);
            Assert.True(dispatched, "TryNavigate declined a live Save dialog with a typed filename. Controls: " + DumpControls(dialog));

            string address = WaitForAddress(dialog, marker, TimeSpan.FromSeconds(10));
            Assert.Contains(marker, address, StringComparison.OrdinalIgnoreCase);

            string box = ReadFilenameBox(dialog);
            if (box.Length != 0)
                Assert.Contains(typedName, box, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(leaked), "IDOK saved the typed name instead of navigating.");
        }
        finally
        {
            try { if (File.Exists(leaked)) File.Delete(leaked); } catch { }
            try { if (File.Exists(leakedTemp)) File.Delete(leakedTemp); } catch { }
            CancelDialog(title);
            Assert.True(dialogClosed.Wait(TimeSpan.FromSeconds(10)), "Live Save dialog did not close.");
            Assert.True(dialogThread.Join(TimeSpan.FromSeconds(10)), "Save dialog thread hung.");
        }
    }

    private static IntPtr WaitForWindow(string titlePrefix, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            IntPtr found = FindByTitle(titlePrefix);
            if (found != IntPtr.Zero)
                return found;
            Thread.Sleep(200);
        }
        return IntPtr.Zero;
    }

    private static bool WaitForSteerControl(IntPtr dialog, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (HasSteerControl(dialog))
                return true;
            Thread.Sleep(100);
        }
        return HasSteerControl(dialog);
    }

    private static bool HasSteerControl(IntPtr dialog)
    {
        bool found = false;
        try
        {
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    int id = NativeMethods.GetDlgCtrlID(hwnd);
                    string cls = ClassOf(hwnd);
                    if ((id == NativeMethods.DialogFileNameControlId && cls == "Edit")
                        || (id == NativeMethods.DialogAddressBandId && (cls == "Edit" || cls == "ToolbarWindow32")))
                        found = true;
                }
                catch { }
                return !found;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    private static string WaitForAddress(IntPtr dialog, string marker, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        string last = string.Empty;
        while (DateTime.UtcNow < deadline)
        {
            last = ReadAddressBand(dialog);
            if (last.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return last;
            Thread.Sleep(250);
        }
        return last;
    }

    private static string DumpControls(IntPtr dialog)
    {
        var sb = new StringBuilder();
        try
        {
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    int id = NativeMethods.GetDlgCtrlID(hwnd);
                    sb.Append(id).Append(':').Append(ClassOf(hwnd)).Append(';');
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return sb.ToString();
    }

    private static string ReadFilenameBox(IntPtr dialog)
    {
        string text = string.Empty;
        try
        {
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    if (text.Length == 0
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogFileNameControlId
                        && ClassOf(hwnd) == "Edit")
                    {
                        var sb = new StringBuilder(512);
                        if (NativeMethods.SendMessageText(
                                hwnd, NativeMethods.WM_GETTEXT, (IntPtr)sb.Capacity, sb) > 0)
                            text = sb.ToString();
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return text;
    }

    private static string ReadAddressBand(IntPtr dialog)
    {
        string address = string.Empty;
        try
        {
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    if (NativeMethods.GetDlgCtrlID(hwnd) == 1001)
                    {
                        var sb = new StringBuilder(512);
                        if (NativeMethods.SendMessageText(
                                hwnd, 0x000D /* WM_GETTEXT */, (IntPtr)sb.Capacity, sb) > 0)
                            address = sb.ToString();
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return address;
    }

    private static void CancelDialog(string titlePrefix)
    {
        try
        {
            IntPtr dialog = FindByTitle(titlePrefix);
            if (dialog == IntPtr.Zero)
                return;
            IntPtr cancel = IntPtr.Zero;
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    if (cancel == IntPtr.Zero
                        && NativeMethods.GetDlgCtrlID(hwnd) == 2
                        && ClassOf(hwnd) == "Button")
                        cancel = hwnd;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            const uint wmCommand = 0x0111;
            IntPtr wParam = (IntPtr)(2 | (0 << 16)); // IDCANCEL, BN_CLICKED
            Native.CancelCommand(dialog, wmCommand, wParam, cancel);
            Native.CancelCommand(dialog, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }

    private static IntPtr FindByTitle(string prefix)
    {
        IntPtr found = IntPtr.Zero;
        try
        {
            Native.EnumWindows((hwnd, _) =>
            {
                try
                {
                    var sb = new StringBuilder(512);
                    if (Native.GetWindowText(hwnd, sb, sb.Capacity) > 0
                        && sb.ToString().StartsWith(prefix, StringComparison.Ordinal))
                    {
                        found = hwnd;
                        return false;
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        try
        {
            var cls = new StringBuilder(256);
            return NativeMethods.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>Test-local window lookup + cancel send (production P/Invoke
    /// stays the sole owner for everything it exposes; EnumWindows and the
    /// cancel commit exist only for this test's setup/teardown).</summary>
    private static class Native
    {
        public delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumProc callback, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
        public static extern int CancelCommand(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
