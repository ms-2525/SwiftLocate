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

    /// <summary>
    /// <see cref="SearchAsync(string,string,int,CancellationToken)"/> with the
    /// owner's Best match / Shortest path choice (owner decision 2026-11-25).
    /// The default ignores it, so every existing fake and decorator stays
    /// valid and simply behaves as before; the production engine honours it.
    /// </summary>
    Task<IReadOnlyList<SearchResult>> SearchAsync(
        string folder, string text, int maxResults, GlobalSearchOrder order,
        CancellationToken cancellationToken) =>
        SearchAsync(folder, text, maxResults, cancellationToken);

    /// <summary>
    /// Same as <see cref="SearchAsync"/>, plus a file-type group from
    /// <see cref="DialogFileTypeFilter"/>. The default ignores the group
    /// so existing fakes stay valid; the orchestrator still drops rows
    /// the group does not allow. Production includes the group in the
    /// Everything query so the fetched rows are already that type.
    /// </summary>
    Task<IReadOnlyList<SearchResult>> SearchInFolderAsync(
        string folder, string text, int maxResults, string fileTypeGroup, CancellationToken cancellationToken)
        => SearchAsync(folder, text, maxResults, cancellationToken);

    /// <summary>Folder-scoped, order-aware <see cref="SearchInFolderAsync"/>.</summary>
    Task<IReadOnlyList<SearchResult>> SearchInFolderAsync(
        string folder, string text, int maxResults, string fileTypeGroup,
        GlobalSearchOrder order, CancellationToken cancellationToken)
        => SearchInFolderAsync(folder, text, maxResults, fileTypeGroup, cancellationToken);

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
