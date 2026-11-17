namespace ExplorerTypeSearch.Services;

/// <summary>
/// Deeper-row match and order. A row stays when the words hit the file
/// name or the extra path under the open folder. Direct children are
/// left out. Direct rows are ordered above these by the decorator.
/// </summary>
public static class SubfolderRanker
{
    public static string RelativeDirectory(string folder, string fullPath)
    {
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(fullPath))
            return "";
        string root = folder.TrimEnd('\\', '/') + "\\";
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return "";
        string rest = fullPath.Substring(root.Length);
        int slash = rest.LastIndexOf('\\');
        if (slash < 0)
            slash = rest.LastIndexOf('/');
        if (slash <= 0)
            return "";
        string dir = rest.Substring(0, slash).Replace('/', '\\').TrimEnd('\\');
        if (dir.Length == 0)
            return "";
        return dir + "\\";
    }

    public static bool HasDeeperRow(IEnumerable<IReadOnlyList<SearchResult>>? groups)
    {
        if (groups is null)
            return false;
        foreach (var group in groups)
        {
            if (group is null)
                continue;
            foreach (var row in group)
            {
                if (!string.IsNullOrEmpty(row.RelativeDir))
                    return true;
            }
        }
        return false;
    }

    public static IReadOnlyList<SearchResult> Shape(
        IEnumerable<SearchResult> candidates,
        string folder,
        IReadOnlyList<string> words,
        SearchMatchMode mode,
        int maxResults)
    {
        if (candidates is null)
            throw new ArgumentNullException(nameof(candidates));
        if (words is null || words.Count == 0)
            throw new ArgumentException("At least one word is required.", nameof(words));
        if (maxResults <= 0)
            return Array.Empty<SearchResult>();

        string phrase = string.Join(" ", words);
        bool orMode = mode == SearchMatchMode.Or && words.Count > 1;
        var scored = new List<(SearchResult Result, int Tier, int Position)>();
        foreach (var row in candidates)
        {
            if (row is null || string.IsNullOrEmpty(row.FullPath))
                continue;
            string relative = string.IsNullOrEmpty(row.RelativeDir)
                ? RelativeDirectory(folder, row.FullPath)
                : row.RelativeDir;
            if (string.IsNullOrEmpty(relative))
                continue;
            int tier = TierOf(row.Name, relative, words, phrase, orMode);
            if (tier < 0)
                continue;
            var tagged = string.IsNullOrEmpty(row.RelativeDir)
                ? row with { RelativeDir = relative }
                : row;
            // Same position rule as the whole-disk ranker: name tiers (0–5)
            // anchor in the name, relative tiers in the relative path + name.
            // One owner: SearchResultRanker.MatchPosition.
            string haystack = tier <= 5 ? row.Name : relative + row.Name;
            scored.Add((tagged, tier, SearchResultRanker.MatchPosition(haystack, words, phrase)));
        }

        return scored
            .OrderBy(t => t.Tier)
            .ThenBy(t => t.Position)
            .ThenBy(t => t.Result.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Result.Name, StringComparer.Ordinal)
            .ThenBy(t => t.Result.FullPath, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .Select(t => t.Result)
            .ToList();
    }

    /// <summary>
    /// Kind word with no name: every deeper row, alphabetical. Direct
    /// children stay out, same as <see cref="Shape"/>.
    /// </summary>
    public static IReadOnlyList<SearchResult> ShapeAll(
        IEnumerable<SearchResult> candidates, string folder, int maxResults)
    {
        if (candidates is null)
            throw new ArgumentNullException(nameof(candidates));
        if (maxResults <= 0)
            return Array.Empty<SearchResult>();

        var scored = new List<SearchResult>();
        foreach (SearchResult row in candidates)
        {
            if (row is null || string.IsNullOrEmpty(row.FullPath))
                continue;
            string relative = string.IsNullOrEmpty(row.RelativeDir)
                ? RelativeDirectory(folder, row.FullPath)
                : row.RelativeDir;
            if (string.IsNullOrEmpty(relative))
                continue;
            scored.Add(string.IsNullOrEmpty(row.RelativeDir)
                ? row with { RelativeDir = relative }
                : row);
        }

        return scored
            .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .ThenBy(r => r.FullPath, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .ToList();
    }

    /// <summary>
    /// OR fan-out already searched one word at a time. Put every direct
    /// hit above every deeper hit, and keep one row per path.
    /// </summary>
    public static IReadOnlyList<SearchResult> MergeFanOut(
        IReadOnlyList<IReadOnlyList<SearchResult>> perWord,
        IReadOnlyList<string> words,
        double share,
        int maxResults)
    {
        if (perWord is null)
            throw new ArgumentNullException(nameof(perWord));
        var directSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directs = new List<SearchResult>();
        foreach (var group in perWord)
        {
            if (group is null)
                continue;
            foreach (var row in group)
            {
                if (row is null || !string.IsNullOrEmpty(row.RelativeDir))
                    continue;
                if (directSeen.Add(row.FullPath))
                    directs.Add(row);
            }
        }

        var subs = new List<SearchResult>();
        var subSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in perWord)
        {
            if (group is null)
                continue;
            foreach (var row in group)
            {
                if (row is null || string.IsNullOrEmpty(row.RelativeDir))
                    continue;
                if (directSeen.Contains(row.FullPath) || !subSeen.Add(row.FullPath))
                    continue;
                subs.Add(row);
            }
        }

        var split = SubfolderSearchOptions.Split(maxResults, share, directs.Count);
        IReadOnlyList<SearchResult> rankedDirect = directs.Count == 0 || words is null || words.Count == 0
            ? directs
            : words.Count == 1
                ? SearchResultRanker.Shape(directs, words[0], Math.Max(split.DirectCap, 1))
                : SearchResultRanker.Shape(directs, words, SearchMatchMode.Or, Math.Max(split.DirectCap, 1));
        if (split.DirectCap <= 0)
            rankedDirect = Array.Empty<SearchResult>();
        else if (rankedDirect.Count > split.DirectCap)
            rankedDirect = rankedDirect.Take(split.DirectCap).ToList();

        var rankedSub = words is null || words.Count == 0
            ? (IReadOnlyList<SearchResult>)Array.Empty<SearchResult>()
            : Shape(subs, "", words, SearchMatchMode.Or, split.SubCap);

        var merged = new List<SearchResult>(rankedDirect.Count + rankedSub.Count);
        merged.AddRange(rankedDirect);
        merged.AddRange(rankedSub);
        return merged;
    }

    private static int TierOf(
        string name, string relative, IReadOnlyList<string> words, string phrase, bool orMode)
    {
        // Same name-quality order as every other surface (exact → prefix →
        // word boundary → contains → all words): one owner, so a deeper row
        // whose own name matches can never rank below one matched only
        // through its folder path.
        int nameTier = SearchResultRanker.NameTierOf(name, words, phrase);
        if (nameTier >= 0)
            return nameTier;

        string haystack = relative + name;
        if (!NameMatcher.ContainsWildcard(phrase)
            && haystack.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            return 6;
        if (ContainsAll(name, relative, words))
            return InSameOrder(haystack, words) ? 7 : 8;
        if (!orMode)
            return -1;
        if (WordHits(name, relative, words[0]))
            return 9;
        for (int i = 1; i < words.Count; i++)
        {
            if (WordHits(name, relative, words[i]))
                return 10;
        }
        return -1;
    }

    private static bool ContainsAll(string name, string relative, IReadOnlyList<string> words)
    {
        foreach (string word in words)
        {
            if (!WordHits(name, relative, word))
                return false;
        }
        return true;
    }

    private static bool WordHits(string name, string relative, string word) =>
        NameMatcher.Matches(name, word) || NameMatcher.Matches(relative, word);

    private static bool InSameOrder(string haystack, IReadOnlyList<string> words)
    {
        int from = 0;
        foreach (string word in words)
        {
            if (NameMatcher.ContainsWildcard(word))
                continue;
            int i = haystack.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                return false;
            from = i + word.Length;
        }
        return true;
    }
}
