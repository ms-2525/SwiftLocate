using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>One picked file or folder inside a list alias.</summary>
public sealed record ListAliasItem(string Path, bool IsFolder);

/// <summary>One saved list alias with its ordered items.</summary>
public sealed record ListAliasList(string Alias, ListAliasItem[] Items);

/// <summary>
/// Ordered list aliases for Global Search (docs/List-Aliases-Logic.md).
/// Typed as <c>@name</c> as the first word, a list alias shows only its picked
/// files and folders; typing more narrows by full-path contains. One name
/// holds up to <see cref="MaxItemsPerList"/> items; the number of lists is
/// uncapped. Names share the folder-alias shape (one owner:
/// <see cref="FolderAliases"/>), stored lower-case, a leading <c>@</c>
/// stripped. Items use the favourites path normalisation (one owner:
/// <see cref="FolderPathNormalizer"/>). Only existing files or folders join;
/// a duplicate path in the same list is refused. Order is add order; up/down
/// moves and Sort A to Z persist. Rename keeps items. Persistence lives in
/// <see cref="SearchSettings"/> at the root <c>listAliases</c> key. Existence
/// is injected so the rules stay testable without disk. Never throws.
/// </summary>
public sealed class ListAliases
{
    /// <summary>Longest accepted alias name (shares the folder-alias rule).</summary>
    public const int MaxAliasLength = FolderAliases.MaxAliasLength;

    /// <summary>Most rows one list holds (owner decision 2026-11-16).</summary>
    public const int MaxItemsPerList = 200;

    /// <summary>Add-list outcome (drives the plain user message).</summary>
    public enum AddListResult
    {
        Added,
        Duplicate,
        InvalidAlias,
        Reserved,
    }

    /// <summary>Rename outcome (drives the plain user message).</summary>
    public enum RenameResult
    {
        Renamed,
        NotFound,
        Duplicate,
        InvalidName,
        Reserved,
    }

    /// <summary>Add-item outcome (drives the plain user message).</summary>
    public enum AddItemResult
    {
        Added,
        NoSuchList,
        Duplicate,
        InvalidPath,
        NotFoundOnDisk,
        ListFull,
    }

    private readonly List<string> _order = new();
    private readonly Dictionary<string, List<ListAliasItem>> _itemsByAlias =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Loads saved lists: trims names, drops invalid names and empty paths,
    /// dedupes case-insensitive, caps each list at
    /// <see cref="MaxItemsPerList"/>, preserves order. Never throws.
    /// </summary>
    public ListAliases(IEnumerable<ListAliasList?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            foreach (ListAliasList? raw in saved)
            {
                if (raw is null)
                    continue;
                string alias = FolderAliases.NormalizeAlias(raw.Alias);
                if (!FolderAliases.IsAliasNameValid(alias) || _itemsByAlias.ContainsKey(alias))
                    continue;
                var items = new List<ListAliasItem>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (raw.Items is not null)
                {
                    foreach (ListAliasItem? item in raw.Items)
                    {
                        if (item is null || items.Count >= MaxItemsPerList)
                            break;
                        string path = FolderPathNormalizer.Normalize(item.Path);
                        if (path.Length == 0 || !seen.Add(path))
                            continue;
                        items.Add(new ListAliasItem(path, item.IsFolder));
                    }
                }
                _order.Add(alias);
                _itemsByAlias[alias] = items;
            }
        }
        catch { }
    }

    /// <summary>How many lists are saved (snapshot).</summary>
    public int Count
    {
        get { lock (_itemsByAlias) { return _order.Count; } }
    }

    /// <summary>List names in saved order (snapshot).</summary>
    public IReadOnlyList<string> Names
    {
        get { lock (_itemsByAlias) { return _order.ToList(); } }
    }

    /// <summary>How many items a list holds, or 0 when missing (snapshot).</summary>
    public int ItemCount(string? alias)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            lock (_itemsByAlias)
                return _itemsByAlias.TryGetValue(name, out var items) ? items.Count : 0;
        }
        catch { return 0; }
    }

    /// <summary>True when the list alias is saved (snapshot).</summary>
    public bool Exists(string? alias)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            lock (_itemsByAlias) { return _itemsByAlias.ContainsKey(name); }
        }
        catch { return false; }
    }

    /// <summary>
    /// True when a saved list names <paramref name="aliasName"/> (rule 19: an
    /// alias and a snippet can never be the same word). The snippet store's
    /// one question for lists. Never throws.
    /// </summary>
    public bool Has(string? aliasName)
    {
        try
        {
            string needle = FolderAliases.NormalizeAlias(aliasName);
            if (!FolderAliases.IsAliasNameValid(needle))
                return false;
            lock (_itemsByAlias) { return _itemsByAlias.ContainsKey(needle); }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Items of a list in order (snapshot, empty when missing).</summary>
    public IReadOnlyList<ListAliasItem> Items(string? alias)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.TryGetValue(name, out var items))
                    return Array.Empty<ListAliasItem>();
                return items.ToList();
            }
        }
        catch { return Array.Empty<ListAliasItem>(); }
    }

    /// <summary>
    /// Validates and appends a list at the end. <paramref name="reserved"/>
    /// answers "does another feature already own this word?" (a folder alias,
    /// the built-in recent word, a saved snippet). Never throws.
    /// </summary>
    public AddListResult TryAddList(string? aliasRaw, Func<string, bool>? reserved = null)
    {
        try
        {
            string alias = FolderAliases.NormalizeAlias(aliasRaw);
            if (!FolderAliases.IsAliasNameValid(alias))
                return AddListResult.InvalidAlias;
            bool claimed = false;
            try { claimed = reserved?.Invoke(alias) == true; }
            catch { claimed = false; }
            if (claimed)
                return AddListResult.Reserved;
            lock (_itemsByAlias)
            {
                if (_itemsByAlias.ContainsKey(alias))
                    return AddListResult.Duplicate;
                _order.Add(alias);
                _itemsByAlias[alias] = new List<ListAliasItem>();
                return AddListResult.Added;
            }
        }
        catch { return AddListResult.InvalidAlias; }
    }

    /// <summary>Removes a whole list and its rows. False when missing. Never throws.</summary>
    public bool RemoveList(string? alias)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.Remove(name))
                    return false;
                _order.RemoveAll(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
                return true;
            }
        }
        catch { return false; }
    }

    /// <summary>
    /// Renames a list, keeping its items and position. Never throws.
    /// </summary>
    public RenameResult TryRename(string? oldAlias, string? newRaw, Func<string, bool>? reserved = null)
    {
        try
        {
            string old = FolderAliases.NormalizeAlias(oldAlias);
            string next = FolderAliases.NormalizeAlias(newRaw);
            if (!FolderAliases.IsAliasNameValid(next))
                return RenameResult.InvalidName;
            bool claimed = false;
            try { claimed = reserved?.Invoke(next) == true; }
            catch { claimed = false; }
            if (claimed)
                return RenameResult.Reserved;
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.TryGetValue(old, out var items))
                    return RenameResult.NotFound;
                if (string.Equals(old, next, StringComparison.OrdinalIgnoreCase))
                    return RenameResult.Duplicate;
                if (_itemsByAlias.ContainsKey(next))
                    return RenameResult.Duplicate;
                _itemsByAlias.Remove(old);
                _itemsByAlias[next] = items;
                for (int i = 0; i < _order.Count; i++)
                {
                    if (string.Equals(_order[i], old, StringComparison.OrdinalIgnoreCase))
                    {
                        _order[i] = next;
                        break;
                    }
                }
                return RenameResult.Renamed;
            }
        }
        catch { return RenameResult.InvalidName; }
    }

    /// <summary>
    /// Validates and appends an item at the end of a list. The item must exist
    /// as a file or a folder (injected predicates); its kind is stored for the
    /// row icon. Never throws.
    /// </summary>
    public AddItemResult TryAddItem(
        string? alias, string? pathRaw,
        Func<string, bool> existsFile, Func<string, bool> existsFolder)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            string path = FolderPathNormalizer.Normalize(pathRaw);
            if (path.Length == 0)
                return AddItemResult.InvalidPath;
            bool isFile = false;
            bool isFolder = false;
            try { isFile = existsFile?.Invoke(path) == true; } catch { isFile = false; }
            try { isFolder = !isFile && existsFolder?.Invoke(path) == true; } catch { isFolder = false; }
            if (!isFile && !isFolder)
                return AddItemResult.NotFoundOnDisk;
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.TryGetValue(name, out var items))
                    return AddItemResult.NoSuchList;
                // Duplicate first: on a full list, re-adding a row the owner
                // can see is "already in this list", not "remove one first".
                foreach (var item in items)
                {
                    if (string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase))
                        return AddItemResult.Duplicate;
                }
                if (items.Count >= MaxItemsPerList)
                    return AddItemResult.ListFull;
                items.Add(new ListAliasItem(path, !isFile && isFolder));
                return AddItemResult.Added;
            }
        }
        catch { return AddItemResult.InvalidPath; }
    }

    /// <summary>Removes one row from a list. False when missing. Never throws.</summary>
    public bool RemoveItem(string? alias, string? path)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            string needle = FolderPathNormalizer.Normalize(path);
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.TryGetValue(name, out var items))
                    return false;
                for (int i = 0; i < items.Count; i++)
                {
                    if (string.Equals(items[i].Path, needle, StringComparison.OrdinalIgnoreCase))
                    {
                        items.RemoveAt(i);
                        return true;
                    }
                }
                return false;
            }
        }
        catch { return false; }
    }

    /// <summary>
    /// Moves one row by <paramref name="delta"/> (-1 up, +1 down). False when
    /// the list or row is missing or the move would leave the list. Never throws.
    /// </summary>
    public bool MoveItem(string? alias, string? path, int delta)
    {
        try
        {
            if (delta != -1 && delta != 1)
                return false;
            string name = FolderAliases.NormalizeAlias(alias);
            string needle = FolderPathNormalizer.Normalize(path);
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.TryGetValue(name, out var items))
                    return false;
                int at = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    if (string.Equals(items[i].Path, needle, StringComparison.OrdinalIgnoreCase))
                    {
                        at = i;
                        break;
                    }
                }
                int to = at + delta;
                if (at < 0 || to < 0 || to >= items.Count)
                    return false;
                (items[to], items[at]) = (items[at], items[to]);
                return true;
            }
        }
        catch { return false; }
    }

    /// <summary>Sorts one list A to Z ignoring case. False when missing. Never throws.</summary>
    public bool Sort(string? alias)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            lock (_itemsByAlias)
            {
                if (!_itemsByAlias.TryGetValue(name, out var items))
                    return false;
                items.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
                return true;
            }
        }
        catch { return false; }
    }

    /// <summary>Snapshot for <see cref="SearchSettings"/>. Never throws.</summary>
    public ListAliasList[] ToSaved()
    {
        try
        {
            lock (_itemsByAlias)
            {
                var saved = new List<ListAliasList>(_order.Count);
                foreach (string alias in _order)
                {
                    if (_itemsByAlias.TryGetValue(alias, out var items))
                        saved.Add(new ListAliasList(alias, items.ToArray()));
                }
                return saved.ToArray();
            }
        }
        catch { return Array.Empty<ListAliasList>(); }
    }

    /// <summary>
    /// Appends the root <c>listAliases</c> array to serializer-built settings
    /// JSON. An empty list returns <paramref name="settingsJson"/> unchanged.
    /// Never throws.
    /// </summary>
    public static string MergeSavedJson(
        string settingsJson, IEnumerable<ListAliasList?>? entries)
    {
        try
        {
            var cleaned = new List<object>();
            var seenLists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entries is not null)
            {
                foreach (ListAliasList? raw in entries)
                {
                    if (raw is null)
                        continue;
                    string alias = FolderAliases.NormalizeAlias(raw.Alias);
                    if (!FolderAliases.IsAliasNameValid(alias) || !seenLists.Add(alias))
                        continue;
                    var items = new List<object>();
                    var seenItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (raw.Items is not null)
                    {
                        foreach (ListAliasItem? item in raw.Items)
                        {
                            if (item is null || items.Count >= MaxItemsPerList)
                                break;
                            string path = FolderPathNormalizer.Normalize(item.Path);
                            if (path.Length == 0 || !seenItems.Add(path))
                                continue;
                            items.Add(new { path, isFolder = item.IsFolder });
                        }
                    }
                    cleaned.Add(new { alias, items });
                }
            }
            if (cleaned.Count == 0)
                return settingsJson;
            return SettingsJson.Append(settingsJson, "listAliases", cleaned);
        }
        catch { return settingsJson; }
    }
}
