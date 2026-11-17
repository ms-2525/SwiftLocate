using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// One path remembered by the <c>@recent</c> list: the first spelling stored,
/// its latest successful kind, how many times it was opened from Global
/// Search, and when it was last opened (UTC Unix milliseconds).
/// </summary>
public sealed record RecentItem(string Path, bool IsFolder, int Opens, long LastOpenedMs);

/// <summary>
/// The Recent list (docs/Recent-Logic.md): every successful open from Global
/// Search, one entry per full path ignoring case, ranked by open count
/// descending, then last-open descending, then full path A→Z. Cap 50; a new
/// open always enters and evicts the lowest-ranked old entry. Nothing on disk
/// is read here — path existence is an injected predicate at render, so the
/// store stays pure. Persistence is the root <c>globalSearchRecent</c> array
/// in <see cref="SearchSettings"/>. Never throws.
/// </summary>
public sealed class GlobalSearchRecent
{
    /// <summary>List cap (owner default): lowest-ranked old entry leaves.</summary>
    public const int MaxEntries = 50;

    private readonly List<RecentItem> _entries = new();

    /// <summary>
    /// Loads saved entries: trims and normalises paths, drops empty/invalid
    /// duplicates, caps at <see cref="MaxEntries"/>. Never throws.
    /// </summary>
    public GlobalSearchRecent(IEnumerable<RecentItem?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            foreach (RecentItem? raw in saved)
            {
                if (raw is null || _entries.Count >= MaxEntries)
                    continue;
                string path = FolderPathNormalizer.Normalize(raw.Path);
                if (path.Length == 0 || Contains(path))
                    continue;
                _entries.Add(new RecentItem(
                    path,
                    raw.IsFolder,
                    Math.Max(1, raw.Opens),
                    Math.Max(0, raw.LastOpenedMs)));
            }
        }
        catch { }
    }

    /// <summary>How many paths are remembered (snapshot).</summary>
    public int Count
    {
        get
        {
            lock (_entries) { return _entries.Count; }
        }
    }

    /// <summary>
    /// The ranked snapshot: open count high to low, then newest last open,
    /// then full path A→Z ignoring case. Mutating it changes nothing.
    /// Never throws.
    /// </summary>
    public IReadOnlyList<RecentItem> Entries
    {
        get
        {
            try
            {
                lock (_entries)
                {
                    var list = _entries.ToList();
                    list.Sort(Compare);
                    return list;
                }
            }
            catch
            {
                return Array.Empty<RecentItem>();
            }
        }
    }

    /// <summary>
    /// Records one successful open: adds one to that path's count, sets its
    /// last-open time, and keeps the first stored spelling. A new path enters
    /// the list; when the list is full the lowest-ranked old entry is
    /// forgotten (the just-recorded entry is never the one dropped).
    /// False for a blank path. Never throws.
    /// </summary>
    public bool Record(string? path, bool isFolder, long nowUnixMs)
    {
        try
        {
            string normalized = FolderPathNormalizer.Normalize(path);
            if (normalized.Length == 0)
                return false;
            lock (_entries)
            {
                int at = IndexOf(normalized);
                if (at >= 0)
                {
                    RecentItem current = _entries[at];
                    _entries[at] = current with
                    {
                        IsFolder = isFolder,
                        Opens = current.Opens + 1,
                        LastOpenedMs = nowUnixMs,
                    };
                    return true;
                }
                _entries.Add(new RecentItem(normalized, isFolder, 1, nowUnixMs));
                if (_entries.Count > MaxEntries)
                    EvictOldest(keepAt: _entries.Count - 1);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// How many times one remembered path was opened from Global Search; 0
    /// when the path is not remembered (or the text is blank). The lookup is
    /// case-insensitive, the same identity <see cref="Record"/> uses, so the
    /// badge reads exactly the number that orders the list. Never throws.
    /// </summary>
    public int OpensOf(string? path)
    {
        try
        {
            string normalized = FolderPathNormalizer.Normalize(path);
            if (normalized.Length == 0)
                return 0;
            lock (_entries)
            {
                int at = IndexOf(normalized);
                return at < 0 ? 0 : _entries[at].Opens;
            }
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>Forgets every entry and its count. Never throws.</summary>
    public void Clear()
    {
        try
        {
            lock (_entries) { _entries.Clear(); }
        }
        catch { }
    }

    /// <summary>
    /// Forgets one remembered path (the row's × in <c>@recent</c> mode):
    /// one entry per full path ignoring case, first spelling stored. True
    /// when an entry was removed. Blank or unknown paths change nothing.
    /// Never throws.
    /// </summary>
    public bool Remove(string? path)
    {
        try
        {
            string normalized = FolderPathNormalizer.Normalize(path);
            if (normalized.Length == 0)
                return false;
            lock (_entries)
            {
                int at = IndexOf(normalized);
                if (at < 0)
                    return false;
                _entries.RemoveAt(at);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Snapshot for <see cref="SearchSettings"/>, ranked. Never throws.</summary>
    public RecentItem[] ToSaved()
    {
        try
        {
            return Entries.ToArray();
        }
        catch
        {
            return Array.Empty<RecentItem>();
        }
    }

    /// <summary>
    /// Reads the root <c>globalSearchRecent</c> array from a settings object.
    /// A missing, wrong-shaped, or unreadable list is empty; one bad entry is
    /// skipped on its own. Never throws.
    /// </summary>
    public static IReadOnlyList<RecentItem> Read(JsonElement root)
    {
        var list = new List<RecentItem>();
        try
        {
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("globalSearchRecent", out JsonElement node) ||
                node.ValueKind != JsonValueKind.Array)
            {
                return list;
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (JsonElement entry in node.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object || list.Count >= MaxEntries)
                    continue;
                string path = entry.TryGetProperty("path", out JsonElement savedPath) &&
                    savedPath.ValueKind == JsonValueKind.String
                        ? savedPath.GetString() ?? string.Empty
                        : string.Empty;
                path = FolderPathNormalizer.Normalize(path);
                if (path.Length == 0 || !seen.Add(path))
                    continue;
                bool isFolder = entry.TryGetProperty("isFolder", out JsonElement folder) &&
                    (folder.ValueKind == JsonValueKind.True || folder.ValueKind == JsonValueKind.False) &&
                    folder.GetBoolean();
                int opens = 1;
                if (entry.TryGetProperty("opens", out JsonElement savedOpens) &&
                    savedOpens.ValueKind == JsonValueKind.Number &&
                    savedOpens.TryGetInt32(out int parsedOpens))
                {
                    opens = Math.Max(1, parsedOpens);
                }
                long lastOpened = 0;
                if (entry.TryGetProperty("lastOpenedMs", out JsonElement savedLast) &&
                    savedLast.ValueKind == JsonValueKind.Number &&
                    savedLast.TryGetInt64(out long parsedLast))
                {
                    lastOpened = Math.Max(0, parsedLast);
                }
                list.Add(new RecentItem(path, isFolder, opens, lastOpened));
            }
        }
        catch { }
        return list;
    }

    /// <summary>
    /// Appends the root <c>globalSearchRecent</c> array to serializer-built
    /// settings JSON. An empty list returns <paramref name="settingsJson"/>
    /// unchanged so an untouched file stays byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(
        string settingsJson, IEnumerable<RecentItem?>? entries)
    {
        try
        {
            var cleaned = new List<object>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entries is not null)
            {
                foreach (RecentItem? raw in entries)
                {
                    if (raw is null || cleaned.Count >= MaxEntries)
                        continue;
                    string path = FolderPathNormalizer.Normalize(raw.Path);
                    if (path.Length == 0 || !seen.Add(path))
                        continue;
                    cleaned.Add(new
                    {
                        path,
                        isFolder = raw.IsFolder,
                        opens = Math.Max(1, raw.Opens),
                        lastOpenedMs = Math.Max(0, raw.LastOpenedMs),
                    });
                }
            }
            if (cleaned.Count == 0)
                return settingsJson;
            return SettingsJson.Append(settingsJson, "globalSearchRecent", cleaned);
        }
        catch
        {
            return settingsJson;
        }
    }

    /// <summary>Ranking: count high, time new, path A→Z. Never throws.</summary>
    private static int Compare(RecentItem left, RecentItem right)
    {
        int byCount = right.Opens.CompareTo(left.Opens);
        if (byCount != 0)
            return byCount;
        int byTime = right.LastOpenedMs.CompareTo(left.LastOpenedMs);
        if (byTime != 0)
            return byTime;
        return string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// True when <paramref name="candidate"/> ranks below
    /// <paramref name="current"/>: lower count, older last open, then path
    /// Z→A. Never throws.
    /// </summary>
    private static bool RanksBelow(RecentItem candidate, RecentItem current)
    {
        if (candidate.Opens != current.Opens)
            return candidate.Opens < current.Opens;
        if (candidate.LastOpenedMs != current.LastOpenedMs)
            return candidate.LastOpenedMs < current.LastOpenedMs;
        return string.Compare(
            candidate.Path, current.Path, StringComparison.OrdinalIgnoreCase) > 0;
    }

    /// <summary>
    /// Removes the lowest-ranked entry except the one just recorded. Never
    /// throws.
    /// </summary>
    private void EvictOldest(int keepAt)
    {
        int victim = -1;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (i == keepAt)
                continue;
            if (victim < 0 || RanksBelow(_entries[i], _entries[victim]))
                victim = i;
        }
        if (victim >= 0)
            _entries.RemoveAt(victim);
    }

    private bool Contains(string path) => IndexOf(path) >= 0;

    private int IndexOf(string path)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Path, path, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
