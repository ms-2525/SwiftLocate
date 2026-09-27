namespace ExplorerTypeSearch.Services;

/// <summary>
/// Ordered favourite folders (the panel's Favourites section, pink). Add /
/// remove / reorder with validation (existing folders only; pasted slashes
/// normalised; duplicates ignored). Persistence lives in
/// <see cref="FolderPanelSettings"/> (load via the constructor, save via
/// <see cref="ToSaved"/>). Existence is an injected predicate so the rules
/// stay testable without disk. Never throws.
/// </summary>
public sealed class FolderPanelFavourites
{
    private readonly List<string> _entries = new();

    /// <summary>
    /// Loads saved entries (trims, drops empty, dedupes case-insensitive,
    /// preserves order). Never throws.
    /// </summary>
    public FolderPanelFavourites(IEnumerable<string?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            foreach (string? raw in saved)
            {
                string path = Normalize(raw);
                if (path.Length != 0 && !Contains(path))
                    _entries.Add(path);
            }
        }
        catch { }
    }

    /// <summary>Snapshot (mutating it changes nothing).</summary>
    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (_entries) { return _entries.ToList(); }
        }
    }

    /// <summary>Add outcome (drives the plain user message).</summary>
    public enum AddResult
    {
        Added,
        Duplicate,
        Invalid,
    }

    /// <summary>
    /// Validates and appends at the end. Normalises (<c>/</c> → <c>\</c>,
    /// trims, strips one or more wrapping <c>"</c> pairs so a pasted
    /// Copy-as-path value matches the bare path, strips trailing
    /// separators except roots). Only existing folders are accepted
    /// (<paramref name="exists"/>); wrong or empty paths are
    /// <see cref="AddResult.Invalid"/>; duplicates (case-insensitive) are
    /// <see cref="AddResult.Duplicate"/>. Never throws.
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
            lock (_entries)
            {
                if (Contains(path))
                    return AddResult.Duplicate;
                _entries.Add(path);
                return AddResult.Added;
            }
        }
        catch
        {
            return AddResult.Invalid;
        }
    }

    /// <summary>Moves one position up. False at the top or when missing. Never throws.</summary>
    public bool MoveUp(string? path)
    {
        try
        {
            lock (_entries)
            {
                int at = IndexOf(path);
                if (at <= 0)
                    return false;
                (_entries[at - 1], _entries[at]) = (_entries[at], _entries[at - 1]);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Moves one position down. False at the end or when missing. Never throws.</summary>
    public bool MoveDown(string? path)
    {
        try
        {
            lock (_entries)
            {
                int at = IndexOf(path);
                if (at < 0 || at >= _entries.Count - 1)
                    return false;
                (_entries[at + 1], _entries[at]) = (_entries[at], _entries[at + 1]);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Removes. False when missing. Never throws.</summary>
    public bool Remove(string? path)
    {
        try
        {
            lock (_entries)
            {
                int at = IndexOf(path);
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

    /// <summary>Snapshot for <see cref="FolderPanelSettings"/>. Never throws.</summary>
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

    private static string Normalize(string? raw)
    {
        string path = (raw ?? string.Empty).Trim().Replace('/', '\\');
        while (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"')
            path = path.Substring(1, path.Length - 2).Trim();
        if (path.Length > 3)
            path = path.TrimEnd('\\');
        return path;
    }

    private bool Contains(string path) => IndexOf(path) >= 0;

    private int IndexOf(string? path)
    {
        string needle = Normalize(path);
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i], needle, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
