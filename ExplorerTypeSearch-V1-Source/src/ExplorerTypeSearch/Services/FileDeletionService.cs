using System.IO;
using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Outcome of one Shell delete request. Never throws past the boundary —
/// failures surface here, not as exceptions.
/// </summary>
public enum FileDeletionOutcome
{
    /// <summary>Shell reports success (file gone or on its way to the bin).</summary>
    Deleted,
    /// <summary>User cancelled at the Shell confirm dialog, or nothing to do.</summary>
    Cancelled,
    /// <summary>Shell refused/failed (locked, access, vanished mid-flight, …).</summary>
    Failed,
}

/// <summary>
/// File-delete boundary: native-equivalent Explorer delete of one result.
/// Production implementation is <see cref="FileDeletionService"/> (Shell
/// <c>SHFileOperationW</c> <c>FO_DELETE</c> — the same confirm + progress UI
/// Explorer itself shows); tests substitute a recording fake to prove the
/// orchestrator deletes exactly the popup's highlighted path — never
/// Explorer's possibly-stale native focus.
/// </summary>
public interface IFileDeleter
{
    /// <summary>
    /// Deletes <paramref name="fullPath"/> with <paramref name="ownerHwnd"/>
    /// as the dialog owner. <paramref name="permanent"/> false recycles
    /// (<c>FOF_ALLOWUNDO</c>); true permanently deletes (Shift+Delete).
    /// Never throws.
    /// </summary>
    FileDeletionOutcome Delete(IntPtr ownerHwnd, string fullPath, bool permanent);
}

/// <summary>
/// Sole Shell-delete owner (one concept = one file). Uses
/// <c>SHFileOperationW</c> <c>FO_DELETE</c> so confirmations, progress, errors
/// and recycle-bin behavior are byte-for-byte what native Explorer shows —
/// no custom dialog, no <c>File.Delete</c> (no undo, no UI). Must run on an
/// STA thread (the WPF dispatcher qualifies); never call from the hook
/// thread. Fail-soft: any doubt returns <see cref="FileDeletionOutcome.Failed"/>
/// without throwing — callers refresh and stay in session either way.
/// </summary>
public sealed class FileDeletionService : IFileDeleter
{
    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOCONFIRMMKDIR = 0x0200;
    // Native Explorer warns when a recycle cannot hold the file and it would
    // be permanently deleted instead. Without this flag the same dialog
    // promises the Recycle Bin and then deletes the file for good.
    private const ushort FOF_WANTNUKEWARNING = 0x4000;
    // NOTE: FOF_NOCONFIRMATION (0x10) and FOF_SILENT (0x4) are deliberately
    // the user must see the same confirm dialog native Explorer shows. Error
    // UI stays enabled for the same reason (locked file, access denied).

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

    /// <summary>
    /// The exact SHFileOperation flag set (pinned by a literal test): the
    /// native confirm/progress UI stays on, a recycle tries the Recycle Bin
    /// first, and a file too large for it warns before a permanent delete.
    /// Never throws.
    /// </summary>
    internal static ushort FlagsFor(bool permanent) =>
        (ushort)(FOF_NOCONFIRMMKDIR | FOF_WANTNUKEWARNING | (permanent ? 0 : FOF_ALLOWUNDO));

    public FileDeletionOutcome Delete(IntPtr ownerHwnd, string fullPath, bool permanent)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fullPath))
                return FileDeletionOutcome.Cancelled;
            // Single existence probe (same pattern as the selection mirror):
            // a vanished target is "nothing to do", not an error popup.
            if (!Path.Exists(fullPath))
                return FileDeletionOutcome.Cancelled;

            ushort flags = FlagsFor(permanent);

            // Double-null-terminated list (single entry + empty terminator).
            var op = new SHFILEOPSTRUCT
            {
                hwnd = ownerHwnd,
                wFunc = FO_DELETE,
                pFrom = fullPath + "\0\0",
                pTo = null,
                fFlags = flags,
                fAnyOperationsAborted = false,
                hNameMappings = IntPtr.Zero,
                lpszProgressTitle = null,
            };
            int rc = SHFileOperation(ref op);
            if (op.fAnyOperationsAborted)
                return FileDeletionOutcome.Cancelled;
            return rc == 0 ? FileDeletionOutcome.Deleted : FileDeletionOutcome.Failed;
        }
        catch
        {
            return FileDeletionOutcome.Failed;
        }
    }
}
