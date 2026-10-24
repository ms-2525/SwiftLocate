using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The open-folder list shows before Everything answers. It must not wipe
/// a list Everything already painted, must not invent rows for a wildcard,
/// and must keep deeper rows that are already on screen.
/// </summary>
public sealed class EarlyDiskPaintTests
{
    [Fact]
    public void Compose_DirectRows_AreShown()
    {
        var direct = new[] { new SearchResult("New", @"C:\Work\New", true) };
        IReadOnlyList<SearchResult>? shown = EarlyDiskPaint.Compose(direct, previousDeeper: null, false, false);
        Assert.NotNull(shown);
        Assert.Equal("New", Assert.Single(shown).Name);
    }

    [Fact]
    public void Compose_EmptyDirect_ShowsNothing() =>
        Assert.Null(EarlyDiskPaint.Compose(Array.Empty<SearchResult>(), null, false, false));

    [Fact]
    public void Compose_AfterEverythingPainted_ShowsNothing()
    {
        var direct = new[] { new SearchResult("New", @"C:\Work\New", true) };
        Assert.Null(EarlyDiskPaint.Compose(direct, null, authoritativeAlready: true, wildcard: false));
    }

    [Fact]
    public void Compose_Wildcard_ShowsNothing()
    {
        var direct = new[] { new SearchResult("New", @"C:\Work\New", true) };
        Assert.Null(EarlyDiskPaint.Compose(direct, null, false, wildcard: true));
    }

    [Fact]
    public void Compose_KeepsDeeperRows_AndDropsTheOldDirectRow()
    {
        var direct = new[] { new SearchResult("New", @"C:\Work\New", true) };
        var previous = new[]
        {
            new SearchResult("Old", @"C:\Work\Old", false),
            new SearchResult("Deep", @"C:\Work\sub\Deep", false) { RelativeDir = @"sub\" },
        };
        IReadOnlyList<SearchResult>? shown = EarlyDiskPaint.Compose(direct, previous, false, false);
        Assert.NotNull(shown);
        Assert.Equal(new[] { "New", "Deep" }, Names(shown));
    }

    [Fact]
    public void Compose_DuplicatePath_IsKeptOnce()
    {
        var row = new SearchResult("New", @"C:\Work\New", true);
        var deeper = new SearchResult("New", @"C:\Work\New", true) { RelativeDir = @"sub\" };
        IReadOnlyList<SearchResult>? shown = EarlyDiskPaint.Compose(new[] { row }, new[] { deeper }, false, false);
        Assert.NotNull(shown);
        Assert.Equal("New", Assert.Single(shown).Name);
    }

    [Fact]
    public void Compose_BlankPath_IsDropped()
    {
        var direct = new[]
        {
            new SearchResult("Blank", "", true),
            new SearchResult("New", @"C:\Work\New", true),
        };
        IReadOnlyList<SearchResult>? shown = EarlyDiskPaint.Compose(direct, null, false, false);
        Assert.NotNull(shown);
        Assert.Equal("New", Assert.Single(shown).Name);
    }

    [Fact]
    public void Compose_NullDirect_ShowsNothing() =>
        Assert.Null(EarlyDiskPaint.Compose(null, null, false, false));

    private static List<string> Names(IReadOnlyList<SearchResult> rows)
    {
        var names = new List<string>(rows.Count);
        foreach (SearchResult row in rows)
            names.Add(row.Name);
        return names;
    }
}
