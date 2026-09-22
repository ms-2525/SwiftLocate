using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Moving onto a deeper result selects the first folder under the open
/// folder. A file in this folder still selects itself.
/// </summary>
public sealed class SubfolderMirrorTests
{
    private const string Folder = @"C:\Project";

    [Theory]
    [InlineData(@"C:\Project\notes.txt", "", @"C:\Project\notes.txt")]
    [InlineData(@"C:\Project\DOC\BRD.docx", @"DOC\", @"C:\Project\DOC")]
    [InlineData(@"C:\Project\DOC\Final-DOC\BRD.docx", @"DOC\Final-DOC\", @"C:\Project\DOC")]
    [InlineData(@"C:\Project\DOC\Final-DOC\More\BRD.docx", @"DOC\Final-DOC\More\", @"C:\Project\DOC")]
    [InlineData(@"C:\Project\DOC\BRD.docx", "DOC", @"C:\Project\DOC")]
    [InlineData(@"C:\Project\DOC\BRD.docx", "DOC/Final-DOC/", @"C:\Project\DOC")]
    [InlineData(@"C:/Project/DOC/Final-DOC/BRD.docx", @"DOC\Final-DOC\", @"C:\Project\DOC")]
    [InlineData(@"C:\Project\दस्तावेज़\BRD.docx", @"दस्तावेज़\", @"C:\Project\दस्तावेज़")]
    public void DeeperRow_SelectsTheFirstSubfolder(string fullPath, string relative, string expected)
    {
        var row = new SearchResult("BRD.docx", fullPath, false) { RelativeDir = relative };

        Assert.Equal(expected, SubfolderMirror.Target(Folder, row));
    }

    [Fact]
    public void OpenFolder_TrailingSlash_StillSelectsTheFirstSubfolder()
    {
        var row = new SearchResult("BRD.docx", Folder + @"\DOC\Final-DOC\BRD.docx", false)
        {
            RelativeDir = @"DOC\Final-DOC\"
        };

        Assert.Equal(Folder + @"\DOC", SubfolderMirror.Target(Folder + @"\", row));
    }

    [Fact]
    public void FolderName_Case_DoesNotChangeTheChosenFolder()
    {
        var row = new SearchResult("BRD.docx", @"c:\project\DOC\BRD.docx", false)
        {
            RelativeDir = @"DOC\"
        };

        Assert.Equal(@"c:\project\DOC", SubfolderMirror.Target(@"c:\project", row));
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"..\")]
    [InlineData(@".\")]
    [InlineData(@"\")]
    [InlineData(@"DOC|bad\")]
    public void UnsafeOrEmptyExtraPath_KeepsTheFileItself(string relative)
    {
        string full = Folder + @"\DOC\BRD.docx";
        var row = new SearchResult("BRD.docx", full, false) { RelativeDir = relative };

        Assert.Equal(full, SubfolderMirror.Target(Folder, row));
    }

    [Fact]
    public void ExtraPath_ThatDoesNotMatchTheFile_KeepsTheFileItself()
    {
        var row = new SearchResult("BRD.docx", Folder + @"\OTHER\BRD.docx", false)
        {
            RelativeDir = @"DOC\"
        };

        Assert.Equal(Folder + @"\OTHER\BRD.docx", SubfolderMirror.Target(Folder, row));
    }

    [Fact]
    public void ResultThatIsTheSubfolder_SelectsThatFolder()
    {
        var row = new SearchResult("DOC", Folder + @"\DOC", true) { RelativeDir = @"DOC\" };

        Assert.Equal(Folder + @"\DOC", SubfolderMirror.Target(Folder, row));
    }

    [Fact]
    public void SlashesOnly_OpenFolder_KeepsTheFileItself()
    {
        var row = new SearchResult("BRD.docx", Folder + @"\DOC\BRD.docx", false)
        {
            RelativeDir = @"DOC\"
        };

        Assert.Equal(row.FullPath, SubfolderMirror.Target(@"\\\", row));
    }

    [Fact]
    public void MissingOpenFolder_KeepsTheFileItself()
    {
        var row = new SearchResult("BRD.docx", Folder + @"\DOC\BRD.docx", false)
        {
            RelativeDir = @"DOC\"
        };

        Assert.Equal(row.FullPath, SubfolderMirror.Target(null, row));
        Assert.Equal(row.FullPath, SubfolderMirror.Target("", row));
    }

    [Fact]
    public void EmptyFilePath_StaysEmpty()
    {
        var row = new SearchResult("", "", false) { RelativeDir = @"DOC\" };

        Assert.Equal("", SubfolderMirror.Target(Folder, row));
    }

    [Fact]
    public void NullResult_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => SubfolderMirror.Target(Folder, null!));
    }
}
