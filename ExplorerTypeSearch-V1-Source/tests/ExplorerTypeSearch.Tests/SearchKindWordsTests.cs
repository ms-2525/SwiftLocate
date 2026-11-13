using System.IO;
using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Shared search-keyword pair (docs/Global-Search-Files-Logic.md §6 rows
/// 11–17, 20): shape, normalisation, read/merge, and the process-wide apply.
/// Mutating tests are serial so the static current pair cannot race other
/// suites; every one restores the factory pair.
/// </summary>
[Collection("Search keyword pair")]
public sealed class SearchKindWordsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Defaults_AreFolderAndFile()
    {
        SearchKindWords.Apply(SearchKeywords.Default);
        Assert.Equal("folder:", SearchKindWords.Folder);
        Assert.Equal("file:", SearchKindWords.File);
        Assert.Equal(SearchKeywords.Default, SearchKindWords.Current);
        Assert.Equal("folder:", SearchKindWords.EngineFolder);
        Assert.Equal("file:", SearchKindWords.EngineFile);
    }

    [Theory]
    [InlineData("reports", "reports:")]
    [InlineData("  REPORTS  ", "reports:")]
    [InlineData("f", "f:")]
    [InlineData("f:", "f:")]
    [InlineData("Folder:", "folder:")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void OneWord_GetsTheTrailingColon(string raw, string expected)
    {
        string expectedWord = expected.Length == 0 ? SearchKindWords.DefaultFolder : expected;
        Assert.True(SearchKindWords.TryNormalize(raw, "file:", out SearchKeywords pair, out string? error));
        Assert.Null(error);
        Assert.Equal(expectedWord, pair.Folder);
        Assert.Equal("file:", pair.File);
    }

    [Theory]
    [InlineData("re ports")]
    [InlineData(":")]
    [InlineData("a:b:")]
    [InlineData("f::")]
    [InlineData("toolongword1234:")]
    [InlineData("re_port")]
    [InlineData("re-port")]
    public void BadShape_IsRefusedWithThePlainMessage(string raw)
    {
        Assert.False(SearchKindWords.TryNormalize(raw, "file:", out SearchKeywords pair, out string? error));
        Assert.Equal(SearchKindWords.ShapeError, error);
        Assert.Equal(SearchKeywords.Default, pair);
    }

    [Fact]
    public void SameWordInBothBoxes_IsRefused()
    {
        Assert.False(SearchKindWords.TryNormalize("file", "file:", out _, out string? error));
        Assert.Equal(SearchKindWords.DifferentError, error);
    }

    [Fact]
    public void BlankFolder_WithDefaultFile_StaysTheFactoryPair()
    {
        Assert.True(SearchKindWords.TryNormalize(null, "file", out SearchKeywords pair, out _));
        Assert.Equal("folder:", pair.Folder);
        Assert.Equal("file:", pair.File);
    }

    [Fact]
    public void Parse_UsesAnExplicitPair()
    {
        var pair = new SearchKeywords("dir:", "fi:");
        ParsedSearch file = SearchKindWords.Parse("fi:gst", pair);
        Assert.Equal(SearchKind.Files, file.Kind);
        Assert.Equal(new[] { "gst" }, file.Words);

        ParsedSearch folder = SearchKindWords.Parse("gst dir:", pair);
        Assert.Equal(SearchKind.Folders, folder.Kind);
        Assert.Equal(new[] { "gst" }, folder.Words);

        ParsedSearch retired = SearchKindWords.Parse("file:gst", pair);
        Assert.Equal(SearchKind.Any, retired.Kind);
        Assert.Equal(new[] { "file:gst" }, retired.Words);
    }

    [Theory]
    [InlineData("FILE:gst", SearchKind.Files, "gst")]
    [InlineData("File:gst", SearchKind.Files, "gst")]
    [InlineData("file:GST", SearchKind.Files, "GST")]
    [InlineData("FOLDER:gst", SearchKind.Folders, "gst")]
    [InlineData("Folder:gst", SearchKind.Folders, "gst")]
    [InlineData("gst FiLe:", SearchKind.Files, "gst")]
    [InlineData("GST folder:", SearchKind.Folders, "GST")]
    public void KindWords_IgnoreCase(string typed, SearchKind expectedKind, string expectedWord)
    {
        // Rule 2 (docs/Global-Search-Files-Logic.md): "capital letters
        // ignored". The name word keeps the case the owner typed.
        SearchKindWords.Apply(SearchKeywords.Default);

        ParsedSearch parsed = SearchKindWords.Parse(typed);

        Assert.Equal(expectedKind, parsed.Kind);
        Assert.Equal(new[] { expectedWord }, parsed.Words);
    }

    [Fact]
    public void BothKeywords_AreAConflict()
    {
        SearchKindWords.Apply(SearchKeywords.Default);
        ParsedSearch parsed = SearchKindWords.Parse("file: folder: gst");
        Assert.Equal(SearchKind.Conflict, parsed.Kind);
        Assert.Equal(new[] { "gst" }, parsed.Words);
    }

    [Fact]
    public void Apply_SwitchesBothSurfacesImmediately()
    {
        try
        {
            SearchKindWords.Apply(new SearchKeywords("dir:", "fi:"));
            Assert.Equal("dir:", SearchKindWords.Folder);
            Assert.Equal("fi:", SearchKindWords.File);
            Assert.Equal(new[] { "gst" }, SearchKindWords.Parse("fi:gst").Words);
            Assert.Equal(SearchKind.Files, SearchKindWords.Parse("fi:gst").Kind);
            Assert.Equal("dir: gst", SearchKindWords.Scope(SearchKind.Folders, "gst"));
        }
        finally
        {
            SearchKindWords.Apply(SearchKeywords.Default);
        }
    }

    [Fact]
    public void Apply_InvalidPair_FallsBackToFactoryWords()
    {
        try
        {
            SearchKindWords.Apply(new SearchKeywords("same:", "same:"));
            Assert.Equal("folder:", SearchKindWords.Folder);
            Assert.Equal("file:", SearchKindWords.File);
        }
        finally
        {
            SearchKindWords.Apply(SearchKeywords.Default);
        }
    }

    [Fact]
    public void Read_MissingNode_IsTheFactoryPair()
    {
        Assert.Equal(SearchKeywords.Default, SearchKindWords.Read(Parse("""{"matchMode":"and"}""")));
        Assert.Equal(SearchKeywords.Default, SearchKindWords.Read(Parse("[]")));
    }

    [Fact]
    public void Read_CustomPair_IsReturned()
    {
        SearchKeywords pair = SearchKindWords.Read(
            Parse("""{"searchKeywords":{"folder":"dir","file":"FI"}}"""));
        Assert.Equal("dir:", pair.Folder);
        Assert.Equal("fi:", pair.File);
    }

    [Fact]
    public void Read_InvalidPair_FallsBackToBothDefaults()
    {
        Assert.Equal(SearchKeywords.Default, SearchKindWords.Read(
            Parse("""{"searchKeywords":{"folder":"fi:","file":"fi:"}}""")));
    }

    [Fact]
    public void Read_OneBadField_FallsBackOnItsOwn()
    {
        SearchKeywords pair = SearchKindWords.Read(
            Parse("""{"searchKeywords":{"folder":"re ports","file":"fi:"}}"""));
        Assert.Equal("folder:", pair.Folder);
        Assert.Equal("fi:", pair.File);
    }

    [Fact]
    public void Merge_DefaultPair_LeavesJsonByteIdentical()
    {
        const string json = """{"matchMode":"and","maxResults":20}""";
        Assert.Equal(json, SearchKindWords.MergeSavedJson(json, SearchKeywords.Default));
    }

    [Fact]
    public void Merge_CustomPair_AppendsTheNestedNode()
    {
        string merged = SearchKindWords.MergeSavedJson(
            """{"matchMode":"and","maxResults":20}""",
            new SearchKeywords("dir:", "fi:"));
        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"searchKeywords":{"folder":"dir:","file":"fi:"}}""",
            merged);
    }

    [Fact]
    public void SettingsFile_RoundTripsThePair()
    {
        string path = Path.Combine(Path.GetTempPath(), "SwiftLocate-keywords-" + Guid.NewGuid() + ".json");
        try
        {
            var settings = new SearchSettings { Keywords = new SearchKeywords("dir:", "fi:") };
            settings.Save(path);
            SearchSettings loaded = SearchSettings.Load(path);
            Assert.Equal(new SearchKeywords("dir:", "fi:"), loaded.Keywords);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }
}

/// <summary>Serial collection for tests that change the process-wide pair.</summary>
[CollectionDefinition("Search keyword pair", DisableParallelization = true)]
public sealed class SearchKeywordPairCollection
{
}
