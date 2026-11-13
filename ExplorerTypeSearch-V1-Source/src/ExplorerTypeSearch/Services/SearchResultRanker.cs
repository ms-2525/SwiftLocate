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
/// extends the same contract per owner decision (entire phrase first):
/// <list type="number">
/// <item>Name STARTS WITH the entire phrase (single word = the rule above).</item>
/// <item>Entire phrase contained elsewhere.</item>
/// <item>Every word contained, in the same order.</item>
/// <item>Every word contained, in any order.</item>
/// <item>OR mode only: first word contained (partial match).</item>
/// <item>OR mode only: some other word contained (partial match).</item>
/// </list>
/// then alphabetical (case-insensitive, ordinal tiebreak — the same total
/// determinism, so same-name file+folder collisions keep a stable pick).
/// AND mode filters to tiers 0–3; single-word queries behave identically
/// in both modes. Per-word matching is <see cref="NameMatcher"/> (contains
/// for literals; wildcard words are not re-filtered). Phrase tiers 0–1
/// apply only when the phrase has no wildcards.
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
        IEnumerable<SearchResult> candidates, string normalizedQuery, int maxResults)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        if (string.IsNullOrEmpty(normalizedQuery))
            throw new ArgumentException("Normalized query must be non-empty.", nameof(normalizedQuery));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");

        return candidates
            .Where(r => NameMatcher.Matches(r.Name, normalizedQuery))
            .OrderBy(r => PrefixBucket(r.Name, normalizedQuery))
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .Take(maxResults)
            .ToList();
    }

    /// <summary>
    /// Kind word with no name: alphabetical, already limited to that kind.
    /// </summary>
    public static IReadOnlyList<SearchResult> ShapeAll(
        IEnumerable<SearchResult> candidates, int maxResults)
    {
        if (candidates is null)
            throw new ArgumentNullException(nameof(candidates));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");

        return candidates
            .Where(r => r is not null)
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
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
    /// match but whose full path contains every word (Global Search's <c>~</c>
    /// mode). Name matches always rank above path-only rows; path-only rows
    /// are then ordered phrase → same order → any order, alphabetical inside.
    /// </summary>
    public static IReadOnlyList<SearchResult> Shape(
        IEnumerable<SearchResult> candidates, IReadOnlyList<string> words, SearchMatchMode mode, int maxResults,
        bool matchPath = false)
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

        var scored = new List<(SearchResult Result, int Tier)>();
        foreach (var r in candidates)
        {
            int tier = TierOf(r.Name, words, phrase, orMode);
            if (tier < 0 && matchPath)
                tier = PathTierOf(r.FullPath, words, phrase);
            if (tier >= 0)
                scored.Add((r, tier));
        }

        IOrderedEnumerable<(SearchResult Result, int Tier)> ordered = scored
            .OrderBy(t => t.Tier)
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
    /// Starts at 6 so every name tier (0–3, and OR partials 4–5) ranks first.
    /// </summary>
    private static int PathTierOf(string path, IReadOnlyList<string> words, string phrase)
    {
        path ??= string.Empty;
        if (!NameMatcher.ContainsWildcard(phrase)
            && path.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            return 6;
        if (!ContainsAll(path, words))
            return -1;
        return InSameOrder(path, words) ? 7 : 8;
    }

    /// <summary>Tier per the class table; -1 = filtered out.</summary>
    private static int TierOf(string name, IReadOnlyList<string> words, string phrase, bool orMode)
    {
        if (!NameMatcher.ContainsWildcard(phrase)
            && name.StartsWith(phrase, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (!NameMatcher.ContainsWildcard(phrase)
            && name.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            return 1;
        if (ContainsAll(name, words))
            return InSameOrder(name, words) ? 2 : 3;
        if (!orMode)
            return -1;
        if (NameMatcher.Matches(name, words[0]))
            return 4;
        for (int i = 1; i < words.Count; i++)
        {
            if (NameMatcher.Matches(name, words[i]))
                return 5;
        }
        return -1;
    }

    /// <summary>
    /// Literal queries keep prefix-first ranking; wildcard queries are
    /// already engine-filtered, so every survivor sits in the same bucket.
    /// </summary>
    private static int PrefixBucket(string name, string query) =>
        NameMatcher.ContainsWildcard(query)
            ? 0
            : name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1;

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
