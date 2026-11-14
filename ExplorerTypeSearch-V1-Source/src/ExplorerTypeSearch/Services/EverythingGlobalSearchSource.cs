namespace ExplorerTypeSearch.Services;

/// <summary>
/// Production <see cref="IGlobalSearchSource"/>: asks Everything for files
/// and folders anywhere on the machine through the existing query boundary.
/// The query text comes ONLY from <see cref="GlobalSearchQuery"/> for an
/// ordinary search, and from <see cref="SubfolderQueryBuilder"/> (recursive)
/// or <see cref="EverythingQueryBuilder"/> (direct-only) for an
/// <c>@alias</c> scope — the alias path is never concatenated by hand. The
/// typed keyword picks the kind, the client-side filter enforces it, and
/// ranking keeps the same prefix-first, then alphabetical order the rest of
/// the app uses. Never throws past the seam — a failure is the caller's
/// shadow path (local lists stay usable).
/// </summary>
public sealed class EverythingGlobalSearchSource : IGlobalSearchSource
{
    private readonly ISearchService _search;
    private readonly FolderAliases? _aliases;

    public EverythingGlobalSearchSource(ISearchService search, FolderAliases? aliases = null)
    {
        _search = search ?? throw new ArgumentNullException(nameof(search));
        _aliases = aliases;
    }

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken)
    {
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse(
            text, _aliases is null ? null : _aliases.Exists);
        string query;
        if (parsed.Alias is null)
        {
            query = GlobalSearchQuery.Build(parsed);
        }
        else
        {
            // A resolved alias scopes the whole query to its folder. Both
            // builders own the escaping and the parent: / path: scope, so the
            // alias path never becomes part of a hand-built string.
            FolderAliasEntry? entry = _aliases?.Find(parsed.Alias);
            if (entry is null)
                return Array.Empty<SearchResult>();
            try
            {
                string scopedText = parsed.ScopedText ?? string.Empty;
                query = parsed.AliasDirectOnly
                    ? EverythingQueryBuilder.Build(entry.Path, scopedText)
                    : SubfolderQueryBuilder.Build(entry.Path, scopedText);
            }
            catch (ArgumentException)
            {
                // Nothing matchable in the scope (a bare alias), or a folder
                // that cannot carry a query: no disk call, no rows.
                return Array.Empty<SearchResult>();
            }
        }
        if (query.Length == 0)
            return Array.Empty<SearchResult>();

        IReadOnlyList<SearchResult> rows = await _search
            .QueryCandidatesAsync(
                query, CandidateBudget(maxResults), parsed.PathSearch, cancellationToken)
            .ConfigureAwait(false);

        var candidates = new List<SearchResult>(rows?.Count ?? 0);
        if (rows is not null)
        {
            foreach (SearchResult row in rows)
            {
                if (row is not null)
                    candidates.Add(row);
            }
        }

        // One kind owner: the same ParsedSearch the Explorer popup uses.
        IReadOnlyList<SearchResult> kept =
            new ParsedSearch(parsed.Kind, parsed.Words).Keep(candidates);
        if (kept.Count == 0)
            return Array.Empty<SearchResult>();

        return parsed.Words.Count == 0
            ? SearchResultRanker.ShapeAll(kept, maxResults)
            : SearchResultRanker.Shape(
                kept, parsed.Words, SearchMatchMode.And, maxResults, matchPath: parsed.PathSearch);
    }

    /// <summary>
    /// Candidates to fetch for a visible limit. Everything returns rows in
    /// name order, and the ranker re-orders them AFTER the fact, so the fetch
    /// must exceed the visible count or the best prefix matches can be cut
    /// before they are ranked. Same 4× headroom as the service's own prepared
    /// ceiling, so a 100-row list is filled by 400 ranked candidates.
    /// </summary>
    private static int CandidateBudget(int maxResults)
    {
        int wanted = maxResults <= 0 ? GlobalSearchSettings.DefaultMaxResults : maxResults;
        int headroom = wanted * 4;
        return Math.Min(headroom, EverythingSearchService.PreparedFetchLimit);
    }
}
