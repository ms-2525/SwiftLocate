namespace ExplorerTypeSearch.Services;

/// <summary>One saved folder alias: the short name and the folder it scopes.</summary>
public sealed record FolderAliasEntry(string Alias, string Path);

/// <summary>
/// The one rule for "does this text look like a folder-alias token?", shared by
/// both stores so an alias and a snippet can never be the same word
/// (docs/Folder-Aliases-Logic.md rule 19).
/// A token is alias-shaped when it is one word starting with <c>@</c> whose
/// remainder is 1–16 of <c>a–z</c>, <c>0–9</c>, <c>-</c> or <c>_</c>, ignoring
/// case — so <c>@od</c>, <c>@OD</c> and <c>@od~</c> collide with the alias
/// <c>od</c>, while the documented snippet shape <c>@gm@</c> never does.
/// Never throws.
/// </summary>
public static class AliasToken
{
    /// <summary>
    /// The lower-case alias name this text refers to, or null when the text is
    /// not alias-shaped. Never throws.
    /// </summary>
    public static string? NameOf(string? text)
    {
        try
        {
            string raw = (text ?? string.Empty).Trim();
            if (raw.Length < 2 || raw[0] != '@')
                return null;
            foreach (char c in raw)
            {
                if (char.IsWhiteSpace(c))
                    return null;
            }
            // One @ only, and exactly one trailing `~` (the direct-only
            // marker). Lower-case first: the shape rule only accepts a–z, so
            // "@OD" must become "od" before it can be judged.
            string body = raw[1..];
            if (body.EndsWith('~'))
                body = body[..^1];
            if (body.Length == 0 || body[0] == '@')
                return null;
            string name = body.ToLowerInvariant();
            return FolderAliases.IsAliasNameValid(name) ? name : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// True when <paramref name="a"/> and <paramref name="b"/> name the same
    /// alias token (case-insensitive, one <c>@</c>, an optional trailing
    /// <c>~</c>). Never throws.
    /// </summary>
    public static bool Same(string? a, string? b)
    {
        string? left = NameOf(a);
        return left is not null && string.Equals(left, NameOf(b), StringComparison.Ordinal);
    }
}
/// <summary>
/// Ordered folder aliases for Global Search (docs/Folder-Aliases-Logic.md).
/// Typed as <c>@name</c> as the first word, an alias limits the search to its
/// folder; <c>@name~</c> limits it to that folder's own files and folders.
/// Add / remove with validation (1–16 letters, numbers, <c>-</c> or <c>_</c>;
/// a leading <c>@</c> is stripped; existing folders only, same path
/// normalisation as favourites; one alias names one folder, the same folder
/// may carry several aliases). Persistence lives in
/// <see cref="SearchSettings"/> at the root <c>folderAliases</c> key (read via
/// the constructor, saved via <see cref="ToSaved"/> and
/// <see cref="MergeSavedJson"/>). Existence is an injected predicate so the
/// rules stay testable without disk. Never throws.
/// </summary>
public sealed class FolderAliases
{
    /// <summary>Longest accepted alias name.</summary>
    public const int MaxAliasLength = 16;

    private readonly List<FolderAliasEntry> _entries = new();

    /// <summary>Add outcome (drives the plain user message).</summary>
    public enum AddResult
    {
        Added,
        Duplicate,
        InvalidAlias,
        InvalidPath,
        /// <summary>A saved snippet already uses this word (rule 19).</summary>
        ReservedBySnippet,
    }

    /// <summary>Rename outcome (drives the plain user message).</summary>
    public enum RenameResult
    {
        Renamed,
        NotFound,
        Duplicate,
        InvalidAlias,
        ReservedBySnippet,
    }

    /// <summary>
    /// Loads saved aliases (trims, strips a leading <c>@</c>, lower-cases the
    /// name, drops invalid names and empty paths, dedupes case-insensitive,
    /// preserves order). Never throws.
    /// </summary>
    public FolderAliases(IEnumerable<FolderAliasEntry?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            foreach (FolderAliasEntry? raw in saved)
            {
                if (raw is null)
                    continue;
                string alias = NormalizeAlias(raw.Alias);
                string path = NormalizePath(raw.Path);
                if (!IsAliasNameValid(alias) || path.Length == 0 || Contains(alias))
                    continue;
                _entries.Add(new FolderAliasEntry(alias, path));
            }
        }
        catch { }
    }

    /// <summary>Snapshot of the aliases in saved order.</summary>
    public IReadOnlyList<FolderAliasEntry> Entries
    {
        get
        {
            lock (_entries) { return _entries.ToList(); }
        }
    }

    /// <summary>How many aliases are saved (snapshot).</summary>
    public int Count
    {
        get
        {
            lock (_entries) { return _entries.Count; }
        }
    }

    /// <summary>
    /// Validates and appends at the end. The alias may carry a leading
    /// <c>@</c> (stripped); its shape is 1–16 of letters, numbers, <c>-</c>,
    /// <c>_</c>. Duplicates (case-insensitive) are refused; the folder must
    /// exist. <paramref name="reserved"/> answers "does another feature
    /// already own this word?" (a saved snippet, rule 19) and refuses with
    /// <see cref="AddResult.ReservedBySnippet"/>. Never throws.
    /// </summary>
    public AddResult TryAdd(
        string? aliasRaw, string? pathRaw, Func<string, bool> exists,
        Func<string, bool>? reserved = null)
    {
        try
        {
            string alias = NormalizeAlias(aliasRaw);
            if (!IsAliasNameValid(alias))
                return AddResult.InvalidAlias;
            bool claimed = false;
            try { claimed = reserved?.Invoke(alias) == true; }
            catch { claimed = false; }
            if (claimed)
                return AddResult.ReservedBySnippet;
            string path = NormalizePath(pathRaw);
            if (path.Length == 0)
                return AddResult.InvalidPath;
            bool ok = false;
            try { ok = exists?.Invoke(path) == true; }
            catch { ok = false; }
            if (!ok)
                return AddResult.InvalidPath;
            lock (_entries)
            {
                if (Contains(alias))
                    return AddResult.Duplicate;
                _entries.Add(new FolderAliasEntry(alias, path));
                return AddResult.Added;
            }
        }
        catch
        {
            return AddResult.InvalidPath;
        }
    }

    /// <summary>Removes by alias (case-insensitive). False when missing. Never throws.</summary>
    public bool Remove(string? alias)
    {
        try
        {
            lock (_entries)
            {
                int at = IndexOf(alias);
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

    /// <summary>
    /// Renames an alias, keeping its folder and position.
    /// <paramref name="reserved"/> answers "does another feature already own
    /// this word?" (the built-in recent word, a list alias, a saved snippet).
    /// Never throws.
    /// </summary>
    public RenameResult TryRename(string? alias, string? newRaw, Func<string, bool>? reserved = null)
    {
        try
        {
            string next = NormalizeAlias(newRaw);
            if (!IsAliasNameValid(next))
                return RenameResult.InvalidAlias;
            bool claimed = false;
            try { claimed = reserved?.Invoke(next) == true; }
            catch { claimed = false; }
            if (claimed)
                return RenameResult.ReservedBySnippet;
            lock (_entries)
            {
                int at = IndexOf(alias);
                if (at < 0)
                    return RenameResult.NotFound;
                string current = _entries[at].Alias;
                if (string.Equals(current, next, StringComparison.OrdinalIgnoreCase))
                    return RenameResult.Duplicate;
                if (Contains(next))
                    return RenameResult.Duplicate;
                string path = _entries[at].Path;
                _entries[at] = new FolderAliasEntry(next, path);
                return RenameResult.Renamed;
            }
        }
        catch
        {
            return RenameResult.InvalidAlias;
        }
    }

    /// <summary>
    /// Finds the alias (case-insensitive), or null. The returned entry is a
    /// snapshot. Never throws.
    /// </summary>
    public FolderAliasEntry? Find(string? alias)
    {
        try
        {
            lock (_entries)
            {
                int at = IndexOf(alias);
                return at < 0 ? null : _entries[at];
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// True when the alias is saved (case-insensitive, a leading <c>@</c>
    /// tolerated). The parser's one question, so no second name rule exists.
    /// Never throws.
    /// </summary>
    public bool Exists(string? alias)
    {
        try
        {
            lock (_entries) { return IndexOf(alias) >= 0; }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when a saved alias names <paramref name="aliasName"/> (rule 19: an
    /// alias and a snippet can never be the same word). The snippet store's one
    /// question. Never throws.
    /// </summary>
    public bool Has(string? aliasName)
    {
        try
        {
            string needle = NormalizeAlias(aliasName);
            if (!IsAliasNameValid(needle))
                return false;
            lock (_entries) { return IndexOf(needle) >= 0; }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Snapshot for <see cref="SearchSettings"/>. Never throws.</summary>
    public FolderAliasEntry[] ToSaved()
    {
        try
        {
            lock (_entries) { return _entries.ToArray(); }
        }
        catch
        {
            return Array.Empty<FolderAliasEntry>();
        }
    }

    /// <summary>
    /// Strips one leading <c>@</c>, trims, and lower-cases. Never throws.
    /// </summary>
    public static string NormalizeAlias(string? raw)
    {
        string alias = (raw ?? string.Empty).Trim();
        if (alias.StartsWith('@'))
            alias = alias[1..].Trim();
        return alias.ToLowerInvariant();
    }

    /// <summary>
    /// True for 1–16 letters, numbers, <c>-</c> or <c>_</c>. Never throws.
    /// </summary>
    public static bool IsAliasNameValid(string? alias)
    {
        string name = alias ?? string.Empty;
        if (name.Length is < 1 or > MaxAliasLength)
            return false;
        foreach (char c in name)
        {
            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_')
                continue;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Trims, normalises separators, strips one or more wrapping
    /// <c>"</c> pairs, and drops trailing separators except roots — the same
    /// shape the favourites and exclusions stores use (one owner:
    /// <see cref="FolderPathNormalizer"/>). Never throws.
    /// </summary>
    public static string NormalizePath(string? raw) => FolderPathNormalizer.Normalize(raw);

    /// <summary>
    /// Appends the root <c>folderAliases</c> array to serializer-built
    /// settings JSON. An empty list returns <paramref name="settingsJson"/>
    /// unchanged so an untouched file stays byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(
        string settingsJson, IEnumerable<FolderAliasEntry?>? entries)
    {
        try
        {
            var cleaned = new List<object>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (entries is not null)
            {
                foreach (FolderAliasEntry? raw in entries)
                {
                    if (raw is null)
                        continue;
                    string alias = NormalizeAlias(raw.Alias);
                    string path = NormalizePath(raw.Path);
                    if (!IsAliasNameValid(alias) || path.Length == 0 || !seen.Add(alias))
                        continue;
                    cleaned.Add(new { alias, path });
                }
            }
            if (cleaned.Count == 0)
                return settingsJson;
            return SettingsJson.Append(settingsJson, "folderAliases", cleaned);
        }
        catch
        {
            return settingsJson;
        }
    }

    private bool Contains(string alias) => IndexOf(alias) >= 0;

    private int IndexOf(string? alias)
    {
        string needle = NormalizeAlias(alias);
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Alias, needle, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
