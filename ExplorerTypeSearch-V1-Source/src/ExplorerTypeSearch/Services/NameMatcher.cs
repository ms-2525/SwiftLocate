namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single owner of client-side "does this file name match this query word".
/// Literal words stay today's case-insensitive substring (so <c>inv</c>
/// still finds <c>invoice</c> and <c>my-invoice</c>). A word containing
/// <c>*</c> or <c>?</c> is NOT re-evaluated here — Everything already
/// owns wildcard matching (unquoted in <see cref="EverythingQueryBuilder"/>).
/// The ranker only uses this to avoid treating <c>Inv*</c> as the literal
/// characters I-n-v-star, which no Windows file can contain.
/// </summary>
public static class NameMatcher
{
    public static bool ContainsWildcard(string? word)
    {
        if (string.IsNullOrEmpty(word))
            return false;
        foreach (char c in word)
        {
            if (c is '*' or '?')
                return true;
        }
        return false;
    }

    public static bool Matches(string? name, string? word)
    {
        name ??= string.Empty;
        word ??= string.Empty;
        if (ContainsWildcard(word))
            return true;
        return name.Contains(word, StringComparison.OrdinalIgnoreCase);
    }
}
