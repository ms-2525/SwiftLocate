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
/// Safety contract (load-bearing):
/// the filename box (control 1148) is used only when it is EMPTY — a typed
/// filename is in-progress user intent and is never clobbered. That makes
/// the IDOK commit safe in both kinds: a bare existing-folder path
/// NAVIGATES (standard dialog behavior) and can never commit a save.
/// Anything unrecognized (custom pickers, elevated dialogs, missing
/// controls) fails closed with false. Never throws.
/// <para/>
/// Steering shape (proven live on Win11, 3/3 runs — the naive shape provably
/// cannot work): a bare WM_SETTEXT is reverted by the dialog's async box
/// re-sync within ~500ms, and a posted Enter is ignored, so the dialog never
/// moves. The working sequence is SETTEXT → CBN_EDITCHANGE to the combo (the
/// dialog adopts the text synchronously) → WM_COMMAND IDOK click (standard
/// Open-button behavior: a folder path navigates). All sends are synchronous
/// with a timeout ceiling, so a hung dialog fails closed instead of blocking.
/// <para/>
/// Win32, not UIA, by observed necessity (2026-09-10): UIA's descendant walk
/// structurally omits the dialog's bottom pane (no 1148/1001 edit is ever
/// exposed — verified live on Win11 26100), while the child HWNDs exist
/// synchronously at dialog creation, so no retry loop is needed either.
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
/// windows + <c>WM_SETTEXT</c> + CBN_EDITCHANGE notify + IDOK commit.
/// No UIA/COM: callable from any thread, though the controller invokes it on
/// the dispatcher. Never throws.
/// </summary>
public sealed class FileDialogNavigator : IFileDialogNavigator
{
    // Long-path ceiling for the filename-box probe (4K chars; anything longer
    // in the box is not a state we navigate from — fail closed).
    private const int MaxProbeChars = 4096;

    public bool TryNavigate(IntPtr dialogHwnd, string folder)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return false;
            IntPtr edit = FindFilenameEdit(dialogHwnd);
            if (edit == IntPtr.Zero || !HasCommitButton(dialogHwnd, out IntPtr commit))
                return false;
            if (!IsEditEmpty(edit))
                return false;
            // A failed text-set must not fall through to commit (a commit on
            // the stale box content would be a no-op beep at best).
            if (!SetEditText(edit, folder))
                return false;
            if (!NotifyEditChange(edit))
                return false;
            return CommitDialog(dialogHwnd, commit);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The inner Edit of the "File name:" combo (class <c>Edit</c>, control ID
    /// 1148). Matched on both class and ID: ID alone would also hit the
    /// parent ComboBoxEx32/ComboBox, which must not receive the text.
    /// </summary>
    private static IntPtr FindFilenameEdit(IntPtr dialogHwnd)
    {
        IntPtr found = IntPtr.Zero;
        try
        {
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (found == IntPtr.Zero
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogFileNameControlId
                        && ClassOf(hwnd) == "Edit")
                        found = hwnd;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    private static bool HasCommitButton(IntPtr dialogHwnd, out IntPtr commitHwnd)
    {
        IntPtr found = IntPtr.Zero;
        try
        {
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (found == IntPtr.Zero
                        && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogCommitButtonId
                        && ClassOf(hwnd) == "Button")
                        found = hwnd;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        commitHwnd = found;
        return found != IntPtr.Zero;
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

    private static bool IsEditEmpty(IntPtr editHwnd)
    {
        try
        {
            var text = new StringBuilder(MaxProbeChars);
            int copied = NativeMethods.SendMessageText(
                editHwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text);
            if (copied <= 0)
                return true;
            return string.IsNullOrWhiteSpace(text.ToString());
        }
        catch
        {
            return false;
        }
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

    // Address band control ID (breadcrumb toolbar text, e.g. "Address: X").
    // Matched on ID only: unlike the filename box (where the ID is shared up
    // the combo chain and the class disambiguates), nothing else in a dialog
    // carries 1001, and band classes vary across dialog styles.
    private const int DialogAddressBandId = 1001;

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
                        && NativeMethods.GetDlgCtrlID(hwnd) == DialogAddressBandId)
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
        // Standard Open-button click delivered as WM_COMMAND IDOK/BN_CLICKED —
        // never global SendKeys (which would land wherever focus happens to
        // be). A bare existing-folder path NAVIGATES (standard behavior in
        // both Open and Save kinds) and can never commit anything: the
        // empty-only guard above guarantees no filename is present.
        // Timeout-ceilinged for the same reason as the notify above.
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
