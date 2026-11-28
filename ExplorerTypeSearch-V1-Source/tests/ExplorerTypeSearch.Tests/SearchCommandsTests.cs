using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins docs/Search-Commands-Logic.md Section 6: the six built-in command
/// words, and the cases where no command row may appear. Literal answers
/// only, no internal mocks.
/// </summary>
public sealed class SearchCommandsTests
{
    [Theory]
    [InlineData("snippets", SearchCommandPage.Snippets)]
    [InlineData("mylists", SearchCommandPage.MyLists)]
    [InlineData("myaliases", SearchCommandPage.FolderAliases)]
    [InlineData("favourites", SearchCommandPage.Favourites)]
    [InlineData("excluded", SearchCommandPage.ExcludedFolders)]
    [InlineData("settings", SearchCommandPage.Settings)]
    // Row 2: capitals are ignored. Row 3: surrounding spaces are ignored.
    [InlineData("Snippets", SearchCommandPage.Snippets)]
    [InlineData("  mylists  ", SearchCommandPage.MyLists)]
    [InlineData("\tEXCLUDED\t", SearchCommandPage.ExcludedFolders)]
    public void Match_WholeBoxOneOfTheFiveWords_ReturnsThatPage(
        string box, SearchCommandPage expected) =>
        Assert.Equal(expected, SearchCommands.Match(box)?.Page);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    // Row 5: a part of a word.
    [InlineData("snip")]
    [InlineData("mylist")]
    // Row 4: a second word.
    [InlineData("snippets gst")]
    [InlineData("snippets  gst")]
    // Row 6: the name-only marker.
    [InlineData("snippets~")]
    // Row 7: the alias spelling.
    [InlineData("@snippets")]
    [InlineData("@mylists")]
    // A keyword, never the plain word.
    [InlineData("folder:snippets")]
    [InlineData("folder:")]
    [InlineData("snippets.txt")]
    [InlineData("snippets,")]
    public void Match_AnythingElse_IsNoCommand(string? box) =>
        Assert.Null(SearchCommands.Match(box));

    [Fact]
    public void Match_ReturnsTheWordTitleAndOneLineDescription()
    {
        SearchCommand command = Assert.IsType<SearchCommand>(
            SearchCommands.Match("snippets"));
        Assert.Equal("snippets", command.Word);
        Assert.Equal("Snippets", command.Title);
        Assert.Equal("Add, edit, pause or delete saved snippets", command.Description);
    }

    [Fact]
    public void All_ListsTheSixWordsInTheOwnerOrder()
    {
        Assert.Equal(
            new[] { "snippets", "mylists", "myaliases", "favourites", "excluded", "settings" },
            SearchCommands.All.Select(c => c.Word));
        Assert.Equal(6, SearchCommands.All.Count);
        Assert.Equal(
            6, SearchCommands.All.Select(c => c.Page).Distinct().Count());
    }

    [Fact]
    public void Match_IsCaseSensitiveOnlyInItsOwnSpelling_NotInTheTypedWord() =>
        Assert.Equal("mylists", SearchCommands.Match("MyLiStS")?.Word);
}
