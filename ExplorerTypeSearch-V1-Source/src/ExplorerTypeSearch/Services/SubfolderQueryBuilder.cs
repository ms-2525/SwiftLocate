namespace ExplorerTypeSearch.Services;

/// <summary>
/// Recursive Everything scope for one folder. The text is today's direct
/// query with the <c>parent:</c> prefix removed, so escaping and word
/// splitting stay in <see cref="EverythingQueryBuilder"/>.
/// </summary>
public static class SubfolderQueryBuilder
{
    public static string Build(string folder, string text)
    {
        string direct = EverythingQueryBuilder.Build(folder, text);
        const string ParentPrefix = "parent:";
        if (!direct.StartsWith(ParentPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Direct query did not start with the parent scope.");
        return direct[ParentPrefix.Length..];
    }
}
