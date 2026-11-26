using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Deeper rows match on the file name and the extra path, and a direct
/// child is never kept in the deeper group.
/// </summary>
public sealed class SubfolderRankerTests
{
    private const string Folder = @"C:\work\pdfs";

    [Fact]
    public void OwnerCase_RecentFinder_MatchesPathPlusName()
    {
        var rows = Rank("recent finder", SearchMatchMode.And, Finder());

        var hit = Assert.Single(rows);
        Assert.Equal("finder.pdf", hit.Name);
        Assert.Equal(@"recent\new\", hit.RelativeDir);
    }

    [Fact]
    public void RecentAlone_MatchesViaThePath()
    {
        var rows = Rank("recent", SearchMatchMode.And, Finder());

        Assert.Equal("finder.pdf", Assert.Single(rows).Name);
    }

    [Fact]
    public void Zzz_DoesNotMatch()
    {
        var rows = Rank("zzz", SearchMatchMode.And, Finder());

        Assert.Empty(rows);
    }

    [Fact]
    public void DirectChild_IsNotADeeperRow()
    {
        var direct = new SearchResult("a.pdf", Folder + @"\a.pdf", false);
        var rows = Rank("a", SearchMatchMode.And, direct);

        Assert.Empty(rows);
        Assert.Equal("", SubfolderRanker.RelativeDirectory(Folder, direct.FullPath));
    }

    [Fact]
    public void And_RequiresEveryWord_Or_KeepsAnyWord()
    {
        var file = Finder();
        Assert.Empty(Rank("recent missing", SearchMatchMode.And, file));
        Assert.Single(Rank("recent missing", SearchMatchMode.Or, file));
        Assert.Single(Rank("finder", SearchMatchMode.Or, file));
    }

    [Fact]
    public void PhraseInTheName_RanksAboveAPathOnlyOrderMatch()
    {
        var phrase = new SearchResult("recent finder.pdf", Folder + @"\old\recent finder.pdf", false);
        var ordered = Finder();

        var rows = Rank("recent finder", SearchMatchMode.And, ordered, phrase);

        Assert.Equal("recent finder.pdf", rows[0].Name);
        Assert.Equal("finder.pdf", rows[1].Name);
    }

    [Fact]
    public void SameOrderAcrossPathAndName_RanksAboveAnyOrder()
    {
        var inOrder = Finder();
        var swapped = new SearchResult("recent.pdf", Folder + @"\finder\recent.pdf", false);

        var rows = Rank("recent finder", SearchMatchMode.And, swapped, inOrder);

        Assert.Equal("finder.pdf", rows[0].Name);
        Assert.Equal("recent.pdf", rows[1].Name);
    }

    [Fact]
    public void Tie_IsAlphabetical()
    {
        var b = new SearchResult("b.pdf", Folder + @"\recent\b.pdf", false);
        var a = new SearchResult("a.pdf", Folder + @"\recent\a.pdf", false);

        var rows = Rank("recent", SearchMatchMode.And, b, a);

        Assert.Equal(new[] { "a.pdf", "b.pdf" }, rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public void WordBoundaryInTheName_BeatsAMidWordContains()
    {
        // Same name-quality order the whole-disk ranker uses: "grapple"
        // sorts first alphabetically, but the match starts mid-word, so the
        // boundary match must win.
        var boundary = new SearchResult("z-app.pdf", Folder + @"\one\z-app.pdf", false);
        var midWord = new SearchResult("grapple.pdf", Folder + @"\two\grapple.pdf", false);

        var rows = Rank("app", SearchMatchMode.And, midWord, boundary);

        Assert.Equal("z-app.pdf", rows[0].Name);
    }

    [Fact]
    public void NameMatch_BeatsAPathOnlyRow_EvenWhenThePathRowSortsFirst()
    {
        var named = new SearchResult("gst.pdf", Folder + @"\old\gst.pdf", false);
        var pathOnly = new SearchResult("aaa.pdf", Folder + @"\gst\aaa.pdf", false);

        var rows = Rank("gst", SearchMatchMode.And, pathOnly, named);

        Assert.Equal("gst.pdf", rows[0].Name);
    }

    [Fact]
    public void EarlierMatch_BeatsLaterMatchInTheSameTier()
    {
        // Same rule as the whole-disk ranker: both deeper rows match the
        // phrase through their folder path (same tier, same closeness), but
        // "zmonitormanager" matches at index 1 while "a-monitormanager"
        // matches at index 2 — and alphabetical alone would put the "a-"
        // folder first.
        var later = new SearchResult("notes.txt", Folder + @"\a-monitormanager\notes.txt", false);
        var earlier = new SearchResult("notes.txt", Folder + @"\zmonitormanager\notes.txt", false);

        var rows = Rank("monitormanager", SearchMatchMode.And, later, earlier);

        Assert.Equal(Folder + @"\zmonitormanager\notes.txt", rows[0].FullPath);
    }

    [Theory]
    [InlineData(20, 0.5, 0, 20, 20)]
    [InlineData(20, 0.5, 4, 20, 20)]
    [InlineData(21, 0.5, 21, 21, 21)]
    [InlineData(5, 0.5, 5, 5, 5)]
    [InlineData(1, 0.5, 1, 1, 1)]
    [InlineData(20, 0, 20, 20, 20)]
    [InlineData(20, 0, 15, 20, 20)]
    [InlineData(25, 0.5, 13, 25, 25)]
    [InlineData(20, 1.5, 0, 20, 20)]
    [InlineData(20, -1, 3, 20, 20)]
    public void Split_GivesEachGroupTheFullLimit(int max, double share, int directShown, int directCap, int subCap)
    {
        var split = SubfolderSearchOptions.Split(max, share, directShown);

        Assert.Equal(directCap, split.DirectCap);
        Assert.Equal(subCap, split.SubCap);
    }

    [Fact]
    public void FanOutMerge_KeepsEveryDirectHitAboveEveryDeeperHit()
    {
        var deep = new SearchResult("finder.pdf", Folder + @"\recent\new\finder.pdf", false)
        {
            RelativeDir = @"recent\new\",
        };
        var wordRecent = new[]
        {
            new SearchResult("recent-notes.pdf", Folder + @"\recent-notes.pdf", false),
            deep,
        };
        var wordFinder = new[]
        {
            new SearchResult("finder-old.pdf", Folder + @"\finder-old.pdf", false),
            deep,
        };

        var merged = SubfolderRanker.MergeFanOut(
            new[] { wordRecent, wordFinder },
            new[] { "recent", "finder" },
            share: 0.5,
            maxResults: 20);

        int lastDirect = -1;
        int firstDeeper = int.MaxValue;
        for (int i = 0; i < merged.Count; i++)
        {
            if (string.IsNullOrEmpty(merged[i].RelativeDir))
                lastDirect = i;
            else
                firstDeeper = Math.Min(firstDeeper, i);
        }
        Assert.True(lastDirect < firstDeeper);
        Assert.Equal(1, merged.Count(r => r.FullPath.EndsWith("finder.pdf", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void DeeperList_HonoursTheShortestPathOrder_LikeGlobalSearch()
    {
        // Owner requirement 2026-11-25: "the subfolder should have the exact
        // same search and ordering as Global Search". Both rows are equal
        // name matches in the same relative folder, so only the order key
        // separates them.
        var deep = new SearchResult("report.pdf", Folder + @"\recent\a\b\c\report.pdf", false);
        var shallow = new SearchResult("report.pdf", Folder + @"\recent\report.pdf", false);

        var best = Rank("report", SearchMatchMode.And, deep, shallow);
        var shortest = SubfolderRanker.Shape(
            [deep, shallow], Folder, EverythingQueryBuilder.Tokenize("report"),
            SearchMatchMode.And, 20, GlobalSearchOrder.ShortestPath);

        // Best match keeps the full path A→Z; the deeper relative path wins.
        Assert.Equal(deep.FullPath, best[0].FullPath);
        // Shortest path puts the shallower one first.
        Assert.Equal(shallow.FullPath, shortest[0].FullPath);
    }

    [Fact]
    public void DeeperList_PrefersTheCleanName_LikeGlobalSearch()
    {
        // The same clean-name key Global Search got on 2026-11-25 applies to
        // deeper rows too, so a copy suffix cannot outrank the real folder.
        var noise = new SearchResult(
            "financialstatementsapp-01a84ce0",
            Folder + @"\financialstatementsapp-01a84ce0\financialstatementsapp-01a84ce0",
            true);
        var real = new SearchResult(
            "FinancialStatementsApp",
            Folder + @"\financialstatementsapp\FinancialStatementsApp",
            true);

        var rows = Rank("financialstatement", SearchMatchMode.And, noise, real);

        Assert.Equal("FinancialStatementsApp", rows[0].Name);
    }

    private static SearchResult Finder() =>
        new("finder.pdf", Folder + @"\recent\new\finder.pdf", false);

    private static IReadOnlyList<SearchResult> Rank(string text, SearchMatchMode mode, params SearchResult[] rows)
    {
        var words = EverythingQueryBuilder.Tokenize(text);
        return SubfolderRanker.Shape(rows, Folder, words, mode, 20);
    }
}
