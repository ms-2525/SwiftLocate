namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single owner of client-side result relevance (owner requirement
/// 2026-09-10: best match first, then alphabetical). The Everything SDK
/// only sorts alphabetically, so a contains-match like "sapphire" can
/// outrank the prefix match "apple" for query "app". This shaper runs on
/// every result set before it reaches the popup:
/// 1. Filter: keep only results whose FILE NAME matches the normalized
///    query. Literal words are case-insensitive contains. Words with
///    <c>*</c>/<c>?</c> pass through — Everything owns wildcard matching
///    (see <see cref="NameMatcher"/>). The SDK can match literals against
///    full paths depending on version/syntax, so the name check is the
///    ground truth for those words.
/// 2. Rank: names STARTING with the query first (the "app before sap"
///    rule), then everything else alphabetically (case-insensitive,
///    ordinal tiebreak for total determinism).
/// 3. Take at most <paramref name="maxResults"/>.
/// Pure function over data — fully unit-testable, no Everything/COM/UI.
///
/// Multi-word shaping (<see cref="Shape(IEnumerable{SearchResult}, IReadOnlyList{string}, SearchMatchMode, int)"/>)
/// extends the same contract with the name-quality order used by launcher
/// and fuzzy finders (fzf's exact → prefix → boundary → contains bonuses,
/// with its "prefer the match in the filename portion" path tiebreak):
/// <list type="number">
/// <item>Name EQUALS the entire phrase (owner report 2026-11-15: the folder
/// actually called <c>sharex</c> must outrank everything else).</item>
/// <item>Name STARTS WITH the entire phrase (single word = the rule above).</item>
/// <item>Entire phrase at a word boundary (after a space, <c>-</c>, <c>_</c>,
/// <c>.</c>, or a lower→Upper camel hump).</item>
/// <item>Entire phrase contained elsewhere.</item>
/// <item>Every word contained in the name, in the same order.</item>
/// <item>Every word contained in the name, in any order.</item>
/// <item>OR mode only: first word contained (partial match).</item>
/// <item>OR mode only: some other word contained (partial match).</item>
/// <item>Path mode only: entire phrase in the full path.</item>
/// <item>Path mode only: every word in the full path, in the same order.</item>
/// <item>Path mode only: every word in the full path, in any order.</item>
/// </list>
/// then, inside one tier: a path already opened from Global Search first (its
/// 0-based Recent position), then the most matched words, then — for path-only
/// rows — the match closest to the file name (fewest folder segments after
/// it), then the earliest match position in the matched text (name for name
/// rows, full path for path rows), then alphabetical (case-insensitive,
/// ordinal tiebreak — the same total determinism, so same-name file+folder
/// collisions keep a stable pick).
/// AND mode filters to name tiers 0–5; path mode adds path tiers 8–10.
/// Single-word
/// queries behave identically in both modes. Per-word matching is
/// <see cref="NameMatcher"/> (contains for literals; wildcard words are not
/// re-filtered). Phrase tiers 0–3 apply only when the phrase has no wildcards.
/// </summary>
public static class SearchResultRanker
{
    /// <summary>
    /// Absolute ceiling for the popup list size. The user's live limit lives
    /// in <see cref="SearchSettings.MaxResults"/> (5–50, default 20); callers
    /// fetch <c>effectiveLimit</c>+1 so <see cref="Cap"/> can tell "exactly N"
    /// from "more than N".
    /// </summary>
    public const int VisibleCap = 50;

    // One ordered vocabulary for the whole app (see the class table). Lower
    // ranks first; a name match is ALWAYS a lower rank than any path-only one.
    private const int NameExact = 0;
    private const int NamePrefix = 1;
    private const int NameWordBoundary = 2;
    private const int NameContains = 3;
    private const int NameAllWordsInOrder = 4;
    private const int NameAllWordsAnyOrder = 5;
    private const int OrFirstWord = 6;
    private const int OrOtherWord = 7;
    private const int PathPhrase = 8;
    private const int PathSameOrder = 9;
    private const int PathAnyOrder = 10;

    /// <summary>
    /// Keeps at most <paramref name="visibleCap"/> rows and reports whether
    /// more ranked hits existed. Returns the same list instance when it
    /// already fits (no copy) so identity-sensitive callers stay valid.
    /// </summary>
    public static (IReadOnlyList<SearchResult> Items, bool Truncated) Cap(
        IReadOnlyList<SearchResult> ranked, int visibleCap)
    {
        if (ranked is null) throw new ArgumentNullException(nameof(ranked));
        if (visibleCap <= 0)
            throw new ArgumentOutOfRangeException(nameof(visibleCap), "Must be positive.");
        if (ranked.Count <= visibleCap)
            return (ranked, false);
        return (ranked.Take(visibleCap).ToList(), true);
    }

    public static IReadOnlyList<SearchResult> Shape(
        IEnumerable<SearchResult> candidates, string normalizedQuery, int maxResults,
        Func<string, int>? usageRank = null,
        GlobalSearchOrder order = GlobalSearchOrder.Relevance)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        if (string.IsNullOrEmpty(normalizedQuery))
            throw new ArgumentException("Normalized query must be non-empty.", nameof(normalizedQuery));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");

        // One ranking owner: a single word is just a one-word phrase, so both
        // overloads can never drift into two different orders.
        return Shape(candidates, new[] { normalizedQuery }, SearchMatchMode.And, maxResults,
            usageRank: usageRank, order: order);
    }

    /// <summary>
    /// Kind word with no name: paths already opened from Global Search first
    /// (their Recent position), then alphabetical, already limited to that kind.
    /// <paramref name="order"/> switches the second key to the total path
    /// length (shortest first) for the owner's Shortest path option; the
    /// usage lead is kept in both orders.
    /// </summary>
    public static IReadOnlyList<SearchResult> ShapeAll(
        IEnumerable<SearchResult> candidates, int maxResults, Func<string, int>? usageRank = null,
        GlobalSearchOrder order = GlobalSearchOrder.Relevance)
    {
        if (candidates is null)
            throw new ArgumentNullException(nameof(candidates));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");

        IOrderedEnumerable<SearchResult> ordered = candidates
            .Where(r => r is not null)
            .OrderBy(r => UsageOf(usageRank, r.FullPath));
        if (order == GlobalSearchOrder.ShortestPath)
            ordered = ordered.ThenBy(r => PathLengthOf(r.FullPath));
        return ordered
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .Take(maxResults)
            .ToList();
    }

    /// <summary>
    /// Name rank after the kind word has dropped the other kind.
    /// A conflict lists nothing. A kind word alone is alphabetical.
    /// </summary>
    public static IReadOnlyList<SearchResult> ShapeParsed(
        IEnumerable<SearchResult> candidates, ParsedSearch parsed, int maxResults)
    {
        if (candidates is null)
            throw new ArgumentNullException(nameof(candidates));
        if (parsed.IsConflict)
            return Array.Empty<SearchResult>();

        var kept = new List<SearchResult>();
        foreach (SearchResult row in candidates)
        {
            if (row is null)
                continue;
            if (parsed.Kind == SearchKind.Folders && !row.IsFolder)
                continue;
            if (parsed.Kind == SearchKind.Files && row.IsFolder)
                continue;
            kept.Add(row);
        }

        if (parsed.Words.Count == 0)
        {
            if (parsed.Kind == SearchKind.Any)
                throw new ArgumentException("Query text must be non-empty.", nameof(parsed));
            return ShapeAll(kept, maxResults);
        }
        if (parsed.Words.Count == 1)
            return Shape(kept, parsed.Words[0], maxResults);
        return Shape(kept, parsed.Words, SearchMatchMode.And, maxResults);
    }

    /// <summary>
    /// Multi-word shaping over tokenized words (see class tiers). Pure
    /// function over data — fully unit-testable, no Everything/COM/UI. <paramref name="words"/> must be
    /// non-empty (use <see cref="EverythingQueryBuilder.Tokenize"/>);
    /// the phrase is the single-spaced join of the words.
    /// <paramref name="matchPath"/> keeps rows whose folder NAME does not
    /// match but whose full path contains every word (Global Search's default
    /// path matching). A name that matches the words always ranks above a row
    /// reached only through its folder path; inside the path tiers the match
    /// nearest the file name wins (fzf's <c>pathname</c> tiebreak), then
    /// alphabetical.
    /// <paramref name="usageRank"/> is the owner's usage signal (docs/Recent-Logic.md
    /// rule 16): 0-based position in the ranked list of paths already opened
    /// from Global Search, or a negative number / no delegate for "never
    /// used". A used NAME match leads the name band, most-used first — the
    /// thing the owner uses comes back even when hundreds of identically named
    /// folders sort above it (owner report 2026-11-15: their own
    /// <c>publish.cmd</c> was buried under every <c>…\publish</c> folder on
    /// the disk). It still never lifts a row that only matches through its
    /// folder path above a name match (owner decision 2026-11-15).
    /// </summary>
    public static IReadOnlyList<SearchResult> Shape(
        IEnumerable<SearchResult> candidates, IReadOnlyList<string> words, SearchMatchMode mode, int maxResults,
        bool matchPath = false, Func<string, int>? usageRank = null,
        GlobalSearchOrder order = GlobalSearchOrder.Relevance)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        if (words is null || words.Count == 0)
            throw new ArgumentException("At least one word is required.", nameof(words));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");

        string phrase = string.Join(" ", words);
        // Single-word queries behave identically in both modes: the partial
        // tiers below are unreachable when only one word exists.
        bool orMode = mode == SearchMatchMode.Or && words.Count > 1;

        var scored = new List<(SearchResult Result, int Tier, int MatchedWords, int Closeness, int Position, int Usage)>();
        foreach (var r in candidates)
        {
            if (r is null)
                continue;
            int matchedWords = NameWordsMatched(r.Name, words);
            int tier = NameTierOf(r.Name, words, phrase);
            if (tier < 0 && orMode)
                tier = OrTierOf(r.Name, words);
            int closeness = 0;
            if (tier < 0 && matchPath)
            {
                tier = PathTierOf(r.FullPath, words, phrase);
                if (tier >= 0)
                    closeness = PathCloseness(r.FullPath, words, phrase);
            }
            if (tier >= 0)
                scored.Add((r, tier, matchedWords, closeness,
                    MatchPosition(tier < PathPhrase ? r.Name : r.FullPath, words, phrase),
                    UsageOf(usageRank, r.FullPath)));
        }

        IOrderedEnumerable<(SearchResult Result, int Tier, int MatchedWords, int Closeness, int Position, int Usage)> ordered = scored
            // Band first: every name match (the OR partials included) stays
            // above every path-only row.
            .OrderBy(t => t.Tier < PathPhrase ? 0 : 1)
            // INSIDE the band the owner's own opens lead, in Recent order
            // (rule 16): a name match he uses must never be buried under
            // hundreds of identical names he never opened. A path-only row
            // still cannot rise above a name match — the band key above holds.
            .ThenBy(t => t.Usage)
            .ThenBy(t => t.Tier)
            .ThenByDescending(t => t.MatchedWords)
            .ThenBy(t => t.Closeness)
            // Then the earliest match wins: the file actually called X sits
            // above a file with X buried in the middle of its name (owner
            // report 2026-11-16: MonitorManager.exe under
            // ..._monitormanager.exe_-_Everything.png).
            .ThenBy(t => t.Position);
        if (order == GlobalSearchOrder.ShortestPath)
        {
            // The owner's Shortest path option (2026-11-22): between equally
            // good matches the shallowest total path comes first. It replaces
            // only the alphabetical fallback, so no match-quality key above it
            // is ever displaced.
            ordered = ordered.ThenBy(t => PathLengthOf(t.Result.FullPath));
        }
        ordered = ordered
            // Only after that, alphabetical.
            .ThenBy(t => t.Result.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Result.Name, StringComparer.Ordinal);
        if (matchPath)
        {
            ordered = ordered
                .ThenBy(t => t.Result.FullPath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(t => t.Result.FullPath, StringComparer.Ordinal);
        }
        return ordered
            .Take(maxResults)
            .Select(t => t.Result)
            .ToList();
    }

    /// <summary>
    /// OR fan-out ranking when a word is a wildcard: membership in each
    /// per-word SDK list is the match (Everything already globbed). Do not
    /// use <see cref="NameMatcher.Matches"/> here — that treats every
    /// wildcard word as matching every name and inverts tiers.
    /// Tiers: in every list → first-word list only → any other list, then
    /// alphabetical. <paramref name="perWord"/> is aligned with
    /// <paramref name="words"/> (index 0 = first word).
    /// </summary>
    public static IReadOnlyList<SearchResult> ShapeFromFanOut(
        IReadOnlyList<IReadOnlyList<SearchResult>> perWord,
        IReadOnlyList<string> words,
        int maxResults)
    {
        if (perWord is null) throw new ArgumentNullException(nameof(perWord));
        if (words is null || words.Count == 0)
            throw new ArgumentException("At least one word is required.", nameof(words));
        if (perWord.Count != words.Count)
            throw new ArgumentException("One result list per word is required.", nameof(perWord));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");
        if (words.Count > 31)
            throw new ArgumentOutOfRangeException(nameof(words), "Too many words for fan-out ranking.");

        var map = new Dictionary<string, (SearchResult Result, int Bits)>(
            StringComparer.OrdinalIgnoreCase);
        for (int w = 0; w < perWord.Count; w++)
        {
            var list = perWord[w];
            if (list is null) continue;
            int bit = 1 << w;
            foreach (var r in list)
            {
                if (map.TryGetValue(r.FullPath, out var cur))
                    map[r.FullPath] = (cur.Result, cur.Bits | bit);
                else
                    map[r.FullPath] = (r, bit);
            }
        }

        int allBits = (1 << words.Count) - 1;
        int firstBit = 1;
        return map.Values
            .Select(t =>
            {
                int tier = (t.Bits & allBits) == allBits ? 0
                    : (t.Bits & firstBit) != 0 ? 1
                    : 2;
                return (t.Result, tier);
            })
            .OrderBy(t => t.tier)
            .ThenBy(t => t.Result.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Result.Name, StringComparer.Ordinal)
            .Take(maxResults)
            .Select(t => t.Result)
            .ToList();
    }

    /// <summary>
    /// Path-only tier for <c>matchPath</c> shaping; -1 = no path match.
    /// Every path tier sits below every name tier, so a row whose own name
    /// matches can never be painted under one reached through its folder path.
    /// </summary>
    private static int PathTierOf(string path, IReadOnlyList<string> words, string phrase)
    {
        path ??= string.Empty;
        if (!NameMatcher.ContainsWildcard(phrase)
            && path.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            return PathPhrase;
        if (!ContainsAll(path, words))
            return -1;
        return InSameOrder(path, words) ? PathSameOrder : PathAnyOrder;
    }

    /// <summary>
    /// How far the matched text sits from the row's own name, counted as the
    /// number of folder separators between the end of the match and the end of
    /// the row's path. The ladder is exact:
    /// <list type="bullet">
    /// <item><b>0</b> — the match is inside the row's own name (this is also
    /// what a folder row scores when the match IS its name).</item>
    /// <item><b>1</b> — the match is in the immediate parent folder.</item>
    /// <item><b>2</b> — the grandparent, and so on, one per level further
    /// up: <c>…\Report\Sub\Deeper\file</c> scores 3.</item>
    /// </list>
    /// It measures the distance from the match to the NAME, not the absolute
    /// depth of the row, so <c>C:\A\Report\file</c> and
    /// <c>C:\A\B\C\Report\file</c> both score 1. A trailing separator is
    /// ignored, so <c>…\Report\</c> and <c>…\Report</c> are the same row
    /// (owner review 2026-11-22: the cosmetic backslash must not cost a rank).
    /// This is the fzf <c>pathname</c> tiebreak — inside one path tier the row
    /// whose match is nearest its name comes first (owner report 2026-11-15:
    /// <c>…\ShareX\Screenshots</c> must beat
    /// <c>…\ShareX\Screenshots\2026-03</c>). Never throws.
    /// </summary>
    internal static int PathCloseness(string path, IReadOnlyList<string> words, string phrase)
    {
        path ??= string.Empty;
        // A trailing separator is cosmetic (a folder spelled with its slash):
        // it must not add a level that the same row without it does not pay.
        int limit = path.TrimEnd('\\', '/').Length;
        int end = -1;
        if (!NameMatcher.ContainsWildcard(phrase))
        {
            int at = path.LastIndexOf(phrase, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
                end = at + phrase.Length;
        }
        if (end < 0)
        {
            // Same left-to-right reading as the tier check, but the LAST
            // matched word decides how close to the name the match landed.
            int from = 0;
            foreach (string word in words)
            {
                if (NameMatcher.ContainsWildcard(word))
                    continue;
                int i = path.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
                if (i < 0)
                    continue;
                from = i + word.Length;
                end = from;
            }
        }
        if (end < 0 || end >= limit)
            return 0;
        int separators = 0;
        for (int i = end; i < limit; i++)
        {
            if (path[i] is '\\' or '/')
                separators++;
        }
        return separators;
    }

    /// <summary>
    /// The shared name-quality rank (see the class table): exact, prefix,
    /// word boundary, contains, every word in order, every word any order.
    /// -1 = the name does not match the words. Single owner, so the deeper
    /// (subfolder) ranker and the whole-disk ranker can never disagree on
    /// what a "name match" is. Never throws.
    /// </summary>
    internal static int NameTierOf(string? name, IReadOnlyList<string> words, string phrase)
    {
        name ??= string.Empty;
        bool literal = !NameMatcher.ContainsWildcard(phrase);
        if (literal)
        {
            if (name.Equals(phrase, StringComparison.OrdinalIgnoreCase))
                return NameExact;
            if (name.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))
                return NamePrefix;
            int at = name.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
                return IsWordBoundary(name, at) ? NameWordBoundary : NameContains;
        }
        if (!ContainsAll(name, words))
            return -1;
        return InSameOrder(name, words) ? NameAllWordsInOrder : NameAllWordsAnyOrder;
    }

    /// <summary>
    /// True when the row's own NAME contains every typed word — the one
    /// definition Stage 1 of Global Search paints
    /// (docs/Global-Search-Phased-Loading-Logic.md): the name band, including
    /// a remembered Recent path whose name matches. A row reached only through
    /// its folder path is Stage 2. Shares <see cref="NameTierOf"/> with the
    /// ranker, so the display split and the ranking can never disagree. Never
    /// throws.
    /// </summary>
    internal static bool IsNameMatch(SearchResult? row, IReadOnlyList<string>? words)
    {
        if (row is null || words is null || words.Count == 0)
            return false;
        return NameTierOf(row.Name, words, string.Join(" ", words)) >= 0;
    }

    /// <summary>OR-mode partials: first word first, then any other word.</summary>
    private static int OrTierOf(string name, IReadOnlyList<string> words)
    {
        if (NameMatcher.Matches(name, words[0]))
            return OrFirstWord;
        for (int i = 1; i < words.Count; i++)
        {
            if (NameMatcher.Matches(name, words[i]))
                return OrOtherWord;
        }
        return -1;
    }

    /// <summary>How many typed words this name contains (wildcards count as a hit).</summary>
    private static int NameWordsMatched(string? name, IReadOnlyList<string> words)
    {
        int count = 0;
        foreach (string word in words)
        {
            if (NameMatcher.Matches(name, word))
                count++;
        }
        return count;
    }

    /// <summary>
    /// Where the match sits in the matched text: the start index of the whole
    /// phrase when it occurs, else the earliest start index of any typed word.
    /// An earlier match ranks first inside its tier. Wildcard words are skipped
    /// (Everything placed them); all-wildcard queries keep alphabetical among
    /// themselves. Never throws.
    /// </summary>
    internal static int MatchPosition(string? haystack, IReadOnlyList<string> words, string phrase)
    {
        haystack ??= string.Empty;
        if (!NameMatcher.ContainsWildcard(phrase))
        {
            int at = haystack.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
                return at;
        }
        int first = int.MaxValue;
        foreach (string word in words)
        {
            if (NameMatcher.ContainsWildcard(word))
                continue;
            int i = haystack.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (i >= 0 && i < first)
                first = i;
        }
        return first;
    }

    /// <summary>
    /// Total length of a row's full path, the key behind the owner's Shortest
    /// path option (2026-11-22). A trailing separator is ignored so a folder
    /// is not ranked one character deeper than the same path without it.
    /// Never throws.
    /// </summary>
    private static int PathLengthOf(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return 0;
        string trimmed = path.TrimEnd('\\', '/');
        return trimmed.Length;
    }

    /// <summary>
    /// Usage position of a row for the one tiebreak: 0 is the most-used /
    /// newest remembered path, <see cref="int.MaxValue"/> is "never opened
    /// from Global Search". A negative answer or a throwing provider counts as
    /// "never used". Never throws.
    /// </summary>
    private static int UsageOf(Func<string, int>? usageRank, string? path)
    {
        if (usageRank is null)
            return int.MaxValue;
        try
        {
            int rank = usageRank(path ?? string.Empty);
            return rank < 0 ? int.MaxValue : rank;
        }
        catch
        {
            return int.MaxValue;
        }
    }

    /// <summary>
    /// True when the match at <paramref name="at"/> starts a word: the name's
    /// first character, any position after a separator/space, or a
    /// lower→Upper camel hump. Never throws.
    /// </summary>
    private static bool IsWordBoundary(string name, int at)
    {
        if (at <= 0 || at >= name.Length)
            return true;
        char previous = name[at - 1];
        if (!char.IsLetterOrDigit(previous))
            return true;
        return char.IsUpper(name[at]) && char.IsLower(previous);
    }

    private static bool ContainsAll(string name, IReadOnlyList<string> words)
    {
        foreach (string word in words)
        {
            if (!NameMatcher.Matches(name, word))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Left-to-right ordered containment (non-overlapping advance — the same
    /// reading the highlighter segments with, so tier-2 rows highlight cleanly).
    /// </summary>
    private static bool InSameOrder(string name, IReadOnlyList<string> words)
    {
        int from = 0;
        foreach (string word in words)
        {
            if (NameMatcher.ContainsWildcard(word))
            {
                // Everything already applied this wildcard. Literal words
                // still advance left-to-right so mixed queries keep order.
                continue;
            }
            int i = name.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                return false;
            from = i + word.Length;
        }
        return true;
    }
}
