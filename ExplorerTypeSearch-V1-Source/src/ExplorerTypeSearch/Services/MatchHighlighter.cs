namespace ExplorerTypeSearch.Services;

/// <summary>
/// Matched-text splitting for result rows (owner requirement 2026-09-10:
/// whatever query text matched inside a filename renders in the match
/// color (blue, like the preview mockup), like Everything's own UI; extended to per-word matches: EVERY matched word
/// renders red). Pure string logic, zero UI: the VIEW binds the parts to
/// Runs (matched ones red) — the split DECISION lives here so it is
/// unit-testable without WPF. One concept = one owner: matching rules
/// change here, never in XAML.
/// Left-to-right greedy scan: at each position the LONGEST word that starts
/// there wins (so words "ann"+"annual" highlight "annual" whole, never
/// "ann"+"ual"); unmatched stretches become plain gap parts. A wildcard
/// word (<c>*</c>/<c>?</c>) lights the whole name — Everything already
/// decided the row matches; we do not reimplement glob. Zero-length parts
/// are never emitted. A name with no usable words (or no match) yields one
/// plain part holding the whole name — highlighting can therefore never
/// lie about what matched.
/// </summary>
public static class MatchHighlighter
{
    /// <summary>One render part: match-colored when <see cref="IsMatch"/>.</summary>
    public sealed record NamePart(string Text, bool IsMatch);

    /// <summary>
    /// Splits <paramref name="name"/> into gap/match parts for
    /// <paramref name="words"/> (case-insensitive). Never throws, never
    /// returns zero-length parts.
    /// </summary>
    public static IReadOnlyList<NamePart> MultiSplit(string? name, IReadOnlyList<string>? words)
    {
        name ??= string.Empty;
        if (name.Length == 0)
            return [new NamePart(string.Empty, false)];

        List<string>? usable = null;
        if (words is not null)
        {
            foreach (string word in words)
            {
                if (word.Length == 0)
                    continue;
                usable ??= new List<string>();
                usable.Add(word);
            }
        }
        if (usable is null || usable.Count == 0)
            return [new NamePart(name, false)];

        // A wildcard word covers the whole name (Everything already
        // matched the row). Literal words then never need to split it.
        foreach (string word in usable)
        {
            if (NameMatcher.ContainsWildcard(word))
                return [new NamePart(name, true)];
        }

        // Longest-first: first hit at a position is the longest match there.
        usable.Sort((a, b) => b.Length.CompareTo(a.Length));

        var parts = new List<NamePart>();
        int i = 0;
        int gapStart = 0;
        while (i < name.Length)
        {
            string? hit = null;
            foreach (string word in usable)
            {
                if (name.AsSpan(i).StartsWith(word, StringComparison.OrdinalIgnoreCase))
                {
                    hit = word;
                    break;
                }
            }
            if (hit is null)
            {
                i++;
                continue;
            }
            if (i > gapStart)
                parts.Add(new NamePart(name.Substring(gapStart, i - gapStart), false));
            parts.Add(new NamePart(name.Substring(i, hit.Length), true));
            i += hit.Length;
            gapStart = i;
        }
        if (gapStart < name.Length)
            parts.Add(new NamePart(name.Substring(gapStart), false));
        return parts;
    }
}
