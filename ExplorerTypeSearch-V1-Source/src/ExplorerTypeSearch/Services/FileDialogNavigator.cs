using System.Collections.Concurrent;
using System.IO;
using System.Text;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Navigation boundary for native file dialogs: steers a foreground
/// Open/Save dialog to a folder. Production implementation is
/// <see cref="FileDialogNavigator"/> (pure Win32, no COM apartment needs);
/// tests substitute a recording fake to prove the controller only navigates
/// on return, plus fail-closed facts below that run headless.
/// <para/>
/// Safety contract (load-bearing): the folder is committed only through the
/// address bar, and only after the dialog is classified as a file picker
/// (title + IDOK caption) and the address edit actually has keyboard focus.
/// The filename box and IDOK/Save are never touched. One Enter, never two
/// (a SendMessage+PostMessage pair was two keypresses: the first navigated,
/// the second hit Save). Anything unrecognized fails closed with false.
/// Never throws.
/// <para/>
/// Steering shape (ThioJoe modern path): posted Alt+D at the picker HWND
/// (localized accelerator from explorerframe.dll, fallback D — never
/// global SendKeys) until GUI-thread focus is edit 41477, SETTEXT, then
/// one posted Enter on that edit only, with the default button parked on
/// Cancel for the duration. Filename is never read or written. A 1001
/// Edit is the filename box on modern Save dialogs and is never programmed.
/// <para/>
/// Win32, not UIA, by observed necessity (2026-09-10): UIA's descendant walk
/// structurally omits the dialog's bottom pane (verified live on Win11 26100).
/// </summary>
public interface IFileDialogNavigator
{
    /// <summary>
    /// Navigates <paramref name="dialogHwnd"/> to <paramref name="folder"/>.
    /// True means the address band verified-moved inside a bounded poll (a
    /// blind dispatched Enter lied once — Excel ignored it — so success is
    /// reported only on observed movement). False = unsupported, failed,
    /// unready, unmoved, not a picker, or not foreground. Never throws.
    /// Blocks for bounded waits (readiness + move-confirm): callers must
    /// run this off the UI thread.
    /// </summary>
    bool TryNavigate(IntPtr dialogHwnd, string folder);

    /// <summary>
    /// One-way fingerprint of the dialog's address band (the 1001
    /// ToolbarWindow32 breadcrumb — never the 1001 Edit, which is the
    /// filename box on modern Save dialogs).
    /// Lets the controller verify a dispatched navigation actually moved the
    /// picker (before/after hashes) without ever reading a path into the log.
    /// Returns "none" when the band is missing or unreadable. Never throws.
    /// </summary>
    string ReadAddressFingerprint(IntPtr dialogHwnd);
}

/// <summary>Production <see cref="IFileDialogNavigator"/> over Win32 child
/// windows: address-bar Enter only, after a picker-kind + focus gate.
/// No UIA/COM: callable from any thread. Never throws.
/// </summary>
public sealed class FileDialogNavigator : IFileDialogNavigator
{
    // Address-bar expand after Alt+D is async; poll this long then give up.
    // Idle-path only, never the hook.
    private const int AddressExpandTimeoutMs = 2000;

    // One in-flight steer per HWND: a second Task.Run from a later
    // foreground flicker must not post another Enter (Save As would
    // commit the file). Static so test and prod instances share it.
    private static readonly ConcurrentDictionary<nint, byte> InFlight = new();

    public bool TryNavigate(IntPtr dialogHwnd, string folder)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return false;
            if (!InFlight.TryAdd((nint)dialogHwnd, 0))
                return false;
            try
            {
                return TryNavigateAddressBar(dialogHwnd, folder);
            }
            finally
            {
                InFlight.TryRemove((nint)dialogHwnd, out _);
            }
        }
        catch
        {
            InFlight.TryRemove((nint)dialogHwnd, out _);
            return false;
        }
    }

    /// <summary>
    /// Put the folder in the address band and Enter once, then CONFIRM the
    /// picker actually moved (and is still open) before reporting success.
    /// Does not touch the filename box, so Save dialogs keep their typed
    /// name and IDOK is never sent.
    /// </summary>
    private static bool TryNavigateAddressBar(IntPtr dialogHwnd, string folder)
    {
        try
        {
            // Presence gate: no address band means this is not a common-item
            // picker. Must fail before injecting Alt+D (a console window
            // pumps WM_NULL and would otherwise eat the chord; a "Save
            // changes?" box is #32770 with an IDOK Save and no band).
            if (FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32") == IntPtr.Zero
                && FindAddressEdit(dialogHwnd) == IntPtr.Zero)
                return false;
            if (!IsDialogClass(dialogHwnd))
                return false;
            if (ClassifyPicker(dialogHwnd) == FileDialogKind.NotPicker)
                return false;
            if (!WaitForDialogReady(dialogHwnd))
                return false;
            string before = AddressFingerprint(dialogHwnd);

            IntPtr edit = EnsureAddressFocused(dialogHwnd);
            if (edit == IntPtr.Zero)
                return false;
            if (!SetEditText(dialogHwnd, edit, folder))
                return false;
            WaitForEditShows(dialogHwnd, edit, folder);
            NotifyAddressChanged(dialogHwnd, edit);
            // SETTEXT / CBN_EDITCHANGE can collapse the band or bounce
            // focus back to the filename box. Re-expand before Enter;
            // never send Enter while the filename box is focused.
            edit = EnsureAddressFocused(dialogHwnd);
            if (edit == IntPtr.Zero)
                return false;
            // Park IDOK on Cancel BEFORE posting Enter, and keep it there
            // until the dialog has processed the key (WaitForAddressMove).
            // Restoring in the same method as PostMessage raced the queue
            // and put Save back as default before Enter landed.
            int originalDef = ReadDefId(dialogHwnd);
            try
            {
                SetDefId(dialogHwnd, NativeMethods.IDCANCEL);
                if (!SendAddressEnter(dialogHwnd))
                    return false;
                if (!WaitForAddressMove(dialogHwnd, before, AddressMoveTimeoutMs))
                    return false;
                // A Save that fired would have destroyed the dialog. Fail
                // closed even if the breadcrumb moved first.
                if (!NativeMethods.IsWindow(dialogHwnd))
                    return false;
                AppLogger.DialogSteerKind(dialogHwnd, DialogSteerKinds.AddressBar);
                return true;
            }
            finally
            {
                if (NativeMethods.IsWindow(dialogHwnd))
                    SetDefId(dialogHwnd, originalDef == 0 ? NativeMethods.IDOK : originalDef);
            }
        }
        catch
        {
            return false;
        }
    }

    private static FileDialogKind ClassifyPicker(IntPtr dialogHwnd)
    {
        try
        {
            return FileDialogPickerKind.Classify(
                WindowText(dialogHwnd), DefaultButtonText(dialogHwnd));
        }
        catch
        {
            return FileDialogKind.Unknown;
        }
    }

    private static string DefaultButtonText(IntPtr dialogHwnd)
    {
        IntPtr button = FindChild(dialogHwnd, NativeMethods.IDOK, "Button");
        return button == IntPtr.Zero ? string.Empty : WindowText(button);
    }

    private static string WindowText(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return string.Empty;
            var sb = new StringBuilder(512);
            return NativeMethods.GetWindowText(hwnd, sb, sb.Capacity) > 0
                ? sb.ToString()
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static bool IsDialogClass(IntPtr hwnd)
    {
        try
        {
            return ExplorerContextClassifier.IsDialogRootClass(ClassOf(hwnd));
        }
        catch
        {
            return false;
        }
    }

    // Dialog-readiness ceiling: how long to wait for a freshly-opened or
    // busy dialog to start pumping messages before programming it. Input
    // sent to a dialog still building its initial view is silently lost
    // (Save test green in isolation, red under suite load; Excel Save As
    // ignoring the Enter the same way). WM_NULL has no side effects; the
    // abort-if-hung flag fails fast on wedged windows instead of burning
    // the whole ceiling. Only reached when steer controls already exist, so
    // bogus/console windows still fail instantly. Pool thread only.
    private const int DialogReadyTimeoutMs = 10000;
    private const int DialogReadyProbeMs = 200;
    private const int DialogReadyPollMs = 150;

    // True once the dialog pumps messages (or immediately when already
    // idle). Never throws; false on timeout / unreadable window.
    private static bool WaitForDialogReady(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero)
                return false;
            var deadline = DateTime.UtcNow.AddMilliseconds(DialogReadyTimeoutMs);
            while (true)
            {
                IntPtr r = NativeMethods.SendMessageTimeout(
                    dialogHwnd, NativeMethods.WM_NULL, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.SMTO_NORMAL | NativeMethods.SMTO_ABORTIFHUNG,
                    (uint)DialogReadyProbeMs, out _);
                if (r != IntPtr.Zero)
                    return true;
                if (DateTime.UtcNow >= deadline)
                    return false;
                Thread.Sleep(DialogReadyPollMs);
            }
        }
        catch
        {
            return false;
        }
    }

    // The Save-protection gate is dialog-thread focus on 41477, not OS
    // foreground: a posted Enter is dispatched by the dialog's own loop
    // via IsDialogMessage(GetFocus()), even when another app is in front.
    // OS-foreground is the controller's job (skip if the user moved on).
    private static bool DialogStillSafe(IntPtr dialogHwnd) =>
        dialogHwnd != IntPtr.Zero && NativeMethods.IsWindow(dialogHwnd);

    // Long confirmation ceiling: loaded machines (and busy host apps like
    // Excel) navigate seconds after the Enter is processed. Shorter ceilings
    // re-fire while navigation is still legitimately in flight. Pool thread
    // only (see caller contract); the dispatcher never waits.
    private const int AddressMoveTimeoutMs = 8000;
    private const int AddressMovePollMs = 150;

    // Bounded confirmation poll for the address band: true as soon as its
    // fingerprint differs from the pre-steer value (and is readable).
    // "none" readings are waited through, not trusted — a closing dialog
    // reads "none" forever and simply times out to false. A destroyed
    // window (Save fired) aborts immediately.
    private static bool WaitForAddressMove(IntPtr dialogHwnd, string before, int timeoutMs)
    {
        try
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                if (!NativeMethods.IsWindow(dialogHwnd))
                    return false;
                string now = AddressFingerprint(dialogHwnd);
                if (now != "none" && !string.Equals(now, before, StringComparison.Ordinal))
                    return true;
                if (DateTime.UtcNow >= deadline)
                    return false;
                Thread.Sleep(AddressMovePollMs);
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Closed vocabulary for <see cref="AppLogger.DialogSteerKind"/>. One
    /// steering path: address-bar Enter.
    /// </summary>
    private static class DialogSteerKinds
    {
        public const string AddressBar = "address";
    }

    /// <summary>
    /// Best-effort edit-changed notification for the address band: tells the
    /// address combo its edit changed so a programmed path is adopted before
    /// the posted Enter is processed, instead of being reverted first.
    /// Carries the live control ID of the band that was actually programmed.
    /// Never throws; result is advisory (callers proceed regardless).
    /// </summary>
    private static void NotifyAddressChanged(IntPtr dialogHwnd, IntPtr editHwnd)
    {
        try
        {
            if (!IsOwnedAddressControl(dialogHwnd, editHwnd))
                return;
            IntPtr combo = NativeMethods.GetParent(editHwnd);
            if (combo == IntPtr.Zero || combo == dialogHwnd)
                return;
            int id = NativeMethods.GetDlgCtrlID(editHwnd);
            IntPtr wParam = (IntPtr)((id & 0xFFFF) | (NativeMethods.CBN_EDITCHANGE << 16));
            NativeMethods.SendMessageTimeout(
                combo, NativeMethods.WM_COMMAND, wParam, editHwnd,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
        }
        catch { }
    }

    private static IntPtr FindAddressEdit(IntPtr dialogHwnd) =>
        FindChild(dialogHwnd, NativeMethods.DialogAddressEditId, "Edit");

    // Alt+D only when the address edit does not already have real keyboard
    // focus. Posting it while focused fights the expanded band; skipping it
    // while the filename box has focus makes Enter hit Save.
    private static IntPtr EnsureAddressFocused(IntPtr dialogHwnd)
    {
        if (!PickerStillSafe(dialogHwnd))
            return IntPtr.Zero;
        IntPtr edit = FindAddressEdit(dialogHwnd);
        if (edit != IntPtr.Zero && IsAddressFocused(dialogHwnd, edit))
            return edit;
        SendAddressBarChord(dialogHwnd);
        return WaitForAddressEditFocused(dialogHwnd);
    }

    private static IntPtr WaitForAddressEditFocused(IntPtr dialogHwnd)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(AddressExpandTimeoutMs);
        while (true)
        {
            if (!PickerStillSafe(dialogHwnd))
                return IntPtr.Zero;
            IntPtr edit = FindAddressEdit(dialogHwnd);
            if (edit != IntPtr.Zero && IsAddressFocused(dialogHwnd, edit))
                return edit;
            if (DateTime.UtcNow >= deadline)
                return IntPtr.Zero;
            Thread.Sleep(25);
        }
    }

    /// <summary>
    /// Cheap last-instant Enter gate: control id + class only (one
    /// GetDlgCtrlID + GetClassName, no waits). True only for the expanded
    /// address band (41477 Edit/Combo). Filename (1148, 1001 Edit) and
    /// IDOK/Save never pass. Public so tests pin the allow-list without a
    /// live dialog.
    /// </summary>
    public static bool AddressBarOwnsFocus(int focusedControlId, string? focusedClass)
    {
        if (focusedControlId != NativeMethods.DialogAddressEditId)
            return false;
        if (string.IsNullOrEmpty(focusedClass))
            return false;
        return focusedClass == "Edit"
            || focusedClass == "ComboBox"
            || focusedClass == "ComboBoxEx32";
    }

    /// <summary>
    /// Cheap denylist for every write (SETTEXT, notify, Enter): filename
    /// box (1148, or 1001 Edit on modern Save) and IDOK/Save. Public so
    /// tests pin it without a live dialog.
    /// </summary>
    public static bool IsUnsafeCommitControl(int controlId, string? className)
    {
        if (controlId == NativeMethods.DialogFileNameControlId)
            return true;
        if (controlId == NativeMethods.DialogAddressBandId
            && string.Equals(className, "Edit", StringComparison.Ordinal))
            return true;
        if (controlId == NativeMethods.IDOK
            && string.Equals(className, "Button", StringComparison.Ordinal))
            return true;
        return false;
    }

    // Child of this dialog + address allow-list + not filename/Save.
    // Used immediately before SETTEXT / notify / Enter.
    private static bool IsOwnedAddressControl(IntPtr dialogHwnd, IntPtr hwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || hwnd == IntPtr.Zero)
                return false;
            if (!NativeMethods.IsWindow(dialogHwnd) || !NativeMethods.IsWindow(hwnd))
                return false;
            if (!NativeMethods.IsChild(dialogHwnd, hwnd))
                return false;
            int id = NativeMethods.GetDlgCtrlID(hwnd);
            string cls = ClassOf(hwnd);
            if (IsUnsafeCommitControl(id, cls))
                return false;
            return AddressBarOwnsFocus(id, cls);
        }
        catch
        {
            return false;
        }
    }

    // Cheap re-check before Alt+D / SETTEXT / Enter: still a live #32770
    // file picker with an address band, not a "Save changes?" box.
    private static bool PickerStillSafe(IntPtr dialogHwnd)
    {
        try
        {
            if (!DialogStillSafe(dialogHwnd))
                return false;
            if (!IsDialogClass(dialogHwnd))
                return false;
            if (ClassifyPicker(dialogHwnd) == FileDialogKind.NotPicker)
                return false;
            if (FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32") == IntPtr.Zero
                && FindAddressEdit(dialogHwnd) == IntPtr.Zero)
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsAddressFocused(IntPtr dialogHwnd, IntPtr addressEdit)
    {
        try
        {
            if (!IsOwnedAddressControl(dialogHwnd, addressEdit))
                return false;
            IntPtr focus = ReadGuiFocus(dialogHwnd);
            if (focus == IntPtr.Zero)
                return false;
            return IsOwnedAddressControl(dialogHwnd, focus);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr ReadGuiFocus(IntPtr dialogHwnd)
    {
        try
        {
            uint tid = NativeMethods.GetWindowThreadProcessId(dialogHwnd, out _);
            if (tid == 0)
                return IntPtr.Zero;
            var info = new NativeMethods.GUITHREADINFO
            {
                cbSize = MarshalSizeOfGuiThreadInfo
            };
            if (!NativeMethods.GetGUIThreadInfo(tid, ref info))
                return IntPtr.Zero;
            return info.hwndFocus;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    // Marshal.SizeOf is the documented way to fill GUITHREADINFO.cbSize.
    private static readonly int MarshalSizeOfGuiThreadInfo =
        System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.GUITHREADINFO>();

    // Localized Alt+letter for the address bar ("A&ddress" → D). Cached.
    // explorerframe.dll,-12896; English fallback D. Never throws.
    private static char AddressBarAccelerator()
    {
        char cached = _addressBarAccelerator;
        if (cached != '\0')
            return cached;
        try
        {
            string src = Environment.ExpandEnvironmentVariables(
                @"@%SystemRoot%\system32\explorerframe.dll,-12896");
            var sb = new StringBuilder(256);
            if (NativeMethods.SHLoadIndirectString(src, sb, (uint)sb.Capacity, IntPtr.Zero) == 0)
            {
                string text = sb.ToString();
                int amp = text.IndexOf('&');
                if (amp >= 0 && amp + 1 < text.Length)
                {
                    char c = char.ToUpperInvariant(text[amp + 1]);
                    if (c is >= 'A' and <= 'Z')
                    {
                        _addressBarAccelerator = c;
                        return c;
                    }
                }
            }
        }
        catch { }
        _addressBarAccelerator = 'D';
        return 'D';
    }

    private static char _addressBarAccelerator;

    // Alt+D posted at the picker (ThioJoe uses Send() because a bare
    // PostMessage without the SYSKEY context bit is ignored). Targeted at
    // this HWND so it cannot land in another window. Re-checks picker
    // kind + address band first — a "Save changes?" box must never see
    // the chord.
    private static void SendAddressBarChord(IntPtr dialogHwnd)
    {
        try
        {
            if (!PickerStillSafe(dialogHwnd))
                return;
            uint vk = (uint)AddressBarAccelerator();
            uint scanAlt = NativeMethods.MapVirtualKey(
                NativeMethods.VK_MENU, NativeMethods.MAPVK_VK_TO_VSC);
            uint scanKey = NativeMethods.MapVirtualKey(vk, NativeMethods.MAPVK_VK_TO_VSC);
            IntPtr altDown = MakeKeyLParam(scanAlt, sys: true, up: false);
            IntPtr keyDown = MakeKeyLParam(scanKey, sys: true, up: false);
            IntPtr keyUp = MakeKeyLParam(scanKey, sys: true, up: true);
            IntPtr altUp = MakeKeyLParam(scanAlt, sys: false, up: true);
            NativeMethods.PostMessage(
                dialogHwnd, NativeMethods.WM_SYSKEYDOWN, (IntPtr)NativeMethods.VK_MENU, altDown);
            NativeMethods.PostMessage(dialogHwnd, NativeMethods.WM_SYSKEYDOWN, (IntPtr)vk, keyDown);
            NativeMethods.PostMessage(dialogHwnd, NativeMethods.WM_SYSKEYUP, (IntPtr)vk, keyUp);
            NativeMethods.PostMessage(
                dialogHwnd, NativeMethods.WM_KEYUP, (IntPtr)NativeMethods.VK_MENU, altUp);
        }
        catch { }
    }

    private static IntPtr MakeKeyLParam(uint scan, bool sys, bool up)
    {
        uint lp = 1u | ((scan & 0xFFu) << 16);
        if (sys)
            lp |= 0x20000000;
        if (up)
            lp |= 0xC0000000;
        return unchecked((IntPtr)(nint)(int)lp);
    }

    private static void WaitForEditShows(IntPtr dialogHwnd, IntPtr editHwnd, string folder)
    {
        try
        {
            string want = (folder ?? string.Empty).TrimEnd(
                Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var deadline = DateTime.UtcNow.AddMilliseconds(300);
            while (true)
            {
                if (!IsOwnedAddressControl(dialogHwnd, editHwnd))
                    return;
                string now = ReadEditText(editHwnd).TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (now.Length != 0 && string.Equals(now, want, StringComparison.OrdinalIgnoreCase))
                    return;
                if (DateTime.UtcNow >= deadline)
                    return;
                Thread.Sleep(25);
            }
        }
        catch { }
    }

    private static string ReadEditText(IntPtr editHwnd)
    {
        try
        {
            var text = new StringBuilder(4096);
            int copied = NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text);
            return copied <= 0 ? string.Empty : text.ToString();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static IntPtr FindChild(IntPtr dialogHwnd, int id, string className)
    {
        IntPtr found = IntPtr.Zero;
        try
        {
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (found == IntPtr.Zero
                        && NativeMethods.GetDlgCtrlID(hwnd) == id
                        && ClassOf(hwnd) == className)
                        found = hwnd;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    // One posted Enter on the control that currently has address-bar focus
    // (ThioJoe). Cheap AddressBarOwnsFocus check is load-bearing: without
    // it a posted Enter is intercepted by IsDialogMessage as IDOK/Save.
    // Never SendMessage+PostMessage together (that is two keypresses).
    private static bool SendAddressEnter(IntPtr dialogHwnd)
    {
        try
        {
            if (!PickerStillSafe(dialogHwnd))
                return false;
            IntPtr focus = ReadGuiFocus(dialogHwnd);
            if (!IsOwnedAddressControl(dialogHwnd, focus))
                return false;
            IntPtr vk = (IntPtr)NativeMethods.VK_RETURN;
            IntPtr downL = (IntPtr)0x001C0001;
            IntPtr upL = unchecked((IntPtr)(nint)unchecked((int)0xC01C0001));
            if (!NativeMethods.PostMessage(focus, NativeMethods.WM_KEYDOWN, vk, downL))
                return false;
            return NativeMethods.PostMessage(focus, NativeMethods.WM_KEYUP, vk, upL);
        }
        catch
        {
            return false;
        }
    }

    private static int ReadDefId(IntPtr dialogHwnd)
    {
        try
        {
            NativeMethods.SendMessageTimeout(
                dialogHwnd, NativeMethods.DM_GETDEFID, IntPtr.Zero, IntPtr.Zero,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out IntPtr result);
            return unchecked((int)((ulong)(nint)result & 0xFFFF));
        }
        catch
        {
            return 0;
        }
    }

    private static void SetDefId(IntPtr dialogHwnd, int id)
    {
        try
        {
            if (!NativeMethods.IsWindow(dialogHwnd) || !IsDialogClass(dialogHwnd))
                return;
            NativeMethods.SendMessageTimeout(
                dialogHwnd, NativeMethods.DM_SETDEFID, (IntPtr)id, IntPtr.Zero,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
        }
        catch { }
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

    private static bool SetEditText(IntPtr dialogHwnd, IntPtr editHwnd, string folder)
    {
        try
        {
            if (!PickerStillSafe(dialogHwnd) || !IsOwnedAddressControl(dialogHwnd, editHwnd))
                return false;
            // WM_SETTEXT returns non-zero on success.
            return NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_SETTEXT, IntPtr.Zero, new StringBuilder(folder)) != 0;
        }
        catch
        {
            return false;
        }
    }

    private const uint CommitTimeoutMs = NativeMethods.MessageTimeoutMs;

    /// <inheritdoc/>
    public string ReadAddressFingerprint(IntPtr dialogHwnd) => AddressFingerprint(dialogHwnd);

    // Static core of ReadAddressFingerprint (pollable from the move-confirm
    // loop without an instance). Reads ONLY a 1001 ToolbarWindow32 (the
    // breadcrumb): a 1001 Edit on modern Save dialogs is the FILENAME box
    // (proven live — [0:ComboBox][1001:Edit]), whose text never moves with
    // navigation, so first-1001-wins made the fingerprint Z-order luck
    // (green in isolation, red under load when the filename box enumerated
    // first and the hash never changed).
    private static string AddressFingerprint(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero)
                return "none";
            string address = string.Empty;
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (address.Length == 0
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogAddressBandId
                        && ClassOf(hwnd) == "ToolbarWindow32")
                    {
                        var text = new StringBuilder(512);
                        if (NativeMethods.SendMessageText(
                                hwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text) > 0)
                            address = text.ToString();
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return AppLogger.FolderId(address);
        }
        catch
        {
            return "none";
        }
    }
}
