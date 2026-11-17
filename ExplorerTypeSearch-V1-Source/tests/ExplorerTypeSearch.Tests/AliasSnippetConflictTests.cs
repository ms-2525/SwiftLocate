using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the shared-word rule (docs/Folder-Aliases-Logic.md rule 19): a word can
/// be a folder alias or a snippet trigger, never both, and each page refuses
/// with its own plain sentence. <see cref="AliasToken"/> is the one reader of
/// "does this look like an @alias", so the two stores can never disagree about
/// which words even collide. Existence is injected; nothing touches the disk.
/// </summary>
public sealed class AliasSnippetConflictTests
{
    // ---- the shared token rule ----

    [Theory]
    [InlineData("@od", "od")]
    [InlineData("@OD", "od")]
    [InlineData("  @Od  ", "od")]
    [InlineData("@od~", "od")]
    [InlineData("@a", "a")]
    [InlineData("@0", "0")]
    [InlineData("@od-1", "od-1")]
    [InlineData("@od_1", "od_1")]
    [InlineData("@abcdefghijklmnop", "abcdefghijklmnop")]
    public void AliasToken_ReadsTheAliasName(string text, string expected)
    {
        Assert.Equal(expected, AliasToken.NameOf(text));
    }

    [Theory]
    [InlineData("@gm@")]                       // the documented snippet shape
    [InlineData("@gm@gm")]
    [InlineData("gmail")]
    [InlineData("sig")]
    [InlineData("@")]
    [InlineData("@o d")]                       // a space means it is not one word
    [InlineData("@od extra")]
    [InlineData("@o.d")]
    [InlineData("@abcdefghijklmnopq")]         // 17 characters: one over
    [InlineData("me@work")]                    // the @ is not leading
    [InlineData("")]
    [InlineData(null)]
    public void AliasToken_RejectsEverythingElse(string? text)
    {
        Assert.Null(AliasToken.NameOf(text));
    }

    [Fact]
    public void AliasToken_SameIsCaseInsensitive_AndIgnoresTheTilde()
    {
        // Both sides must be typed tokens: a bare name is not one.
        Assert.True(AliasToken.Same("@od", "@OD"));
        Assert.True(AliasToken.Same("@OD", "@od~"));
        Assert.False(AliasToken.Same("@od", "@wk"));
        Assert.False(AliasToken.Same("@gm@", "@gm"));
        Assert.False(AliasToken.Same("@od", "od"));
        Assert.False(AliasToken.Same("od", "od"));
    }

    // ---- the alias page refuses a snippet's word ----

    private static Func<string, bool> Only(params string[] folders) =>
        path => folders.Contains(path, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Alias_RefusedWhenASnippetAlreadyOwnsThatWord()
    {
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@od", "OneDrive"));

        var aliases = new FolderAliases();
        FolderAliases.AddResult result = aliases.TryAdd(
            "@od", @"D:\OneDrive", Only(@"D:\OneDrive"), snippets.OwnsAliasWord);

        Assert.Equal(FolderAliases.AddResult.ReservedBySnippet, result);
        Assert.Empty(aliases.Entries);
    }

    [Fact]
    public void Alias_RefusedIgnoringCaseAndTheTilde()
    {
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@OD~", "OneDrive"));

        var aliases = new FolderAliases();
        Assert.Equal(
            FolderAliases.AddResult.ReservedBySnippet,
            aliases.TryAdd("od", @"D:\OneDrive", Only(@"D:\OneDrive"), snippets.OwnsAliasWord));
        Assert.Empty(aliases.Entries);
    }

    [Fact]
    public void Alias_AllowedWhenTheSnippetIsNotAliasShaped()
    {
        var snippets = new SnippetStore();
        // The documented snippet shape can never be an alias.
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@gm@", "gmail.com"));
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("sig", "Best regards,"));

        var aliases = new FolderAliases();
        Assert.Equal(
            FolderAliases.AddResult.Added,
            aliases.TryAdd("od", @"D:\OneDrive", Only(@"D:\OneDrive"), snippets.OwnsAliasWord));
        Assert.Equal(@"D:\OneDrive", aliases.Find("od")!.Path);
    }

    [Fact]
    public void Alias_AllowedWhenTheSnippetIsPaused()
    {
        // A paused snippet is still a saved trigger and still owns the word:
        // pausing must never quietly free a word for an alias.
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@od", "OneDrive"));
        Assert.True(snippets.Toggle("@od"));

        var aliases = new FolderAliases();
        Assert.Equal(
            FolderAliases.AddResult.ReservedBySnippet,
            aliases.TryAdd("od", @"D:\OneDrive", Only(@"D:\OneDrive"), snippets.OwnsAliasWord));
    }

    [Fact]
    public void Alias_WithoutThePredicate_KeepsTodaysBehaviour()
    {
        // The store's own contract is unchanged when no other feature is wired.
        var aliases = new FolderAliases();
        Assert.Equal(
            FolderAliases.AddResult.Added,
            aliases.TryAdd("od", @"D:\OneDrive", Only(@"D:\OneDrive")));
    }

    [Fact]
    public void Alias_APredicateThatThrows_DoesNotBlockTheAdd()
    {
        var aliases = new FolderAliases();
        Assert.Equal(
            FolderAliases.AddResult.Added,
            aliases.TryAdd("od", @"D:\OneDrive", Only(@"D:\OneDrive"),
                _ => throw new InvalidOperationException("boom")));
    }

    // ---- the snippets page refuses an alias's word ----

    [Fact]
    public void Snippet_RefusedWhenAnAliasAlreadyOwnsThatWord()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        var snippets = new SnippetStore();

        SnippetStore.SaveResult result =
            snippets.TryAdd("@od", "OneDrive", aliases.Has);

        Assert.Equal(SnippetStore.SaveResult.ReservedByAlias, result);
        Assert.Equal(0, snippets.Count);
    }

    [Fact]
    public void Snippet_RefusedIgnoringCaseAndTheTilde()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        var snippets = new SnippetStore();

        Assert.Equal(
            SnippetStore.SaveResult.ReservedByAlias,
            snippets.TryAdd("@OD", "x", aliases.Has));
        Assert.Equal(
            SnippetStore.SaveResult.ReservedByAlias,
            snippets.TryAdd("@od~", "x", aliases.Has));
        Assert.Equal(0, snippets.Count);
    }

    [Fact]
    public void Snippet_AllowedWhenTheAliasIsATrailingAtSign()
    {
        // An alias can never carry a second @, so the snippet shape stays free.
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        var snippets = new SnippetStore();

        Assert.Equal(
            SnippetStore.SaveResult.Added,
            snippets.TryAdd("@od@", "x", aliases.Has));
        Assert.Equal(
            SnippetStore.SaveResult.Added,
            snippets.TryAdd("sig", "Best regards,", aliases.Has));
    }

    [Fact]
    public void Snippet_EditingItsOwnTrigger_IsNeverReserved()
    {
        // The snippet is saved first and the alias appears afterwards, which
        // is only possible in a hand-edited settings file. Editing that
        // snippet's TEXT must still work: its trigger is unchanged.
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@od", "old"));
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);

        Assert.Equal(
            SnippetStore.SaveResult.Updated,
            snippets.TryUpdate("@od", "@od", "new", aliases.Has));
        Assert.Equal("new", snippets.Items[0].Text);
        Assert.Equal("@od", snippets.Items[0].Trigger);
    }

    [Fact]
    public void Snippet_ChangingToAnAliasWord_IsRefused()
    {
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("sig", "Best regards,"));
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);

        Assert.Equal(
            SnippetStore.SaveResult.ReservedByAlias,
            snippets.TryUpdate("sig", "@od", "x", aliases.Has));
        Assert.Equal("sig", snippets.Items[0].Trigger);
    }

    [Fact]
    public void Snippet_WithoutThePredicate_KeepsTodaysBehaviour()
    {
        var snippets = new SnippetStore();
        Assert.Equal(SnippetStore.SaveResult.Added, snippets.TryAdd("@od", "x"));
    }

    [Fact]
    public void Snippet_APredicateThatThrows_DoesNotBlockTheAdd()
    {
        var snippets = new SnippetStore();
        Assert.Equal(
            SnippetStore.SaveResult.Added,
            snippets.TryAdd("@od", "x", _ => throw new InvalidOperationException("boom")));
    }

    // ---- the exact owner-facing sentences ----

    [Fact]
    public void BothSidesHaveTheirOwnPlainSentence()
    {
        Assert.Equal(
            "That word is a folder alias — pick a different trigger.",
            SnippetStore.Message(SnippetStore.SaveResult.ReservedByAlias));
        Assert.Equal(
            "That word is a snippet trigger — pick a different alias.",
            GlobalSearchController.AliasReservedSentence);
        // Neither refusal reuses the same-tab duplicate sentence.
        Assert.NotEqual(
            SnippetStore.Message(SnippetStore.SaveResult.Duplicate),
            SnippetStore.Message(SnippetStore.SaveResult.ReservedByAlias));
    }

    [Fact]
    public void TheSharedCheck_MatchesWhatTheStoresRefuse()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);

        Assert.True(SnippetStore.IsReservedByAlias("@od", aliases.Has));
        Assert.True(SnippetStore.IsReservedByAlias("@OD~", aliases.Has));
        Assert.False(SnippetStore.IsReservedByAlias("@gm@", aliases.Has));
        Assert.False(SnippetStore.IsReservedByAlias("gmail", aliases.Has));
        // No alias feature wired: nothing is ever reserved.
        Assert.False(SnippetStore.IsReservedByAlias("@od", null));
    }

    // ---- the third kind: list aliases (docs/List-Aliases-Logic.md rule 19) ----

    [Fact]
    public void List_RefusedWhenAFolderAliasOwnsThatWord()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        var lists = new ListAliases();

        Assert.Equal(ListAliases.AddListResult.Reserved, lists.TryAddList("od", aliases.Exists));
        Assert.Equal(ListAliases.AddListResult.Reserved, lists.TryAddList("@OD", aliases.Exists));
        Assert.Equal(0, lists.Count);
    }

    [Fact]
    public void List_AllowedWhenNoFolderAliasOwnsThatWord()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        var lists = new ListAliases();

        Assert.Equal(ListAliases.AddListResult.Added, lists.TryAddList("myexe", aliases.Exists));
        Assert.Equal(ListAliases.AddListResult.Duplicate, lists.TryAddList("myexe", aliases.Exists));
    }

    [Fact]
    public void Snippet_RefusedWhenAListOwnsThatWord()
    {
        var lists = new ListAliases();
        Assert.Equal(ListAliases.AddListResult.Added, lists.TryAddList("myexe"));

        var snippets = new SnippetStore();
        Assert.Equal(
            SnippetStore.SaveResult.ReservedByListAlias,
            snippets.TryAdd("@myexe", "x", null, lists.Has));
        Assert.Equal(
            SnippetStore.SaveResult.ReservedByListAlias,
            snippets.TryAdd("@MYEXE~", "x", null, lists.Has));
        Assert.Equal(0, snippets.Count);
        Assert.Equal(
            "That word is a list alias — pick a different trigger.",
            SnippetStore.Message(SnippetStore.SaveResult.ReservedByListAlias));
    }

    [Fact]
    public void Snippet_AllowedWhenNoListOwnsThatWord()
    {
        var lists = new ListAliases();
        Assert.Equal(ListAliases.AddListResult.Added, lists.TryAddList("myexe"));

        var snippets = new SnippetStore();
        Assert.Equal(
            SnippetStore.SaveResult.Added,
            snippets.TryAdd("@od", "x", null, lists.Has));
        Assert.Equal(
            SnippetStore.SaveResult.Added,
            snippets.TryAdd("@myexe@", "x", null, lists.Has));
    }

    [Fact]
    public void TheSharedListCheck_MatchesWhatTheStoresRefuse()
    {
        var lists = new ListAliases();
        Assert.Equal(ListAliases.AddListResult.Added, lists.TryAddList("myexe"));

        Assert.True(SnippetStore.IsReservedByListAlias("@myexe", lists.Has));
        Assert.True(SnippetStore.IsReservedByListAlias("@MYEXE~", lists.Has));
        Assert.False(SnippetStore.IsReservedByListAlias("@gm@", lists.Has));
        Assert.False(SnippetStore.IsReservedByListAlias("gmail", lists.Has));
        Assert.False(SnippetStore.IsReservedByListAlias("@myexe", null));
    }

    // ---- the built-in @recent word (docs/Recent-Logic.md rule 10) ----

    [Theory]
    [InlineData("@recent")]
    [InlineData("@RECENT")]
    [InlineData("  @recent  ")]
    public void RecentToken_IsTheReservedFirstWord(string text)
    {
        Assert.True(RecentScope.IsToken(text));
    }

    [Theory]
    [InlineData("@recent~")]
    [InlineData("@recent2")]
    [InlineData("@recently")]
    [InlineData("recent")]
    [InlineData("gst @recent")]
    [InlineData("")]
    [InlineData(null)]
    public void RecentToken_RejectsEverythingElse(string? text)
    {
        Assert.False(RecentScope.IsToken(text));
    }

    [Fact]
    public void RecentAlias_IsReserved_IgnoringCaseAndTheSign()
    {
        Assert.True(RecentScope.IsReservedAlias("recent"));
        Assert.True(RecentScope.IsReservedAlias("@RECENT"));
        Assert.False(RecentScope.IsReservedAlias("@recent2"));
        Assert.False(RecentScope.IsReservedAlias("@recently"));
        Assert.False(RecentScope.IsReservedAlias("od"));
    }

    [Fact]
    public void RecentTrigger_IsOnlyTheTwoExactShapes()
    {
        Assert.True(RecentScope.IsReservedTrigger("@recent"));
        Assert.True(RecentScope.IsReservedTrigger("@RECENT"));
        Assert.True(RecentScope.IsReservedTrigger("@recent~"));
        Assert.True(RecentScope.IsReservedTrigger(" @RECENT~ "));
        Assert.False(RecentScope.IsReservedTrigger("@recent2"));
        Assert.False(RecentScope.IsReservedTrigger("@recently"));
        Assert.False(RecentScope.IsReservedTrigger("recent"));
        Assert.False(RecentScope.IsReservedTrigger("@recent~x"));
    }

    [Fact]
    public void Recent_RefusalsAreTheExactOwnerSentences()
    {
        Assert.Equal(
            "That word is the built-in @recent command — pick a different alias.",
            RecentScope.AliasReservedSentence);
        Assert.Equal(
            "That trigger is the built-in @recent command — pick a different trigger.",
            RecentScope.TriggerReservedSentence);
    }
}
