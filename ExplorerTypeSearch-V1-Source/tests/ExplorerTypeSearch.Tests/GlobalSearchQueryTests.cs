using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins Global Search's whole-disk query text (docs/Global-Search-Files-Logic.md):
/// no keyword means files AND folders, the shared keyword picks one kind, both
/// keywords send nothing, wildcards pass through, never a <c>parent:</c> scope,
/// and an empty box must send nothing at all.
/// </summary>
public sealed class GlobalSearchQueryTests
{
    [Fact]
    public void EmptyInput_BuildsNoQuery()
    {
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(null));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(""));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build("   "));
    }

    [Fact]
    public void OneWord_IsQuoted_WithNoKindMacro()
    {
        Assert.Equal("\"gst\"", GlobalSearchQuery.Build("gst"));
    }

    [Theory]
    [InlineData("GST", "\"GST\"")]
    [InlineData("  gst  ", "\"gst\"")]
    [InlineData("gst returns", "\"gst\" \"returns\"")]
    [InlineData("gst   returns", "\"gst\" \"returns\"")]
    public void Words_AreAnded_WithoutAFolderScope(string typed, string expected)
    {
        Assert.Equal(expected, GlobalSearchQuery.Build(typed));
    }

    [Fact]
    public void WildcardWord_StaysUnquoted()
    {
        // Everything owns globbing; the app never re-implements it.
        Assert.Equal("inv*", GlobalSearchQuery.Build("inv*"));
        Assert.Equal("rep?rt", GlobalSearchQuery.Build("rep?rt"));
        Assert.Equal("\"audit\" *25*", GlobalSearchQuery.Build("audit *25*"));
    }

    [Fact]
    public void NeverEmitsAParentScope()
    {
        string query = GlobalSearchQuery.Build("gst returns 2026");
        Assert.DoesNotContain("parent:", query);
        Assert.DoesNotContain("folder:", query);
    }

    [Fact]
    public void FileKeyword_AddsTheFileMacro()
    {
        Assert.Equal("\"gst\" file:", GlobalSearchQuery.Build("file: gst"));
        Assert.Equal("\"gst\" file:", GlobalSearchQuery.Build("gst file:"));
        Assert.Equal("\"gst\" file:", GlobalSearchQuery.Build("file:gst"));
    }

    [Fact]
    public void FolderKeyword_AddsTheFolderMacro()
    {
        Assert.Equal("\"gst\" folder:", GlobalSearchQuery.Build("folder: gst"));
        Assert.Equal("\"gst\" folder:", GlobalSearchQuery.Build("folder:gst"));
    }

    [Theory]
    [InlineData("FILE:gst", "\"gst\" file:")]
    [InlineData("File:gst", "\"gst\" file:")]
    [InlineData("file:GST", "\"GST\" file:")]
    [InlineData("FOLDER:gst", "\"gst\" folder:")]
    [InlineData("Folder:gst", "\"gst\" folder:")]
    [InlineData("GST FiLe:", "\"GST\" file:")]
    public void KindKeywords_IgnoreCase(string typed, string expected)
    {
        // The keyword is recognised in any case; the name word keeps its
        // own case (Everything matches names case-insensitively).
        Assert.Equal(expected, GlobalSearchQuery.Build(typed));
    }

    [Fact]
    public void KeywordAlone_BuildsJustItsMacro()
    {
        Assert.Equal("folder:", GlobalSearchQuery.Build("folder:"));
        Assert.Equal("file:", GlobalSearchQuery.Build("file:"));
    }

    [Fact]
    public void BothKeywords_BuildNoQuery()
    {
        Assert.Equal(string.Empty, GlobalSearchQuery.Build("file: folder: gst"));
        Assert.True(GlobalSearchQuery.Parse("file: folder: gst").IsConflict);
    }

    [Fact]
    public void WordsAreCapped()
    {
        string typed = string.Join(" ", Enumerable.Range(1, 12).Select(i => "w" + i));
        string query = GlobalSearchQuery.Build(typed);
        Assert.Equal(GlobalSearchQuery.MaxWords, query.Split(' ').Length);
        Assert.DoesNotContain("folder:", query);
    }

    [Fact]
    public void QuotesInsideAWord_AreEscaped()
    {
        string query = GlobalSearchQuery.Build("ab\"cd");
        Assert.Equal("\"ab\"\"cd\"", query);
    }

    [Fact]
    public void ContainsWildcard_RecognisesBothCharacters()
    {
        Assert.True(GlobalSearchQuery.ContainsWildcard("inv*"));
        Assert.True(GlobalSearchQuery.ContainsWildcard("re?ort"));
        Assert.False(GlobalSearchQuery.ContainsWildcard("invoice"));
        Assert.False(GlobalSearchQuery.ContainsWildcard(null));
    }

    // ---- name-only marker (docs/Global-Search-Path-Logic.md) ----

    [Fact]
    public void Marker_TurnsPathSearchOff_AndIsNeverSearched()
    {
        // Owner decision 2026-11-15: the marker INVERTS what it used to mean.
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse("~gst");

        Assert.False(parsed.PathSearch);
        Assert.Equal(SearchKind.Any, parsed.Kind);
        Assert.Equal(new[] { "gst" }, parsed.Words);
        Assert.Equal("\"gst\"", GlobalSearchQuery.Build("~gst"));
    }

    [Fact]
    public void WithoutMarker_PathSearchIsOn()
    {
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse("gst");

        Assert.True(parsed.PathSearch);
        Assert.Equal(new[] { "gst" }, parsed.Words);
    }

    [Fact]
    public void Marker_IsStrippedBetweenAndInsideWords()
    {
        Assert.Equal("\"gst\" \"returns\"", GlobalSearchQuery.Build("gst ~ returns"));
        // The marker is a marker, not a separator: without a space it joins.
        Assert.Equal("\"gstreturns\"", GlobalSearchQuery.Build("~gst~returns"));
        Assert.Equal("\"gst2025\"", GlobalSearchQuery.Build("gst~2025"));
    }

    [Fact]
    public void MarkerAlone_BuildsNoQuery()
    {
        Assert.Equal(string.Empty, GlobalSearchQuery.Build("~"));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(" ~ "));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build("~~~"));
        Assert.Empty(GlobalSearchQuery.Parse("~").Words);
        Assert.False(GlobalSearchQuery.Parse("~").PathSearch);
    }

    [Fact]
    public void Marker_CombinesWithAKeyword()
    {
        Assert.Equal("\"gst\" file:", GlobalSearchQuery.Build("~file:gst"));
        Assert.False(GlobalSearchQuery.Parse("~file:gst").PathSearch);
        Assert.Equal(SearchKind.Files, GlobalSearchQuery.Parse("~file:gst").Kind);
    }

    [Fact]
    public void MatchText_StripsTheMarkerAndKindWords()
    {
        Assert.Equal("gst", GlobalSearchQuery.MatchText("~gst"));
        Assert.Equal("gst returns", GlobalSearchQuery.MatchText("  gst ~ returns  "));
        Assert.Equal("gst2025", GlobalSearchQuery.MatchText("gst~2025"));
        Assert.Equal("gst", GlobalSearchQuery.MatchText("file:gst"));
        Assert.Equal("gst", GlobalSearchQuery.MatchText("folder:gst"));
        Assert.Equal(string.Empty, GlobalSearchQuery.MatchText("folder:"));
        Assert.Equal(string.Empty, GlobalSearchQuery.MatchText("~"));
        Assert.Equal(string.Empty, GlobalSearchQuery.MatchText(null));
    }

    // ---- folder aliases (docs/Folder-Aliases-Logic.md §6) ----

    /// <summary>
    /// The Section 6 fixture: <c>od</c> → OneDrive, <c>wk</c> → Work.
    /// Case-insensitive, exactly like <see cref="FolderAliases.Find"/>.
    /// </summary>
    private static bool AliasExists(string name) =>
        FolderAliases.NormalizeAlias(name) is "od" or "wk";

    private static GlobalSearchQuery.ParsedQuery ParseAlias(string text) =>
        GlobalSearchQuery.Parse(text, AliasExists);

    [Fact]
    public void Alias_FirstWord_IsRead_AndTheRestIsScopedText()
    {
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od gst");

        Assert.Equal("od", parsed.Alias);
        Assert.False(parsed.AliasDirectOnly);
        Assert.Equal("gst", parsed.ScopedText?.Trim());
        Assert.Equal(new[] { "gst" }, parsed.Words);
        Assert.Equal(SearchKind.Any, parsed.Kind);
        Assert.True(GlobalSearchQuery.CanQuery(parsed));
    }

    [Fact]
    public void Alias_AttachedTilde_MakesItDirectOnly_AndIsNeverTheNameOnlyMarker()
    {
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od~ gst");

        Assert.Equal("od", parsed.Alias);
        Assert.True(parsed.AliasDirectOnly);
        Assert.Equal("gst", parsed.ScopedText?.Trim());
        // The alias ~ was consumed with the token: it never switches the
        // query to name-only, so path matching keeps its DEFAULT (on).
        Assert.True(parsed.PathSearch);
    }

    [Fact]
    public void Alias_IsCaseInsensitive_AndStoredLowercase()
    {
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@OD GST");

        Assert.Equal("od", parsed.Alias);
        Assert.Equal(new[] { "GST" }, parsed.Words);
    }

    [Fact]
    public void DoubleAt_IsNotAnAlias()
    {
        // Rule 1: an alias token is @ plus 1-16 name characters. A second @
        // is an ordinary search word, not a scope.
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@@od gst");

        Assert.Null(parsed.Alias);
        Assert.Null(parsed.ListAlias);
    }

    [Fact]
    public void Alias_WithoutSpace_StillSplitsOnTheToken()
    {
        GlobalSearchQuery.ParsedQuery withSpace = ParseAlias("@od gst");
        GlobalSearchQuery.ParsedQuery noSpace = ParseAlias("@odgst");

        Assert.Null(noSpace.Alias);
        Assert.Equal("od", withSpace.Alias);
    }

    [Fact]
    public void Alias_KeepsTheKeywordsAndTheNameOnlyMarker()
    {
        GlobalSearchQuery.ParsedQuery files = ParseAlias("@od file:gst");
        Assert.Equal("od", files.Alias);
        Assert.Equal(SearchKind.Files, files.Kind);
        Assert.Equal(new[] { "gst" }, files.Words);
        Assert.True(GlobalSearchQuery.CanQuery(files));

        GlobalSearchQuery.ParsedQuery path = ParseAlias("@od ~gst");
        Assert.Equal("od", path.Alias);
        Assert.False(path.PathSearch);
        Assert.Equal(new[] { "gst" }, path.Words);

        GlobalSearchQuery.ParsedQuery directPath = ParseAlias("@od~ ~gst");
        Assert.True(directPath.AliasDirectOnly);
        Assert.False(directPath.PathSearch);
    }

    [Fact]
    public void BareAlias_ResolvesButCannotQuery()
    {
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od");

        Assert.Equal("od", parsed.Alias);
        Assert.Equal(string.Empty, parsed.ScopedText);
        Assert.Empty(parsed.Words);
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
    }

    [Fact]
    public void BareAliasWithTilde_ResolvesButCannotQuery()
    {
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od~");

        Assert.Equal("od", parsed.Alias);
        Assert.True(parsed.AliasDirectOnly);
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
    }

    [Fact]
    public void KeywordAloneAfterAnAlias_CanStillQuery()
    {
        // `@od file:` lists every file under the alias — a real search.
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od file:");

        Assert.Equal("od", parsed.Alias);
        Assert.Equal(SearchKind.Files, parsed.Kind);
        Assert.True(GlobalSearchQuery.CanQuery(parsed));
    }

    [Fact]
    public void BothKeywordsAfterAnAlias_IsStillAConflict()
    {
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od file: folder: gst");

        Assert.Equal("od", parsed.Alias);
        Assert.True(parsed.IsConflict);
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
    }

    [Fact]
    public void UnknownAlias_FallsThroughToTheWholeBox()
    {
        // Row 9: "@nope gst" is an ordinary AND search over both words.
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@nope gst");

        Assert.Null(parsed.Alias);
        Assert.Null(parsed.ScopedText);
        Assert.Equal(new[] { "@nope", "gst" }, parsed.Words);
        Assert.Equal("\"@nope\" \"gst\"", GlobalSearchQuery.Build(parsed));
    }

    [Fact]
    public void InvalidAliasShape_FallsThroughToTheWholeBox()
    {
        // Row 10: "@o!x gst" is not a valid name, so it is an ordinary search.
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@o!x gst");

        Assert.Null(parsed.Alias);
        Assert.Equal(new[] { "@o!x", "gst" }, parsed.Words);
    }

    [Fact]
    public void AliasNotFirstWord_IsAnOrdinaryWord()
    {
        // Row 13: "gst @od" never scopes.
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("gst @od");

        Assert.Null(parsed.Alias);
        Assert.Equal(new[] { "gst", "@od" }, parsed.Words);
    }

    [Fact]
    public void EmailLikeWord_IsAnOrdinaryWord()
    {
        // Row 14: "me@work" keeps its @ inside the word.
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("me@work");

        Assert.Null(parsed.Alias);
        Assert.Equal(new[] { "me@work" }, parsed.Words);
        Assert.Equal("\"me@work\"", GlobalSearchQuery.Build(parsed));
    }

    [Fact]
    public void BackspaceToAShortPrefix_LosesTheScope()
    {
        // Row 15: "@od" is a scope, "@o" is not a saved alias.
        Assert.Equal("od", ParseAlias("@od").Alias);
        Assert.Null(ParseAlias("@o").Alias);
    }

    [Fact]
    public void NoAliasPredicate_KeepsTodaysBehaviour()
    {
        // The no-argument call never resolves an alias, even for a saved name.
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse("@od gst");

        Assert.Null(parsed.Alias);
        Assert.Null(parsed.ScopedText);
        Assert.Equal(new[] { "@od", "gst" }, parsed.Words);
        Assert.Equal("\"@od\" \"gst\"", GlobalSearchQuery.Build("@od gst"));
    }

    [Fact]
    public void AliasPredicateThatThrows_FallsThroughToTheWholeBox()
    {
        GlobalSearchQuery.ParsedQuery parsed =
            GlobalSearchQuery.Parse("@od gst", _ => throw new IOException("boom"));

        Assert.Null(parsed.Alias);
        Assert.Equal(new[] { "@od", "gst" }, parsed.Words);
    }

    [Fact]
    public void AliasPredicateIsAskedOnlyForAValidShape()
    {
        var asked = new List<string>();
        GlobalSearchQuery.Parse("@o!x gst", name =>
        {
            asked.Add(name);
            return true;
        });

        Assert.Empty(asked);
    }

    [Fact]
    public void CanQuery_PinsTheBoundary()
    {
        Assert.True(GlobalSearchQuery.CanQuery(GlobalSearchQuery.Parse("gst")));
        Assert.True(GlobalSearchQuery.CanQuery(GlobalSearchQuery.Parse("file:")));
        Assert.True(GlobalSearchQuery.CanQuery(GlobalSearchQuery.Parse("folder:")));
        Assert.False(GlobalSearchQuery.CanQuery(GlobalSearchQuery.Parse("")));
        Assert.False(GlobalSearchQuery.CanQuery(GlobalSearchQuery.Parse("~")));
        Assert.False(GlobalSearchQuery.CanQuery(GlobalSearchQuery.Parse("file: folder:")));
    }

    [Fact]
    public void ScopedText_BuildsTheSameQueryAsTheStrippedBox()
    {
        // The alias token contributes nothing to the query text: the source
        // builds from ScopedText, so "@od file:gst" must equal "file:gst".
        GlobalSearchQuery.ParsedQuery parsed = ParseAlias("@od file:gst");

        Assert.Equal(
            GlobalSearchQuery.Build("file:gst"),
            GlobalSearchQuery.Build(GlobalSearchQuery.Parse(parsed.ScopedText)));
    }

    // ---- @recent (docs/Recent-Logic.md rule 1) ----

    [Fact]
    public void Recent_FirstWord_IsTheMode_AndNeverQueriesTheDisk()
    {
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse("@recent");

        Assert.True(parsed.RecentOnly);
        Assert.Equal(string.Empty, parsed.RecentText);
        Assert.Empty(parsed.Words);
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(parsed));
    }

    [Fact]
    public void Recent_RemainderIsTheFilterText()
    {
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse("@recent gst returns");

        Assert.True(parsed.RecentOnly);
        Assert.Equal("gst returns", parsed.RecentText);
        Assert.Equal(new[] { "gst", "returns" }, parsed.Words);
        Assert.Equal(SearchKind.Any, parsed.Kind);
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(parsed));
    }

    [Fact]
    public void Recent_IsCaseInsensitive_AndIgnoresLeadingSpace()
    {
        GlobalSearchQuery.ParsedQuery parsed = GlobalSearchQuery.Parse("   @RECENT   gst");

        Assert.True(parsed.RecentOnly);
        Assert.Equal("gst", parsed.RecentText);
        Assert.Equal(new[] { "gst" }, parsed.Words);
    }

    [Theory]
    [InlineData("@recent~")]
    [InlineData("@recent2")]
    [InlineData("@recently")]
    [InlineData("gst @recent")]
    [InlineData("gst@recent")]
    public void Recent_OnlyTheExactFirstWordIsTheMode(string typed)
    {
        Assert.False(GlobalSearchQuery.Parse(typed).RecentOnly);
    }

    [Fact]
    public void Recent_KeepsTheKeywordsAndStripsTheNameOnlyMarker()
    {
        GlobalSearchQuery.ParsedQuery files = GlobalSearchQuery.Parse("@recent file:gst");
        Assert.True(files.RecentOnly);
        Assert.Equal(SearchKind.Files, files.Kind);
        Assert.Equal(new[] { "gst" }, files.Words);

        GlobalSearchQuery.ParsedQuery path = GlobalSearchQuery.Parse("@recent ~gst");
        Assert.True(path.RecentOnly);
        Assert.False(path.PathSearch);
        Assert.Equal(new[] { "gst" }, path.Words);
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(path));
    }

    [Fact]
    public void Recent_WinsOverASavedAliasNamedRecent()
    {
        // Rule 10: the exact token is always the built-in list, even when an
        // older settings file still carries an alias named `recent`.
        GlobalSearchQuery.ParsedQuery exact =
            GlobalSearchQuery.Parse("@recent gst", _ => true);

        Assert.True(exact.RecentOnly);
        Assert.Null(exact.Alias);

        // The tilde form is NOT the built-in (rule 1), so that old alias still
        // scopes on `@recent~` until the owner removes it.
        GlobalSearchQuery.ParsedQuery tilde =
            GlobalSearchQuery.Parse("@recent~ gst", _ => true);

        Assert.False(tilde.RecentOnly);
        Assert.Equal("recent", tilde.Alias);
    }

    [Fact]
    public void Recent_MatchTextReturnsTheRemainderWords()
    {
        Assert.Equal("gst returns", GlobalSearchQuery.MatchText("@recent gst returns"));
        Assert.Equal("gst", GlobalSearchQuery.MatchText("@recent file:gst"));
        Assert.Equal(string.Empty, GlobalSearchQuery.MatchText("@recent"));
        Assert.Equal(string.Empty, GlobalSearchQuery.MatchText("@recent file:"));
    }
}
