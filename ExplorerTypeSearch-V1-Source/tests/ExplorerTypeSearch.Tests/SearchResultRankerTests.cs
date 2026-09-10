using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the relevance contract (owner requirement 2026-09-10): the best
/// match — the name STARTING with the query — ranks first, then the rest
/// alphabetically. The user's exact case: query "app" must surface "apple"
/// before "sapphire", which pure-alphabetical SDK order got wrong.
/// </summary>
public sealed class SearchResultRankerTests
{
    private static SearchResult File(string name) =>
        new(name, @"C:\Top\" + name, IsFolder: false);

    [Fact]
    public void PrefixMatch_BeatsContainsMatch_UsersExactCase()
    {
        // Discriminating case: "a-app.txt" sorts FIRST alphabetically
        // ('-' < 'p') but must NOT outrank the prefix match "apple.txt".
        // Pure-alphabetical SDK order gets this wrong (the user saw "sap"-
        // style contains-matches above "app"-style prefix matches).
        var shaped = SearchResultRanker.Shape(
            [File("sapphire.txt"), File("a-app.txt"), File("apple.txt"), File("pineapple.txt")],
            "app", 12);
        Assert.Equal(["apple.txt", "a-app.txt", "pineapple.txt", "sapphire.txt"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void PrefixGroup_SortedAlphabetically()
    {
        var shaped = SearchResultRanker.Shape(
            [File("application.txt"), File("apple.txt"), File("app.txt")], "app", 12);
        Assert.Equal(["app.txt", "apple.txt", "application.txt"],
            shaped.Select(r => r.Name));
    }

    [Fact]
    public void Matching_IsCaseInsensitive()
    {
        var shaped = SearchResultRanker.Shape(
            [File("APPLE.txt"), File("cherry.txt")], "app", 12);
        Assert.Single(shaped);
        Assert.Equal("APPLE.txt", shaped[0].Name);
    }

    [Fact]
    public void PathOnlyMatch_FilteredOut_NameIsGroundTruth()
    {
        // Guards SDK versions that match the query against the full path:
        // only FILE-NAME matches may reach the popup.
        var shaped = SearchResultRanker.Shape(
            [new SearchResult("other.txt", @"C:\app\other.txt", false), File("apple.txt")],
            "app", 12);
        Assert.Single(shaped);
        Assert.Equal("apple.txt", shaped[0].Name);
    }

    [Fact]
    public void MaxResults_CapsAfterRanking()
    {
        var candidates = Enumerable.Range(0, 20)
            .Select(i => File($"app{i:00}.txt"));
        var shaped = SearchResultRanker.Shape(candidates, "app", 5);
        Assert.Equal(5, shaped.Count);
        Assert.Equal("app00.txt", shaped[0].Name);
    }

    [Fact]
    public void NoMatches_ReturnsEmpty_PopupShowsNoMatchFound()
    {
        var shaped = SearchResultRanker.Shape([File("cherry.txt")], "zzz", 12);
        Assert.Empty(shaped);
    }

    [Fact]
    public void Guards_RejectBadInput()
    {
        Assert.Throws<ArgumentNullException>(() => SearchResultRanker.Shape(null!, "app", 12));
        Assert.Throws<ArgumentException>(() => SearchResultRanker.Shape([File("a.txt")], "", 12));
        Assert.Throws<ArgumentOutOfRangeException>(() => SearchResultRanker.Shape([File("a.txt")], "app", 0));
    }
}
