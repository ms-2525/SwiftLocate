using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Byte-identity proof for the settings-write refactor. The seven sections now
/// share <see cref="SettingsJson.Append"/>; these assertions use the EXACT
/// literal text the previous per-section copies produced, so any drift in
/// spacing, key order, or the trailing brace fails here rather than in the
/// owner's settings.json.
/// </summary>
public sealed class SettingsJsonByteIdentityTests
{
    private const string Base = """{"matchMode":"and","maxResults":20,"popupScale":1}""";

    [Fact]
    public void GlobalSearch_WritesTheExactBytes()
    {
        var options = new GlobalSearchSettings
        {
            Enabled = false,
            Shortcut = "double-shift",
            ShowHistory = true,
        };

        string merged = GlobalSearchSettings.MergeSavedJson(Base, options);

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"globalSearch":{"enabled":false,"shortcut":"double-shift","showHistory":true}}""",
            merged);
    }

    [Fact]
    public void Snippets_WritesTheExactBytes()
    {
        var options = new SnippetSettings
        {
            Enabled = true,
            Items = new List<SnippetItem> { new("@gm@", "gmail.com", true) },
        };

        string merged = SnippetSettings.MergeSavedJson(Base, options);

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"snippets":{"enabled":true,"items":[{"trigger":"@gm@","text":"gmail.com","enabled":true}]}}""",
            merged);
    }

    [Fact]
    public void Subfolders_WritesTheExactBytes()
    {
        var options = new SubfolderSearchOptions { IncludeSubfolders = true, SubfolderShare = 0.5 };

        string merged = SubfolderSearchOptions.MergeSavedJson(Base, options);

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"subfolders":{"include":true,"share":0.5}}""",
            merged);
    }

    [Fact]
    public void SearchKeywords_WritesTheExactBytes()
    {
        var pair = new SearchKeywords("dir:", "doc:");

        string merged = SearchKindWords.MergeSavedJson(Base, pair);

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"searchKeywords":{"folder":"dir:","file":"doc:"}}""",
            merged);
    }

    [Fact]
    public void ExcludedPaths_WritesTheExactBytes()
    {
        string merged = ExcludedPaths.MergeSavedJson(Base, new[] { @"D:\Work\node_modules" });

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"excludedPaths":["D:\\Work\\node_modules"]}""",
            merged);
    }

    [Fact]
    public void FolderAliases_WritesTheExactBytes()
    {
        string merged = FolderAliases.MergeSavedJson(
            Base, new[] { new FolderAliasEntry("od", @"D:\OneDrive") });

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"folderAliases":[{"alias":"od","path":"D:\\OneDrive"}]}""",
            merged);
    }

    [Fact]
    public void ListAliases_WritesTheExactBytes()
    {
        string merged = ListAliases.MergeSavedJson(
            Base,
            [new ListAliasList("myexe", [new ListAliasItem(@"C:\Tools\app.exe", IsFolder: false)])]);

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"listAliases":[{"alias":"myexe","items":[{"path":"C:\\Tools\\app.exe","isFolder":false}]}]}""",
            merged);
    }

    [Fact]
    public void Recent_WritesTheExactBytes()
    {
        string merged = GlobalSearchRecent.MergeSavedJson(
            Base,
            [new RecentItem(@"C:\Work\GST", IsFolder: true, Opens: 3, LastOpenedMs: 1_763_100_000_000)]);

        Assert.Equal(
            """{"matchMode":"and","maxResults":20,"popupScale":1,"globalSearchRecent":[{"path":"C:\\Work\\GST","isFolder":true,"opens":3,"lastOpenedMs":1763100000000}]}""",
            merged);
    }

    [Fact]
    public void FactoryDefaults_LeaveTheFileUntouched()
    {
        // Every section must return the SAME string instance/text, so an
        // untouched file is never rewritten.
        Assert.Equal(Base, GlobalSearchSettings.MergeSavedJson(Base, new GlobalSearchSettings()));
        Assert.Equal(Base, SnippetSettings.MergeSavedJson(Base, new SnippetSettings()));
        Assert.Equal(Base, SubfolderSearchOptions.MergeSavedJson(Base, new SubfolderSearchOptions()));
        Assert.Equal(Base, SearchKindWords.MergeSavedJson(Base, SearchKeywords.Default));
        Assert.Equal(Base, ExcludedPaths.MergeSavedJson(Base, Array.Empty<string>()));
        Assert.Equal(Base, FolderAliases.MergeSavedJson(Base, Array.Empty<FolderAliasEntry>()));
        Assert.Equal(Base, ListAliases.MergeSavedJson(Base, Array.Empty<ListAliasList>()));
        Assert.Equal(Base, GlobalSearchRecent.MergeSavedJson(Base, Array.Empty<RecentItem>()));
        Assert.Equal(Base, FolderPanelSettings.MergeSavedJson(Base, new FolderPanelSettings()));
    }
}
