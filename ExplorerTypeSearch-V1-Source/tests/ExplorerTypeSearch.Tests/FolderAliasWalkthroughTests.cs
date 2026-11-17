using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The Section 6 walkthrough table of docs/Folder-Aliases-Logic.md as
/// executable literals, using the sheet's own fixture:
/// aliases <c>od</c> → <c>D:\OneDrive</c> and <c>wk</c> → <c>D:\Work</c>,
/// favourite <c>D:\Work\GST Returns</c>, recent <c>E:\Compliance\GST Notices</c>,
/// and the OneDrive disk rows the sheet names (plus <c>GST Folder</c>, which
/// row 12 requires as a direct child).
/// The candidate lists model what Everything returns for each scope (every row
/// under the folder for <c>path:</c>, the direct children for <c>parent:</c>);
/// the assertions then read the visible list the owner sees. Never touches the
/// disk, the registry, or a live engine.
///
/// <para><b>Four cells in the sheet undercount.</b> Rows 1, 2, 5 and 11 omit
/// folder rows that the sheet's own rules require: rule 2 and rule 9 keep
/// folders unless <c>file:</c> is typed, and rows 4, 6 and 12 confirm that
/// <c>D:\OneDrive\GST Returns</c> and <c>D:\OneDrive\GST Folder</c> match by
/// name under exactly these scopes. These tests pin the rule-consistent
/// result and name the sheet's figure beside it. See CURRENT_STATE.md.</para>
/// </summary>
public sealed class FolderAliasWalkthroughTests
{
    private const string OneDrive = @"D:\OneDrive";
    private const string Work = @"D:\Work";

    private static readonly FolderAliases Aliases = new(
    [
        new FolderAliasEntry("od", OneDrive),
        new FolderAliasEntry("wk", Work),
    ]);

    /// <summary>Every row under <c>D:\OneDrive</c>, as the recursive query returns them.</summary>
    private static readonly SearchResult[] Recursive =
    [
        new("GST Notes.txt", @"D:\OneDrive\GST Notes.txt", false),
        new("GST Returns", @"D:\OneDrive\GST Returns", true),
        new("GST Folder", @"D:\OneDrive\GST Folder", true),
        new("summary.docx", @"D:\OneDrive\GST Folder\summary.docx", false),
        new("GST Return 2026-27.xlsx", @"D:\OneDrive\Reports\GST Return 2026-27.xlsx", false),
        new("GST Old.pdf", @"D:\OneDrive\Reports\Old\2024\GST Old.pdf", false),
        new("gst-todo.md", @"D:\OneDrive\Personal\gst-todo.md", false),
        new("Reports", @"D:\OneDrive\Reports", true),
        new("Old", @"D:\OneDrive\Reports\Old", true),
        new("2024", @"D:\OneDrive\Reports\Old\2024", true),
        new("Personal", @"D:\OneDrive\Personal", true),
    ];

    /// <summary>Only the direct children of <c>D:\OneDrive</c> (a <c>parent:</c> query).</summary>
    private static readonly SearchResult[] Direct =
    [
        new("GST Notes.txt", @"D:\OneDrive\GST Notes.txt", false),
        new("GST Returns", @"D:\OneDrive\GST Returns", true),
        new("GST Folder", @"D:\OneDrive\GST Folder", true),
        new("Reports", @"D:\OneDrive\Reports", true),
        new("Personal", @"D:\OneDrive\Personal", true),
    ];

    /// <summary>
    /// The visible Search results for one typed box, decided exactly as the
    /// production pair does: the alias-aware parse, the kind filter, then the
    /// one ranker.
    /// </summary>
    private static IReadOnlyList<string> Screen(
        string box, IReadOnlyList<SearchResult> disk)
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse(box, Aliases.Exists);
        IReadOnlyList<SearchResult> kept =
            new ParsedSearch(parsed.Kind, parsed.Words).Keep(disk);
        if (kept.Count == 0)
            return Array.Empty<string>();
        // Same two flags as EverythingGlobalSearchSource: the engine is never
        // told to match a scoped query's own path (the builders own the
        // scope), and a direct-only scope is name-only by construction.
        bool rankMatchPath = parsed.Alias is null
            ? parsed.PathSearch
            : !parsed.AliasDirectOnly && parsed.PathSearch;
        IReadOnlyList<SearchResult> shaped = parsed.Words.Count == 0
            ? SearchResultRanker.ShapeAll(kept, 20)
            : SearchResultRanker.Shape(
                kept, parsed.Words, SearchMatchMode.And, 20, matchPath: rankMatchPath);
        return shaped.Select(r => r.FullPath).ToList();
    }

    // ---- rows 1-2: the two scopes ----

    [Fact]
    public void Row1_RecursiveScope_ShowsOneDriveNameAndPathMatches()
    {
        Assert.Equal("od", GlobalSearchQuery.Parse("@od gst", Aliases.Exists).Alias);

        IReadOnlyList<string> rows = Screen("@od gst", Recursive);

        // Every OneDrive row whose own name carries gst, alphabetically, plus
        // `summary.docx` — whose folder name carries it and which now counts
        // because path matching is the default (owner decision 2026-11-15).
        // The sheet prints "· 4" and lists only its four FILES (rows 4 and 11
        // count the same four); its own row 4 says the folder is "absent"
        // only because `file:` drops it, so the two folders belong here.
        Assert.Equal(
            [
                @"D:\OneDrive\GST Folder",
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\Reports\Old\2024\GST Old.pdf",
                @"D:\OneDrive\Reports\GST Return 2026-27.xlsx",
                @"D:\OneDrive\GST Returns",
                @"D:\OneDrive\Personal\gst-todo.md",
                @"D:\OneDrive\GST Folder\summary.docx",
            ],
            rows);
        // Never another folder's hit, never the local lists.
        Assert.DoesNotContain(@"D:\Work\GST\return.txt", rows);
        Assert.DoesNotContain(@"E:\Compliance\GST Notices", rows);
        // `summary.docx` matches only through its folder name, and no marker
        // was typed, so path matching is ON.
        Assert.Contains(@"D:\OneDrive\GST Folder\summary.docx", rows);
    }

    [Fact]
    public void Row2_DirectScope_ShowsOnlyTheFoldersOwnMatches()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("@od~ gst", Aliases.Exists);
        Assert.True(parsed.AliasDirectOnly);
        // The alias ~ is consumed with the token: it is never the name-only
        // marker, so path matching keeps its default (on) — a direct-child
        // scope is name-only by construction either way.
        Assert.True(parsed.PathSearch);

        IReadOnlyList<string> rows = Screen("@od~ gst", Direct);

        // The sheet prints "· 1" (the file only), but its row 12 lists these
        // same three direct children for the same scope.
        Assert.Equal(
            [
                @"D:\OneDrive\GST Folder",
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\GST Returns",
            ],
            rows);
        Assert.DoesNotContain(@"D:\OneDrive\GST Folder\summary.docx", rows);
        Assert.DoesNotContain(@"D:\OneDrive\Reports\GST Return 2026-27.xlsx", rows);
    }

    [Fact]
    public void Row3_CaseInsensitiveAliasAndWords_ShowTheSameScreen()
    {
        Assert.Equal(Screen("@od gst", Recursive), Screen("@OD GST", Recursive));
        Assert.Equal("od", GlobalSearchQuery.Parse("@OD GST", Aliases.Exists).Alias);
    }

    // ---- rows 4-6: the shared keyword inside a scope ----

    [Fact]
    public void Row4_FileKeyword_ListsTheFourFiles()
    {
        IReadOnlyList<string> rows = Screen("@od file:gst", Recursive);

        Assert.Equal(
            [
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\Reports\Old\2024\GST Old.pdf",
                @"D:\OneDrive\Reports\GST Return 2026-27.xlsx",
                @"D:\OneDrive\Personal\gst-todo.md",
                // Path matching is the default: its folder name carries gst.
                @"D:\OneDrive\GST Folder\summary.docx",
            ],
            rows);
        Assert.DoesNotContain(@"D:\OneDrive\GST Returns", rows);
    }

    [Fact]
    public void Row5_RecursiveFolderKeyword_ListsTheMatchingFolders()
    {
        IReadOnlyList<string> rows = Screen("@od folder:gst", Recursive);

        // The sheet prints "· 1" (GST Returns); GST Folder is the second
        // recursive folder name match, named by its own row 12.
        Assert.Equal([@"D:\OneDrive\GST Folder", @"D:\OneDrive\GST Returns"], rows);
        Assert.Contains(@"D:\OneDrive\GST Returns", rows);
    }

    [Fact]
    public void Row6_DirectFolderKeyword_ListsTheDirectFolders()
    {
        IReadOnlyList<string> rows = Screen("@od~ folder:gst", Direct);

        Assert.Equal([@"D:\OneDrive\GST Folder", @"D:\OneDrive\GST Returns"], rows);
        Assert.Contains(@"D:\OneDrive\GST Returns", rows);
    }

    // ---- rows 7-8: the bare alias ----

    [Fact]
    public void Row7_8_BareAlias_CannotQuery_AndKeepsTheDirectFlag()
    {
        GlobalSearchQuery.ParsedQuery bare = GlobalSearchQuery.Parse("@od", Aliases.Exists);
        Assert.Equal("od", bare.Alias);
        Assert.False(GlobalSearchQuery.CanQuery(bare));

        GlobalSearchQuery.ParsedQuery direct =
            GlobalSearchQuery.Parse("@od~", Aliases.Exists);
        Assert.Equal("od", direct.Alias);
        Assert.True(direct.AliasDirectOnly);
        Assert.False(GlobalSearchQuery.CanQuery(direct));
    }

    // ---- rows 9-10: unknown and invalid names fall through ----

    [Fact]
    public void Row9_UnknownAlias_IsAnOrdinaryAndSearch()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("@nope gst", Aliases.Exists);

        Assert.Null(parsed.Alias);
        Assert.Null(parsed.ScopedText);
        Assert.Equal(new[] { "@nope", "gst" }, parsed.Words);
        Assert.Equal("\"@nope\" \"gst\"", GlobalSearchQuery.Build(parsed));
    }

    [Fact]
    public void Row10_InvalidShape_IsAnOrdinaryAndSearch()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("@o!x gst", Aliases.Exists);

        Assert.Null(parsed.Alias);
        Assert.Equal("\"@o!x\" \"gst\"", GlobalSearchQuery.Build(parsed));
    }

    // ---- rows 11-14: the marker, the word position, the email shape ----

    [Fact]
    public void Row11_TheNameOnlyMarker_DropsTheFolderNameMatches()
    {
        Assert.False(GlobalSearchQuery.Parse("@od ~gst", Aliases.Exists).PathSearch);

        IReadOnlyList<string> rows = Screen("@od ~gst", Recursive);

        // The four files plus the two folder names whose own name carries gst.
        // `summary.docx` matched only through its folder name, so the marker
        // leaves it out (owner decision 2026-11-15: `~` means names only).
        Assert.Equal(
            [
                @"D:\OneDrive\GST Folder",
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\Reports\Old\2024\GST Old.pdf",
                @"D:\OneDrive\Reports\GST Return 2026-27.xlsx",
                @"D:\OneDrive\GST Returns",
                @"D:\OneDrive\Personal\gst-todo.md",
            ],
            rows);
        Assert.DoesNotContain(@"D:\OneDrive\GST Folder\summary.docx", rows);
    }

    [Fact]
    public void Row12_DirectScopeWithTheMarker_KeepsOnlyDirectChildren()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("@od~ ~gst", Aliases.Exists);
        Assert.True(parsed.AliasDirectOnly);
        Assert.False(parsed.PathSearch);

        IReadOnlyList<string> rows = Screen("@od~ ~gst", Direct);

        Assert.Equal(
            [
                @"D:\OneDrive\GST Folder",
                @"D:\OneDrive\GST Notes.txt",
                @"D:\OneDrive\GST Returns",
            ],
            rows);
        Assert.DoesNotContain(@"D:\OneDrive\GST Folder\summary.docx", rows);
    }

    [Fact]
    public void Row13_AliasNotFirst_IsTodaysUnscopedSearch()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("gst @od", Aliases.Exists);

        Assert.Null(parsed.Alias);
        Assert.Equal(new[] { "gst", "@od" }, parsed.Words);
    }

    [Fact]
    public void Row14_EmailShapedWord_StaysOneOrdinaryWord()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("me@work", Aliases.Exists);

        Assert.Null(parsed.Alias);
        // The @ sits inside the word, so it is the only word, escaped whole.
        Assert.Equal("\"me@work\"", GlobalSearchQuery.Build(parsed));
    }

    [Fact]
    public void Row15_BackspaceToOneLetter_DropsTheScope()
    {
        Assert.Equal("od", GlobalSearchQuery.Parse("@od", Aliases.Exists).Alias);
        Assert.Null(GlobalSearchQuery.Parse("@o", Aliases.Exists).Alias);
    }

    // ---- rows 22, 25-26, 29-31: page and settings literals ----

    [Fact]
    public void Row22_BareAliasSentence_NamesTheFolder()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("docs", @"E:\My Documents")]);
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("@docs", aliases.Exists);

        Assert.Equal(@"E:\My Documents", aliases.Find(parsed.Alias!)!.Path);
        Assert.Equal("My Documents", GlobalSearchFilter.NameOfPath(@"E:\My Documents"));
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
    }

    [Fact]
    public void Row25_DeadAliasFolder_StillScopes()
    {
        Assert.Equal("od", GlobalSearchQuery.Parse("@od gst", Aliases.Exists).Alias);

        var dead = new FolderAliases([new FolderAliasEntry("od", @"D:\Gone")]);
        Assert.Equal("od", GlobalSearchQuery.Parse("@od gst", dead.Exists).Alias);
        Assert.Equal(@"D:\Gone", dead.Find("od")!.Path);
    }

    [Fact]
    public void Row26_AfterRemoval_TheSameBoxIsAnOrdinarySearch()
    {
        var aliases = new FolderAliases(
        [
            new FolderAliasEntry("od", OneDrive),
            new FolderAliasEntry("wk", Work),
        ]);
        Assert.Equal("od", GlobalSearchQuery.Parse("@od gst", aliases.Exists).Alias);

        Assert.True(aliases.Remove("od"));

        GlobalSearchQuery.ParsedQuery after =
            GlobalSearchQuery.Parse("@od gst", aliases.Exists);
        Assert.Null(after.Alias);
        Assert.Equal("\"@od\" \"gst\"", GlobalSearchQuery.Build(after));
    }

    [Fact]
    public void Row29_DriveRootAlias_ScopesToTheRootThroughTheBuilder()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("c", @"C:\")]);

        Assert.Equal(@"C:\", aliases.Find("c")!.Path);
        Assert.Equal("c", GlobalSearchQuery.Parse("@c windows", aliases.Exists).Alias);
        // The recursive builder always keeps the folder as a required term
        // and adds a path alternative per word; the root never loses its
        // separator.
        Assert.Equal(
            "\"C:\\\" <windows | path:\"C:\\*windows*\">",
            SubfolderQueryBuilder.Build(@"C:\", "windows"));
        Assert.Equal(
            "parent:\"C:\\\" windows",
            EverythingQueryBuilder.Build(@"C:\", "windows"));
    }

    [Fact]
    public void Row30_31_NoSavedAliases_MeansNoScopeAtAll()
    {
        var empty = new FolderAliases();

        Assert.Empty(empty.Entries);
        Assert.Null(GlobalSearchQuery.Parse("@od gst", empty.Exists).Alias);
        Assert.Equal(
            "\"@od\" \"gst\"",
            GlobalSearchQuery.Build(GlobalSearchQuery.Parse("@od gst", empty.Exists)));
    }

    [Fact]
    public void Row27_ExclusionsStillApplyInsideAScope()
    {
        var exclusions = new ExcludedPaths([@"D:\OneDrive\Reports"]);

        IReadOnlyList<SearchResult> kept = exclusions.Keep(Recursive);
        IReadOnlyList<string> paths = kept.Select(r => r.FullPath).ToList();

        // The Reports rows are dropped even though they match the scope.
        Assert.DoesNotContain(@"D:\OneDrive\Reports\GST Return 2026-27.xlsx", paths);
        Assert.DoesNotContain(@"D:\OneDrive\Reports\Old\2024\GST Old.pdf", paths);
        Assert.Contains(@"D:\OneDrive\GST Notes.txt", paths);
        Assert.Contains(@"D:\OneDrive\Personal\gst-todo.md", paths);
    }
}
