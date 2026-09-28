namespace ExplorerTypeSearch.Services;

/// <summary>
/// Which way to move a newest-first file list to reach one file.
/// The Downloads window groups by date and only draws the rows on
/// screen, so a name that is in the folder can still be missing until
/// the list moves to that file's date.
/// </summary>
public static class DialogListScroll
{
    public enum Way
    {
        /// <summary>The file's time is already among the rows on screen.</summary>
        Here,

        /// <summary>The file is newer. Move toward the top.</summary>
        Newer,

        /// <summary>The file is older. Move toward the bottom.</summary>
        Older,
    }

    public static Way Place(DateTime file, DateTime newestOnScreen, DateTime oldestOnScreen)
    {
        if (file > newestOnScreen)
            return Way.Newer;
        if (file < oldestOnScreen)
            return Way.Older;
        return Way.Here;
    }
}
