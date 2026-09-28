using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Windows.Automation;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Navigation boundary for native file dialogs: steers a foreground
/// Open/Save dialog to a folder. Production implementation is
/// <see cref="FileDialogNavigator"/> (pure Win32, no COM apartment needs);
/// tests substitute a recording fake to prove the controller only navigates
/// on return, plus fail-closed facts below that run headless.
/// <para/>
/// Safety contract (load-bearing): a folder change is committed only through
/// the address bar, and only after the dialog is classified as a file picker
/// (title + IDOK caption) and the address edit actually has keyboard focus.
/// A folder change never sends IDOK. One address-bar Enter, never two (a
/// SendMessage+PostMessage pair was two keypresses: the first navigated, the
/// second hit Save). A search Enter on a file writes that exact name into
/// the file-name box and posts one click on Open or Save. A folder steps in
/// and does not press the button. Anything unrecognized fails closed with
/// false. Never throws.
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

    /// <summary>
    /// Takes this dialog's one write slot. False when the window is gone or
    /// a write is already in progress. The caller must finish with
    /// <see cref="TryPlaceReserved"/> or <see cref="ReleasePlace"/>.
    /// </summary>
    bool TryReserve(IntPtr dialogHwnd) => false;

    /// <summary>
    /// Places one choice into a dialog whose slot <see cref="TryReserve"/>
    /// already holds, then releases the slot. False changes nothing that
    /// can be avoided. Never throws.
    /// </summary>
    bool TryPlaceReserved(IntPtr dialogHwnd, string fullPath, bool isFolder) => false;

    /// <summary>
    /// Reserves and places on the calling thread. False when the dialog is
    /// gone, not foreground, not a picker, busy, or the choice cannot be
    /// shown. A file posts one click on Open or Save after the name is in
    /// the box. A folder does not press the button. Never throws.
    /// </summary>
    bool TryPlace(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        if (!TryReserve(dialogHwnd))
            return false;
        return TryPlaceReserved(dialogHwnd, fullPath, isFolder);
    }

    /// <summary>Drops a slot taken by <see cref="TryReserve"/> without writing.</summary>
    void ReleasePlace(IntPtr dialogHwnd) { }

    /// <summary>
    /// Asks the dialog's file list to show <paramref name="fullPath"/>'s
    /// name. Returns once the request is queued, not once the list has
    /// moved. False when the name is not a single file or folder. Never
    /// presses Open or Save. Never throws. Arrow-key bursts do not queue
    /// here — <see cref="ShellSelectionSync"/> is the one wait, and it
    /// calls <see cref="ApplyHighlight"/> when that wait ends.
    /// </summary>
    bool TryHighlight(IntPtr dialogHwnd, string fullPath) => false;

    /// <summary>
    /// Paints <paramref name="fullPath"/> into the dialog list, then calls
    /// <paramref name="completed"/> once. The shared highlight queue does
    /// not paint the next row until that call, so the row the user stopped
    /// on is the one that stays. <paramref name="completed"/> may run after
    /// this method returns. Never throws.
    /// </summary>
    void ApplyHighlight(IntPtr dialogHwnd, string fullPath, Action completed)
    {
        try { TryHighlight(dialogHwnd, fullPath); }
        catch { }
        finally
        {
            try { completed(); }
            catch { }
        }
    }

    /// <summary>
    /// Puts the keyboard on the file list without changing which file is
    /// selected. False when the dialog is not in front or has no list.
    /// Never throws.
    /// </summary>
    bool FocusItemsView(IntPtr dialogHwnd) => false;
}

/// <summary>Production <see cref="IFileDialogNavigator"/> over Win32 child
/// windows. Quick Switch is address-bar Enter only. A search Enter places
/// one choice through the same gates. No UIA/COM. Never throws.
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

    public bool TryReserve(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            return InFlight.TryAdd((nint)dialogHwnd, 0);
        }
        catch
        {
            return false;
        }
    }

    public void ReleasePlace(IntPtr dialogHwnd)
    {
        try { InFlight.TryRemove((nint)dialogHwnd, out _); }
        catch { }
    }

    public bool TryPlace(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        if (!TryReserve(dialogHwnd))
            return false;
        return TryPlaceReserved(dialogHwnd, fullPath, isFolder);
    }

    public bool TryPlaceReserved(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        try
        {
            return Place(dialogHwnd, fullPath, isFolder);
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleasePlace(dialogHwnd);
        }
    }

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
                return TryNavigateAddressBar(dialogHwnd, folder, requireForeground: false);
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
    private static bool TryNavigateAddressBar(IntPtr dialogHwnd, string folder, bool requireForeground)
    {
        try
        {
            // Presence gate: no address band means this is not a common-item
            // picker. Must fail before injecting Alt+D (a console window
            // pumps WM_NULL and would otherwise eat the chord; a "Save
            // changes?" box is #32770 with an IDOK Save and no band).
            if (requireForeground && !IsForeground(dialogHwnd))
                return false;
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
                if (requireForeground && !IsForeground(dialogHwnd))
                    return false;
                if (!SendAddressEnter(dialogHwnd))
                    return false;
                if (!WaitForAddressMove(dialogHwnd, before, AddressMoveTimeoutMs))
                    return false;
                // A Save that fired would have destroyed the dialog. Fail
                // closed even if the breadcrumb moved first.
                if (!NativeMethods.IsWindow(dialogHwnd))
                    return false;
                // Search Enter leaves the keyboard on the file list so the
                // next letter can search the folder just opened. Quick Switch
                // does not move the keyboard.
                if (requireForeground)
                    FocusItemsViewWhenReady(dialogHwnd);
                // Search placement logs activation, not the Quick Switch steer line.
                if (!requireForeground)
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
    /// True when this window has the common-item address band (breadcrumb
    /// toolbar 1001, or the expanded address edit 41477). The same presence
    /// gate <see cref="PickerStillSafe"/> uses before any key. A console
    /// window and a "Save changes?" box do not have it. Never throws.
    /// </summary>
    public static bool HasAddressBand(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            return FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32") != IntPtr.Zero
                || FindChild(dialogHwnd, NativeMethods.DialogAddressEditId, "Edit") != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Open / Save / Unknown / NotPicker for a live window. Empty and dead
    /// windows are Unknown, never a picker we will type into. Never throws.
    /// </summary>
    public static FileDialogKind ReadKind(IntPtr dialogHwnd)
    {
        if (dialogHwnd == IntPtr.Zero)
            return FileDialogKind.Unknown;
        return ClassifyPicker(dialogHwnd);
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

    /// <inheritdoc/>
    public bool TryHighlight(IntPtr dialogHwnd, string fullPath)
    {
        try
        {
            if (DialogListHighlight.BareName(fullPath) is null)
                return false;
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            ApplyHighlight(dialogHwnd, fullPath, static () => { });
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public void ApplyHighlight(IntPtr dialogHwnd, string fullPath, Action completed)
    {
        try
        {
            string? name = DialogListHighlight.BareName(fullPath);
            if (name is null || dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
            {
                try { AppLogger.SelectionPainted(dialogHwnd, SelectionPaintKinds.Dialog, false); } catch { }
                Signal(completed);
                return;
            }

            // The queue thread is the WPF dispatcher. Painting here would
            // freeze the search list, and a selection started on that
            // thread does not show in the dialog. One STA thread paints,
            // then tells the shared queue it can light the next row.
            var sta = new Thread(() =>
            {
                bool painted = false;
                try
                {
                    if (NativeMethods.IsWindow(dialogHwnd) && !InFlight.ContainsKey((nint)dialogHwnd))
                        painted = SelectHighlighted(dialogHwnd, name);
                }
                catch { painted = false; }
                finally
                {
                    try { AppLogger.SelectionPainted(dialogHwnd, SelectionPaintKinds.Dialog, painted); } catch { }
                    Signal(completed);
                }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.IsBackground = true;
            sta.Start();
        }
        catch
        {
            Signal(completed);
        }
    }

    private static void Signal(Action? completed)
    {
        try { completed?.Invoke(); } catch { }
    }

    /// <inheritdoc/>
    public bool FocusItemsView(IntPtr dialogHwnd)
    {
        try
        {
            if (!IsForeground(dialogHwnd))
                return false;
            IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
            return list != IntPtr.Zero && FocusWindow(list);
        }
        catch
        {
            return false;
        }
    }

    // How long a search Enter waits for the new folder's file list to exist
    // before giving the keyboard back. The place thread only — never the UI.
    private const int ListReadyTimeoutMs = 1500;
    private const int ListReadyPollMs = 40;

    private static void FocusItemsViewWhenReady(IntPtr dialogHwnd)
    {
        try
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(ListReadyTimeoutMs);
            while (NativeMethods.IsWindow(dialogHwnd) && IsForeground(dialogHwnd))
            {
                IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
                if (list != IntPtr.Zero
                    && FocusWindow(list)
                    && FilePickerProbe.FocusIsItemsView(dialogHwnd))
                    return;
                if (DateTime.UtcNow >= deadline)
                    return;
                Thread.Sleep(ListReadyPollMs);
            }
        }
        catch { }
    }

    // Selects one direct child in the dialog's own file list. Does not press
    // Enter. ItemContainer reaches a row that is not on screen yet; a plain
    // name walk covers a list that already realized its rows.
    // Explorer parity: the Explorer mirror selects data-level (Shell COM
    // SelectItem with SELECT|DESELECTOTHERS|ENSUREVISIBLE|FOCUSED), so one
    // call always lands. A dialog list paints through UIA, where a single
    // attempt can miss (rows not yet realized, virtualized rows, a Select
    // without focus) and fail silently — the exact "Up/Down moves the popup
    // but the dialog list never follows" report. So one attempt is followed
    // by a bounded confirm-and-retry on this worker thread (never the UI
    // thread): re-read the live list, try list then parent then dialog,
    // and stop as soon as the selection or the file-name box shows the
    // name. Always gives up silently inside ~800ms so the shared queue
    // still advances to the next row. Never throws.
    private static bool SelectHighlighted(IntPtr dialogHwnd, string bareName)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(HighlightConfirmTimeoutMs);
        while (true)
        {
            try
            {
                if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                    return false;
                IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
                bool attempted = false;
                if (list != IntPtr.Zero && TrySelectHandle(list, bareName))
                    attempted = true;
                if (!attempted)
                {
                    IntPtr parent = list == IntPtr.Zero ? IntPtr.Zero : NativeMethods.GetParent(list);
                    if (parent != IntPtr.Zero && parent != dialogHwnd && TrySelectHandle(parent, bareName))
                        attempted = true;
                }
                if (!attempted)
                    attempted = TrySelectHandle(dialogHwnd, bareName);
                if (attempted && SelectionShows(dialogHwnd, bareName))
                    return true;
            }
            catch { }
            if (DateTime.UtcNow >= deadline)
                return false;
            Thread.Sleep(HighlightConfirmPollMs);
        }
    }

    // How long one highlight paint keeps confirming before giving up.
    // Worker thread only — never the UI thread.
    private const int HighlightConfirmTimeoutMs = 800;
    private const int HighlightConfirmPollMs = 40;

    /// <summary>
    /// True when the dialog already shows <paramref name="bareName"/>: its
    /// list selection contains the name (suffix-tolerant, like the live
    /// test's check) or the file-name box shows it (an Open list echoes the
    /// selection there). Read-only UIA + one edit read. Never throws.
    /// </summary>
    private static bool SelectionShows(IntPtr dialogHwnd, string bareName)
    {
        try
        {
            IntPtr edit = FindFileNameEdit(dialogHwnd);
            if (edit != IntPtr.Zero
                && string.Equals(ReadEditText(edit), bareName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch { }
        try
        {
            IntPtr list = FilePickerProbe.FindItemsView(dialogHwnd);
            if (list == IntPtr.Zero)
                return false;
            AutomationElement? view = AutomationElement.FromHandle(list);
            if (view is null
                || !view.TryGetCurrentPattern(SelectionPattern.Pattern, out object? pattern)
                || pattern is not SelectionPattern selection)
                return false;
            foreach (AutomationElement item in selection.Current.GetSelection())
            {
                string name;
                try { name = item.Current.Name; }
                catch { continue; }
                if (DialogListHighlight.ItemNameMatches(name, bareName))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool TrySelectHandle(IntPtr hwnd, string bareName)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(hwnd);
            return root is not null && TrySelectIn(root, bareName);
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySelectIn(AutomationElement root, string bareName)
    {
        try
        {
            if (root.TryGetCurrentPattern(ItemContainerPattern.Pattern, out object? containerObj)
                && containerObj is ItemContainerPattern container)
            {
                AutomationElement? byProperty = container.FindItemByProperty(
                    null, AutomationElement.NameProperty, bareName);
                if (byProperty is not null && InvokeSelect(byProperty))
                    return true;
            }
        }
        catch { }

        try
        {
            AutomationElement? exact = root.FindFirst(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.NameProperty, bareName));
            if (exact is not null && InvokeSelect(exact))
                return true;
        }
        catch { }

        try
        {
            AutomationElementCollection items = root.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
            int count = Math.Min(items.Count, 200);
            for (int i = 0; i < count; i++)
            {
                AutomationElement item = items[i];
                if (DialogListHighlight.ItemNameMatches(item.Current.Name, bareName)
                    && InvokeSelect(item))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private static bool InvokeSelect(AutomationElement item)
    {
        try
        {
            if (!item.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? pattern)
                || pattern is not SelectionItemPattern selection)
                return false;
            if (item.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object? scrollObj)
                && scrollObj is ScrollItemPattern scroll)
            {
                try { scroll.ScrollIntoView(); } catch { }
            }
            selection.Select();
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Search Enter. The caller already holds the in-flight slot. Repeats the
    // gates at the last instant. A file writes the exact name, then posts
    // one click on Open or Save. A folder steps in and does not press the
    // button. Never throws.
    private static bool Place(IntPtr dialogHwnd, string fullPath, bool isFolder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fullPath))
                return false;
            bool exists = isFolder ? Directory.Exists(fullPath) : File.Exists(fullPath);
            var kind = ClassifyPicker(dialogHwnd);
            bool foreground = IsForeground(dialogHwnd);
            bool alive = dialogHwnd != IntPtr.Zero && NativeMethods.IsWindow(dialogHwnd);
            DialogPlaceKind action = DialogPlacePolicy.Decide(kind, isFolder, alive, foreground, exists);
            if (action == DialogPlaceKind.NavigateFolder)
                return TryNavigateAddressBar(dialogHwnd, fullPath, requireForeground: true);
            if (action == DialogPlaceKind.CommitFile)
                return CommitFile(dialogHwnd, Path.GetFileName(fullPath), kind);
            return false;
        }
        catch
        {
            return false;
        }
    }

    // The name is written as text. Typing it would drop Shift, so "(" in
    // "Invoice (1).pdf" would be sent as "9" and the button would open the
    // wrong file. The click is posted only after the box shows this name.
    private static bool CommitFile(IntPtr dialogHwnd, string name, FileDialogKind kind)
    {
        if (!DialogPlacePolicy.IsBareFileName(name))
            return false;
        if (!LastInstant(dialogHwnd, kind))
            return false;
        IntPtr edit = FindFileNameEdit(dialogHwnd);
        if (!IsFileNameEdit(dialogHwnd, edit))
            return false;
        if (NativeMethods.SendMessageText(
                edit, NativeMethods.WM_SETTEXT, IntPtr.Zero, new StringBuilder(name)) == 0)
            return false;
        if (!string.Equals(ReadEditText(edit), name, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!NativeMethods.IsWindow(dialogHwnd) || !LastInstant(dialogHwnd, kind))
            return false;
        IntPtr button = FindChild(dialogHwnd, NativeMethods.IDOK, "Button");
        if (button == IntPtr.Zero || !NativeMethods.IsWindow(button))
            return false;
        return NativeMethods.PostMessage(button, NativeMethods.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
    }

    private static bool FocusWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
                return false;
            uint current = NativeMethods.GetCurrentThreadId();
            uint owner = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
            uint foreground = NativeMethods.GetWindowThreadProcessId(NativeMethods.GetForegroundWindow(), out _);
            NativeMethods.AttachThreadInput(current, foreground, true);
            NativeMethods.AttachThreadInput(current, owner, true);
            try
            {
                NativeMethods.SetForegroundWindow(hwnd);
                NativeMethods.SetFocus(hwnd);
                return true;
            }
            finally
            {
                NativeMethods.AttachThreadInput(current, owner, false);
                NativeMethods.AttachThreadInput(current, foreground, false);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool IsForeground(IntPtr dialogHwnd) =>
        dialogHwnd != IntPtr.Zero
        && ExplorerContextService.GetForegroundRoot(NativeMethods.GetForegroundWindow()) == dialogHwnd;

    private static bool LastInstant(IntPtr dialogHwnd, FileDialogKind expected)
    {
        try
        {
            if (!NativeMethods.IsWindow(dialogHwnd) || !IsForeground(dialogHwnd))
                return false;
            if (!IsDialogClass(dialogHwnd) || !HasAddressBand(dialogHwnd))
                return false;
            return ClassifyPicker(dialogHwnd) == expected;
        }
        catch
        {
            return false;
        }
    }

    // 1148 Edit or combo, or the modern Save file-name box (1001 Edit).
    // Never the 1001 address toolbar and never the address edit 41477.
    private static IntPtr FindFileNameEdit(IntPtr dialogHwnd)
    {
        IntPtr edit = FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "Edit");
        if (edit != IntPtr.Zero)
            return edit;
        IntPtr combo = FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "ComboBox");
        if (combo == IntPtr.Zero)
            combo = FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "ComboBoxEx32");
        if (combo != IntPtr.Zero)
            return combo;
        return FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "Edit");
    }

    private static bool IsFileNameEdit(IntPtr dialogHwnd, IntPtr edit)
    {
        try
        {
            if (edit == IntPtr.Zero || !NativeMethods.IsWindow(edit))
                return false;
            if (!NativeMethods.IsChild(dialogHwnd, edit))
                return false;
            int id = NativeMethods.GetDlgCtrlID(edit);
            string cls = ClassOf(edit);
            if (id == NativeMethods.DialogAddressEditId)
                return false;
            if (id == NativeMethods.DialogFileNameControlId
                && cls is "Edit" or "ComboBox" or "ComboBoxEx32")
                return true;
            return id == NativeMethods.DialogAddressBandId && cls == "Edit";
        }
        catch
        {
            return false;
        }
    }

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
