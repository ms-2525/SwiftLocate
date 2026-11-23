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
    public void AnswersWholeQuery_OnlyWhenTheReadIsTheWholeAnswer()
    {
        var rows = new[] { new SearchResult("notes.txt", Path.Combine(_root, "notes.txt"), false) };

        // A plain word in a folder that was walked: every match is a direct
        // child, so the read is complete — including when it matched nothing.
        Assert.True(DirectFolderListing.AnswersWholeQuery(
            rows, EverythingQueryBuilder.Parse("notes"), readable: true));
        Assert.True(DirectFolderListing.AnswersWholeQuery(
            Array.Empty<SearchResult>(), EverythingQueryBuilder.Parse("nothing-here"), readable: true));

        // A kind word alone lists every item of that kind — all direct children.
        Assert.True(DirectFolderListing.AnswersWholeQuery(
            rows, EverythingQueryBuilder.Parse("file:"), readable: true));

        // A wildcard is Everything's: the read adds nothing, so it is not the answer.
        Assert.False(DirectFolderListing.AnswersWholeQuery(
            rows, EverythingQueryBuilder.Parse("notes*"), readable: true));
        Assert.False(DirectFolderListing.AnswersWholeQuery(
            rows, EverythingQueryBuilder.Parse("no?es"), readable: true));

        // An unreadable folder has no answer of its own: the engine stays the
        // fail-soft second source, whether rows were read or not.
        Assert.False(DirectFolderListing.AnswersWholeQuery(
            rows, EverythingQueryBuilder.Parse("notes"), readable: false));
        Assert.False(DirectFolderListing.AnswersWholeQuery(
            null, EverythingQueryBuilder.Parse("notes"), readable: false));

        // Both kind words list nothing; the engine is never the answer either.
        Assert.False(DirectFolderListing.AnswersWholeQuery(
            rows, EverythingQueryBuilder.Parse("file: folder:"), readable: true));
    }

    [Fact]
    public void Read_ReportsAPartialWalkAsNotReadable()
    {
        ParsedSearch parsed = EverythingQueryBuilder.Parse("notes");
        var read = DirectFolderListing.ReadFolder(_root, parsed, DialogFileTypeFilter.ShowAll);
        Assert.True(read.Complete);
        Assert.Contains(read.Rows, row => row.Name.Equals("notes.txt", StringComparison.OrdinalIgnoreCase));

        // A folder that does not exist can never be the whole answer.
        var missing = DirectFolderListing.ReadFolder(
            Path.Combine(_root, "gone-" + Guid.NewGuid().ToString("N")),
            parsed, DialogFileTypeFilter.ShowAll);
        Assert.Empty(missing.Rows);
        Assert.False(missing.Complete);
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
    public void Read_ShowHidden_KeepsTheHiddenFolder()
    {
        // Owner requirement 2026-11-22: C:\Users\<name>\AppData is marked
        // Hidden by Windows, so Global Search needs a way to list it.
        string hiddenFolder = Path.Combine(_root, "AppData");
        Directory.CreateDirectory(hiddenFolder);
        File.SetAttributes(hiddenFolder, FileAttributes.Directory | FileAttributes.Hidden);

        ParsedSearch parsed = EverythingQueryBuilder.Parse("appd");

        var normal = DirectFolderListing.Read(_root, parsed, DialogFileTypeFilter.ShowAll);
        Assert.DoesNotContain(normal, row => row.Name == "AppData");

        var shown = DirectFolderListing.Read(
            _root, parsed, DialogFileTypeFilter.ShowAll, showHidden: true);
        Assert.Contains(shown, row => row.Name == "AppData");
    }

    [Fact]
    public void KeepVisible_ShowHidden_KeepsTheHiddenRow()
    {
        string hidden = Path.Combine(_root, "AppData");
        Directory.CreateDirectory(hidden);
        File.SetAttributes(hidden, FileAttributes.Directory | FileAttributes.Hidden);

        var ranked = new List<SearchResult>
        {
            new("AppData", hidden, IsFolder: true),
        };

        Assert.Empty(DirectFolderListing.KeepVisible(ranked, 5));
        Assert.Single(DirectFolderListing.KeepVisible(ranked, 5, showHidden: true));
    }

    [Fact]
    public void KeepVisible_ShowHidden_MarksTheKeptRow()
    {
        // Owner request 2026-11-23: the view paints a closed eye from the row's
        // own IsHidden answer, so KeepVisible must CARRY the result of the
        // attribute read it already performs rather than dropping it.
        string hidden = Path.Combine(_root, "AppData");
        Directory.CreateDirectory(hidden);
        File.SetAttributes(hidden, FileAttributes.Directory | FileAttributes.Hidden);

        var ranked = new List<SearchResult>
        {
            new("AppData", hidden, IsFolder: true),
        };

        SearchResult kept = Assert.Single(
            DirectFolderListing.KeepVisible(ranked, 5, showHidden: true));
        Assert.True(kept.IsHidden);

        // An ordinary row is passed through as the very same instance: the
        // property is the only per-row change, so nothing else may be copied.
        var plain = new List<SearchResult>
        {
            new("live.txt", Path.Combine(_root, "live.txt"), false),
        };
        Assert.Same(plain, DirectFolderListing.KeepVisible(plain, 5));
        Assert.False(DirectFolderListing.KeepVisible(plain, 5)[0].IsHidden);
    }

    [Fact]
    public void Read_ShowHidden_CarriesTheHiddenFlagToTheRow()
    {
        // The folder read already has the attributes in hand, so the row it
        // builds must say so; a hidden row must never look ordinary.
        string hiddenFolder = Path.Combine(_root, "AppData");
        Directory.CreateDirectory(hiddenFolder);
        File.SetAttributes(hiddenFolder, FileAttributes.Directory | FileAttributes.Hidden);

        ParsedSearch parsed = EverythingQueryBuilder.Parse("appd");

        SearchResult row = Assert.Single(DirectFolderListing.Read(
            _root, parsed, DialogFileTypeFilter.ShowAll, showHidden: true),
            r => r.Name == "AppData");
        Assert.True(row.IsHidden);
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
    public void KeepVisible_DropsAHiddenRow_AndBackfillsFromTheNextOne()
    {
        // The wide candidate query no longer asks the engine for attributes
        // (that request costs ~85 µs per row), so hidden rows are dropped from
        // the ranked SHORTLIST instead — and a hidden row must never take a
        // visible row's slot.
        string hidden = Path.Combine(_root, "kept-aside.txt");
        File.WriteAllText(hidden, "h");
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.Archive);
        string visible = Path.Combine(_root, "notes.txt");

        var ranked = new List<SearchResult>
        {
            new("kept-aside.txt", hidden, false),
            new("notes.txt", visible, false),
        };

        var kept = DirectFolderListing.KeepVisible(ranked, 1);

        SearchResult row = Assert.Single(kept);
        Assert.Equal(visible, row.FullPath);
    }

    [Fact]
    public void KeepVisible_NoHiddenRow_ReturnsTheCallersOwnList()
    {
        var ranked = new List<SearchResult>
        {
            new("Book1.xlsx", Path.Combine(_root, "Book1.xlsx"), false),
            new("notes.txt", Path.Combine(_root, "notes.txt"), false),
        };

        Assert.Same(ranked, DirectFolderListing.KeepVisible(ranked, 5));
    }

    [Fact]
    public void KeepVisible_RespectsTheCap_AndKeepsAnUnreadablePath()
    {
        var ranked = new List<SearchResult>();
        for (int i = 0; i < 5; i++)
            ranked.Add(new SearchResult($"r{i}.txt", Path.Combine(_root, $"r{i}.txt"), false));

        Assert.Equal(2, DirectFolderListing.KeepVisible(ranked, 2).Count);
        Assert.Single(DirectFolderListing.KeepVisible(ranked, 1));
        Assert.Empty(DirectFolderListing.KeepVisible(null, 3));
        Assert.Empty(DirectFolderListing.KeepVisible(ranked, 0));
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
