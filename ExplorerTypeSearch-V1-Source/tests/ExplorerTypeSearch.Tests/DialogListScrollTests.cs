using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// A newest-first list. The file is above the rows on screen, below
/// them, or already in that time span.
/// </summary>
public sealed class DialogListScrollTests
{
    private static readonly DateTime Older = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Newer = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Place_FileNewerThanTheScreen_MovesTowardTheTop()
    {
        Assert.Equal(DialogListScroll.Way.Newer, DialogListScroll.Place(Newer.AddDays(1), Newer, Older));
    }

    [Fact]
    public void Place_FileOlderThanTheScreen_MovesTowardTheBottom()
    {
        Assert.Equal(DialogListScroll.Way.Older, DialogListScroll.Place(Older.AddDays(-1), Newer, Older));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(40)]
    public void Place_FileInsideTheScreen_Stays(int daysAfterOldest)
    {
        DateTime file = Older.AddDays(daysAfterOldest);
        Assert.Equal(DialogListScroll.Way.Here, DialogListScroll.Place(file, Newer, Older));
    }
}
