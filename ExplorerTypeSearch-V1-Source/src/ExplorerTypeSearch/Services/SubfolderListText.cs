namespace ExplorerTypeSearch.Services;

/// <summary>
/// Words for the subfolder divider and the status line. The popup paints
/// these; it does not decide them.
/// </summary>
public static class SubfolderListText
{
    public static bool ShowBothGroups(int directCount, int deeperCount) =>
        directCount > 0 && deeperCount > 0;

    public static int DeeperCap(int maxResults, double share, int directShown) =>
        SubfolderSearchOptions.Split(maxResults, share, directShown).SubCap;

    public static string Divider(int shown, int cap) =>
        "Subfolders · " + shown.ToString() + " of " + cap.ToString();

    /// <summary>
    /// Status sentence when both groups are on screen. No spaces around
    /// <c>+</c> or <c>=</c>. The popup bolds every number and italicises
    /// the deeper count.
    /// </summary>
    public static string BothGroupsStatus(int directCount, int deeperCount) =>
        "Showing " + directCount.ToString() + "+" + deeperCount.ToString()
        + "=" + (directCount + deeperCount).ToString();
}
