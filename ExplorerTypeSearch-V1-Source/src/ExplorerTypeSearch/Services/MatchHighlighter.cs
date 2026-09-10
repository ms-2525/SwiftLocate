namespace ExplorerTypeSearch.Services;

/// <summary>
/// Matched-text splitting for result rows (owner requirement 2026-09-10:
/// whatever query text matched inside a filename renders red, like
/// Everything's own UI). Pure string logic, zero UI: finds the FIRST
/// case-insensitive occurrence of the query in the name and splits it
/// into before/match/after. The VIEW (<c>SearchPopup</c> row template)
/// only binds the three parts to three Runs (middle one red) — the split
/// DECISION lives here so it is unit-testable without WPF. One concept =
/// one owner: matching rules change here, never in XAML.
/// First occurrence only (typical queries match once, usually as a
/// prefix); a query that is empty or not literally contained yields no
/// match and the name renders whole in the default color — highlighting
/// can therefore never lie about what matched.
/// </summary>
public static class MatchHighlighter
{
    public sealed record HighlightedName(string Before, string Match, string After);

    public static HighlightedName Split(string? name, string? query)
    {
        name ??= string.Empty;
        query ??= string.Empty;
        if (name.Length == 0 || query.Length == 0)
            return new HighlightedName(string.Empty, string.Empty, name);
        int i = name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return new HighlightedName(string.Empty, string.Empty, name);
        return new HighlightedName(name[..i], name.Substring(i, query.Length), name[(i + query.Length)..]);
    }
}
