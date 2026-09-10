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
}
