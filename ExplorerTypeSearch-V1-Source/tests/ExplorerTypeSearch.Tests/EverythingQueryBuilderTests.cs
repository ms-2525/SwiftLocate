using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

public sealed class EverythingQueryBuilderTests
{
    [Fact]
    public void SimpleToken_ParentScopedCurrentFolderOnly()
    {
        Assert.Equal("parent:\"C:\\Test\\A\\\" invoice", EverythingQueryBuilder.Build(@"C:\Test\A", "invoice"));
    }

    [Fact]
    public void Scope_IsParentNotBarePath_ExcludesSubfoldersByContract()
    {
        // Regression: the bare "folder\" scope was recursive (subfolder
        // results leaked in). parent: scopes to direct children only.
        string q = EverythingQueryBuilder.Build(@"C:\Test\A", "invoice");
        Assert.StartsWith("parent:", q);
    }

    [Fact]
    public void FolderTrailingBackslash_Normalized()
    {
        Assert.Equal(
            EverythingQueryBuilder.Build(@"C:\Test\A", "invoice"),
            EverythingQueryBuilder.Build(@"C:\Test\A\", "invoice"));
    }

    [Fact]
    public void RootFolder_KeepsSingleBackslash()
    {
        Assert.Equal("parent:\"C:\\\" invoice", EverythingQueryBuilder.Build(@"C:\", "invoice"));
    }

    [Fact]
    public void CommonFilenameChars_StayBare()
    {
        Assert.Equal("parent:\"C:\\Test\\A\\\" my-file.pdf", EverythingQueryBuilder.Build(@"C:\Test\A", "my-file.pdf"));
        Assert.Equal("parent:\"C:\\Test\\A\\\" my_file", EverythingQueryBuilder.Build(@"C:\Test\A", "my_file"));
    }

    [Fact]
    public void Spaces_SplitIntoAndWords()
    {
        // Owner decision: every word is a separate match (Everything native
        // AND) — the old literal-phrase quoting is gone by contract.
        Assert.Equal("parent:\"C:\\Test\\A\\\" annual report", EverythingQueryBuilder.Build(@"C:\Test\A", "annual report"));
    }

    [Fact]
    public void ExtraSpaces_CollapseToSingleSeparators()
    {
        Assert.Equal(
            EverythingQueryBuilder.Build(@"C:\Test\A", "annual report"),
            EverythingQueryBuilder.Build(@"C:\Test\A", "  annual   report  "));
    }

    [Fact]
    public void Quote_DoubledAndQuoted_CannotBreakScope()
    {
        // Per-word escaping now: "say" stays bare, "\"hi\"" is still
        // doubled + quoted, so user text can never break the folder scope.
        Assert.Equal("parent:\"C:\\Test\\A\\\" say \"\"\"hi\"\"\"", EverythingQueryBuilder.Build(@"C:\Test\A", "say \"hi\""));
    }

    [Fact]
    public void Wildcards_StayBare_SoEverythingTreatsThemAsHelpers()
    {
        // * and ? are not legal in Windows names, so they are glob helpers
        // (not literals). Quoting would make Everything search for the
        // characters themselves and hide every real file.
        Assert.Equal("parent:\"C:\\Test\\A\\\" a*b", EverythingQueryBuilder.Build(@"C:\Test\A", "a*b"));
        Assert.Equal("parent:\"C:\\Test\\A\\\" a?b", EverythingQueryBuilder.Build(@"C:\Test\A", "a?b"));
        Assert.Equal("parent:\"C:\\Test\\A\\\" *", EverythingQueryBuilder.Build(@"C:\Test\A", "*"));
        Assert.Equal("parent:\"C:\\Test\\A\\\" Inv*", EverythingQueryBuilder.Build(@"C:\Test\A", "Inv*"));
    }

    [Fact]
    public void WildcardPlusOtherOperator_StillQuoted()
    {
        // [ is still an Everything operator; quoting the whole word is the
        // fail-closed path (wildcards in that same word become literals).
        Assert.Equal("parent:\"C:\\Test\\A\\\" \"file[1]*\"", EverythingQueryBuilder.Build(@"C:\Test\A", "file[1]*"));
    }

    [Fact]
    public void Brackets_QuotedLiterally()
    {
        Assert.Equal("parent:\"C:\\Test\\A\\\" \"file[1]\"", EverythingQueryBuilder.Build(@"C:\Test\A", "file[1]"));
    }

    [Fact]
    public void BackslashInText_Quoted_CannotEscapeScope()
    {
        string q = EverythingQueryBuilder.Build(@"C:\Test\A", @"..\secret");
        Assert.StartsWith("parent:\"C:\\Test\\A\\\" ", q);
        Assert.Contains("\"..\\secret\"", q);
    }

    [Fact]
    public void Unicode_Preserved()
    {
        Assert.Equal("parent:\"C:\\Test\\A\\\" caf\u00e9", EverythingQueryBuilder.Build(@"C:\Test\A", "caf\u00e9"));
    }

    [Fact]
    public void LongQuery_TruncatedToMax()
    {
        string longText = new string('a', 500);
        string q = EverythingQueryBuilder.Build(@"C:\Test\A", longText);
        Assert.Equal("parent:\"C:\\Test\\A\\\" " + new string('a', EverythingQueryBuilder.MaxQueryTextLength), q);
    }

    [Fact]
    public void EmptyFolder_Throws()
    {
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build("", "invoice"));
    }

    [Fact]
    public void EmptyText_Throws()
    {
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(@"C:\Test\A", "   "));
    }

    [Fact]
    public void ControlCharsOnly_ThrowsAfterSanitization()
    {
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(@"C:\Test\A", ""));
    }

    [Fact]
    public void FolderWithQuote_Throws()
    {
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build("C:\\Te\"st", "invoice"));
    }

    [Fact]
    public void NormalizeText_TrimsAndTruncates_SameAsBuildUses()
    {
        Assert.Equal("invoice", EverythingQueryBuilder.NormalizeText("  invoice  "));
        Assert.Equal(new string('a', EverythingQueryBuilder.MaxQueryTextLength),
            EverythingQueryBuilder.NormalizeText(new string('a', 500)));
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.NormalizeText("   "));
    }

    [Fact]
    public void Tokenize_SplitsTrimsAndCaps_NeverThrows()
    {
        Assert.Empty(EverythingQueryBuilder.Tokenize(null));
        Assert.Empty(EverythingQueryBuilder.Tokenize("   "));
        Assert.Empty(EverythingQueryBuilder.Tokenize(""));
        Assert.Equal(new[] { "invoice" }, EverythingQueryBuilder.Tokenize("  invoice  "));
        Assert.Equal(new[] { "annual", "report" }, EverythingQueryBuilder.Tokenize("  annual   report  "));
        Assert.Equal(new[] { "mai" }, EverythingQueryBuilder.Tokenize("mai "));
        // Pasted newline becomes a separator, not a corrupt query.
        Assert.Equal(new[] { "annual", "report" }, EverythingQueryBuilder.Tokenize("annual\nreport"));
        // Bounded work: extras drop after MaxWords.
        string many = string.Join(" ", System.Linq.Enumerable.Range(0, 20).Select(i => "w" + i));
        var words = EverythingQueryBuilder.Tokenize(many);
        Assert.Equal(EverythingQueryBuilder.MaxWords, words.Count);
        Assert.Equal("w0", words[0]);
        Assert.Equal("w7", words[EverythingQueryBuilder.MaxWords - 1]);
        Assert.Empty(EverythingQueryBuilder.Tokenize("\u0001\u0002"));
        string exact = string.Join(" ", Enumerable.Range(0, EverythingQueryBuilder.MaxWords).Select(i => "w" + i));
        Assert.Equal(EverythingQueryBuilder.MaxWords, EverythingQueryBuilder.Tokenize(exact).Count);
    }

    [Theory]
    [InlineData("a+b", "\"a+b\"")]
    [InlineData("a:b", "\"a:b\"")]
    [InlineData("a!b", "\"a!b\"")]
    [InlineData("a(b)", "\"a(b)\"")]
    [InlineData("a{b}", "\"a{b}\"")]
    [InlineData("a=b", "\"a=b\"")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("a/b", "\"a/b\"")]
    [InlineData("a&b", "\"a&b\"")]
    [InlineData("a#b", "\"a#b\"")]
    [InlineData("a@b", "\"a@b\"")]
    [InlineData("a~b", "\"a~b\"")]
    public void OperatorChars_AreQuotedLiterally(string text, string escaped)
    {
        Assert.Equal("parent:\"C:\\Test\\A\\\" " + escaped,
            EverythingQueryBuilder.Build(@"C:\Test\A", text));
    }

    [Fact]
    public void FolderTrailingForwardSlash_Normalized()
    {
        Assert.Equal(
            EverythingQueryBuilder.Build(@"C:\Test\A", "invoice"),
            EverythingQueryBuilder.Build(@"C:\Test\A/", "invoice"));
    }

    [Fact]
    public void Build_DropsWordsBeyondMaxWords()
    {
        string many = string.Join(" ", Enumerable.Range(0, 10).Select(i => "w" + i));
        string q = EverythingQueryBuilder.Build(@"C:\Test\A", many);
        Assert.EndsWith("w7", q);
        Assert.DoesNotContain("w8", q);
        Assert.DoesNotContain("w9", q);
    }

    [Fact]
    public void WhitespaceFolder_Throws()
    {
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build("   ", "invoice"));
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(null!, "invoice"));
    }

    [Fact]
    public void NormalizeText_ControlInMiddle_BecomesSpace()
    {
        Assert.Equal("a b", EverythingQueryBuilder.NormalizeText("a\tb"));
        Assert.Equal(new string('a', EverythingQueryBuilder.MaxQueryTextLength),
            EverythingQueryBuilder.NormalizeText(new string('a', EverythingQueryBuilder.MaxQueryTextLength)));
        Assert.Equal(new string('a', EverythingQueryBuilder.MaxQueryTextLength),
            EverythingQueryBuilder.NormalizeText(new string('a', EverythingQueryBuilder.MaxQueryTextLength + 1)));
    }
}
