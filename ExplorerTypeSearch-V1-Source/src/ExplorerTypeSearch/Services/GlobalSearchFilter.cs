namespace ExplorerTypeSearch.Services;

/// <summary>
/// Global Search section identity. Fixed ordinary order: Favourites, History,
/// Folder aliases, Results. The <c>@recent</c> mode paints only
/// <see cref="Recent"/>, and a list-alias scope paints only
/// <see cref="List"/>.
/// </summary>
public enum GlobalSearchSectionKind
{
    Favourites,
    History,
    Recent,
    List,
    FolderAlias,
    Commands,
    Results,
}

/// <summary>
/// One visible Global Search row (name + full path, plus where it came from).
/// <see cref="IsFolder"/> is always true for the folder lists; only disk rows
/// and list rows can be files. <see cref="Exists"/> is false only for a saved
/// path that is gone: the row stays visible (so it can be removed) but paints
/// <c>Folder not found</c> / <c>File not found</c>, exactly like the folder
/// panel's own favourites list (docs/Favourites-Logic.md rule 5).
/// <see cref="Opens"/> is the saved Global Search run count (0 = no badge,
/// docs/Run-Count-Badge-Logic.md). <see cref="Name"/> overrides the displayed
/// last path segment — the folder-alias picker shows <c>@od</c> above the
/// folder path (null keeps <c>NameOfPath</c>). <see cref="Detail"/> replaces
/// the second line with a sentence instead of the path — a command row says
/// what its page is for (null keeps the path).
/// <para>
/// <see cref="IsHidden"/> is the row's own <see cref="FileAttributes.Hidden"/>
/// answer, carried from <see cref="SearchResult.IsHidden"/> so the view can
/// mark the row without a second disk read (owner request 2026-11-23). It is
/// only ever known for whole-disk rows, where the shortlist filter already
/// read the attributes; a curated list row (Favourites, History, Recent, My
/// lists) leaves it false, because asking the disk per row per keystroke is
/// not a cost this surface pays.
/// </para>
/// </summary>
public sealed record GlobalSearchRow(
    string Path, GlobalSearchSectionKind Kind, bool IsFolder = true, bool Exists = true,
    int Opens = 0, string? Name = null, string? Detail = null, bool IsHidden = false);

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
    public const string FolderAliasesTitle = "Folder aliases";
    public const string ResultsTitle = "Search results";

    /// <summary>
    /// The one-row section above everything when the whole box is a built-in
    /// command word (docs/Search-Commands-Logic.md).
    /// </summary>
    public const string CommandsTitle = "Commands";

    /// <summary>
    /// Divider over Stage 2's folder-path matches
    /// (docs/Global-Search-Phased-Loading-Logic.md rule 5). Stage 1's name
    /// rows stay above it and never move.
    /// </summary>
    public const string PathStageTitle = "Also matching folder paths";

    /// <summary>
    /// Applies the filter. <paramref name="favourites"/> is already limited to
    /// the entries shown in Global Search; <paramref name="showHistory"/>
    /// remains the whole-section History switch; null disk rows mean "no disk
    /// answer yet" (the section is then omitted, never painted as empty).
    /// <paramref name="kind"/> is the parsed keyword result: Files hides both
    /// folder lists, Conflict lists nothing. <paramref name="scoped"/> is an
    /// <c>@alias</c> scope being live: both folder lists are skipped entirely
    /// (including the Favourites manage header), because the box itself is the
    /// scope indicator (docs/Folder-Aliases-Logic.md §2 rule 3).
    /// <paramref name="aliases"/> is the saved folder-alias list for the
    /// picker: an empty box shows every saved alias under <c>Folder aliases</c>,
    /// and a box that is only an <c>@</c> prefix shows the matching ones
    /// (see <see cref="IsAliasPicker"/>). Disk rows keep
    /// the order the source ranked them in — the usage tiebreak lives in
    /// <see cref="SearchResultRanker"/> (docs/Recent-Logic.md rule 16), so this
    /// type never re-orders them. <paramref name="pathTail"/> is Stage 2's
    /// folder-path answer: it paints under the <see cref="PathStageTitle"/>
    /// divider, after every name row, and a path already shown above is never
    /// repeated. Never throws.
    /// </summary>
    public static GlobalSearchResult Apply(
        IReadOnlyList<string>? favourites,
        IReadOnlyList<string>? history,
        IReadOnlyList<SearchResult>? disk,
        string? query,
        bool showHistory = true,
        SearchKind kind = SearchKind.Any,
        Func<string, bool>? exists = null,
        bool scoped = false,
        Func<string, int>? runCount = null,
        IReadOnlyList<FolderAliasEntry>? aliases = null,
        IReadOnlyList<SearchResult>? pathTail = null)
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
                        path, GlobalSearchSectionKind.Favourites, IsFolder: true, Exists: ok,
                        Opens: RunCountOf(runCount, path)));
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
                    rows.Add(new GlobalSearchRow(
                        path, GlobalSearchSectionKind.History,
                        Opens: RunCountOf(runCount, path)));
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

            // The folder-alias picker (owner decision 2026-11-17): an empty box
            // lists every saved alias, and a one-word `@prefix` box lists the
            // ones it can become. An exact alias is a live scope, never the
            // picker, so `IsAliasPicker` is false for it. `file:` hides it with
            // the other folder lists; an alias scope hides it with them too.
            if (showFolders && IsAliasPicker(aliases, query))
            {
                string prefix = AliasPickerPrefix(query);
                int total = 0;
                var aliasRows = new List<GlobalSearchRow>();
                foreach (FolderAliasEntry entry in aliases!)
                {
                    if (entry is null || string.IsNullOrWhiteSpace(entry.Alias))
                        continue;
                    total++;
                    if (prefix.Length != 0
                        && !entry.Alias.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    bool ok = true;
                    if (exists is not null)
                    {
                        try { ok = exists(entry.Path); } catch { ok = false; }
                    }
                    aliasRows.Add(new GlobalSearchRow(
                        entry.Path, GlobalSearchSectionKind.FolderAlias,
                        IsFolder: true, Exists: ok, Name: "@" + entry.Alias));
                }
                if (aliasRows.Count != 0)
                {
                    sections.Add(new GlobalSearchSection(
                        GlobalSearchSectionKind.FolderAlias,
                        FolderAliasesTitle,
                        Header(FolderAliasesTitle, aliasRows.Count, total, prefix.Length != 0),
                        aliasRows));
                    flat.AddRange(aliasRows);
                }
            }

            // The disk section exists only while a query or keyword is active:
            // an empty box is the two local lists, never a whole-disk dump.
            if (active && disk is not null)
            {
                // One row builder for both bands: Stage 1's name rows and
                // Stage 2's path tail obey the same kind and de-duplication
                // rules, so the divider can never hide a duplicate.
                List<GlobalSearchRow> DiskRows(IReadOnlyList<SearchResult> hits)
                {
                    var made = new List<GlobalSearchRow>();
                    foreach (SearchResult hit in hits)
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
                        made.Add(new GlobalSearchRow(
                            hit.FullPath, GlobalSearchSectionKind.Results, hit.IsFolder,
                            Opens: RunCountOf(runCount, hit.FullPath),
                            IsHidden: hit.IsHidden));
                    }
                    return made;
                }

                List<GlobalSearchRow> rows = DiskRows(disk);
                List<GlobalSearchRow> tail = pathTail is null
                    ? new List<GlobalSearchRow>()
                    : DiskRows(pathTail);
                // A name section that lost every row to the local lists above
                // must not leave an empty header over the path rows.
                if (rows.Count == 0 && tail.Count != 0)
                {
                    rows = tail;
                    tail = new List<GlobalSearchRow>();
                }
                sections.Add(new GlobalSearchSection(
                    GlobalSearchSectionKind.Results,
                    ResultsTitle,
                    Header(ResultsTitle, rows.Count, rows.Count, filtering: false),
                    rows));
                flat.AddRange(rows);
                if (tail.Count != 0)
                {
                    sections.Add(new GlobalSearchSection(
                        GlobalSearchSectionKind.Results,
                        PathStageTitle,
                        Header(PathStageTitle, tail.Count, tail.Count, filtering: false),
                        tail));
                    flat.AddRange(tail);
                }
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
                    path, GlobalSearchSectionKind.Recent, entry.IsFolder,
                    Opens: entry.Opens));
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

    /// <summary>
    /// Applies a list-alias scope (docs/List-Aliases-Logic.md): one section
    /// headed <c>@alias</c> with the picked files and folders in their saved
    /// order. Every typed word must appear in the full path; the parsed
    /// keyword keeps one kind; a tilde changes nothing (the words already
    /// ignore it). Missing paths stay as greyed rows (fail-open on an
    /// existence-check exception) so the owner can remove them. Exclusions
    /// never filter these rows: they are curated, not search hits. Never throws.
    /// </summary>
    public static GlobalSearchResult ApplyList(
        IReadOnlyList<ListAliasItem>? entries,
        string alias,
        string? query,
        SearchKind kind = SearchKind.Any,
        Func<string, bool, bool>? exists = null,
        Func<string, int>? runCount = null)
    {
        try
        {
            if (kind == SearchKind.Conflict)
                return EmptyResult();
            string name = FolderAliases.NormalizeAlias(alias);
            if (!FolderAliases.IsAliasNameValid(name))
                return EmptyResult();
            // The box still carries the "@alias" token; narrow text is what
            // follows it. Strip one leading @word when present so the alias
            // itself is never a match word.
            string narrow = (query ?? string.Empty).TrimStart();
            if (narrow.StartsWith('@'))
            {
                int end = 0;
                while (end < narrow.Length && !char.IsWhiteSpace(narrow[end]))
                    end++;
                narrow = end >= narrow.Length ? string.Empty : narrow[end..];
            }
            IReadOnlyList<string> words = GlobalSearchQuery.Parse(narrow).Words;
            bool narrowing = words.Count > 0 || kind is SearchKind.Folders or SearchKind.Files;
            string title = "@" + name;
            int total = 0;
            var rows = new List<GlobalSearchRow>();
            foreach (ListAliasItem? entry in entries ?? Array.Empty<ListAliasItem>())
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.Path))
                    continue;
                string path = entry.Path.Trim();
                total++;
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
                bool live = true;
                if (exists is not null)
                {
                    try { live = exists(path, entry.IsFolder); }
                    catch { live = true; }
                }
                rows.Add(new GlobalSearchRow(path, GlobalSearchSectionKind.List, entry.IsFolder, live,
                    Opens: RunCountOf(runCount, path)));
            }
            if (rows.Count == 0)
                return EmptyResult();
            var section = new GlobalSearchSection(
                GlobalSearchSectionKind.List,
                title,
                Header(title, rows.Count, total, narrowing),
                rows);
            return new GlobalSearchResult(
                new[] { section }, rows, rows.Count, null);
        }
        catch
        {
            return EmptyResult();
        }
    }

    /// <summary>No rows, no sections, no notice. Never throws.</summary>
    private static GlobalSearchResult EmptyResult() =>
        new(Array.Empty<GlobalSearchSection>(), Array.Empty<GlobalSearchRow>(), 0, null);

    /// <summary>
    /// The row's saved run count for the badge; 0 when no lookup was supplied
    /// or it throws. Fail-soft on purpose: the badge is information only and
    /// must never break a painted row. Never throws.
    /// </summary>
    private static int RunCountOf(Func<string, int>? runCount, string path)
    {
        if (runCount is null)
            return 0;
        try
        {
            int opens = runCount(path);
            return opens > 0 ? opens : 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// True while the box is the folder-alias picker rather than an ordinary
    /// search (docs/Folder-Aliases-Logic.md §2 rule 20): the box is empty, or
    /// its ONLY word is an <c>@</c> prefix of a saved alias. An exact saved
    /// alias is the live scope, not the picker; an unknown <c>@word</c> with no
    /// saved prefix is still an ordinary search word exactly as before.
    /// The controller uses the same predicate to skip the whole-disk query, so
    /// the picker and the empty card can never disagree. Never throws.
    /// </summary>
    public static bool IsAliasPicker(IReadOnlyList<FolderAliasEntry>? aliases, string? query)
    {
        try
        {
            if (aliases is null || aliases.Count == 0)
                return false;
            string raw = (query ?? string.Empty).Trim();
            if (raw.Length == 0)
                return true;
            // One word only: once the owner types a search word after the
            // prefix, this is an ordinary search again.
            foreach (char c in raw)
            {
                if (char.IsWhiteSpace(c))
                    return false;
            }
            if (raw[0] != '@')
                return false;
            string name = raw[1..].TrimEnd('~');
            if (name.Length == 0)
                return true;
            // An exact alias — live or dead — is the scope, never a picker.
            foreach (FolderAliasEntry entry in aliases)
            {
                if (entry is not null
                    && string.Equals(entry.Alias, name, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            foreach (FolderAliasEntry entry in aliases)
            {
                if (entry is not null
                    && entry.Alias.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The typed alias prefix without <c>@</c> or a trailing <c>~</c>; empty
    /// while the box is empty or holds a lone <c>@</c> (both mean "all saved
    /// aliases"). Never throws.
    /// </summary>
    private static string AliasPickerPrefix(string? query)
    {
        try
        {
            string raw = (query ?? string.Empty).Trim();
            return raw.Length <= 1 ? string.Empty : raw[1..].TrimEnd('~');
        }
        catch
        {
            return string.Empty;
        }
    }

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
