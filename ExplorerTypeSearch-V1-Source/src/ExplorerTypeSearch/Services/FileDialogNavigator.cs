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
/// Safety contract (load-bearing): an existing-folder path is committed
/// through the address bar (Enter) or the filename box (IDOK). A folder
/// path NAVIGATES and can never commit a save. Filename-box steering
/// saves and restores any typed name (ThioJoe HasEditControl). Anything
/// unrecognized (custom pickers, elevated dialogs, missing controls) fails
/// closed with false. Never throws.
/// <para/>
/// Steering shape (ThioJoe modern path first — proven live: Win11 Save
/// dialogs often have no 1148 filename edit at all, but they do have the
/// address band): expand the breadcrumb if needed, SETTEXT the path, Enter
/// on that edit. Fallback is SETTEXT → CBN_EDITCHANGE → IDOK on the
/// filename combo, then restore the original name. Bare SETTEXT without
/// notify/Enter is reverted by the dialog's async re-sync. All sends are
/// synchronous with a timeout ceiling, so a hung dialog fails closed
/// instead of blocking.
/// <para/>
/// Win32, not UIA, by observed necessity (2026-09-10): UIA's descendant walk
/// structurally omits the dialog's bottom pane (no 1148/1001 edit is ever
/// exposed — verified live on Win11 26100).
/// </summary>
public interface IFileDialogNavigator
{
    /// <summary>
    /// Navigates <paramref name="dialogHwnd"/> to <paramref name="folder"/>.
    /// Returns true when navigation was dispatched (not when it completed —
    /// the dialog navigates asynchronously); false when the dialog is
    /// unsupported or anything failed. Never throws.
    /// </summary>
    bool TryNavigate(IntPtr dialogHwnd, string folder);

    /// <summary>
    /// One-way fingerprint of the dialog's address band (control 1001).
    /// Lets the controller verify a dispatched navigation actually moved the
    /// picker (before/after hashes) without ever reading a path into the log.
    /// Returns "none" when the band is missing or unreadable. Never throws.
    /// </summary>
    string ReadAddressFingerprint(IntPtr dialogHwnd);
}

/// <summary>Production <see cref="IFileDialogNavigator"/> over Win32 child
/// windows: address-bar Enter first, filename-box IDOK fallback.
/// No UIA/COM: callable from any thread, though the controller invokes it on
/// the dispatcher. Never throws.
/// </summary>
public sealed class FileDialogNavigator : IFileDialogNavigator
{
    // Long-path ceiling for the filename-box probe (4K chars; anything longer
    // in the box is not a state we navigate from — fail closed).
    private const int MaxProbeChars = 4096;
    // Breadcrumb expand is async; poll this long then give up. Idle-path
    // only, never the hook.
    private const int AddressExpandTimeoutMs = 800;
    // Explorerframe breadcrumb edit (sibling of toolbar 1001 when expanded).
    private const int AddressBandEditId = 41477;

    public bool TryNavigate(IntPtr dialogHwnd, string folder)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return false;
            // Filename box (1148) is the proven Open-dialog path. Win11 Save
            // dialogs often have no 1148 at all — those fall through to the
            // address bar (ThioJoe modern path). Address-bar-first broke
            // Open: a click on the breadcrumb left the dialog in edit mode
            // so IDOK never ran and Cancel could not close it.
            if (TryNavigateFilenameBox(dialogHwnd, folder))
                return true;
            return TryNavigateAddressBar(dialogHwnd, folder);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// ThioJoe modern-dialog path: put the folder in the address band and
    /// Enter. Does not touch the filename box, so Save dialogs keep their
    /// typed name and IDOK is never sent.
    /// </summary>
    private static bool TryNavigateAddressBar(IntPtr dialogHwnd, string folder)
    {
        IntPtr edit = FindAddressEdit(dialogHwnd);
        if (edit == IntPtr.Zero)
        {
            IntPtr toolbar = FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32");
            if (toolbar == IntPtr.Zero || !ClickControl(toolbar))
                return false;
            edit = WaitForAddressEdit(dialogHwnd);
        }
        if (edit == IntPtr.Zero)
            return false;
        if (!SetEditText(edit, folder))
            return false;
        return SendEnter(edit);
    }

    /// <summary>
    /// ThioJoe HasEditControl path: park the typed filename, IDOK a folder
    /// path (navigates), restore the name. Tried first because it is the
    /// proven Open-dialog sequence; Save dialogs without a 1148 fall through
    /// to the address bar.
    /// </summary>
    private static bool TryNavigateFilenameBox(IntPtr dialogHwnd, string folder)
    {
        IntPtr edit = FindFilenameEdit(dialogHwnd);
        if (edit == IntPtr.Zero || !HasCommitButton(dialogHwnd, out IntPtr commit))
            return false;
        string original = ReadEditText(edit);
        if (!SetEditText(edit, folder))
            return false;
        if (!NotifyEditChange(edit))
        {
            RestoreEditText(edit, original);
            return false;
        }
        bool committed = CommitDialog(dialogHwnd, commit);
        RestoreEditText(edit, original);
        return committed;
    }

    /// <summary>
    /// The inner Edit of the "File name:" combo (class <c>Edit</c>, control ID
    /// 1148). Matched on both class and ID: ID alone would also hit the
    /// parent ComboBoxEx32/ComboBox, which must not receive the text.
    /// </summary>
    private static IntPtr FindFilenameEdit(IntPtr dialogHwnd) =>
        FindChild(dialogHwnd, NativeMethods.DialogFileNameControlId, "Edit");

    private static bool HasCommitButton(IntPtr dialogHwnd, out IntPtr commitHwnd)
    {
        commitHwnd = FindChild(dialogHwnd, NativeMethods.DialogCommitButtonId, "Button");
        return commitHwnd != IntPtr.Zero;
    }

    private static IntPtr FindAddressEdit(IntPtr dialogHwnd)
    {
        // 41477 is the expanded breadcrumb ComboBoxEx edit (the one that
        // accepts a path + Enter). 1001 Edit is the same band in some
        // styles; prefer 41477 so we don't SETTEXT a display-only child.
        IntPtr edit = FindChild(dialogHwnd, AddressBandEditId, "Edit");
        return edit != IntPtr.Zero
            ? edit
            : FindChild(dialogHwnd, NativeMethods.DialogAddressBandId, "Edit");
    }

    private static IntPtr WaitForAddressEdit(IntPtr dialogHwnd)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(AddressExpandTimeoutMs);
        while (true)
        {
            IntPtr edit = FindAddressEdit(dialogHwnd);
            if (edit != IntPtr.Zero)
                return edit;
            if (DateTime.UtcNow >= deadline)
                return IntPtr.Zero;
            Thread.Sleep(25);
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

    private static bool ClickControl(IntPtr hwnd)
    {
        try
        {
            if (!NativeMethods.GetClientRect(hwnd, out NativeMethods.RECT rect))
                return false;
            // Left-of-center: the path text, not the dropdown chevron.
            int x = Math.Max(16, (rect.Right - rect.Left) / 3);
            int y = Math.Max(4, (rect.Bottom - rect.Top) / 2);
            IntPtr pos = MakeLParam(x, y);
            IntPtr down = NativeMethods.SendMessageTimeout(
                hwnd, NativeMethods.WM_LBUTTONDOWN, (IntPtr)NativeMethods.MK_LBUTTON, pos,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
            if (down == IntPtr.Zero)
                return false;
            IntPtr up = NativeMethods.SendMessageTimeout(
                hwnd, NativeMethods.WM_LBUTTONUP, IntPtr.Zero, pos,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
            return up != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    private static bool SendEnter(IntPtr hwnd)
    {
        try
        {
            // Posted key-down/up, not SendMessage: the dialog treats queued
            // input as a real Enter (ThioJoe). Scan 0x1C; up has transition bits.
            IntPtr vk = (IntPtr)NativeMethods.VK_RETURN;
            IntPtr downL = (IntPtr)0x001C0001;
            IntPtr upL = unchecked((IntPtr)(nint)unchecked((int)0xC01C0001));
            if (!NativeMethods.PostMessage(hwnd, NativeMethods.WM_KEYDOWN, vk, downL))
                return false;
            return NativeMethods.PostMessage(hwnd, NativeMethods.WM_KEYUP, vk, upL);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr MakeLParam(int low, int high) =>
        (IntPtr)((high << 16) | (low & 0xFFFF));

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

    private static string ReadEditText(IntPtr editHwnd)
    {
        try
        {
            var text = new StringBuilder(MaxProbeChars);
            int copied = NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text);
            return copied <= 0 ? string.Empty : text.ToString();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void RestoreEditText(IntPtr editHwnd, string original)
    {
        // Best-effort: navigation already dispatched (or failed closed). A
        // restore miss leaves the folder path in the box — ugly, not a save.
        try
        {
            if (!SetEditText(editHwnd, original ?? string.Empty))
                return;
            NotifyEditChange(editHwnd);
        }
        catch { }
    }

    private static bool SetEditText(IntPtr editHwnd, string folder)
    {
        try
        {
            // WM_SETTEXT returns non-zero on success.
            return NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_SETTEXT, IntPtr.Zero, new StringBuilder(folder)) != 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Tells the filename combo its edit changed (CBN_EDITCHANGE), so the
    /// dialog adopts the programmed text synchronously. Without this the
    /// dialog's async box re-sync wipes the text within ~500ms and the later
    /// commit steers nothing (proven live). The notification goes to the
    /// combo (the edit's parent) carrying the filename control ID, exactly as
    /// a user keystroke would surface. Timeout-ceilinged: a hung dialog fails
    /// closed instead of blocking the dispatcher.
    /// </summary>
    private static bool NotifyEditChange(IntPtr editHwnd)
    {
        try
        {
            IntPtr combo = NativeMethods.GetParent(editHwnd);
            if (combo == IntPtr.Zero)
                return false;
            IntPtr wParam = (IntPtr)((NativeMethods.DialogFileNameControlId & 0xFFFF)
                | (NativeMethods.CBN_EDITCHANGE << 16));
            IntPtr sent = NativeMethods.SendMessageTimeout(
                combo, NativeMethods.WM_COMMAND, wParam, editHwnd,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
            return sent != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    private const uint CommitTimeoutMs = 2000;

    /// <inheritdoc/>
    public string ReadAddressFingerprint(IntPtr dialogHwnd)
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
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogAddressBandId)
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

    private static bool CommitDialog(IntPtr dialogHwnd, IntPtr commitHwnd)
    {
        // Standard Open/Save-button click delivered as WM_COMMAND IDOK/BN_CLICKED —
        // never global SendKeys (which would land wherever focus happens to
        // be). A bare existing-folder path NAVIGATES (standard behavior in
        // both Open and Save kinds) and can never commit a save: Directory.Exists
        // plus SETTEXT of that folder is the whole payload. Timeout-ceilinged
        // for the same reason as the notify above.
        try
        {
            IntPtr wParam = (IntPtr)((NativeMethods.DialogCommitButtonId & 0xFFFF)
                | (NativeMethods.BN_CLICKED << 16));
            IntPtr sent = NativeMethods.SendMessageTimeout(
                dialogHwnd, NativeMethods.WM_COMMAND, wParam, commitHwnd,
                NativeMethods.SMTO_NORMAL, CommitTimeoutMs, out _);
            return sent != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }
}
