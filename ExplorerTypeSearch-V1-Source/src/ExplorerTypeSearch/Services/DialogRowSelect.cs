namespace ExplorerTypeSearch.Services;

/// <summary>
/// How one Open or Save list row is shown for the highlighted search
/// result. A row the dialog has not built yet is realized, then scrolled
/// into view once. Realizing does not itself move the list; the one
/// scroll-into-view does. A row already built stays put unless it is
/// actually off screen, in which case it gets that same one scroll.
/// </summary>
public readonly record struct DialogRowSelectPlan(bool Realize, bool ScrollIntoView)
{
    /// <summary>
    /// <paramref name="virtualized"/> is the list saying this row is not
    /// built yet. That flag wins over <paramref name="offscreen"/>, which
    /// is false for those rows on Windows 11 even when they are not visible.
    /// </summary>
    public static DialogRowSelectPlan For(bool virtualized, bool offscreen)
    {
        if (virtualized)
            return new DialogRowSelectPlan(Realize: true, ScrollIntoView: true);
        return new DialogRowSelectPlan(Realize: false, ScrollIntoView: offscreen);
    }
}
