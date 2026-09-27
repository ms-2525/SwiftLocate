using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// State owner for dialog folder-follow (Listary Quick Switch parity):
/// remembers the last visited Explorer folder and, per foreground file
/// dialog, whether Explorer was visited after the dialog appeared and what
/// the dialog was last synced to. Single owner — the controller only feeds
/// observations (<see cref="NoteExplorerFolder"/>, <see cref="NoteDialogSeen"/>,
/// <see cref="RefreshExplorerFolder"/>) and asks (<see cref="ShouldSyncDialog"/>),
/// then reports attempts via <see cref="MarkSynced"/>.
/// <para/>
/// Ordering uses a monotonic sequence instead of wall-clock time: tests stay
/// deterministic (no same-tick flakes) and the "visited after" question is
/// exactly a counter comparison. Never throws: invalid input is ignored,
/// queries on unknown dialogs return false (fail closed).
/// Disk: one <see cref="Directory.Exists"/> probe per noted Explorer folder
/// (foreground changes and FileList keystrokes are rare — never per-render).
/// </summary>
public sealed class DialogFolderSyncService
{
    private readonly object _gate = new();
    private string _lastExplorerFolder = string.Empty;
    private long _explorerVersion;
    private readonly Dictionary<IntPtr, DialogSyncState> _dialogs = new();

    // Soak guard: HWNDs are reused but never "closed" from our side, so the
    // map would grow one entry per dialog forever. 64 live dialogs at once
    // is absurd — wholesale reset past the cap only costs one missed sync.
    private const int MaxTrackedDialogs = 64;

    private sealed record DialogSyncState(long ExplorerVersionAtFirstSeen, string LastSyncedFolder);

    /// <summary>
    /// Raised once per recorded Explorer visit (after <see
    /// cref="NoteExplorerFolder"/> validates and stores the folder; carries
    /// the normalized path). The ONE additive notification the folder-panel
    /// history reuses — no second visit rule lives anywhere. Raised outside
    /// the lock (subscribers persist to disk); never throws past subscribers
    /// (a throwing subscriber is swallowed so visits keep working).
    /// </summary>
    public event Action<string>? ExplorerVisitRecorded;

    /// <summary>
    /// Last visited Explorer folder. Empty when none is known yet.
    /// </summary>
    public string LastExplorerFolder
    {
        get { lock (_gate) { return _lastExplorerFolder; } }
    }

    /// <summary>
    /// Records an Explorer folder visit. Ignores null/empty/missing folders
    /// (a failed resolve must never clear the last good folder). Returns true
    /// when the visit was recorded (lets the controller log the follow target
    /// honestly — a rejected visit must not look noted). Never throws.
    /// <para/>
    /// Same-folder clicks still count: the owner brings the already-open
    /// Explorer window to the foreground and then the picker, which is the
    /// Quick Switch "return". Loop prevention is <see cref="MarkSynced"/>
    /// (already-synced), not a same-folder skip here.
    /// </summary>
    public bool NoteExplorerFolder(string? folder)
    {
        string normalized;
        try
        {
            if (!TryNormalizeExisting(folder, out normalized))
                return false;
            lock (_gate)
            {
                _lastExplorerFolder = normalized;
                _explorerVersion++;
            }
        }
        catch { return false; }
        // Outside the lock: subscribers persist (disk IO) and must never
        // block or break the visit itself.
        try { ExplorerVisitRecorded?.Invoke(normalized); } catch { }
        return true;
    }

    /// <summary>
    /// Applies a live re-read of the Explorer window's current folder.
    /// Same-window navigation and tab switches fire no foreground event, so
    /// the last visit can still name the folder the user has already left.
    /// <para/>
    /// Unlike <see cref="NoteExplorerFolder"/> this is not a visit: a
    /// same-path re-read is a no-op (must not impersonate "returned from
    /// Explorer" for a dialog that just opened). A <em>different</em> path
    /// updates last-folder and versions, which re-arms already-synced
    /// dialogs. Invalid/missing input is ignored. Never throws.
    /// </summary>
    public bool RefreshExplorerFolder(string? folder)
    {
        try
        {
            if (!TryNormalizeExisting(folder, out string normalized))
                return false;
            lock (_gate)
            {
                if (string.Equals(_lastExplorerFolder, normalized, StringComparison.OrdinalIgnoreCase))
                    return false;
                _lastExplorerFolder = normalized;
                _explorerVersion++;
                return true;
            }
        }
        catch { return false; }
    }

    /// <summary>
    /// Stable folder identity for already-synced comparisons (full path,
    /// trailing slash stripped except drive roots). Never throws past the
    /// caller — invalid input surfaces as empty.
    /// </summary>
    private static string NormalizeFolder(string folder)
    {
        string full = Path.GetFullPath(folder);
        return full.Length > 3
            ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            : full;
    }

    private static bool TryNormalizeExisting(string? folder, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return false;
        normalized = NormalizeFolder(folder);
        return normalized.Length != 0;
    }

    /// <summary>
    /// Records that a file dialog became foreground. First sighting pins the
    /// current Explorer version so "visited after" is answerable later;
    /// repeat sightings never move the pin (otherwise the dialog could never
    /// be "returned to"). Zero handles are ignored. Never throws.
    /// </summary>
    public void NoteDialogSeen(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero)
                return;
            lock (_gate)
            {
                if (!_dialogs.ContainsKey(dialogHwnd))
                {
                    if (_dialogs.Count >= MaxTrackedDialogs)
                        _dialogs.Clear();
                    _dialogs[dialogHwnd] = new DialogSyncState(_explorerVersion, string.Empty);
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// True when the dialog should now navigate to the last Explorer folder
    /// (see <see cref="DialogFolderSyncPolicy"/>). Unknown dialogs return
    /// false — callers normally call <see cref="NoteDialogSeen"/> first.
    /// Never throws; <paramref name="targetFolder"/> is empty when false.
    /// </summary>
    public bool ShouldSyncDialog(IntPtr dialogHwnd, out string targetFolder)
    {
        targetFolder = string.Empty;
        try
        {
            lock (_gate)
            {
                if (dialogHwnd == IntPtr.Zero || !_dialogs.TryGetValue(dialogHwnd, out var state))
                    return false;
                string folder = _lastExplorerFolder;
                bool hasFolder = folder.Length != 0;
                bool visitedAfter = _explorerVersion > state.ExplorerVersionAtFirstSeen;
                bool alreadySynced = folder.Length != 0 &&
                    string.Equals(folder, state.LastSyncedFolder, StringComparison.OrdinalIgnoreCase);
                if (!DialogFolderSyncPolicy.ShouldSync(hasFolder, visitedAfter, alreadySynced))
                    return false;
                targetFolder = folder;
                return true;
            }
        }
        catch
        {
            targetFolder = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// Closed-vocabulary reason <see cref="ShouldSyncDialog"/> is currently
    /// false for a dialog (see <see cref="DialogSyncReasons"/>; empty when it
    /// should sync). Lets the controller log one greppable line instead of a
    /// free-text guess. Never throws.
    /// </summary>
    public string SyncBlockReason(IntPtr dialogHwnd)
    {
        try
        {
            lock (_gate)
            {
                if (!_dialogs.TryGetValue(dialogHwnd, out var state))
                    return DialogSyncReasons.NotReturn;
                if (_lastExplorerFolder.Length == 0)
                    return DialogSyncReasons.NoFolder;
                if (_explorerVersion <= state.ExplorerVersionAtFirstSeen)
                    return DialogSyncReasons.NotReturn;
                if (string.Equals(_lastExplorerFolder, state.LastSyncedFolder, StringComparison.OrdinalIgnoreCase))
                    return DialogSyncReasons.AlreadySynced;
                return string.Empty;
            }
        }
        catch
        {
            return DialogSyncReasons.NotReturn;
        }
    }

    /// <summary>
    /// Records a sync attempt for a dialog (call after navigating, whether it
    /// succeeded or failed-closed on an unsupported dialog — either way the
    /// same folder must not be retried on every foreground flicker; a NEW
    /// Explorer folder still re-arms). Unknown dialogs are ignored.
    /// Never throws.
    /// </summary>
    public void MarkSynced(IntPtr dialogHwnd, string folder)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folder))
                return;
            string normalized = NormalizeFolder(folder);
            if (normalized.Length == 0)
                return;
            lock (_gate)
            {
                if (_dialogs.TryGetValue(dialogHwnd, out var state))
                    _dialogs[dialogHwnd] = state with { LastSyncedFolder = normalized };
            }
        }
        catch { }
    }
}
