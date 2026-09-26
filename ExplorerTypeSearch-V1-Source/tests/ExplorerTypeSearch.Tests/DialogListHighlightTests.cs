using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The file shown in an Open or Save list is the highlighted search row's
/// own name. A shorter name must not steal a longer one.
/// </summary>
public sealed class DialogListHighlightTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(".", null)]
    [InlineData("..", null)]
    [InlineData(@"C:\Work\alpha.txt", "alpha.txt")]
    [InlineData(@"C:\Work\inner\", "inner")]
    [InlineData(@"C:\Work\inner/", "inner")]
    [InlineData("alpha.txt", "alpha.txt")]
    [InlineData(@"C:\", null)]
    public void BareName_IsTheFileOrFolderOnly(string? path, string? expected)
    {
        Assert.Equal(expected, DialogListHighlight.BareName(path));
    }

    [Theory]
    [InlineData(null, "alpha.txt", false)]
    [InlineData("", "alpha.txt", false)]
    [InlineData("alpha.txt", "", false)]
    [InlineData("alpha.txt", "alpha.txt", true)]
    [InlineData("ALPHA.TXT", "alpha.txt", true)]
    [InlineData("alpha.txt, Type: Text Document", "alpha.txt", true)]
    [InlineData("alpha.txt\r\nText Document", "alpha.txt", true)]
    [InlineData("alpha-proof.txt", "alpha", false)]
    [InlineData("alpha.txt.bak", "alpha.txt", false)]
    [InlineData("zulu-other.txt", "alpha.txt", false)]
    public void ItemNameMatches_ExactOrMetadataSuffix(string? itemName, string bareName, bool expected)
    {
        Assert.Equal(expected, DialogListHighlight.ItemNameMatches(itemName, bareName));
    }
}
