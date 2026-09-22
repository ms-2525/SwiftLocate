namespace ExplorerTypeSearch.Services;

/// <summary>
/// Search-engine boundary. Production implementation is
/// <see cref="EverythingSearchService"/> (Everything SDK, serialized + folder
/// scoped). Tests substitute a gated fake to force adversarial completion
/// ordering (older request completing after newer) deterministically — the
/// real engine cannot be made to race on demand. The stale-result contract
/// (request IDs + cancellation + render guards) lives above this boundary in
/// <c>SearchOrchestrator</c> and is identical for both implementations.
/// </summary>
public interface ISearchService
{
    Task<IReadOnlyList<SearchResult>> SearchAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken);

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    /// <summary>
    /// Runs an already-built query and returns raw rows, no name ranking.
    /// Default throws so fakes that only implement <see cref="SearchAsync"/>
    /// stay valid. The deeper search treats that as a failed deeper query.
    /// </summary>
    Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
        string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        => Task.FromException<IReadOnlyList<SearchResult>>(
            new NotSupportedException("Prepared queries are not available."));
    // SUBFOLDER-EXT: end — delete with the Subfolder feature
}
