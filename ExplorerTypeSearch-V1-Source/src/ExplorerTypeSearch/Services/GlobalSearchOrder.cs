namespace ExplorerTypeSearch.Services;

/// <summary>
/// How Global Search orders its whole-disk <c>Search results</c> band
/// (owner requirement 2026-11-22: an extra sort condition on the total path
/// length, shortest first).
/// <list type="bullet">
/// <item><see cref="Relevance"/>: today's order — match quality inside each
/// band, then alphabetical (default).</item>
/// <item><see cref="ShortestPath"/>: the same bands and match tiers, but
/// inside them the row with the shortest full path comes first, so a shallow
/// file is never buried under a deep descendant of the same name.</item>
/// </list>
/// The bands never change in either mode: a row whose own name matches every
/// word stays above a row reached only through its folder path, and the
/// owner's already-opened paths still lead their band
/// (docs/Global-Search-Path-Logic.md rules 5 and 6).
/// </summary>
public enum GlobalSearchOrder
{
    /// <summary>Match quality first, then alphabetical (default).</summary>
    Relevance = 0,
    /// <summary>Match quality first, then the shortest full path.</summary>
    ShortestPath = 1,
}
