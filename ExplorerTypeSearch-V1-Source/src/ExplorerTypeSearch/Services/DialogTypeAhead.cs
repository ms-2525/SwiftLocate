namespace ExplorerTypeSearch.Services;

/// <summary>
/// How long to wait before typing the next file name into an Open/Save
/// list. The list keeps the previous name for a short beat and would
/// glue the next name onto it.
/// </summary>
public static class DialogTypeAhead
{
    /// <summary>Quiet gap the shell uses before it forgets the last name.</summary>
    public const int GapMs = 1000;

    /// <summary>
    /// Milliseconds to wait at <paramref name="now"/> so a name typed at
    /// <paramref name="lastChar"/> is not still in the list. Zero when
    /// nothing has been typed, or the gap has already passed.
    /// </summary>
    public static int WaitBefore(long now, long lastChar, int gapMs)
    {
        if (lastChar == 0 || gapMs <= 0)
            return 0;
        long elapsed = now - lastChar;
        if (elapsed < 0 || elapsed >= gapMs)
            return 0;
        return (int)(gapMs - elapsed);
    }
}
