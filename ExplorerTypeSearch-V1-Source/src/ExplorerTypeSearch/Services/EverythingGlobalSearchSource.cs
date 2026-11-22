using System.Diagnostics;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Production <see cref="IGlobalSearchSource"/>: asks Everything for files
/// and folders anywhere on the machine through the existing query boundary.
/// The query text comes ONLY from <see cref="GlobalSearchQuery"/> for an
/// ordinary search, and from <see cref="SubfolderQueryBuilder"/> (recursive)
/// or <see cref="EverythingQueryBuilder"/> (direct-only) for an
/// <c>@alias</c> scope — the alias path is never concatenated by hand. The
/// typed keyword picks the kind, the client-side filter enforces it, and
/// <see cref="SearchResultRanker"/> orders the rows.
/// <para>
/// <b>The name band is fetched on its own.</b> Everything sorts its answer by
/// name and truncates it, so one path-matching query can return a pool with NO
/// name match in it at all (measured 2026-11-15: typing <c>publish</c> filled
/// all 240 rows with files inside <c>…\publish\</c> folders, and not one row
/// was named <c>publish…</c>). The whole point of the ranker — a name match
/// always outranks a path-only row — needs those rows to exist, so they are
/// asked for with match-path OFF first. The path-only tail is fetched second
/// and asks for the engine's whole answer (up to the same ceiling): the
/// nearest-to-name row can sort past any smaller, name-ordered cut (owner
/// report 2026-11-17: the <c>VSR</c> folder itself was invisible under 340
/// alphabetically earlier descendants).
/// </para>
/// <para>
/// <b>What the owner already opened is always a candidate.</b> The engine's
/// alphabetical window is finite, so a deeply buried name can still sit past
/// it (the same word needed 1,000 name rows before <c>publish.cmd</c>
/// appeared). Every live path in the Recent store is therefore merged into the
/// pool, and <see cref="SearchResultRanker"/> puts the owner's used name
/// matches at the top of the name band (docs/Recent-Logic.md rule 16). It
/// still never lifts a path-only row above a name match.
/// </para>
/// <para>
/// <b>Two query shapes never pay the engine's slowest scan.</b> A direct-only
/// alias (<c>@od~</c>) is answered by reading that folder (measured 2026-11-16:
/// Everything's <c>parent:</c> scope is 250-500 ms, the folder read is the
/// truth anyway). And the path band waits for <see cref="PathBandSettleMs"/> of
/// quiet before it is sent, because a 300-600 ms scan cannot be aborted once
/// Everything has it — a burst would otherwise hold the static gate against
/// the next keystroke. The name band is never delayed.
/// </para>
/// Never throws past the seam — a failure is the caller's shadow path (local
/// lists stay usable).
/// </summary>
public sealed class EverythingGlobalSearchSource : IGlobalSearchSource, IPartialGlobalSearchSource
{
    /// <summary>
    /// Quiet window before the PATH band is sent. A keystroke costs a name
    /// band (60-124 ms); the path band is a 300-600 ms scan that cannot be
    /// aborted once Everything has it (Everything_QueryW blocks), so a burst
    /// must not send one it is about to abandon — the next keystroke would
    /// then wait behind it on the static gate. A typed word is settled after
    /// ~250 ms of no key (5 keys/s = 200 ms apart), and only then is the tail
    /// fetched. The name band is never delayed: its rows paint first.
    /// </summary>
    public const int PathBandSettleMs = 250;

    private readonly ISearchService _search;
    private readonly FolderAliases? _aliases;
    private readonly GlobalSearchRecent? _usage;
    private readonly Func<string, bool, bool>? _exists;
    private readonly Func<string, ParsedSearch, DirectFolderListing.FolderRead>? _folderRead;
    private readonly Func<CancellationToken, Task> _pathBandSettle;

    // The owner's two live presentation choices (owner requirement 2026-11-22).
    // Both are read per query, so a change on the settings page applies to the
    // very next search without rebuilding the source.
    private readonly Func<GlobalSearchOrder> _order;
    private readonly Func<bool> _showHidden;

    // The Recent store asks "is this path still there?" once per entry per
    // keystroke. A burst repeats the same 50 paths thousands of times, and on
    // a disconnected network share one Directory.Exists can block for the SMB
    // timeout — on the way to the FIRST paint. Answers are therefore kept for
    // a couple of seconds: long enough to serve a typing burst, short enough
    // that a file deleted a moment ago stops being offered.
    private const int ExistsMemoMs = 2000;
    private const int ExistsMemoCap = 128;
    private readonly Dictionary<string, (bool Alive, long At)> _existsMemo =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly object _existsGate = new();

    /// <summary>
    /// <paramref name="exists"/> answers "may this remembered path appear as a
    /// result?" (path, isFolder) — still on disk AND not in the excluded list.
    /// It is the same question the Recent list asks before it paints a row,
    /// plus the one app-wide exclusion rule every search surface obeys. Null
    /// means the Recent store is not merged into the pool (tests, and any
    /// caller with no store). Never throws.
    /// <para>
    /// <paramref name="folderRead"/> answers a DIRECT-ONLY alias scope
    /// (<c>@od~</c>) from the folder itself instead of Everything's
    /// <c>parent:</c> scan, which measured 250-500 ms on Everything 1.4.1
    /// (2026-11-16). Null keeps the engine query for that shape (tests).
    /// </para>
    /// <para>
    /// <paramref name="pathBandSettle"/> is the quiet window before the path
    /// band; null uses <see cref="PathBandSettleMs"/>. Tests pass a no-op so
    /// they never wait on a wall clock.
    /// </para>
    /// </summary>
    public EverythingGlobalSearchSource(
        ISearchService search,
        FolderAliases? aliases = null,
        GlobalSearchRecent? usage = null,
        Func<string, bool, bool>? exists = null,
        Func<string, ParsedSearch, DirectFolderListing.FolderRead>? folderRead = null,
        Func<CancellationToken, Task>? pathBandSettle = null,
        Func<GlobalSearchOrder>? order = null,
        Func<bool>? showHidden = null)
    {
        _search = search ?? throw new ArgumentNullException(nameof(search));
        _aliases = aliases;
        _usage = usage;
        _exists = exists;
        _folderRead = folderRead;
        _pathBandSettle = pathBandSettle ?? DefaultPathBandSettle;
        _order = order ?? (() => GlobalSearchOrder.Relevance);
        _showHidden = showHidden ?? (() => false);
    }

    private static Task DefaultPathBandSettle(CancellationToken token) =>
        Task.Delay(PathBandSettleMs, token);

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken) =>
        SearchAsync(text, maxResults, cancellationToken, onPartial: null);

    /// <summary>
    /// The streaming form. The name band is ranked and handed to
    /// <paramref name="onPartial"/> before the slower path band is asked for,
    /// so the owner sees the good name matches while the tail is still on its
    /// way. The final answer still contains both bands. Never throws past the
    /// seam except cancellation; a callback that throws cannot break the
    /// search (it is caller code).
    /// </summary>
    public async Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken,
        Action<IReadOnlyList<SearchResult>>? onPartial)
    {
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse(
            text, _aliases is null ? null : _aliases.Exists);
        string query;
        // Path matching is the default (owner decision 2026-11-15); a `~`
        // turns it off for the whole query. A scoped alias query is built by
        // its own builders, so the engine never matches the scope's own path:
        // the recursive builder spells each word as name-or-path-under-the-
        // folder, and a direct-only scope is name-only by construction.
        bool engineMatchPath;
        bool rankMatchPath;
        // True for an ordinary word query in the default path mode: the only
        // shape that needs the name band fetched separately from the path
        // band. A keyword alone has no name to band, and a scoped alias query
        // already carries its own scope (one call, as built).
        bool splitBands;
        // A direct-only alias scope (`@od~`) answered by the folder itself:
        // its rows replace the whole engine call. Null otherwise.
        DirectFolderListing.FolderRead? folderAnswer = null;
        if (parsed.Alias is null)
        {
            query = GlobalSearchQuery.Build(parsed);
            engineMatchPath = parsed.PathSearch;
            rankMatchPath = parsed.PathSearch;
            splitBands = parsed.PathSearch && parsed.Words.Count > 0;
        }
        else
        {
            // A resolved alias scopes the whole query to its folder. Both
            // builders own the escaping and the parent: / path: scope, so the
            // alias path never becomes part of a hand-built string.
            FolderAliasEntry? entry = _aliases?.Find(parsed.Alias);
            if (entry is null)
                return Array.Empty<SearchResult>();
            string scopedText = parsed.ScopedText ?? string.Empty;
            // `@od~` is that folder's own files and folders — the same
            // question the open-folder read answers, and Everything's
            // parent: scope (what the builder would emit) is its slowest
            // query shape. Answer it from the folder when the read finished;
            // otherwise fall through to the engine exactly as before.
            DirectFolderListing.FolderRead? answered = parsed.AliasDirectOnly
                ? await TryReadAliasFolderAsync(entry.Path, scopedText, cancellationToken)
                    .ConfigureAwait(false)
                : null;
            if (answered is { } fromDisk)
            {
                folderAnswer = fromDisk;
                query = string.Empty;
            }
            else
            {
                try
                {
                    query = parsed.AliasDirectOnly
                        ? EverythingQueryBuilder.Build(entry.Path, scopedText)
                        : SubfolderQueryBuilder.Build(entry.Path, scopedText, parsed.PathSearch);
                }
                catch (ArgumentException)
                {
                    // Nothing matchable in the scope (a bare alias), or a folder
                    // that cannot carry a query: no disk call, no rows.
                    return Array.Empty<SearchResult>();
                }
            }
            engineMatchPath = false;
            rankMatchPath = !parsed.AliasDirectOnly && parsed.PathSearch;
            splitBands = false;
        }
        if (query.Length == 0 && folderAnswer is null)
            return Array.Empty<SearchResult>();

        long totalStartedAt = Stopwatch.GetTimestamp();
        var candidates = new List<SearchResult>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // One kind owner: the same ParsedSearch the Explorer popup uses.
        var kind = new ParsedSearch(parsed.Kind, parsed.Words);
        int limit = Math.Max(1, maxResults);
        // An @alias scope is closed: every hit must live under the alias
        // folder. The owner's Recent working set is a cross-folder list, so
        // merging it here would paint a path outside the scope (often first,
        // because usage ranks before tier). docs/Folder-Aliases-Logic.md
        // rule 2 / row 1.
        bool scopedSearch = parsed.Alias is not null;
        // One lookup for the whole query: the partial and the final ranking
        // must use the same usage order, or the first rows would move when
        // the path tail lands.
        Func<string, int>? usage = UsageLookup();
        IReadOnlyList<SearchResult> kept;
        long nameMs = 0, knownMs = 0, partialMs = 0, pathMs = 0, finalMs = 0, keepMs = 0;
        int nameRows = 0, pathRows = 0;
        bool pathSkipped = false, pathFailed = false;
        if (folderAnswer is { } fromFolder)
        {
            // The alias folder answered the query: no engine call, no gate.
            long stage = Stopwatch.GetTimestamp();
            Merge(candidates, seen, fromFolder.Rows);
            nameMs = ElapsedMs(stage);
            nameRows = fromFolder.Rows.Count;
            stage = Stopwatch.GetTimestamp();
            if (!scopedSearch)
                AddKnownPaths(candidates, seen);
            knownMs = ElapsedMs(stage);
            kept = kind.Keep(candidates);
            pathSkipped = true;
        }
        else if (splitBands)
        {
            // The name band first, at the boundary's widest window: the owner
            // asked for the ranking to see ALL the engine's name matches for
            // the word, not a sample (measured 2026-11-15: `publish` matches
            // 1,515 names here, and the 240-row window that used to be asked
            // for held none of the best ones). Everything truncates at the
            // ceiling only when the word really matches more names than any
            // list could rank.
            long stage = Stopwatch.GetTimestamp();
            IReadOnlyList<SearchResult> nameBand = await _search.QueryCandidatesAsync(
                    query, NameBandBudget(parsed), matchPath: false, cancellationToken)
                .ConfigureAwait(false);
            nameMs = ElapsedMs(stage);
            nameRows = nameBand.Count;
            Merge(candidates, seen, nameBand);

            // The owner's own working set is never at the mercy of that window
            // (except under an @alias scope, which is closed by definition).
            stage = Stopwatch.GetTimestamp();
            if (!scopedSearch)
                AddKnownPaths(candidates, seen);
            knownMs = ElapsedMs(stage);
            kept = kind.Keep(candidates);

            // Stage 1 is NAME matches only (docs/Global-Search-Phased-
            // Loading-Logic.md rule 4). The Recent working set still joins the
            // final pool, but a remembered row whose own name does not carry
            // every word belongs to Stage 2 and must never paint above the
            // divider. Counted AFTER the Recent merge: a remembered NAME match
            // fills a Stage 1 slot exactly like an engine row; a remembered
            // PATH-only row never does.
            int stageOneRows = 0;
            foreach (SearchResult row in kept)
            {
                if (SearchResultRanker.IsNameMatch(row, parsed.Words))
                    stageOneRows++;
            }
            // Paint the name matches NOW, before the slower path band. The
            // path rows can only fill the tail, so making the first paint wait
            // for them is pure perceived latency (measured 2026-11-16: name
            // band 80–130 ms, path band 320–400 ms, one paint after both).
            IReadOnlyList<SearchResult> early = Array.Empty<SearchResult>();
            if (stageOneRows != 0)
            {
                var nameOnly = new List<SearchResult>(stageOneRows);
                foreach (SearchResult row in kept)
                {
                    if (SearchResultRanker.IsNameMatch(row, parsed.Words))
                        nameOnly.Add(row);
                }
                stage = Stopwatch.GetTimestamp();
                early = RankAndKeep(
                    nameOnly, parsed, rankMatchPath, maxResults, usage, out _,
                    _order(), _showHidden());
                partialMs = ElapsedMs(stage);
                if (onPartial is not null && early.Count != 0)
                {
                    try { onPartial(early); } catch { }
                }
            }
            // Path-only rows rank below every name row, so fetching them is
            // pure waste once Stage 1 can already fill the visible list
            // (sheet rule 5): no divider, no skeleton, no scan. The test is
            // the PAINTED name list, not the candidate count: a hidden row
            // drops out of the visible list, and Stage 2 must run to fill the
            // slot it left (audit 17/11/2026).
            if (early.Count < limit)
            {
                // Only now, once nothing more has been typed for a moment, is
                // the tail worth its price: the scan is 300-600 ms and cannot
                // be aborted, so sending it mid-burst would hold the static
                // gate against the next keystroke's name band. Cancellation
                // during the settle is the normal "user kept typing" path.
                await _pathBandSettle(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                stage = Stopwatch.GetTimestamp();
                try
                {
                    // The whole path answer, not 4× the visible list: the
                    // engine returns it sorted by NAME, so the row the ranker
                    // would put first by path closeness can sort past the cut
                    // (owner report 2026-11-17: "vsr papa office" never listed
                    // the VSR folder itself — 340 rows of descendants named
                    // 01…, .git and 2025-26 filled the window). Same boundary
                    // ceiling as the name band, so ranking always sees the
                    // answer it is asked to order.
                    IReadOnlyList<SearchResult> pathBand = await _search.QueryCandidatesAsync(
                            query, EverythingSearchService.MaxPreparedFetch,
                            matchPath: true, cancellationToken)
                        .ConfigureAwait(false);
                    pathMs = ElapsedMs(stage);
                    pathRows = pathBand.Count;
                    Merge(candidates, seen, pathBand);
                    kept = kind.Keep(candidates);
                }
                catch (OperationCanceledException)
                {
                    pathMs = ElapsedMs(stage);
                    throw;
                }
                catch when (kept.Count != 0)
                {
                    // The name rows already answer the query; a failed path
                    // tail must not wipe them (fail-soft, same rule as the
                    // local lists staying usable when Everything fails).
                    pathMs = ElapsedMs(stage);
                    pathFailed = true;
                }
            }
            else
            {
                pathSkipped = true;
            }
        }
        else
        {
            // A single call that RANKS still asks for the whole answer: a `~`
            // name-only query has no path band, so this call IS its name band;
            // an @alias scope is its own bounded whole. Only a keyword-only
            // query (no words) is pure alphabetical, where 4×visible is enough
            // because nothing is re-ordered after the fetch.
            int budget = parsed.Words.Count == 0
                ? CandidateBudget(maxResults)
                : NameBandBudget(parsed);
            long stage = Stopwatch.GetTimestamp();
            IReadOnlyList<SearchResult> single = await _search.QueryCandidatesAsync(
                    query, budget, engineMatchPath, cancellationToken)
                .ConfigureAwait(false);
            nameMs = ElapsedMs(stage);
            nameRows = single.Count;
            Merge(candidates, seen, single);
            stage = Stopwatch.GetTimestamp();
            if (!scopedSearch)
                AddKnownPaths(candidates, seen);
            knownMs = ElapsedMs(stage);
            kept = kind.Keep(candidates);
            pathSkipped = true;
        }

        if (kept.Count == 0)
        {
            AppLogger.GlobalSearchStages(
                ElapsedMs(totalStartedAt), nameMs, nameRows, knownMs,
                partialMs, pathMs, pathRows, finalMs, 0, 0,
                rankMatchPath, pathSkipped, pathFailed);
            return Array.Empty<SearchResult>();
        }

        // One shared ranking owner: the same tiers for every surface, plus the
        // owner's own opens leading the name band. Hidden rows are dropped from
        // the SHORTLIST, after ranking: the wide window above was fetched
        // without the engine's attribute load, and a hidden row must never take
        // a visible row's slot.
        long finalStartedAt = Stopwatch.GetTimestamp();
        IReadOnlyList<SearchResult> result =
            RankAndKeep(kept, parsed, rankMatchPath, maxResults, usage, out keepMs,
                _order(), _showHidden());
        finalMs = ElapsedMs(finalStartedAt);
        AppLogger.GlobalSearchStages(
            ElapsedMs(totalStartedAt), nameMs, nameRows, knownMs,
            partialMs, pathMs, pathRows, finalMs, keepMs, result.Count,
            rankMatchPath, pathSkipped, pathFailed);
        return result;
    }

    /// <summary>Milliseconds since a <see cref="Stopwatch"/> timestamp.</summary>
    private static long ElapsedMs(long startedAt) =>
        (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

    /// <summary>
    /// Reads a direct-only alias folder (<c>@od~</c>) from the folder itself,
    /// and reports whether that read is the whole answer. Null on any
    /// ambiguity — no reader, nothing typed, a wildcard word, an unreadable
    /// folder — so the caller falls back to the engine query it built before
    /// (identical behaviour to the pre-2026-11-16 code). The walk runs on a
    /// worker: it is disk I/O and the caller may be the UI thread. Never
    /// throws except cancellation.
    /// </summary>
    private async Task<DirectFolderListing.FolderRead?> TryReadAliasFolderAsync(
        string folder, string scopedText, CancellationToken cancellationToken)
    {
        if (_folderRead is null || string.IsNullOrWhiteSpace(scopedText))
            return null;
        ParsedSearch scoped = EverythingQueryBuilder.Parse(scopedText);
        if (!scoped.CanSearch || scoped.IsConflict)
            return null;
        DirectFolderListing.FolderRead read;
        try
        {
            read = await Task.Run(() => _folderRead(folder, scoped), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        return DirectFolderListing.AnswersWholeQuery(read.Rows, scoped, read.Complete)
            ? read
            : null;
    }

    /// <summary>
    /// The one ranking + visibility step shared by the early paint and the
    /// final answer, so the partial and final lists can never disagree.
    /// </summary>
    private static IReadOnlyList<SearchResult> RankAndKeep(
        IReadOnlyList<SearchResult> kept, GlobalSearchQuery.ParsedQuery parsed,
        bool rankMatchPath, int maxResults, Func<string, int>? usage, out long keepMs,
        GlobalSearchOrder order = GlobalSearchOrder.Relevance, bool showHidden = false)
    {
        // Rank the whole pool and let KeepVisible apply the cap: capping here
        // first let hidden rows use up visible slots (audit 17/11/2026, A2).
        int rankCap = Math.Max(maxResults, kept.Count);
        IReadOnlyList<SearchResult> ranked = parsed.Words.Count == 0
            ? SearchResultRanker.ShapeAll(kept, rankCap, usage, order)
            : SearchResultRanker.Shape(
                kept, parsed.Words, SearchMatchMode.And, rankCap,
                matchPath: rankMatchPath, usageRank: usage, order: order);
        long keepStartedAt = Stopwatch.GetTimestamp();
        IReadOnlyList<SearchResult> visible =
            DirectFolderListing.KeepVisible(ranked, maxResults, showHidden);
        keepMs = ElapsedMs(keepStartedAt);
        return visible;
    }

    /// <summary>
    /// Adds one engine answer to the pool, dropping a path that is already
    /// there (the name band and the path band overlap by definition). Never
    /// throws.
    /// </summary>
    private static void Merge(
        List<SearchResult> into, HashSet<string> seen, IReadOnlyList<SearchResult>? rows)
    {
        if (rows is null)
            return;
        foreach (SearchResult row in rows)
        {
            if (row is null || string.IsNullOrWhiteSpace(row.FullPath))
                continue;
            if (seen.Add(row.FullPath))
                into.Add(row);
        }
    }

    /// <summary>
    /// Merges every live path the owner already opened from Global Search into
    /// the pool. Without this, a name match that Everything's alphabetical
    /// window never reaches stays invisible no matter what the ranker would do
    /// with it (owner report 2026-11-15: their own <c>publish.cmd</c> never
    /// showed up). A dead remembered path is dropped, fail-open on a throwing
    /// check — the same rule the Recent list paints by. Never throws.
    /// </summary>
    private void AddKnownPaths(List<SearchResult> into, HashSet<string> seen)
    {
        if (_usage is null || _exists is null)
            return;
        IReadOnlyList<RecentItem> entries;
        try { entries = _usage.Entries; } catch { return; }
        if (entries.Count == 0)
            return;
        foreach (RecentItem? item in entries)
        {
            if (item is null)
                continue;
            string path = (item.Path ?? string.Empty).Trim();
            if (path.Length == 0 || !seen.Add(path))
                continue;
            if (!StillAlive(path, item.IsFolder))
                continue;
            into.Add(new SearchResult(GlobalSearchFilter.NameOfPath(path), path, item.IsFolder));
        }
    }

    /// <summary>
    /// The remembered-path question, answered from a 2-second memo so a typing
    /// burst asks the disk once per path instead of once per keystroke. A
    /// throwing or absent provider counts as alive (fail-open — the same rule
    /// the Recent list paints by). Never throws.
    /// </summary>
    private bool StillAlive(string path, bool isFolder)
    {
        if (_exists is null)
            return true;
        string key = (isFolder ? "d:" : "f:") + path;
        long now = Environment.TickCount64;
        lock (_existsGate)
        {
            if (_existsMemo.TryGetValue(key, out (bool Alive, long At) hit)
                && now - hit.At <= ExistsMemoMs)
                return hit.Alive;
        }

        bool alive;
        try { alive = _exists(path, isFolder); } catch { alive = true; }

        lock (_existsGate)
        {
            if (_existsMemo.Count >= ExistsMemoCap)
                _existsMemo.Clear();
            _existsMemo[key] = (alive, now);
        }
        return alive;
    }

    /// <summary>
    /// One lookup for a whole query: full path → 0-based position in the ranked
    /// Recent list (what the owner opened from Global Search), or -1 when the
    /// path was never opened. Built once from a snapshot, so ranking never
    /// re-sorts the store per row. Null when there is nothing remembered.
    /// Never throws.
    /// </summary>
    private Func<string, int>? UsageLookup()
    {
        if (_usage is null)
            return null;
        Dictionary<string, int> rank;
        try
        {
            IReadOnlyList<RecentItem> entries = _usage.Entries;
            if (entries.Count == 0)
                return null;
            rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Count; i++)
            {
                string path = FolderPathNormalizer.Normalize(entries[i]?.Path);
                if (path.Length != 0)
                    rank.TryAdd(path, i);
            }
        }
        catch
        {
            return null;
        }
        return path => rank.TryGetValue(
            FolderPathNormalizer.Normalize(path), out int at) ? at : -1;
    }

    /// <summary>
    /// Name-band window for a one-character word. A single letter matches
    /// millions of names; ranking the whole 50,000-row window is not
    /// meaningful and the owner is still typing. 5,000 keeps the first
    /// keystroke cheap without pretending to rank the alphabet. From three
    /// characters on the full window applies — that is where the owner's
    /// exact-name cases live (`publish` needed 1,000 rows, 2026-11-15).
    /// </summary>
    private const int SingleCharacterNameBudget = 5000;

    /// <summary>Name-band window for a two-character word: still broad, but
    /// already narrowed enough that 20,000 candidates cover the useful
    /// matches. Three or more characters ask for the whole answer.</summary>
    private const int TwoCharacterNameBudget = 20000;

    /// <summary>
    /// How many name rows to ask the engine for. The full window is kept for
    /// every query that can have a meaningful exact/prefix answer; only the
    /// 1-2 character prefixes (where the owner is demonstrably still typing)
    /// are narrowed. Multi-word phrases always take the full window: the
    /// phrase itself is the narrowing.
    /// </summary>
    private static int NameBandBudget(GlobalSearchQuery.ParsedQuery parsed)
    {
        if (parsed.Words.Count != 1)
            return EverythingSearchService.MaxPreparedFetch;
        return parsed.Words[0].Length switch
        {
            <= 1 => SingleCharacterNameBudget,
            2 => TwoCharacterNameBudget,
            _ => EverythingSearchService.MaxPreparedFetch,
        };
    }

    /// <summary>
    /// Candidates to fetch for a visible limit on the ONE shape that is not
    /// ranked after the fetch: a keyword-only box (`file:` / `folder:` with no
    /// word), whose answer is already alphabetical. Every ranked single call
    /// (`~` name-only, `@alias`) uses <see cref="NameBandBudget"/> instead.
    /// Everything returns rows in name order and the ranker re-orders them
    /// after the fact, so the fetch exceeds the visible count.
    /// </summary>
    private static int CandidateBudget(int maxResults)
    {
        int wanted = maxResults <= 0 ? GlobalSearchSettings.DefaultMaxResults : maxResults;
        int headroom = wanted * 4;
        return Math.Min(headroom, EverythingSearchService.PreparedFetchLimit);
    }
}
