using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the list-alias store (docs/List-Aliases-Logic.md section 6 rows).
/// Existence is injected, so no test touches the disk.
/// </summary>
public sealed class ListAliasesTests
{
    private static Func<string, bool> Files(params string[] paths) =>
        p => paths.Contains(p, StringComparer.OrdinalIgnoreCase);
    private static Func<string, bool> Folders(params string[] paths) =>
        p => paths.Contains(p, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void AddList_KeepsLowerCaseOrder()
    {
        var lists = new ListAliases();
        Assert.Equal(ListAliases.AddListResult.Added, lists.TryAddList("@MyExe"));
        Assert.Equal(ListAliases.AddListResult.Duplicate, lists.TryAddList("myexe"));
        Assert.Equal(["myexe"], lists.Names);
    }

    [Theory]
    [InlineData("o d", false)]
    [InlineData("", false)]
    [InlineData("abcdefghijklmnopq", false)]
    [InlineData("od-1", true)]
    public void AddList_ValidatesShape(string raw, bool ok)
    {
        var lists = new ListAliases();
        var result = lists.TryAddList(raw);
        Assert.Equal(ok ? ListAliases.AddListResult.Added : ListAliases.AddListResult.InvalidAlias, result);
    }

    [Fact]
    public void AddList_ReservedWordIsRefused()
    {
        var lists = new ListAliases();
        Assert.Equal(ListAliases.AddListResult.Reserved, lists.TryAddList("recent", _ => true));
    }

    [Fact]
    public void AddItem_DuplicateAndMissingAreRefused()
    {
        var lists = new ListAliases();
        lists.TryAddList("myexe");
        var files = Files(@"C:\Tools\ShareX\ShareX.exe");
        var folders = Folders(@"C:\Tools\ShareX");
        Assert.Equal(ListAliases.AddItemResult.Added,
            lists.TryAddItem("myexe", @"C:\Tools\ShareX\ShareX.exe", files, folders));
        Assert.Equal(ListAliases.AddItemResult.Duplicate,
            lists.TryAddItem("MYEXE", @"c:\tools\sharex\sharex.exe", files, folders));
        Assert.Equal(ListAliases.AddItemResult.NotFoundOnDisk,
            lists.TryAddItem("myexe", @"D:\Nope\app.exe", files, folders));
    }

    [Fact]
    public void ItemCap_IsExactlyTwoHundred_AndADuplicateStillWinsOnAFullList()
    {
        var lists = new ListAliases();
        lists.TryAddList("big");
        string[] paths = Enumerable.Range(0, 201).Select(i => $@"C:\f{i}.txt").ToArray();
        var files = Files(paths);

        for (int i = 0; i < 200; i++)
            Assert.Equal(ListAliases.AddItemResult.Added,
                lists.TryAddItem("big", paths[i], files, Folders()));

        Assert.Equal(200, lists.Items("big").Count);
        // Re-adding a visible row on a full list says "already in this list".
        Assert.Equal(ListAliases.AddItemResult.Duplicate,
            lists.TryAddItem("big", paths[0], files, Folders()));
        // A new row is the only one that reports the cap.
        Assert.Equal(ListAliases.AddItemResult.ListFull,
            lists.TryAddItem("big", paths[200], files, Folders()));
    }

    [Fact]
    public void Rename_KeepsItems_AndRefusesUsedName()
    {
        var lists = new ListAliases();
        lists.TryAddList("myexe");
        lists.TryAddItem("myexe", @"C:\Tools\a.exe", Files(@"C:\Tools\a.exe"), Folders());
        lists.TryAddList("work");
        Assert.Equal(ListAliases.RenameResult.Renamed, lists.TryRename("myexe", "apps"));
        Assert.Equal([@"C:\Tools\a.exe"], lists.Items("apps").Select(i => i.Path));
        Assert.Equal(ListAliases.RenameResult.Duplicate, lists.TryRename("apps", "WORK"));
        Assert.Equal(ListAliases.RenameResult.InvalidName, lists.TryRename("apps", "bad name"));
    }

    [Fact]
    public void Move_AndSort_KeepOrder()
    {
        var lists = new ListAliases();
        lists.TryAddList("myexe");
        var files = Files(@"C:\b.exe", @"C:\a.exe", @"C:\c.exe");
        lists.TryAddItem("myexe", @"C:\b.exe", files, Folders());
        lists.TryAddItem("myexe", @"C:\a.exe", files, Folders());
        lists.TryAddItem("myexe", @"C:\c.exe", files, Folders());
        Assert.True(lists.Sort("myexe"));
        Assert.Equal([@"C:\a.exe", @"C:\b.exe", @"C:\c.exe"], lists.Items("myexe").Select(i => i.Path));
        Assert.True(lists.MoveItem("myexe", @"C:\a.exe", 1));
        Assert.Equal([@"C:\b.exe", @"C:\a.exe", @"C:\c.exe"], lists.Items("myexe").Select(i => i.Path));
    }

    [Fact]
    public void FolderAlias_Rename_KeepsPath()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        Assert.Equal(FolderAliases.RenameResult.Renamed, aliases.TryRename("od", "docs"));
        Assert.Equal(@"D:\OneDrive", aliases.Find("docs")?.Path);
        Assert.Equal(FolderAliases.RenameResult.Duplicate, aliases.TryRename("docs", "DOCS"));
    }

    [Fact]
    public void Parse_ListAliasWins_AndTildeIsIgnored()
    {
        var parsed = GlobalSearchQuery.Parse("@MyExe sharex", _ => false, n => n == "myexe");
        Assert.Equal("myexe", parsed.ListAlias);
        Assert.False(GlobalSearchQuery.CanQuery(parsed));
        Assert.Equal(string.Empty, GlobalSearchQuery.Build(parsed));

        var tilded = GlobalSearchQuery.Parse("@myexe~ sharex", _ => false, n => n == "myexe");
        Assert.Equal("myexe", tilded.ListAlias);

        var unknown = GlobalSearchQuery.Parse("@nope gst", _ => false, _ => false);
        Assert.Null(unknown.ListAlias);
        Assert.Null(unknown.Alias);

        var both = GlobalSearchQuery.Parse("@both x", _ => true, _ => true);
        Assert.Equal("both", both.ListAlias);
        Assert.Null(both.Alias);
    }

    [Fact]
    public void ApplyList_NarrowsByFullPath_AndKeepsMissingRows()
    {
        var entries = new List<ListAliasItem>
        {
            new(@"C:\Tools\ShareX\ShareX.exe", false),
            new(@"C:\Tools\Notepad++\notepad++.exe", false),
            new(@"D:\Work\GST", true),
        };
        var full = GlobalSearchFilter.ApplyList(entries, "myexe", "@myexe");
        Assert.Single(full.Sections);
        Assert.Equal("@myexe · 3", full.Sections[0].HeaderText);
        Assert.Equal(3, full.FlatRows.Count);

        var narrowed = GlobalSearchFilter.ApplyList(entries, "myexe", "@myexe sharex");
        Assert.Equal("@myexe · 1 of 3", narrowed.Sections[0].HeaderText);
        Assert.Equal(@"C:\Tools\ShareX\ShareX.exe", narrowed.FlatRows[0].Path);

        var kind = GlobalSearchFilter.ApplyList(entries, "myexe", "@myexe", SearchKind.Folders);
        Assert.Single(kind.FlatRows);
        Assert.True(kind.FlatRows[0].IsFolder);

        var missing = GlobalSearchFilter.ApplyList(
            entries, "myexe", "@myexe",
            SearchKind.Any, (_, _) => false);
        Assert.Equal(3, missing.FlatRows.Count);
        Assert.All(missing.FlatRows, r => Assert.False(r.Exists));
    }
}
