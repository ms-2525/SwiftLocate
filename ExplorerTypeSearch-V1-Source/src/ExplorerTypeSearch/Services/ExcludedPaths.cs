using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The one app-wide list of excluded folders (docs/Excluded-Paths-Logic.md).
/// A path on this list hides itself and every file and folder underneath it
/// from every search surface; Favourites, Recent, and the folder panel's own
/// lists are never filtered. Matching is case-insensitive and
/// separator-aware, so <c>D:\Work\node_modules</c> never hides
/// <c>D:\Work\node_modules_backup</c>.
/// Add / remove with validation (existing folders only; pasted slashes and
/// wrapping quotes normalised; duplicates ignored). Persistence lives in
/// <see cref="SearchSettings"/> at the root <c>excludedPaths</c> key (read
/// via the constructor, saved via <see cref="ToSaved"/> and
/// <see cref="MergeSavedJson"/>). Existence is an injected predicate so the
/// rules stay testable without disk. Never throws.
/// </summary>
public sealed class ExcludedPaths
{
    private readonly List<string> _paths = new();

    /// <summary>Add outcome (drives the plain user message).</summary>
    public enum AddResult
    {
        Added,
        Duplicate,
        Invalid,
    }

    /// <summary>
    /// Loads saved paths (trims, normalises, drops empty, dedupes
    /// case-insensitive, preserves order). Never throws.
    /// </summary>
    public ExcludedPaths(IEnumerable<string?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            foreach (string? raw in saved)
            {
                string path = Normalize(raw);
                if (path.Length == 0 || Contains(path))
                    continue;
                _paths.Add(path);
            }
        }
        catch { }
    }

    /// <summary>Snapshot of the paths in saved order (mutating it changes nothing).</summary>
    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (_paths) { return _paths.ToList(); }
        }
    }

    /// <summary>How many paths are excluded (snapshot).</summary>
    public int Count
    {
        get
        {
            lock (_paths) { return _paths.Count; }
        }
    }

    /// <summary>
    /// Validates and appends at the end. <paramref name="exists"/> decides
    /// whether the folder is real; wrong, empty, or non-existent paths are
    /// <see cref="AddResult.Invalid"/>; normalised duplicates
    /// (case-insensitive) are <see cref="AddResult.Duplicate"/>. A nested
    /// path already covered by a parent is accepted exactly as typed.
    /// Never throws.
    /// </summary>
    public AddResult TryAdd(string? raw, Func<string, bool> exists)
    {
        try
        {
            string path = Normalize(raw);
            if (path.Length == 0)
                return AddResult.Invalid;
            bool ok = false;
            try { ok = exists?.Invoke(path) == true; }
            catch { ok = false; }
            if (!ok)
                return AddResult.Invalid;
            lock (_paths)
            {
                if (Contains(path))
                    return AddResult.Duplicate;
                _paths.Add(path);
                return AddResult.Added;
            }
        }
        catch
        {
            return AddResult.Invalid;
        }
    }

    /// <summary>Removes. False when missing. Never throws.</summary>
    public bool Remove(string? path)
    {
        try
        {
            lock (_paths)
            {
                int at = IndexOf(path);
                if (at < 0)
                    return false;
                _paths.RemoveAt(at);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is an excluded folder itself or
    /// lives underneath one after a path separator. Case-insensitive; empty
    /// input is never excluded. Never throws.
    /// </summary>
    public bool IsExcluded(string? candidate)
    {
        try
        {
            string path = (candidate ?? string.Empty).Trim();
            if (path.Length == 0)
                return false;
            lock (_paths)
            {
                foreach (string excluded in _paths)
                {
                    if (path.Equals(excluded, StringComparison.OrdinalIgnoreCase))
                        return true;
                    // A drive root keeps its separator (C:\), every other
                    // path gains one, so the check can never cross a folder
                    // boundary (node_modules vs node_modules_backup).
                    string prefix = excluded.TrimEnd('\\') + "\\";
                    if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Drops excluded rows from a search result list, preserving order and
    /// the original list when nothing is excluded. Never throws.
    /// </summary>
    public IReadOnlyList<SearchResult> Keep(IReadOnlyList<SearchResult>? rows)
    {
        if (rows is null || rows.Count == 0)
            return Array.Empty<SearchResult>();
        try
        {
            lock (_paths)
            {
                if (_paths.Count == 0)
                    return rows;
            }
            var kept = new List<SearchResult>(rows.Count);
            foreach (SearchResult row in rows)
            {
                if (row is null || IsExcluded(row.FullPath))
                    continue;
                kept.Add(row);
            }
            return kept;
        }
        catch
        {
            return rows ?? Array.Empty<SearchResult>();
        }
    }

    /// <summary>Snapshot for <see cref="SearchSettings"/>. Never throws.</summary>
    public string[] ToSaved()
    {
        try
        {
            lock (_paths) { return _paths.ToArray(); }
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Trims, normalises separators, strips one or more wrapping
    /// <c>"</c> pairs, and drops trailing separators except roots — the same
    /// shape the favourites store uses, so a pasted Copy-as-path value
    /// matches the bare path. Never throws.
    /// </summary>
    public static string Normalize(string? raw)
    {
        string path = (raw ?? string.Empty).Trim().Replace('/', '\\');
        while (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"')
            path = path.Substring(1, path.Length - 2).Trim();
        if (path.Length > 3)
            path = path.TrimEnd('\\');
        return path;
    }

    /// <summary>
    /// Appends the root <c>excludedPaths</c> array to serializer-built
    /// settings JSON. An empty list returns <paramref name="settingsJson"/>
    /// unchanged so an untouched file stays byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(string settingsJson, IEnumerable<string>? paths)
    {
        try
        {
            var cleaned = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (paths is not null)
            {
                foreach (string? raw in paths)
                {
                    string path = Normalize(raw);
                    if (path.Length == 0 || !seen.Add(path))
                        continue;
                    cleaned.Add(path);
                }
            }
            if (cleaned.Count == 0)
                return settingsJson;
            if (string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}')
                return settingsJson;
            string array = JsonSerializer.Serialize(cleaned);
            return string.Concat(
                settingsJson.AsSpan(0, settingsJson.Length - 1),
                ",\"excludedPaths\":",
                array,
                "}");
        }
        catch
        {
            return settingsJson;
        }
    }

    private bool Contains(string path) => IndexOf(path) >= 0;

    private int IndexOf(string? path)
    {
        string needle = Normalize(path);
        for (int i = 0; i < _paths.Count; i++)
        {
            if (string.Equals(_paths[i], needle, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
