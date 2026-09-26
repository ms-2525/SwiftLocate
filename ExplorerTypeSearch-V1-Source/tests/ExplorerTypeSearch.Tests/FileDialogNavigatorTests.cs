using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

// Live modal system dialogs steal machine foreground while open: nothing
// else may run concurrently (foreground/focus-sensitive suites flaked — one
// failure in 599, then a host crash — when they did).
[CollectionDefinition("LiveDialogSerial", DisableParallelization = true)]
public sealed class LiveDialogSerialCollection;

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
    public void SendMessageText_ZeroHwnd_ReturnsZero_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(0, NativeMethods.SendMessageText(
                IntPtr.Zero, NativeMethods.WM_GETTEXT, (IntPtr)16, new StringBuilder(16))));
        Assert.Null(exception);
    }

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
        // A real window with no dialog controls: no address band. Testhost
        // often has no main window — desktop is a live HWND that is not a picker.
        IntPtr hwnd = NativeConsoleWindow();
        if (hwnd == IntPtr.Zero)
            hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            hwnd = new IntPtr(0x7FFF0001);
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(hwnd, Path.GetTempPath())));
        Assert.Null(exception);
    }

    private static IntPtr NativeConsoleWindow()
    {
        try { return System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; }
        catch { return IntPtr.Zero; }
    }

    [Fact]
    public void HasAddressBand_ZeroHwnd_IsFalse_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(FileDialogNavigator.HasAddressBand(IntPtr.Zero)));
        Assert.Null(exception);
    }

    [Fact]
    public void ReadKind_ZeroHwnd_IsUnknown_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(FileDialogKind.Unknown, FileDialogNavigator.ReadKind(IntPtr.Zero)));
        Assert.Null(exception);
    }

    [Fact]
    public void ReadAddressFingerprint_UnknownDialog_ReturnsNone()
    {
        var navigator = new FileDialogNavigator();
        Assert.Equal("none", navigator.ReadAddressFingerprint(IntPtr.Zero));
        Assert.Equal("none", navigator.ReadAddressFingerprint(new IntPtr(0x7FFF0001)));
    }

    /// <summary>
    /// Cheap Enter gate (see <see cref="FileDialogNavigator.AddressBarOwnsFocus"/>):
    /// only the expanded address band (41477) may receive Enter. Filename
    /// and IDOK/Save never pass — that Enter would commit a file.
    /// </summary>
    [Theory]
    [InlineData(41477, "Edit", true)]
    [InlineData(41477, "ComboBox", true)]
    [InlineData(41477, "ComboBoxEx32", true)]
    [InlineData(1148, "Edit", false)]
    [InlineData(1148, "ComboBox", false)]
    [InlineData(1001, "Edit", false)]
    [InlineData(1001, "ToolbarWindow32", false)]
    [InlineData(1, "Button", false)]
    [InlineData(2, "Button", false)]
    [InlineData(41477, "Button", false)]
    [InlineData(41477, "", false)]
    [InlineData(0, "Edit", false)]
    public void AddressBarOwnsFocus_OnlyExpandedAddressBand(int id, string cls, bool allowed)
    {
        Assert.Equal(allowed, FileDialogNavigator.AddressBarOwnsFocus(id, cls));
    }

    [Fact]
    public void AddressBarOwnsFocus_NullClass_NeverAllows()
    {
        Assert.False(FileDialogNavigator.AddressBarOwnsFocus(41477, null));
    }

    /// <summary>
    /// Cheap denylist for SETTEXT / notify / Enter: filename and IDOK/Save
    /// are never programmable. Address 41477 is never in this list.
    /// </summary>
    [Theory]
    [InlineData(1148, "Edit", true)]
    [InlineData(1148, "ComboBox", true)]
    [InlineData(1001, "Edit", true)]
    [InlineData(1001, "ToolbarWindow32", false)]
    [InlineData(1, "Button", true)]
    [InlineData(2, "Button", false)]
    [InlineData(41477, "Edit", false)]
    [InlineData(41477, "ComboBox", false)]
    [InlineData(0, "Edit", false)]
    public void IsUnsafeCommitControl_FilenameAndSaveOnly(int id, string cls, bool unsafeCommit)
    {
        Assert.Equal(unsafeCommit, FileDialogNavigator.IsUnsafeCommitControl(id, cls));
    }

    /// <summary>
    /// Positive steering proof (regression for "folder-follow never moves the
    /// picker"): drives a REAL common-item Open dialog with the production
    /// navigator and asserts the address band follows. Guards the load-bearing
    /// sequence — a bare WM_SETTEXT is reverted by the dialog's async re-sync
    /// and a posted Enter is ignored, so without the CBN_EDITCHANGE notify +
    /// address-bar Enter the address never changes and this goes red.
    /// <para/>
    /// Self-contained: the dialog lives on its own STA thread (ShowDialog runs
    /// its own modal loop, no pump needed) under a GUID title, so parallel
    /// tests cannot collide with it. Alt+D is posted at the picker HWND
    /// (not global SendKeys). Every wait is bounded and the dialog is
    /// cancelled in <c>finally</c>, so a failure can never leave a modal
    /// window behind. Needs an interactive desktop like the render tests.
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
                    InitialDirectory = Path.GetTempPath(),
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
            Assert.True(WaitForSteerControl(dialog, TimeSpan.FromSeconds(10)),
                "Open dialog never grew an address band. Controls: " + DumpControls(dialog));
            ActivateDialog(dialog);

            bool dispatched = new FileDialogNavigator().TryNavigate(dialog, target);
            Assert.True(dispatched, "TryNavigate declined a live empty Open dialog. Controls: " + DumpControls(dialog));
            Assert.True(NativeMethods.IsWindow(dialog), "Open dialog closed after steer — a file was opened.");
            Assert.False(dialogClosed.IsSet, "Open dialog's ShowDialog returned after steer — a file was opened.");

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
            CloseLiveDialog(title, dialogClosed, dialogThread);
        }
    }

    /// <summary>
    /// Save dialogs ship with a typed/default filename (Excel Book1.xlsx,
    /// Notepad *.txt). Steering goes through the address bar only, so a
    /// filled box still navigates, the original name is untouched, IDOK is
    /// never sent, and the dialog STAYS OPEN (a second Enter would Save and
    /// close it). A second steer (Explorer switch-back) must also not Save.
    /// </summary>
    [Fact]
    [Trait("Category", "Live")]
    public void TryNavigate_SteersLiveSaveDialog_WithTypedFilename()
    {
        string dirA = Path.Combine(Path.GetTempPath(), "ets-nav-a-" + Guid.NewGuid().ToString("N"));
        string dirB = Path.Combine(Path.GetTempPath(), "ets-nav-b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        string markerA = Path.GetFileName(dirA);
        string markerB = Path.GetFileName(dirB);
        string title = "ETS-NAV-SAVE-" + Guid.NewGuid().ToString("N");
        string typedName = "ets-nav-save-" + Guid.NewGuid().ToString("N") + ".txt";
        string leakedA = Path.Combine(dirA, typedName);
        string leakedB = Path.Combine(dirB, typedName);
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
                    InitialDirectory = dirA,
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
            ActivateDialog(dialog);

            var navigator = new FileDialogNavigator();
            bool first = navigator.TryNavigate(dialog, dirB);
            Assert.True(first, "TryNavigate declined a live Save dialog with a typed filename. Controls: " + DumpControls(dialog));

            Assert.True(NativeMethods.IsWindow(dialog), "Save dialog closed after the first steer — the file was saved.");
            Assert.False(dialogClosed.IsSet, "Save dialog's ShowDialog returned after the first steer — the file was saved.");

            string addressB = WaitForAddress(dialog, markerB, TimeSpan.FromSeconds(10));
            Assert.Contains(markerB, addressB, StringComparison.OrdinalIgnoreCase);

            string box = WaitForFilenameRestored(dialog, typedName, TimeSpan.FromSeconds(8));
            if (box.Length != 0)
                Assert.Contains(typedName, box, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(leakedA), "First steer saved the typed name into the starting folder.");
            Assert.False(File.Exists(leakedB), "First steer saved the typed name into the target folder.");

            // Switch-back: a second steer must not fire a leftover Enter
            // into the filename box (that is Save).
            ActivateDialog(dialog);
            bool second = navigator.TryNavigate(dialog, dirA);
            Assert.True(second, "Second TryNavigate declined a live Save dialog. Controls: " + DumpControls(dialog));
            Assert.True(NativeMethods.IsWindow(dialog), "Save dialog closed after the second steer — the file was saved.");
            Assert.False(dialogClosed.IsSet, "Save dialog's ShowDialog returned after the second steer — the file was saved.");

            string addressA = WaitForAddress(dialog, markerA, TimeSpan.FromSeconds(10));
            Assert.Contains(markerA, addressA, StringComparison.OrdinalIgnoreCase);
            Thread.Sleep(500);
            Assert.False(File.Exists(leakedA), "Second steer saved the typed name into folder A.");
            Assert.False(File.Exists(leakedB), "Second steer saved the typed name into folder B.");
            Assert.False(File.Exists(leakedTemp), "Steering saved the typed name into Temp.");
            Assert.True(NativeMethods.IsWindow(dialog), "Save dialog closed after the settle wait — a delayed Save fired.");
        }
        finally
        {
            try { if (File.Exists(leakedA)) File.Delete(leakedA); } catch { }
            try { if (File.Exists(leakedB)) File.Delete(leakedB); } catch { }
            try { if (File.Exists(leakedTemp)) File.Delete(leakedTemp); } catch { }
            try { if (Directory.Exists(dirA)) Directory.Delete(dirA, true); } catch { }
            try { if (Directory.Exists(dirB)) Directory.Delete(dirB, true); } catch { }
            CloseLiveDialog(title, dialogClosed, dialogThread);
        }
    }

    /// <summary>
    /// Open dialogs with a pre-filled filename still steer through the
    /// address bar: the picker navigates and the typed text is left alone.
    /// Pins the non-empty-Open cell of the steering matrix (Open-empty and
    /// Save-typed are covered by the neighboring tests).
    /// </summary>
    [Fact]
    [Trait("Category", "Live")]
    public void TryNavigate_SteersLiveOpenDialog_WithTypedFilename()
    {
        string target = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (target.Length == 0 || !Directory.Exists(target))
            target = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string marker = Path.GetFileName(target);
        string title = "ETS-NAV-OPEN-" + Guid.NewGuid().ToString("N");
        // Realistic pre-filled Open state: an EXISTING file (a nonexistent
        // name parks the dialog in a CheckFileExists error state that fights
        // any navigation — that corner is the dialog's own validation, not
        // our steering contract, which only ever commits existing folders).
        string probeFile = Path.Combine(
            Path.GetTempPath(), "ets-nav-open-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(probeFile, "ets");
        string typedName = Path.GetFileName(probeFile);

        using var dialogClosed = new ManualResetEventSlim(false);
        var dialogThread = new Thread(() =>
        {
            try
            {
                using var dlg = new OpenFileDialog
                {
                    Title = title,
                    Filter = "All files (*.*)|*.*",
                    FileName = typedName,
                    InitialDirectory = Path.GetTempPath(),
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
            Assert.True(WaitForSteerControl(dialog, TimeSpan.FromSeconds(10)),
                "Open dialog never grew an address band or filename box. Controls: " + DumpControls(dialog));
            // Settle gate: the prefill lands asynchronously (view selection
            // of the existing file); steering before the box shows it races
            // dialog init and the commit is swallowed. Production never hits
            // this — it steers long-open pickers on foreground return.
            Assert.True(WaitForFilenamePrefill(dialog, typedName, TimeSpan.FromSeconds(10)),
                "Open dialog never showed its pre-filled filename. Box: '" + ReadFilenameBox(dialog) + "'");
            ActivateDialog(dialog);

            bool dispatched = new FileDialogNavigator().TryNavigate(dialog, target);
            Assert.True(dispatched, "TryNavigate declined a live Open dialog with a typed filename. Controls: " + DumpControls(dialog));
            Assert.True(NativeMethods.IsWindow(dialog), "Open dialog closed after steer — the typed file was opened.");
            Assert.False(dialogClosed.IsSet, "Open dialog's ShowDialog returned after steer — the typed file was opened.");

            string address = WaitForAddress(dialog, marker, TimeSpan.FromSeconds(10));
            Assert.Contains(marker, address, StringComparison.OrdinalIgnoreCase);

            string box = WaitForFilenameRestored(dialog, typedName, TimeSpan.FromSeconds(8));
            Assert.Contains(typedName, box, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { if (File.Exists(probeFile)) File.Delete(probeFile); } catch { }
            CloseLiveDialog(title, dialogClosed, dialogThread);
        }
    }

    // Production refuses to send Alt+D/Enter unless the picker is the OS
    // foreground window (a background Save dialog treats Enter as Save).
    // Live tests own the dialog HWND and must raise it themselves.
    private static bool ActivateDialog(IntPtr dialog)
    {
        try
        {
            Native.ShowWindow(dialog, 9); // SW_RESTORE
            Native.SetForegroundWindow(dialog);
            var deadline = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < deadline)
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == dialog || NativeMethods.GetRootWindow(fg) == dialog)
                    return true;
                Native.SetForegroundWindow(dialog);
                Thread.Sleep(50);
            }
            IntPtr last = NativeMethods.GetForegroundWindow();
            return last == dialog || NativeMethods.GetRootWindow(last) == dialog;
        }
        catch
        {
            return false;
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
                    // Address band only: a 1001 Edit is the filename box on
                    // modern Save dialogs, not a steer control.
                    if ((id == NativeMethods.DialogAddressBandId && cls == "ToolbarWindow32")
                        || (id == 41477 && cls == "Edit"))
                        found = true;
                }
                catch { }
                return !found;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    private static bool WaitForFilenamePrefill(IntPtr dialog, string typedName, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (ReadFilenameBox(dialog).Contains(typedName, StringComparison.OrdinalIgnoreCase))
                return true;
            Thread.Sleep(100);
        }
        return ReadFilenameBox(dialog).Contains(typedName, StringComparison.OrdinalIgnoreCase);
    }

    private static string WaitForFilenameRestored(IntPtr dialog, string typedName, TimeSpan timeout)
    {
        // Dialogs without a 1148 box (common on Win11 Save) never expose the
        // name this helper can read — return immediately instead of burning
        // the whole budget.
        if (!HasFilenameBox(dialog))
        {
            Thread.Sleep(500);
            if (!HasFilenameBox(dialog))
                return string.Empty;
        }
        string last = string.Empty;
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            last = ReadFilenameBox(dialog);
            if (last.Contains(typedName, StringComparison.OrdinalIgnoreCase))
                return last;
            Thread.Sleep(150);
        }
        return last;
    }

    private static bool HasFilenameBox(IntPtr dialog)
    {
        bool found = false;
        try
        {
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    if (!found
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogFileNameControlId
                        && ClassOf(hwnd) == "Edit")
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
        // Same rule as production AddressFingerprint: the 1001
        // ToolbarWindow32 breadcrumb only. A 1001 Edit is the filename box on
        // modern Save dialogs — reading it makes the fingerprint Z-order luck
        // (its text never moves with navigation).
        string address = string.Empty;
        try
        {
            NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
            {
                try
                {
                    if (address.Length == 0
                        && NativeMethods.GetDlgCtrlID(hwnd) == 1001
                        && ClassOf(hwnd) == "ToolbarWindow32")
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

    private static void CloseLiveDialog(string title, ManualResetEventSlim closed, Thread thread)
    {
        // Never Assert here: a throw in finally hides the try-body failure
        // (seen as "did not close" when the real miss was steering).
        for (int i = 0; i < 3 && !closed.IsSet; i++)
        {
            CancelDialog(title);
            if (closed.Wait(TimeSpan.FromSeconds(3)))
                break;
        }
        thread.Join(TimeSpan.FromSeconds(5));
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
            // Address-bar steering can leave the breadcrumb in edit mode:
            // the first Esc/IDCANCEL only leaves that mode. Send Esc, then
            // IDCANCEL twice, then WM_CLOSE.
            const uint wmKeyDown = 0x0100;
            const uint wmKeyUp = 0x0101;
            IntPtr vkEsc = (IntPtr)0x1B;
            Native.CancelCommand(dialog, wmKeyDown, vkEsc, (IntPtr)0x00010001);
            Native.CancelCommand(dialog, wmKeyUp, vkEsc, unchecked((IntPtr)(nint)unchecked((int)0xC0010001)));
            const uint wmCommand = 0x0111;
            IntPtr wParam = (IntPtr)(2 | (0 << 16)); // IDCANCEL, BN_CLICKED
            Native.CancelCommand(dialog, wmCommand, wParam, cancel);
            Thread.Sleep(50);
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

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    }
}
