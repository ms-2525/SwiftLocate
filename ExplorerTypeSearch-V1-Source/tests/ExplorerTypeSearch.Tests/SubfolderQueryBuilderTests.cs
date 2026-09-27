using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Recursive scope is today's direct query without the parent: prefix.
/// Escaping stays in <see cref="EverythingQueryBuilder"/>.
/// </summary>
public sealed class SubfolderQueryBuilderTests
{
    [Theory]
    [InlineData(@"C:\pdfs", "finder", "\"C:\\pdfs\\\" <finder | path:\"C:\\pdfs\\*finder*\">")]
    [InlineData(@"C:\My Documents", "annual report", "\"C:\\My Documents\\\" <annual | path:\"C:\\My Documents\\*annual*\"> <report | path:\"C:\\My Documents\\*report*\">")]
    [InlineData(@"C:\pdfs", "say \"hi\"", "\"C:\\pdfs\\\" <say | path:\"C:\\pdfs\\*say*\"> <\"\"\"hi\"\"\" | path:\"C:\\pdfs\\*\"\"hi\"\"*\">")]
    [InlineData(@"C:\pdfs", "a*b", "\"C:\\pdfs\\\" <a*b | path:\"C:\\pdfs\\*a*b*\">")]
    [InlineData(@"C:\pdfs", "a?b", "\"C:\\pdfs\\\" <a?b | path:\"C:\\pdfs\\*a?b*\">")]
    [InlineData(@"C:\pdfs", "file[1]", "\"C:\\pdfs\\\" <\"file[1]\" | path:\"C:\\pdfs\\*file[1]*\">")]
    [InlineData(@"C:\pdfs", "caf\u00e9", "\"C:\\pdfs\\\" <caf\u00e9 | path:\"C:\\pdfs\\*caf\u00e9*\">")]
    public void RecursiveScope_ReusesTodaysEscaping(string folder, string text, string expected)
    {
        Assert.Equal(expected, SubfolderQueryBuilder.Build(folder, text));
        Assert.StartsWith("parent:", EverythingQueryBuilder.Build(folder, text), StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyText_ThrowsTheSameArgumentExceptionAsTheDirectBuilder()
    {
        var direct = Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(@"C:\pdfs", "   "));
        var deeper = Assert.Throws<ArgumentException>(() => SubfolderQueryBuilder.Build(@"C:\pdfs", "   "));

        Assert.Equal(direct.ParamName, deeper.ParamName);
    }

    [Fact]
    public void QuoteInFolder_ThrowsTheSameArgumentExceptionAsTheDirectBuilder()
    {
        var direct = Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build("C:\\a\"b", "finder"));
        var deeper = Assert.Throws<ArgumentException>(() => SubfolderQueryBuilder.Build("C:\\a\"b", "finder"));

        Assert.Equal(direct.ParamName, deeper.ParamName);
    }
}
