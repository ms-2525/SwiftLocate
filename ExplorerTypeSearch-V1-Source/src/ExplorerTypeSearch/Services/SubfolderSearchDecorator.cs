namespace ExplorerTypeSearch.Services;

/// <summary>
/// Search wrapper for subfolder results. Off is one call to the inner
/// service with the same arguments and the same list. On runs today's
/// direct search, then one deeper indexed query. A deeper failure keeps
/// the direct hits.
/// </summary>
public sealed class SubfolderSearchDecorator : ISearchService
{
    private readonly ISearchService _inner;
    private readonly SubfolderSearchOptions _options;

    public SubfolderSearchDecorator(ISearchService inner, SubfolderSearchOptions options)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken) =>
        SearchAsync(folder, text, maxResults, GlobalSearchOrder.Relevance, cancellationToken);

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string folder, string text, int maxResults, GlobalSearchOrder order,
        CancellationToken cancellationToken)
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        if (parsed.IsConflict)
            return Task.FromResult<IReadOnlyList<SearchResult>>(Array.Empty<SearchResult>());
        if (!_options.IncludeSubfolders)
            return Kinded(_inner.SearchAsync(folder, text, maxResults, order, cancellationToken), parsed);
        return SearchIncludingDeeperAsync(folder, text, maxResults, parsed, order, cancellationToken);
    }

    /// <summary>
    /// Direct children only, even when Include subfolders is on. File-picker
    /// search uses this. Explorer search does not.
    /// </summary>
    public Task<IReadOnlyList<SearchResult>> SearchDirectAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken) =>
        SearchDirectAsync(folder, text, maxResults, GlobalSearchOrder.Relevance, cancellationToken);

    public Task<IReadOnlyList<SearchResult>> SearchDirectAsync(
        string folder, string text, int maxResults, GlobalSearchOrder order,
        CancellationToken cancellationToken)
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        if (parsed.IsConflict)
            return Task.FromResult<IReadOnlyList<SearchResult>>(Array.Empty<SearchResult>());
        return Kinded(_inner.SearchAsync(folder, text, maxResults, order, cancellationToken), parsed);
    }

    /// <summary>
    /// Direct children of one file type. Does not search subfolders.
    /// </summary>
    public Task<IReadOnlyList<SearchResult>> SearchDirectTypedAsync(
        string folder, string text, int maxResults, string fileTypeGroup, CancellationToken cancellationToken) =>
        SearchDirectTypedAsync(
            folder, text, maxResults, fileTypeGroup, GlobalSearchOrder.Relevance, cancellationToken);

    public Task<IReadOnlyList<SearchResult>> SearchDirectTypedAsync(
        string folder, string text, int maxResults, string fileTypeGroup,
        GlobalSearchOrder order, CancellationToken cancellationToken)
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        if (parsed.IsConflict)
            return Task.FromResult<IReadOnlyList<SearchResult>>(Array.Empty<SearchResult>());
        return Kinded(
            _inner.SearchInFolderAsync(folder, text, maxResults, fileTypeGroup, order, cancellationToken),
            parsed);
    }

    /// <summary>
    /// Prepared queries are outside the subfolder feature: forward them
    /// verbatim. Without this pass-through, callers that hold the COMPOSED
    /// service (the whole-disk folder Global Search) hit the interface's default
    /// implementation, which throws NotSupportedException — Global Search then
    /// claimed Everything was not running on every query.
    /// </summary>
    public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
        string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken) =>
        _inner.QueryCandidatesAsync(preparedQuery, fetchLimit, matchPath, cancellationToken);

    private async Task<IReadOnlyList<SearchResult>> SearchIncludingDeeperAsync(
        string folder, string text, int maxResults, ParsedSearch parsed,
        GlobalSearchOrder order, CancellationToken cancellationToken)
    {
        // Blank text must fail the way today's search fails, not as a new error.
        // A kind word alone is a real search (every folder, or every file).
        if (!parsed.CanSearch)
            return await _inner.SearchAsync(folder, text, maxResults, order, cancellationToken)
                .ConfigureAwait(false);

        var reserved = SubfolderSearchOptions.Split(maxResults, _options.SubfolderShare, 0);
        var direct = await Kinded(
            _inner.SearchAsync(folder, text, reserved.DirectCap, order, cancellationToken),
            parsed).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            string query = SubfolderQueryBuilder.Build(folder, text);
            // Match-path stays off. The query itself asks for the file name
            // or a folder name under the open folder. One call, same budget.
            var raw = await _inner.QueryCandidatesAsync(
                query, CandidateBudget, matchPath: false, cancellationToken).ConfigureAwait(false);
            if (raw is null)
                throw new InvalidOperationException("deeper-shape");
            cancellationToken.ThrowIfCancellationRequested();

            var words = parsed.Words;
            var final = SubfolderSearchOptions.Split(
                maxResults, _options.SubfolderShare, direct.Count);
            // A multi-word call is AND. OR fan-out calls this once per word.
            // A kind word alone keeps every deeper row of that kind.
            var limited = parsed.Keep(raw);
            // Rank WITHOUT the cap, then drop hidden rows and take the cap, so
            // a hidden deeper row can never take a visible row's place (the
            // candidate query no longer asks the engine for attributes).
            var deeper = words.Count == 0
                ? SubfolderRanker.ShapeAll(limited, folder, int.MaxValue, order)
                : SubfolderRanker.Shape(
                    limited, folder, words, SearchMatchMode.And, int.MaxValue, order);
            deeper = DirectFolderListing.KeepVisible(deeper, final.SubCap);
            cancellationToken.ThrowIfCancellationRequested();
            return Combine(direct, deeper);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLogger.EverythingQueryFailed(AppLogger.ErrorCategory(ex));
            // TDD §15: direct hits stay when there are any. With none, the
            // orchestrator must present the named engine sentence, not
            // "No match found" for a subfolder half that never ran.
            if (direct.Count == 0)
                throw;
            return direct;
        }
    }

    private const int CandidateBudget = 100;

    private static async Task<IReadOnlyList<SearchResult>> Kinded(
        Task<IReadOnlyList<SearchResult>> pending, ParsedSearch parsed)
    {
        IReadOnlyList<SearchResult> rows = await pending.ConfigureAwait(false);
        return parsed.Keep(rows);
    }

    private static IReadOnlyList<SearchResult> Combine(
        IReadOnlyList<SearchResult> direct, IReadOnlyList<SearchResult> deeper)
    {
        if (deeper.Count == 0)
            return direct;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var merged = new List<SearchResult>(direct.Count + deeper.Count);
        foreach (var row in direct)
        {
            if (row is null)
                continue;
            if (seen.Add(row.FullPath))
                merged.Add(row);
        }
        foreach (var row in deeper)
        {
            if (row is null || string.IsNullOrEmpty(row.RelativeDir))
                continue;
            if (seen.Add(row.FullPath))
                merged.Add(row);
        }
        return merged;
    }
}
