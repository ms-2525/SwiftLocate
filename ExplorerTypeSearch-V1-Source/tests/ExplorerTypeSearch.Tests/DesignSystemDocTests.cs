using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The design contract cannot drift. The token table in
/// <c>docs/DESIGN-SYSTEM.md</c> is generated from the real dictionary by
/// <c>scripts/Update-DesignSystemDoc.ps1</c>; this test proves the file on
/// disk is that generated output, so a token cannot exist undocumented and
/// the doc cannot name a token that does not exist.
/// </summary>
public sealed class DesignSystemDocTests
{
    private const string TokenFile = "src/ExplorerTypeSearch/UI/Design/Tokens.xaml";
    private const string DocFile = "docs/DESIGN-SYSTEM.md";
    private const string Begin = "<!-- BEGIN GENERATED TOKENS -->";
    private const string End = "<!-- END GENERATED TOKENS -->";

    /// <summary>
    /// Reads every declared token in dictionary order. The value text is
    /// deliberately coarse: the doc states the shape of a value, the
    /// dictionary states the exact one.
    /// </summary>
    internal static IReadOnlyList<(string Key, string Value)> ReadTokens(string xaml)
    {
        var tokens = new List<(string, string)>();
        const string pattern =
            "<(?<type>[A-Za-z:]+)\\s+x:Key=\"(?<key>[^\"]+)\"(?<rest>[^>]*?)(?:/>|>(?<inner>.*?)</[A-Za-z:]+>)";

        foreach (Match m in Regex.Matches(xaml, pattern, RegexOptions.Singleline))
        {
            string type = m.Groups["type"].Value;
            string key = m.Groups["key"].Value;
            string rest = m.Groups["rest"].Value;
            string value;

            if (type.EndsWith("SolidColorBrush", StringComparison.Ordinal))
            {
                Match color = Regex.Match(rest, "Color=\"([^\"]+)\"");
                value = color.Success ? color.Groups[1].Value : "(complex)";
            }
            else if (!m.Groups["inner"].Success)
            {
                value = "(empty)";
            }
            else if (m.Groups["inner"].Value.Contains('<'))
            {
                value = "(complex)";
            }
            else
            {
                value = m.Groups["inner"].Value.Trim();
            }

            tokens.Add((key, value));
        }
        return tokens;
    }

    internal static string BuildTable(string xaml)
    {
        var text = new StringBuilder();
        text.AppendLine(Begin);
        text.AppendLine("| Token | Value |");
        text.AppendLine("|---|---|");
        foreach ((string key, string value) in ReadTokens(xaml))
            text.AppendLine($"| `{key}` | `{value}` |");
        text.Append(End);
        return text.ToString();
    }

    internal static string ExtractTable(string doc)
    {
        int start = doc.IndexOf(Begin, StringComparison.Ordinal);
        int end = doc.IndexOf(End, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, $"The {Begin} / {End} markers are missing from {DocFile}.");
        return doc[start..(end + End.Length)];
    }

    // ---- synthetic: prove the comparison can fail ----

    [Fact]
    public void TableBuilder_ReadsABrushValue_AndAMissingTokenShowsAsADiff()
    {
        const string xaml =
            "<ResourceDictionary>\n" +
            "  <SolidColorBrush x:Key=\"A\" Color=\"#FF0000\" po:Freeze=\"True\"/>\n" +
            "  <sys:Double x:Key=\"B\">19</sys:Double>\n" +
            "</ResourceDictionary>\n";

        Assert.Equal(
            new[] { ("A", "#FF0000"), ("B", "19") },
            ReadTokens(xaml));

        string table = BuildTable(xaml);
        Assert.Contains("| `B` | `19` |", table, StringComparison.Ordinal);
        Assert.DoesNotContain("`C`", table, StringComparison.Ordinal);
    }

    // ---- integration: the real contract ----

    [Fact]
    public void DocumentedTokenTable_IsGeneratedFromTheRealTokenDictionary()
    {
        string root = RepositoryConventionsTests.FindRepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, TokenFile.Replace('/', Path.DirectorySeparatorChar)));
        string doc = File.ReadAllText(Path.Combine(root, DocFile.Replace('/', Path.DirectorySeparatorChar)));

        Assert.Equal(BuildTable(xaml).TrimEnd(), ExtractTable(doc).TrimEnd());
    }

    /// <summary>Every token key in the doc is a real key, explicitly.</summary>
    [Fact]
    public void EveryDocumentedToken_ExistsInTheDictionary()
    {
        string root = RepositoryConventionsTests.FindRepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, TokenFile.Replace('/', Path.DirectorySeparatorChar)));
        string doc = File.ReadAllText(Path.Combine(root, DocFile.Replace('/', Path.DirectorySeparatorChar)));

        var declared = ReadTokens(xaml).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var documented = Regex
            .Matches(ExtractTable(doc), "^\\| `([^`]+)` \\|", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(declared.Count, documented.Count);
        Assert.Empty(documented.Except(declared));
        Assert.Empty(declared.Except(documented));
    }
}
