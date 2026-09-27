using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// folder: and file: limit a search. The spellings live in SearchKindWords.
/// Behaviour tests build the typed text from those constants, so a rename
/// keeps working. ShippedWords_AreFolderAndFile is the one spelling pin.
/// </summary>
public sealed class SearchKindTests
{
    private const string Root = @"C:\Test\A";

    [Fact]
    public void ShippedWords_AreFolderAndFile()
    {
        // Rename by editing SearchKindWords, then update this pin.
        Assert.Equal("folder:", SearchKindWords.Folder);
        Assert.Equal("file:", SearchKindWords.File);
        Assert.Equal("folder:", SearchKindWords.EngineFolder);
        Assert.Equal("file:", SearchKindWords.EngineFile);
    }

    [Fact]
    public void KindWord_Anywhere_LimitsToThatKind()
    {
        AssertKind(SearchKind.Folders, SearchKindWords.Folder, SearchKindWords.EngineFolder);
        AssertKind(SearchKind.Files, SearchKindWords.File, SearchKindWords.EngineFile);
    }

    [Fact]
    public void KindWord_Alone_ListsEveryItemOfThatKind()
    {
        string folderQuery = EverythingQueryBuilder.Build(Root, SearchKindWords.Folder);
        Assert.Equal("parent:\"C:\\Test\\A\\\" " + SearchKindWords.EngineFolder, folderQuery);
        Assert.Empty(EverythingQueryBuilder.Tokenize(SearchKindWords.Folder));
        Assert.Equal(SearchKind.Folders, EverythingQueryBuilder.Parse(SearchKindWords.Folder).Kind);
        Assert.True(EverythingQueryBuilder.Parse(SearchKindWords.File).CanSearch);

        string fileQuery = EverythingQueryBuilder.Build(Root, "  " + SearchKindWords.File.ToUpperInvariant() + "  ");
        Assert.Equal("parent:\"C:\\Test\\A\\\" " + SearchKindWords.EngineFile, fileQuery);
    }

    [Fact]
    public void BothKindWords_MatchNothing()
    {
        string spaced = SearchKindWords.File + " report " + SearchKindWords.Folder;
        string attached = SearchKindWords.Folder + SearchKindWords.File + "code";
        foreach (string text in new[] { spaced, attached, SearchKindWords.File + SearchKindWords.Folder })
        {
            ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
            Assert.True(parsed.IsConflict);
            Assert.False(parsed.CanSearch);
            Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(Root, text));
        }

        Assert.Equal(new[] { "code" }, EverythingQueryBuilder.Parse(attached).Words);
        Assert.Equal(new[] { "report" }, EverythingQueryBuilder.Parse(spaced).Words);

        var direct = Assert.Throws<ArgumentException>(
            () => EverythingQueryBuilder.Build(@"C:\pdfs", spaced));
        var deeper = Assert.Throws<ArgumentException>(
            () => SubfolderQueryBuilder.Build(@"C:\pdfs", spaced));
        Assert.Equal(direct.ParamName, deeper.ParamName);
    }

    [Fact]
    public void PlainWords_AreNotKindWords()
    {
        string bare = SearchKindWords.Folder.TrimEnd(':');
        string plural = bare + "s:";
        string prefixed = "my" + SearchKindWords.Folder;

        Assert.Equal(SearchKind.Any, EverythingQueryBuilder.Parse(bare).Kind);
        Assert.Equal("parent:\"C:\\Test\\A\\\" " + bare, EverythingQueryBuilder.Build(Root, bare));

        Assert.Equal(SearchKind.Any, EverythingQueryBuilder.Parse(plural).Kind);
        Assert.Equal("parent:\"C:\\Test\\A\\\" \"" + plural + "\"", EverythingQueryBuilder.Build(Root, plural));

        Assert.Equal(SearchKind.Any, EverythingQueryBuilder.Parse(prefixed).Kind);
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" \"" + prefixed + "\"",
            EverythingQueryBuilder.Build(Root, prefixed));

        // folder:file is folders whose name contains "file", not both kinds.
        ParsedSearch namedFile = EverythingQueryBuilder.Parse(SearchKindWords.Folder + "file");
        Assert.Equal(SearchKind.Folders, namedFile.Kind);
        Assert.Equal(new[] { "file" }, namedFile.Words);
    }

    [Fact]
    public void RepeatedKindWord_StaysOneKind()
    {
        string text = SearchKindWords.Folder + " " + SearchKindWords.Folder + " code";
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        Assert.Equal(SearchKind.Folders, parsed.Kind);
        Assert.Equal(new[] { "code" }, parsed.Words);
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" " + SearchKindWords.EngineFolder + " code",
            EverythingQueryBuilder.Build(Root, text));
    }

    [Fact]
    public void KindWord_DoesNotUseANameSlot()
    {
        string[] names = Enumerable.Range(0, 9).Select(i => "w" + i).ToArray();
        string text = SearchKindWords.Folder + " " + string.Join(" ", names);
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        Assert.Equal(SearchKind.Folders, parsed.Kind);
        Assert.Equal(EverythingQueryBuilder.MaxWords, parsed.Words.Count);
        Assert.Equal("w0", parsed.Words[0]);
        Assert.Equal("w7", parsed.Words[EverythingQueryBuilder.MaxWords - 1]);
        Assert.DoesNotContain("w8", parsed.Words);

        string query = EverythingQueryBuilder.Build(Root, text);
        Assert.EndsWith("w7", query);
        Assert.DoesNotContain("w8", query);

        // A later opposite kind word still counts, past the name cap.
        string conflict = text + " " + SearchKindWords.File;
        Assert.True(EverythingQueryBuilder.Parse(conflict).IsConflict);
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(Root, conflict));
    }

    [Fact]
    public void KindWord_SurvivesANewline_AndDropsTextPastTheCap()
    {
        ParsedSearch split = EverythingQueryBuilder.Parse(SearchKindWords.Folder + "\ninvoice");
        Assert.Equal(SearchKind.Folders, split.Kind);
        Assert.Equal(new[] { "invoice" }, split.Words);

        string pastCap = new string('a', EverythingQueryBuilder.MaxQueryTextLength) + SearchKindWords.Folder;
        Assert.Equal(SearchKind.Any, EverythingQueryBuilder.Parse(pastCap).Kind);

        string kindFirst = SearchKindWords.File + " " + new string('b', 300);
        ParsedSearch kept = EverythingQueryBuilder.Parse(kindFirst);
        Assert.Equal(SearchKind.Files, kept.Kind);
        Assert.Single(kept.Words);
        Assert.True(kept.Words[0].Length < 300);
    }

    [Fact]
    public void BlankText_IsUnsearchable_AndNeverThrowsFromParse()
    {
        Assert.False(EverythingQueryBuilder.Parse(null).CanSearch);
        Assert.False(EverythingQueryBuilder.Parse("").CanSearch);
        Assert.False(EverythingQueryBuilder.Parse("   ").CanSearch);
        Assert.False(EverythingQueryBuilder.Parse("\u0001\u0002").CanSearch);
        Assert.Empty(EverythingQueryBuilder.Tokenize(null));
        Assert.Throws<ArgumentException>(() => EverythingQueryBuilder.Build(Root, "   "));
    }

    [Fact]
    public void FileTypeGroup_Stays_AndTheKindMacroFollowsIt()
    {
        const string group = "<ext:pdf|folder:>";
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" " + group + " " + SearchKindWords.EngineFile + " invoice",
            EverythingQueryBuilder.Build(Root, SearchKindWords.File + " invoice", group));
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" " + group + " " + SearchKindWords.EngineFolder,
            EverythingQueryBuilder.Build(Root, SearchKindWords.Folder, group));
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" " + SearchKindWords.EngineFile + " inv*",
            EverythingQueryBuilder.Build(Root, SearchKindWords.File + " inv*"));
    }

    [Fact]
    public void DeeperQuery_UsesTheSameKindMacro()
    {
        Assert.Equal(
            "\"C:\\pdfs\\\" " + SearchKindWords.EngineFolder + " <finder | path:\"C:\\pdfs\\*finder*\">",
            SubfolderQueryBuilder.Build(@"C:\pdfs", SearchKindWords.Folder + " finder"));
        Assert.Equal(
            "\"C:\\pdfs\\\" " + SearchKindWords.EngineFile,
            SubfolderQueryBuilder.Build(@"C:\pdfs", SearchKindWords.File));
    }

    [Fact]
    public void Keep_DropsTheOtherKind_AndReturnsTheSameListWhenNothingChanges()
    {
        var file = new SearchResult("a.txt", @"C:\a.txt", false);
        var folder = new SearchResult("Docs", @"C:\Docs", true);
        SearchResult[] rows = { file, folder };

        Assert.Same(rows, EverythingQueryBuilder.Parse("invoice").Keep(rows));
        Assert.Equal(folder, Assert.Single(EverythingQueryBuilder.Parse(SearchKindWords.Folder).Keep(rows)));
        Assert.Equal(file, Assert.Single(EverythingQueryBuilder.Parse(SearchKindWords.File).Keep(rows)));
        Assert.Empty(EverythingQueryBuilder.Parse(SearchKindWords.Folder + SearchKindWords.File).Keep(rows));
        Assert.Throws<ArgumentNullException>(
            () => EverythingQueryBuilder.Parse("invoice").Keep(null!));
    }

    [Fact]
    public void Shape_KindAndName_KeepsOnlyMatchingRowsOfThatKind()
    {
        SearchResult[] rows =
        {
            new("invoice.txt", @"C:\invoice.txt", false),
            new("invoice", @"C:\invoice", true),
            new("other", @"C:\other", true),
        };

        SearchResult only = Assert.Single(SearchResultRanker.ShapeParsed(
            rows, EverythingQueryBuilder.Parse(SearchKindWords.Folder + " invoice"), 10));
        Assert.Equal("invoice", only.Name);
        Assert.True(only.IsFolder);
    }

    [Fact]
    public void Shape_KindAlone_IsAlphabeticalAndCapped()
    {
        SearchResult[] rows =
        {
            new("zeta", @"C:\zeta", true),
            new("alpha.txt", @"C:\alpha.txt", false),
            new("Alpha", @"C:\Alpha", true),
        };

        ParsedSearch folders = EverythingQueryBuilder.Parse(SearchKindWords.Folder);
        Assert.Equal(
            new[] { "Alpha", "zeta" },
            SearchResultRanker.ShapeParsed(rows, folders, 10).Select(row => row.Name));
        Assert.Equal(
            "Alpha",
            Assert.Single(SearchResultRanker.ShapeParsed(rows, folders, 1)).Name);

        Assert.Empty(SearchResultRanker.ShapeParsed(
            rows, EverythingQueryBuilder.Parse(SearchKindWords.Folder + SearchKindWords.File), 10));
        Assert.Throws<ArgumentException>(() =>
            SearchResultRanker.ShapeParsed(rows, EverythingQueryBuilder.Parse("   "), 10));
        Assert.Throws<ArgumentNullException>(() =>
            SearchResultRanker.ShapeParsed(null!, folders, 10));
    }

    private static void AssertKind(SearchKind kind, string typed, string engine)
    {
        string expected = "parent:\"C:\\Test\\A\\\" " + engine + " code";
        Assert.Equal(expected, EverythingQueryBuilder.Build(Root, typed + " code"));
        Assert.Equal(expected, EverythingQueryBuilder.Build(Root, "code " + typed));
        Assert.Equal(expected, EverythingQueryBuilder.Build(Root, typed + "code"));
        Assert.Equal(
            expected,
            EverythingQueryBuilder.Build(Root, "  " + typed.ToUpperInvariant() + "   code  "));

        string middle = "report " + typed + " 2024";
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" " + engine + " report 2024",
            EverythingQueryBuilder.Build(Root, middle));

        ParsedSearch parsed = EverythingQueryBuilder.Parse(middle);
        Assert.Equal(kind, parsed.Kind);
        Assert.Equal(new[] { "report", "2024" }, parsed.Words);
        Assert.Equal(new[] { "code" }, EverythingQueryBuilder.Tokenize(typed + " code"));
    }
}
