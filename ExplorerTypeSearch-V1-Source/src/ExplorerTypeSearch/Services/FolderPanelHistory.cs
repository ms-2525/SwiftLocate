namespace ExplorerTypeSearch.Services;

/// <summary>
/// Recently visited folders (the panel's History section). Cap 20, newest
/// first, revisiting moves to the top instead of repeating. Records Explorer
/// visits (fed by the single visit rule via the visit notification) and panel
/// jumps. Pure list rules; persistence lives in
/// <see cref="FolderPanelSettings"/> (load via the constructor, save via
/// <see cref="ToSaved"/>). Never throws.
/// </summary>
public sealed class FolderPanelHistory
{
    /// <summary>History length cap (owner decision): newest 20 win.</summary>
    public const int MaxEntries = 20;

    private readonly List<string> _entries = new();

    /// <summary>
    /// Loads saved entries (oldest or newest first — every entry is
    /// re-recorded newest-first through the same rule). Trims, drops empty,
    /// dedupes (case-insensitive), caps. Never throws.
    /// </summary>
    public FolderPanelHistory(IEnumerable<string?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            // Saved newest-first stays newest-first by recording oldest-first.
            var list = saved.ToList();
            for (int i = list.Count - 1; i >= 0; i--)
                RecordVisit(list[i]);
        }
        catch { }
    }

    /// <summary>Newest first. The list is a snapshot (mutating it changes nothing).</summary>
    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (_entries) { return _entries.ToList(); }
        }
    }

    /// <summary>
    /// Records a visit: trims, ignores null/empty, moves revisits to the
    /// top, caps at <see cref="MaxEntries"/>. True when the list changed.
    /// Callers pass already-validated folders (Explorer visits arrive
    /// pre-validated from the visit rule; jumps navigate validated targets),
    /// so this method trusts non-empty input. Never throws.
    /// </summary>
    public bool RecordVisit(string? folder)
    {
        try
        {
            string path = (folder ?? string.Empty).Trim();
            if (path.Length == 0)
                return false;
            lock (_entries)
            {
                int at = _entries.FindIndex(e =>
                    string.Equals(e, path, StringComparison.OrdinalIgnoreCase));
                if (at == 0)
                    return false;
                if (at > 0)
                    _entries.RemoveAt(at);
                _entries.Insert(0, path);
                while (_entries.Count > MaxEntries)
                    _entries.RemoveAt(_entries.Count - 1);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Snapshot for <see cref="FolderPanelSettings"/> (newest first). Never throws.</summary>
    public string[] ToSaved()
    {
        try
        {
            lock (_entries) { return _entries.ToArray(); }
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
