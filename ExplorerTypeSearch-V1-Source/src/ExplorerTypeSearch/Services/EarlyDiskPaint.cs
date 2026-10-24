namespace ExplorerTypeSearch.Services;

/// <summary>
/// What to show from the open folder before Everything answers.
/// Direct rows come from the folder itself. Deeper rows already on screen
/// stay until Everything replaces the list. An empty folder, a wildcard,
/// and a list Everything already painted for this keystroke are left alone.
/// Pure.
/// </summary>
public static class EarlyDiskPaint
{
    public static IReadOnlyList<SearchResult>? Compose(
        IReadOnlyList<SearchResult>? direct,
        IReadOnlyList<SearchResult>? previousDeeper,
        bool authoritativeAlready,
        bool wildcard)
    {
        if (authoritativeAlready || wildcard || direct is null || direct.Count == 0)
            return null;

        var list = new List<SearchResult>(direct.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SearchResult row in direct)
        {
            if (row is null || string.IsNullOrEmpty(row.FullPath))
                continue;
            if (seen.Add(row.FullPath))
                list.Add(row);
        }
        if (list.Count == 0)
            return null;
        if (previousDeeper is null)
            return list;

        foreach (SearchResult row in previousDeeper)
        {
            if (row is null || string.IsNullOrEmpty(row.RelativeDir) || string.IsNullOrEmpty(row.FullPath))
                continue;
            if (seen.Add(row.FullPath))
                list.Add(row);
        }
        return list;
    }
}
