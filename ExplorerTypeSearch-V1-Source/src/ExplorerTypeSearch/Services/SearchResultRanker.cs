namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single owner of client-side result relevance (owner requirement
/// 2026-09-10: best match first, then alphabetical). The Everything SDK
/// only sorts alphabetically, so a contains-match like "sapphire" can
/// outrank the prefix match "apple" for query "app". This shaper runs on
/// every result set before it reaches the popup:
/// 1. Filter: keep only results whose FILE NAME contains the normalized
///    query (case-insensitive). The SDK can match against full paths
///    depending on version/syntax, so the name check is the ground truth
///    that the contract "we search file names in this folder" holds.
/// 2. Rank: names STARTING with the query first (the "app before sap"
///    rule), then everything else alphabetically (case-insensitive,
///    ordinal tiebreak for total determinism).
/// 3. Take at most <paramref name="maxResults"/>.
/// Pure function over data — fully unit-testable, no Everything/COM/UI.
/// </summary>
public static class SearchResultRanker
{
    public static IReadOnlyList<SearchResult> Shape(
        IEnumerable<SearchResult> candidates, string normalizedQuery, int maxResults)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        if (string.IsNullOrEmpty(normalizedQuery))
            throw new ArgumentException("Normalized query must be non-empty.", nameof(normalizedQuery));
        if (maxResults <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxResults), "Must be positive.");

        return candidates
            .Where(r => r.Name.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.Name.StartsWith(normalizedQuery, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .Take(maxResults)
            .ToList();
    }
}
