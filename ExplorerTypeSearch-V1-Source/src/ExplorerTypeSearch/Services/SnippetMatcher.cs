namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole snippet-match owner: does the typed tail end with a saved, unpaused
/// trigger, exactly as saved (case-sensitive), and if several do, the LONGEST
/// one wins (docs/Snippets-Logic.md rules 2 and 9). Pure, allocation-free.
/// </summary>
public static class SnippetMatcher
{
    /// <summary>
    /// The snippet to expand, or null when no saved trigger matches the tail.
    /// Never throws.
    /// </summary>
    public static SnippetItem? Match(ReadOnlySpan<char> typed, IReadOnlyList<SnippetItem>? items)
    {
        if (items is null || items.Count == 0 || typed.Length == 0)
            return null;
        SnippetItem? best = null;
        for (int i = 0; i < items.Count; i++)
        {
            SnippetItem item = items[i];
            if (item is null || !item.Enabled)
                continue;
            string trigger = item.Trigger ?? string.Empty;
            if (trigger.Length == 0 || trigger.Length > typed.Length)
                continue;
            if (!typed.EndsWith(trigger.AsSpan(), StringComparison.Ordinal))
                continue;
            if (best is null || trigger.Length > (best.Trigger?.Length ?? 0))
                best = item;
        }
        return best;
    }
}
