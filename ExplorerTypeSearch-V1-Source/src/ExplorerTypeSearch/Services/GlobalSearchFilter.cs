namespace ExplorerTypeSearch.Services;

/// <summary>
/// Global Search section identity. Fixed ordinary order: Favourites, History,
/// Results. The <c>@recent</c> mode paints only <see cref="Recent"/>.
/// </summary>
public enum GlobalSearchSectionKind
{
    Favourites,
    History,
    Recent,
    Results,
}

/// <summary>
/// One visible Global Search row (name + full path, plus where it came from).
/// <see cref="IsFolder"/> is always true for the two folder lists; only disk
/// rows can be files. <see cref="Exists"/> is false only for a pinned folder
/// that is gone: the row stays visible (so it can be removed) but paints
/// <c>Folder not found</c>, exactly like the folder panel's own favourites
/// list (docs/Favourites-Logic.md rule 5).
/// </summary>
public sealed record GlobalSearchRow(
    string Path, GlobalSearchSectionKind Kind, bool IsFolder = true, bool Exists = true);

/// <summary>One visible section: header text plus its rows (empty sections are omitted).</summary>
public sealed record GlobalSearchSection(
    GlobalSearchSectionKind Kind,
    string Title,
    string HeaderText,
    IReadOnlyList<GlobalSearchRow> Rows);

/// <summary>
/// Global Search filter output: visible sections in fixed order, the flat selection
/// order, the total visible count, and the partial footer sentence a dead
/// pinned folder produces (null when everything resolved).
/// </summary>
public sealed record GlobalSearchResult(
    IReadOnlyList<GlobalSearchSection> Sections,
    IReadOnlyList<GlobalSearchRow> FlatRows,
    int VisibleCount,
    string? Notice);

/// <summary>
/// Pure Global Search filter (docs/Global-Search-Files-Logic.md). One typed
/// query over the shared pinned and History lists and the whole-disk rows:
/// <list type="bullet">
/// <item>local matching is case-insensitive contains over the FULL PATH via
/// <see cref="NameMatcher"/> (one match owner, so <c>*</c>/<c>?</c> behave
/// exactly like the rest of the app);</item>
/// <item>the typed keyword decides the kind: no keyword keeps Favourites and
/// History, the file keyword hides them (they are all folders), a conflict
/// lists nothing;</item>
/// <item>disk rows are name-filtered the same way, then de-duplicated against
/// every path already shown above (no path appears twice);</item>
/// <item>headers carry <c>N</c>, or <c>N of M</c> while filtering.</item>
/// </list>
/// The controller passes only the favourites whose per-entry Global Search
/// switch is ON. The Favourites header is kept when that list is empty and
/// nothing is being filtered, because the manage button lives there.
/// Never throws.
/// </summary>
public static class GlobalSearchFilter
{
    /// <summary>Section titles (fixed order).</summary>
    public const string FavouritesTitle = "Favourites";
    public const string HistoryTitle = "History";
    public const string RecentTitle = "Recent";
    public const string ResultsTitle = "Search results";

    /// <summary>
    /// Applies the filter. <paramref name="favourites"/> is already limited to
    /// the entries shown in Global Search; <paramref name="showHistory"/>
    /// remains the whole-section History switch; null disk rows mean "no disk
    /// answer yet" (the section is then omitted, never painted as empty).
    /// <paramref name="kind"/> is the parsed keyword result: Files hides both
    /// folder lists, Conflict lists nothing. <paramref name="scoped"/> is an
    /// <c>@alias</c> scope being live: both folder lists are skipped entirely
    /// (including the Favourites manage header), because the box itself is the
    /// scope indicator (docs/Folder-Aliases-Logic.md §2 rule 3). Never throws.
    /// </summary>
    public static GlobalSearchResult Apply(
        IReadOnlyList<string>? favourites,
        IReadOnlyList<string>? history,
        IReadOnlyList<SearchResult>? disk,
        string? query,
        bool showHistory = true,
        SearchKind kind = SearchKind.Any,
        Func<string, bool>? exists = null,
        bool scoped = false)
    {
        try
        {
            if (kind == SearchKind.Conflict)
            {
                return new GlobalSearchResult(
                    Array.Empty<GlobalSearchSection>(),
                    Array.Empty<GlobalSearchRow>(),
                    0,
                    null);
            }

            string word = GlobalSearchQuery.MatchText(query);
            bool filtering = word.Length != 0;
            bool active = filtering || kind is SearchKind.Folders or SearchKind.Files;
            // A live alias scope hides Favourites and Recent outright: those
            // paths are outside the aliased folder by definition.
            bool showFolders = kind != SearchKind.Files && !scoped;
            var sections = new List<GlobalSearchSection>(3);
            var flat = new List<GlobalSearchRow>();
            var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? notice = null;

            if (showFolders)
            {
                List<string> allPins = Clean(favourites);
                var pinRows = new List<GlobalSearchRow>();
                foreach (string path in allPins)
                {
                    if (filtering && !NameMatcher.Matches(path, word))
                        continue;
                    // A dead pin is shown (so it can be removed) but flagged on
                    // its own row — the folder panel flags the exact row, and
                    // docs/Favourites-Logic.md requires both surfaces to match.
                    bool ok = true;
                    if (exists is not null)
                    {
                        try { ok = exists(path); } catch { ok = false; }
                    }
                    pinRows.Add(new GlobalSearchRow(
                        path, GlobalSearchSectionKind.Favourites, IsFolder: true, Exists: ok));
                    shown.Add(path);
                }
                if (pinRows.Any(row => !row.Exists))
                    notice = "A pinned folder was not found.";
                if (pinRows.Count != 0 || !filtering)
                {
                    sections.Add(new GlobalSearchSection(
                        GlobalSearchSectionKind.Favourites,
                        FavouritesTitle,
                        Header(FavouritesTitle, pinRows.Count, allPins.Count, filtering),
                        pinRows));
                    flat.AddRange(pinRows);
                }
            }

            if (showHistory && showFolders)
            {
                // History is not a pin: unlike a favourite (kept and flagged
                // so it can be removed), a history folder that is gone is
                // simply not shown. An existence-check failure keeps the row
                // rather than hiding a folder that may still be reachable.
                int liveTotal = 0;
                var rows = new List<GlobalSearchRow>();
                foreach (string path in Clean(history))
                {
                    bool live = true;
                    if (exists is not null)
                    {
                        try { live = exists(path); } catch { live = true; }
                    }
                    if (!live)
                        continue;
                    liveTotal++;
                    if (filtering && !NameMatcher.Matches(path, word))
                        continue;
                    rows.Add(new GlobalSearchRow(path, GlobalSearchSectionKind.History));
                    shown.Add(path);
                }
                if (rows.Count != 0)
                {
                    sections.Add(new GlobalSearchSection(
                        GlobalSearchSectionKind.History,
                        HistoryTitle,
                        Header(HistoryTitle, rows.Count, liveTotal, filtering),
                        rows));
                    flat.AddRange(rows);
                }
            }

            // The disk section exists only while a query or keyword is active:
            // an empty box is the two local lists, never a whole-disk dump.
            if (active && disk is not null)
            {
                var rows = new List<GlobalSearchRow>();
                foreach (SearchResult hit in disk)
                {
                    if (hit is null || string.IsNullOrWhiteSpace(hit.FullPath))
                        continue;
                    // The source already kind-filters; repeat it here so the
                    // visible list can never disagree with the typed keyword.
                    if (kind == SearchKind.Files && hit.IsFolder)
                        continue;
                    if (kind == SearchKind.Folders && !hit.IsFolder)
                        continue;
                    if (!shown.Add(hit.FullPath))
                        continue;
                    rows.Add(new GlobalSearchRow(
                        hit.FullPath, GlobalSearchSectionKind.Results, hit.IsFolder));
                }
                sections.Add(new GlobalSearchSection(
                    GlobalSearchSectionKind.Results,
                    ResultsTitle,
                    Header(ResultsTitle, rows.Count, rows.Count, filtering: false),
                    rows));
                flat.AddRange(rows);
            }

            return new GlobalSearchResult(sections, flat, flat.Count, notice);
        }
        catch
        {
            return new GlobalSearchResult(
                Array.Empty<GlobalSearchSection>(),
                Array.Empty<GlobalSearchRow>(),
                0,
                null);
        }
    }

    /// <summary>
    /// Applies the <c>@recent</c> mode (docs/Recent-Logic.md): one Recent
    /// section built from the ranked remembered list. Missing paths are hidden
    /// (fail-open on an existence-check exception); every typed word must
    /// appear in the full path; the parsed keyword keeps one kind. Store order
    /// is preserved, so typing never reorders the surviving rows. The header
    /// counts live remembered items as <c>M</c>. Never throws.
    /// </summary>
    public static GlobalSearchResult ApplyRecent(
        IReadOnlyList<RecentItem>? entries,
        string? query,
        SearchKind kind = SearchKind.Any,
        Func<string, bool, bool>? exists = null)
    {
        try
        {
            if (kind == SearchKind.Conflict)
                return EmptyResult();
            IReadOnlyList<string> words = GlobalSearchQuery.Parse(query ?? string.Empty).Words;
            bool narrowing = words.Count > 0 || kind is SearchKind.Folders or SearchKind.Files;
            int liveTotal = 0;
            var rows = new List<GlobalSearchRow>();
            foreach (RecentItem? entry in entries ?? Array.Empty<RecentItem>())
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.Path))
                    continue;
                string path = entry.Path.Trim();
                bool live = true;
                if (exists is not null)
                {
                    try { live = exists(path, entry.IsFolder); }
                    catch { live = true; }
                }
                if (!live)
                    continue;
                liveTotal++;
                if (kind == SearchKind.Folders && !entry.IsFolder)
                    continue;
                if (kind == SearchKind.Files && entry.IsFolder)
                    continue;
                bool matches = true;
                foreach (string word in words)
                {
                    if (word.Length != 0 && !NameMatcher.Matches(path, word))
                    {
                        matches = false;
                        break;
                    }
                }
                if (!matches)
                    continue;
                rows.Add(new GlobalSearchRow(
                    path, GlobalSearchSectionKind.Recent, entry.IsFolder));
            }
            if (rows.Count == 0)
                return EmptyResult();
            var section = new GlobalSearchSection(
                GlobalSearchSectionKind.Recent,
                RecentTitle,
                Header(RecentTitle, rows.Count, liveTotal, narrowing),
                rows);
            return new GlobalSearchResult(
                new[] { section }, rows, rows.Count, null);
        }
        catch
        {
            return EmptyResult();
        }
    }

    /// <summary>Display name of a row (last segment; roots keep the full path).</summary>
    public static string NameOfPath(string? path) => FolderPanelFilter.NameOfPath(path);

    /// <summary>No rows, no sections, no notice. Never throws.</summary>
    private static GlobalSearchResult EmptyResult() =>
        new(Array.Empty<GlobalSearchSection>(), Array.Empty<GlobalSearchRow>(), 0, null);

    /// <summary><c>Title · N</c>, or <c>Title · N of M</c> while filtering.</summary>
    private static string Header(string title, int shown, int total, bool filtering) =>
        filtering && total != shown ? $"{title} · {shown} of {total}" : $"{title} · {shown}";

    /// <summary>Trimmed, non-empty paths, order preserved, duplicates dropped.</summary>
    private static List<string> Clean(IReadOnlyList<string>? paths)
    {
        var list = new List<string>();
        if (paths is null)
            return list;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string raw in paths)
        {
            string path = (raw ?? string.Empty).Trim();
            if (path.Length == 0 || !seen.Add(path))
                continue;
            list.Add(path);
        }
        return list;
    }
}
