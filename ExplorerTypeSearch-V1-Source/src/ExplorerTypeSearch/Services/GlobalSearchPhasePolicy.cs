namespace ExplorerTypeSearch.Services;

/// <summary>
/// Which part of the whole-disk answer is still on its way
/// (docs/Global-Search-Phased-Loading-Logic.md).
/// <list type="bullet">
/// <item><see cref="None"/> — no whole-disk search is on screen: an empty
/// box, a local-only list (<c>@recent</c>, a saved list, the alias picker),
/// or a query whose both stages have finished (or failed).</item>
/// <item><see cref="Names"/> — the quiet wait or Stage 1 (name matches) is
/// pending.</item>
/// <item><see cref="Paths"/> — Stage 1 is painted and Stage 2 (folder-path
/// matches) is pending.</item>
/// </list>
/// </summary>
public enum GlobalSearchLoadStage
{
    None,
    Names,
    Paths,
}

/// <summary>
/// Pure phased-loading rules for Global Search (docs/Global-Search-Phased-Loading-Logic.md):
/// the quiet wait, whether Stage 2 still has work, and how many skeleton rows
/// mark a loading stage. The controller sequences them; this type owns only
/// the decisions, so its tests are literal and clock-free. Never throws.
/// </summary>
public static class GlobalSearchPhasePolicy
{
    /// <summary>
    /// Quiet window after the last key before the whole-disk search starts
    /// (owner value, 150 ms — a code value, not a settings control). Local
    /// Favourites/History/aliases still filter on every key. Zero is
    /// meaningful: the search then starts on every key, as it did before
    /// this step.
    /// </summary>
    public const int QuietWaitMs = 150;

    /// <summary>
    /// Grey placeholder rows painted while a stage is loading. They are not
    /// results: the view never puts them in its selectable row list.
    /// </summary>
    public const int SkeletonRowCount = 3;

    /// <summary>
    /// How long a pending whole-disk answer stays silent before the footer
    /// stops implying a normal wait and names the engine instead (owner
    /// decision 18/11/2026). The engine's single native query cannot be
    /// cancelled or timed out, and it blocked for 6.7-11.5 s three times
    /// (log 2026-11-16/17/18), so the only honest fix is to say who is slow.
    /// Normal answers are 100-900 ms, well below this.
    /// </summary>
    public const int SlowEngineMs = 3000;

    /// <summary>
    /// How many times one typed query may be sent before the card says the
    /// engine is not answering (owner decision 18/11/2026): the first send,
    /// then a resend every <see cref="SlowEngineMs"/> until this many are
    /// spent, then the give-up sentence. Three sends is ~9 s, far past every
    /// normal answer measured on this machine (100-900 ms).
    /// </summary>
    public const int EngineAttempts = 3;

    /// <summary>
    /// True while Stage 2 (the folder-path band) still has room to add a
    /// row. A name stage that already fills the visible limit skips Stage 2
    /// entirely: no divider, no skeleton, no path scan.
    /// </summary>
    public static bool RunsPathStage(int nameRows, int visibleLimit)
    {
        int limit = Math.Max(1, visibleLimit);
        return Math.Max(0, nameRows) < limit;
    }

    /// <summary>
    /// The stage to show once the name band painted <paramref name="nameRows"/>
    /// rows: <see cref="GlobalSearchLoadStage.Paths"/> while the path band is
    /// still coming, <see cref="GlobalSearchLoadStage.None"/> when the name
    /// rows already fill the list.
    /// </summary>
    public static GlobalSearchLoadStage StageAfterNameStage(int nameRows, int visibleLimit) =>
        RunsPathStage(nameRows, visibleLimit)
            ? GlobalSearchLoadStage.Paths
            : GlobalSearchLoadStage.None;

    /// <summary>Skeleton rows for a stage: three while loading, none when done.</summary>
    public static int SkeletonRows(GlobalSearchLoadStage stage) =>
        stage == GlobalSearchLoadStage.None ? 0 : SkeletonRowCount;
}
