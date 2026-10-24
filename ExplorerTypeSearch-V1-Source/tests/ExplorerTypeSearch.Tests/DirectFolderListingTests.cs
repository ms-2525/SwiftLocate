using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The open folder's own listing. A file that is sitting in the folder
/// is found even when Everything's index has not caught up. Children of
/// subfolders are not listed.
/// </summary>
public sealed class DirectFolderListingTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "ets-list-" + Guid.NewGuid().ToString("N"));

    public DirectFolderListingTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "inner"));
        Directory.CreateDirectory(Path.Combine(_root, "tally-notes"));
        File.WriteAllText(Path.Combine(_root, "Book1.xlsx"), "x");
        File.WriteAllText(Path.Combine(_root, "notes.txt"), "n");
        File.WriteAllText(Path.Combine(_root, "inner", "secret.txt"), "s");
    }

    public void Dispose()
    {
        try
        {
            if (!Directory.Exists(_root))
                return;
            foreach (string path in Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(path, FileAttributes.Normal); } catch { }
            }

            Directory.Delete(_root, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void Read_OrMode_KeepsANameThatMatchesEitherWord()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("book notes");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll, SearchMatchMode.Or);

        Assert.Contains(rows, row => row.Name.Equals("Book1.xlsx", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, row => row.Name.Equals("notes.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => row.Name.Equals("secret.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Read_AndMode_RequiresEveryWord()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("book notes");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);

        Assert.Empty(rows);
    }

    [Fact]
    public void Read_FindsTheVisibleFile_AndNotAFileInsideASubfolder()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("book");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);

        Assert.Contains(rows, row => row.Name.Equals("Book1.xlsx", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => row.Name.Equals("notes.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => row.Name.Equals("secret.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Read_FolderWord_ListsOnlyFolders()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("folder:");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);

        Assert.Contains(rows, row => row.IsFolder && row.Name.Equals("inner", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, row => row.IsFolder && row.Name.Equals("tally-notes", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => !row.IsFolder);
    }

    [Fact]
    public void Read_WildcardWord_AddsNothing()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("book*");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);
        Assert.Empty(rows);
    }

    [Fact]
    public void Read_TypeGroup_KeepsMatchingFilesAndFolders()
    {
        var type = DialogFileTypeFilter.FromQueryGroup("<ext:xlsx|folder:>");
        ParsedSearch parsed = EverythingQueryBuilder.Parse("o");
        var rows = DirectFolderListing.Read(_root, parsed, type);

        Assert.Contains(rows, row => row.Name.Equals("Book1.xlsx", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, row => row.IsFolder && row.Name.Equals("tally-notes", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => row.Name.Equals("notes.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Read_FolderPicker_KeepsFoldersAndDropsFiles()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("o");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.FoldersOnly);

        Assert.Contains(rows, row => row.IsFolder && row.Name.Equals("tally-notes", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => !row.IsFolder);
    }

    [Fact]
    public void Read_SkipsHiddenItems_KeepsASystemOnlyFolder()
    {
        string hiddenFolder = Path.Combine(_root, "memo-notes");
        Directory.CreateDirectory(hiddenFolder);
        File.SetAttributes(hiddenFolder, FileAttributes.Directory | FileAttributes.Hidden);

        string hiddenFile = Path.Combine(_root, "minutes-private.txt");
        File.WriteAllText(hiddenFile, "h");
        File.SetAttributes(hiddenFile, FileAttributes.Hidden | FileAttributes.Archive);

        string link = Path.Combine(_root, "My Music");
        Directory.CreateDirectory(link);
        File.SetAttributes(link, FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);

        string systemOnly = Path.Combine(_root, "minutes");
        Directory.CreateDirectory(systemOnly);
        File.SetAttributes(systemOnly, FileAttributes.Directory | FileAttributes.System);

        ParsedSearch parsed = EverythingQueryBuilder.Parse("m");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);

        Assert.DoesNotContain(rows, row => row.Name.Equals("My Music", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => row.Name.Equals("memo-notes", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(rows, row => row.Name.Equals("minutes-private.txt", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, row => row.Name.Equals("minutes", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(0x2416u, true)]
    [InlineData(0x2u, true)]
    [InlineData(0x10u, false)]
    [InlineData(0x14u, false)]
    public void IsHiddenResult_UsesTheAttributeValue(uint sdkAttributes, bool hidden)
    {
        Assert.Equal(hidden, DirectFolderListing.IsHiddenResult(sdkAttributes, null));
    }

    [Fact]
    public void IsHiddenResult_ZeroAttributes_ReadsThePath()
    {
        string hidden = Path.Combine(_root, "kept-aside.txt");
        File.WriteAllText(hidden, "h");
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.Archive);

        string visible = Path.Combine(_root, "Book1.xlsx");

        Assert.True(DirectFolderListing.IsHiddenResult(0, hidden));
        Assert.False(DirectFolderListing.IsHiddenResult(0, visible));
        Assert.False(DirectFolderListing.IsHiddenResult(0, Path.Combine(_root, "missing.txt")));
        Assert.False(DirectFolderListing.IsHiddenResult(0, null));
    }

    [Fact]
    public void Merge_KeepsTheExistingRow_AndAddsTheMissingOne()
    {
        var into = new List<SearchResult>
        {
            new("Book1.xlsx", Path.Combine(_root, "Book1.xlsx"), false),
        };
        var disk = new List<SearchResult>
        {
            new("book1.xlsx", Path.Combine(_root, "Book1.xlsx"), false),
            new("notes.txt", Path.Combine(_root, "notes.txt"), false),
        };

        DirectFolderListing.Merge(into, disk);

        Assert.Equal(2, into.Count);
        Assert.Equal("Book1.xlsx", into[0].Name);
        Assert.Equal("notes.txt", into[1].Name);
    }
}
