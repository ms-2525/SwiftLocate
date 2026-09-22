using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Client-side name match: literal words stay contains. Wildcard words
/// pass through — Everything owns <c>*</c>/<c>?</c>; we must not treat
/// them as the literal characters (no Windows file can contain them).
/// </summary>
public sealed class NameMatcherTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("inv", false)]
    [InlineData("invoice.pdf", false)]
    [InlineData("*", true)]
    [InlineData("?", true)]
    [InlineData("Inv*", true)]
    [InlineData("Inv?", true)]
    [InlineData("*.pdf", true)]
    [InlineData("a?c", true)]
    [InlineData("a*b?c", true)]
    public void ContainsWildcard_DetectsStarAndQuestion(string? word, bool expected)
    {
        Assert.Equal(expected, NameMatcher.ContainsWildcard(word));
    }

    [Theory]
    [InlineData("invoice.pdf", "inv", true)]
    [InlineData("my-invoice.txt", "inv", true)]
    [InlineData("INV 2026.pdf", "inv", true)]
    [InlineData("other.txt", "inv", false)]
    [InlineData("invoice.pdf", "INV", true)]
    [InlineData("", "inv", false)]
    [InlineData("invoice.pdf", "", true)] // same as string.Contains("")
    public void Matches_Literal_IsContainsIgnoreCase(string name, string word, bool expected)
    {
        Assert.Equal(expected, NameMatcher.Matches(name, word));
    }

    [Theory]
    [InlineData("Invoice.pdf", "Inv*")]
    [InlineData("my-invoice.txt", "Inv*")]
    [InlineData("Inv", "Inv?")]
    [InlineData("notes.txt", "*.pdf")]
    [InlineData("a.txt", "*")]
    public void Matches_WildcardWord_PassesThrough_EverythingOwnsGlob(string name, string word)
    {
        Assert.True(NameMatcher.Matches(name, word));
    }

    [Fact]
    public void NullInputs_NeverThrow_TreatAsEmpty()
    {
        Assert.False(NameMatcher.ContainsWildcard(null));
        Assert.True(NameMatcher.Matches(null, "*"));
        Assert.False(NameMatcher.Matches(null, "inv"));
        Assert.True(NameMatcher.Matches("invoice", null)); // empty literal contains
    }

    [Fact]
    public void Matches_LiteralStillFilters_WhenNoWildcard()
    {
        Assert.True(NameMatcher.Matches("invoice.pdf", "inv"));
        Assert.True(NameMatcher.Matches("my-invoice.txt", "inv"));
        Assert.False(NameMatcher.Matches("other.txt", "inv"));
    }
}
