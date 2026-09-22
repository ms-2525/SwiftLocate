using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Matched-text splitting contract (owner requirement 2026-09-10: the
/// query text matched inside a filename renders red; extended to per-word:
/// EVERY matched word renders red). Pins the pure decision — gap/match
/// parts over tokenized words — including every way there can be NO match
/// (no usable words, absent text, empty name): those render whole in the
/// default color, so highlighting can never lie about what matched.
/// </summary>
public sealed class MatchHighlighterTests
{
    private static string Concat(IReadOnlyList<MatchHighlighter.NamePart> parts) =>
        string.Concat(parts.Select(p => p.Text));

    private static void AssertParts(
        IReadOnlyList<MatchHighlighter.NamePart> parts,
        params (string Text, bool IsMatch)[] expected)
    {
        Assert.Equal(expected.Length, parts.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i].Text, parts[i].Text);
            Assert.Equal(expected[i].IsMatch, parts[i].IsMatch);
        }
    }

    [Fact]
    public void PrefixMatch_SplitsAroundWord()
    {
        var parts = MatchHighlighter.MultiSplit("annual report.docx", ["annual"]);

        AssertParts(parts, ("annual", true), (" report.docx", false));
        Assert.Equal("annual report.docx", Concat(parts));
    }

    [Fact]
    public void MidNameMatch_SplitsThreeWays()
    {
        var parts = MatchHighlighter.MultiSplit("my annual report.docx", ["annual"]);

        AssertParts(parts, ("my ", false), ("annual", true), (" report.docx", false));
    }

    [Fact]
    public void Match_PreservesNameCasing_NotQueryCasing()
    {
        // The red run must show the FILE's own letters ("ANNUAL"), not the
        // lowercase typed query — otherwise rows would misspell filenames.
        var parts = MatchHighlighter.MultiSplit("ANNUAL report.docx", ["annual"]);

        AssertParts(parts, ("ANNUAL", true), (" report.docx", false));
    }

    [Fact]
    public void FullNameMatch_SingleMatchPart()
    {
        var parts = MatchHighlighter.MultiSplit("abc", ["abc"]);

        AssertParts(parts, ("abc", true));
    }

    [Fact]
    public void EveryOccurrence_Highlighted()
    {
        // Per-word contract (Q3): every match renders red, not just the first.
        var parts = MatchHighlighter.MultiSplit("aa aa", ["aa"]);

        AssertParts(parts, ("aa", true), (" ", false), ("aa", true));
        Assert.Equal("aa aa", Concat(parts));
    }

    [Fact]
    public void MultipleWords_EachMatchHighlighted()
    {
        var parts = MatchHighlighter.MultiSplit("annual report.docx", ["annual", "report"]);

        AssertParts(parts, ("annual", true), (" ", false), ("report", true), (".docx", false));
        Assert.Equal("annual report.docx", Concat(parts));
    }

    [Fact]
    public void OverlappingWords_LongestWins()
    {
        var parts = MatchHighlighter.MultiSplit("annual", ["ann", "annual"]);

        AssertParts(parts, ("annual", true));
    }

    [Fact]
    public void UnmatchedWords_Ignored()
    {
        var parts = MatchHighlighter.MultiSplit("annual report.docx", ["annual", "zzz"]);

        AssertParts(parts, ("annual", true), (" report.docx", false));
    }

    [Fact]
    public void EmptyWords_Skipped()
    {
        var parts = MatchHighlighter.MultiSplit("annual", ["", "annual"]);

        AssertParts(parts, ("annual", true));
    }

    [Theory]
    [InlineData("annual report.docx", "zzz")]   // absent word
    [InlineData("ann", "annual")]               // word longer than name
    public void NoMatch_RendersWholeName_Unsplit(string? name, string word)
    {
        var parts = MatchHighlighter.MultiSplit(name, [word]);

        AssertParts(parts, (name ?? string.Empty, false));
    }

    [Fact]
    public void NoUsableWords_RendersWholeName_Unsplit()
    {
        AssertParts(MatchHighlighter.MultiSplit("annual", []), ("annual", false));
        AssertParts(MatchHighlighter.MultiSplit("annual", null), ("annual", false));
        AssertParts(MatchHighlighter.MultiSplit("annual", [""]), ("annual", false));
        AssertParts(MatchHighlighter.MultiSplit("", ["annual"]), ("", false));
        AssertParts(MatchHighlighter.MultiSplit(null, ["annual"]), ("", false));
    }

    [Fact]
    public void AdjacentWords_NoGapPart()
    {
        var parts = MatchHighlighter.MultiSplit("ab", ["a", "b"]);

        AssertParts(parts, ("a", true), ("b", true));
        Assert.Equal("ab", Concat(parts));
    }

    [Fact]
    public void GreedyConsume_LeavesUnmatchedTail()
    {
        var parts = MatchHighlighter.MultiSplit("aaa", ["aa"]);

        AssertParts(parts, ("aa", true), ("a", false));
    }

    [Fact]
    public void ShorterWord_HighlightsWhenItIsTheOnlyHit()
    {
        var parts = MatchHighlighter.MultiSplit("annual", ["ann"]);

        AssertParts(parts, ("ann", true), ("ual", false));
    }

    [Fact]
    public void WildcardWord_HighlightsWholeName_EngineAlreadyMatched()
    {
        var parts = MatchHighlighter.MultiSplit("Invoice.pdf", ["Inv*"]);

        AssertParts(parts, ("Invoice.pdf", true));
        Assert.Equal("Invoice.pdf", Concat(parts));
    }

    [Fact]
    public void WildcardQuestion_HighlightsWholeName()
    {
        var parts = MatchHighlighter.MultiSplit("Inva", ["Inv?"]);

        AssertParts(parts, ("Inva", true));
    }

    [Fact]
    public void LiteralStillHighlightsSubstring_WhenNoWildcard()
    {
        var parts = MatchHighlighter.MultiSplit("my-invoice.pdf", ["inv"]);

        AssertParts(parts, ("my-", false), ("inv", true), ("oice.pdf", false));
    }

    [Fact]
    public void MixedWildcardAndLiteral_WholeName()
    {
        var parts = MatchHighlighter.MultiSplit("Invoice 2026.pdf", ["Inv*", "2026"]);

        AssertParts(parts, ("Invoice 2026.pdf", true));
    }
}
