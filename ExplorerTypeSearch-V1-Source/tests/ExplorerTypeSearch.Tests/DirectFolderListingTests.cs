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
        try { Directory.Delete(_root, recursive: true); } catch { }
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
    public void Read_SkipsProtectedSystemLink_KeepsAHiddenFolder()
    {
        string hidden = Path.Combine(_root, "memo-notes");
        Directory.CreateDirectory(hidden);
        File.SetAttributes(hidden, FileAttributes.Directory | FileAttributes.Hidden);

        string link = Path.Combine(_root, "My Music");
        Directory.CreateDirectory(link);
        File.SetAttributes(link, FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);

        ParsedSearch parsed = EverythingQueryBuilder.Parse("m");
        var rows = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);

        Assert.DoesNotContain(rows, row => row.Name.Equals("My Music", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, row => row.Name.Equals("memo-notes", StringComparison.OrdinalIgnoreCase));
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
