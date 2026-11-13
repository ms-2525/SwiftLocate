namespace ExplorerTypeSearch.Services;

/// <summary>
/// One favourite folder plus where it is allowed to appear. A new favourite
/// starts shown in both surfaces; the owner changes the flags from the
/// Favourites page. Immutable so a snapshot can never be edited in place.
/// </summary>
public sealed record FavouriteEntry(string Path, bool ShowInPanel, bool ShowInGlobalSearch);

/// <summary>
/// The one owner of the Favourites page's two switch labels and their
/// tooltips. Both surfaces (the folder panel's page and Global Search's page)
/// render the SAME two switches for the SAME shared list, so the words may
/// exist exactly once — a drifted tooltip in one window would silently tell
/// the owner something untrue about the other.
/// </summary>
public static class FavouriteChipText
{
    /// <summary>The Open/Save folder-panel switch label.</summary>
    public const string PanelLabel = "PANEL";

    /// <summary>The Global Search switch label.</summary>
    public const string SearchLabel = "SEARCH";

    /// <summary>Tooltip for the panel switch in its current state.</summary>
    public static string PanelTooltip(bool shown) => shown
        ? "Shown in the Open/Save folder panel — click to hide"
        : "Hidden in the Open/Save folder panel — click to show";

    /// <summary>Tooltip for the Global Search switch in its current state.</summary>
    public static string SearchTooltip(bool shown) => shown
        ? "Shown in Global Search — click to hide"
        : "Hidden in Global Search — click to show";
}

/// <summary>
/// Ordered favourite folders (the panel's Favourites section, pink). Add /
/// remove / reorder with validation (existing folders only; pasted slashes
/// normalised; duplicates ignored) and the two per-entry display switches.
/// Persistence lives in <see cref="FolderPanelSettings"/> (load via the
/// constructor, save via <see cref="ToSaved"/> and
/// <see cref="ToSavedDisplay"/>). Existence is an injected predicate so the
/// rules stay testable without disk. Never throws.
/// </summary>
public sealed class FolderPanelFavourites
{
    private readonly List<FavouriteEntry> _entries = new();

    /// <summary>
    /// Loads saved entries (trims, drops empty, dedupes case-insensitive,
    /// preserves order). <paramref name="savedDisplay"/> carries the saved
    /// per-entry flags; an entry missing there starts shown in both surfaces.
    /// <paramref name="legacyShowInPanel"/> / <paramref name="legacyShowInGlobalSearch"/>
    /// are the old section-level switches, applied once on upgrade to entries
    /// with no saved flags so an owner's previous hide choice is preserved.
    /// Never throws.
    /// </summary>
    public FolderPanelFavourites(
        IEnumerable<string?>? saved = null,
        IReadOnlyDictionary<string, FavouriteDisplay>? savedDisplay = null,
        bool legacyShowInPanel = true,
        bool legacyShowInGlobalSearch = true)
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
                bool panel = legacyShowInPanel;
                bool global = legacyShowInGlobalSearch;
                FavouriteDisplay? display = FindDisplay(savedDisplay, path);
                if (display is not null)
                {
                    panel = display.Panel;
                    global = display.GlobalSearch;
                }
                _entries.Add(new FavouriteEntry(path, panel, global));
            }
        }
        catch { }
    }

    /// <summary>Snapshot of the paths in user order (mutating it changes nothing).</summary>
    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (_entries)
            {
                var paths = new List<string>(_entries.Count);
                foreach (FavouriteEntry entry in _entries)
                    paths.Add(entry.Path);
                return paths;
            }
        }
    }

    /// <summary>Snapshot of every entry with its two display flags.</summary>
    public IReadOnlyList<FavouriteEntry> DisplayEntries
    {
        get
        {
            lock (_entries) { return _entries.ToList(); }
        }
    }

    /// <summary>Paths shown in the Open/Save folder panel, in saved order.</summary>
    public IReadOnlyList<string> PanelEntries
    {
        get
        {
            lock (_entries)
            {
                var paths = new List<string>();
                foreach (FavouriteEntry entry in _entries)
                    if (entry.ShowInPanel)
                        paths.Add(entry.Path);
                return paths;
            }
        }
    }

    /// <summary>Paths shown in Global Search, in saved order.</summary>
    public IReadOnlyList<string> GlobalSearchEntries
    {
        get
        {
            lock (_entries)
            {
                var paths = new List<string>();
                foreach (FavouriteEntry entry in _entries)
                    if (entry.ShowInGlobalSearch)
                        paths.Add(entry.Path);
                return paths;
            }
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
    /// <see cref="AddResult.Duplicate"/>. A new entry starts shown in both
    /// surfaces. Never throws.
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
                _entries.Add(new FavouriteEntry(path, true, true));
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

    /// <summary>
    /// Flips the entry's folder-panel switch. False when missing. Never throws.
    /// </summary>
    public bool TogglePanel(string? path) => Toggle(path, panel: true);

    /// <summary>
    /// Flips the entry's Global Search switch. False when missing. Never throws.
    /// </summary>
    public bool ToggleGlobalSearch(string? path) => Toggle(path, panel: false);

    private bool Toggle(string? path, bool panel)
    {
        try
        {
            lock (_entries)
            {
                int at = IndexOf(path);
                if (at < 0)
                    return false;
                FavouriteEntry entry = _entries[at];
                _entries[at] = panel
                    ? entry with { ShowInPanel = !entry.ShowInPanel }
                    : entry with { ShowInGlobalSearch = !entry.ShowInGlobalSearch };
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
            lock (_entries) { return _entries.Select(e => e.Path).ToArray(); }
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Snapshot of the non-default flags only: an entry shown in both
    /// surfaces is omitted, so a file with no hidden favourite stays small.
    /// Never throws.
    /// </summary>
    public Dictionary<string, FavouriteDisplay> ToSavedDisplay()
    {
        var saved = new Dictionary<string, FavouriteDisplay>(StringComparer.OrdinalIgnoreCase);
        try
        {
            lock (_entries)
            {
                foreach (FavouriteEntry entry in _entries)
                {
                    if (entry.ShowInPanel && entry.ShowInGlobalSearch)
                        continue;
                    saved[entry.Path] = new FavouriteDisplay
                    {
                        Panel = entry.ShowInPanel,
                        GlobalSearch = entry.ShowInGlobalSearch,
                    };
                }
            }
        }
        catch { }
        return saved;
    }

    private static FavouriteDisplay? FindDisplay(
        IReadOnlyDictionary<string, FavouriteDisplay>? savedDisplay, string path)
    {
        if (savedDisplay is null || savedDisplay.Count == 0)
            return null;
        try
        {
            if (savedDisplay.TryGetValue(path, out FavouriteDisplay? exact))
                return exact;
            foreach (KeyValuePair<string, FavouriteDisplay> pair in savedDisplay)
            {
                if (string.Equals(Normalize(pair.Key), path, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
        }
        catch { }
        return null;
    }

    private static string Normalize(string? raw) => FolderPathNormalizer.Normalize(raw);

    private bool Contains(string path) => IndexOf(path) >= 0;

    private int IndexOf(string? path)
    {
        string needle = Normalize(path);
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].Path, needle, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
