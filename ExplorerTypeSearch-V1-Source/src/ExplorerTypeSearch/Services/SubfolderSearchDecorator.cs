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
        string folder, string text, int maxResults, CancellationToken cancellationToken)
    {
        if (!_options.IncludeSubfolders)
            return _inner.SearchAsync(folder, text, maxResults, cancellationToken);
        return SearchIncludingDeeperAsync(folder, text, maxResults, cancellationToken);
    }

    /// <summary>
    /// Direct children only, even when Include subfolders is on. File-picker
    /// search uses this. Explorer search does not.
    /// </summary>
    public Task<IReadOnlyList<SearchResult>> SearchDirectAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken) =>
        _inner.SearchAsync(folder, text, maxResults, cancellationToken);

    /// <summary>
    /// Direct children of one file type. Does not search subfolders.
    /// </summary>
    public Task<IReadOnlyList<SearchResult>> SearchDirectTypedAsync(
        string folder, string text, int maxResults, string fileTypeGroup, CancellationToken cancellationToken) =>
        _inner.SearchInFolderAsync(folder, text, maxResults, fileTypeGroup, cancellationToken);

    private async Task<IReadOnlyList<SearchResult>> SearchIncludingDeeperAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken)
    {
        // Blank text must fail the way today's search fails, not as a new error.
        if (EverythingQueryBuilder.Tokenize(text).Count == 0)
            return await _inner.SearchAsync(folder, text, maxResults, cancellationToken)
                .ConfigureAwait(false);

        var reserved = SubfolderSearchOptions.Split(maxResults, _options.SubfolderShare, 0);
        var direct = await _inner.SearchAsync(
            folder, text, reserved.DirectCap, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            string query = SubfolderQueryBuilder.Build(folder, text);
            var raw = await _inner.QueryCandidatesAsync(
                query, CandidateBudget, matchPath: true, cancellationToken).ConfigureAwait(false);
            if (raw is null)
                throw new InvalidOperationException("deeper-shape");
            cancellationToken.ThrowIfCancellationRequested();

            var words = EverythingQueryBuilder.Tokenize(text);
            var final = SubfolderSearchOptions.Split(
                maxResults, _options.SubfolderShare, direct.Count);
            // A multi-word call is AND. OR fan-out calls this once per word.
            var deeper = SubfolderRanker.Shape(
                raw, folder, words, SearchMatchMode.And, final.SubCap);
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
            return direct;
        }
    }

    private const int CandidateBudget = 100;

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
