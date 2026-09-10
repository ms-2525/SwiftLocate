using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Matched-text splitting contract (owner requirement 2026-09-10: the
/// query text matched inside a filename renders red). Pins the pure
/// decision — first case-insensitive occurrence split into
/// before/match/after — including every way there can be NO match (empty
/// query, absent text, empty name): those render whole in the default
/// color, so highlighting can never lie about what matched.
/// </summary>
public sealed class MatchHighlighterTests
{
    [Fact]
    public void PrefixMatch_SplitsAroundQuery()
    {
        var parts = MatchHighlighter.Split("annual report.docx", "annual");

        Assert.Equal(string.Empty, parts.Before);
        Assert.Equal("annual", parts.Match);
        Assert.Equal(" report.docx", parts.After);
    }

    [Fact]
    public void MidNameMatch_SplitsThreeWays()
    {
        var parts = MatchHighlighter.Split("my annual report.docx", "annual");

        Assert.Equal("my ", parts.Before);
        Assert.Equal("annual", parts.Match);
        Assert.Equal(" report.docx", parts.After);
    }

    [Fact]
    public void Match_PreservesNameCasing_NotQueryCasing()
    {
        // The red run must show the FILE's own letters ("ANNUAL"), not the
        // lowercase typed query — otherwise rows would misspell filenames.
        var parts = MatchHighlighter.Split("ANNUAL report.docx", "annual");

        Assert.Equal("ANNUAL", parts.Match);
        Assert.Equal(" report.docx", parts.After);
    }

    [Fact]
    public void FullNameMatch_EmptyEdges()
    {
        var parts = MatchHighlighter.Split("abc", "abc");

        Assert.Equal(string.Empty, parts.Before);
        Assert.Equal("abc", parts.Match);
        Assert.Equal(string.Empty, parts.After);
    }

    [Fact]
    public void FirstOccurrenceOnly_RestStaysInAfter()
    {
        var parts = MatchHighlighter.Split("aa aa", "aa");

        Assert.Equal(string.Empty, parts.Before);
        Assert.Equal("aa", parts.Match);
        Assert.Equal(" aa", parts.After);
    }

    [Theory]
    [InlineData("annual report.docx", "zzz")]   // absent text
    [InlineData("annual report.docx", "")]      // empty query
    [InlineData("annual report.docx", null)]    // null query
    [InlineData("", "annual")]                  // empty name
    [InlineData(null, "annual")]                // null name
    [InlineData("ann", "annual")]               // query longer than name
    public void NoMatch_RendersWholeName_Unsplit(string? name, string? query)
    {
        var parts = MatchHighlighter.Split(name, query);

        Assert.Equal(string.Empty, parts.Before);
        Assert.Equal(string.Empty, parts.Match);
        Assert.Equal(name ?? string.Empty, parts.After);
    }
}
