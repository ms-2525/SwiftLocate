using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

public sealed class DialogFileTypeFilterTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("All files")]
    [InlineData("All Files (*.*)")]
    [InlineData("All Files (*)")]
    [InlineData("Files ()")]
    [InlineData("Custom (report*)")]
    [InlineData("Mixed (*.pdf;report*)")]
    [InlineData("Odd (*.tar.gz)")]
    public void UnreadableOrAllFiles_ShowsEveryFile(string? caption)
    {
        var filter = DialogFileTypeFilter.Parse(caption);
        Assert.False(filter.Restricts);
        Assert.Null(filter.QueryGroup);
        Assert.Equal(string.Empty, filter.Key);
        Assert.True(filter.Allows("notes.docx", false));
        Assert.True(filter.Allows("readme", false));
        Assert.True(filter.Allows("Papers", true));
    }

    [Fact]
    public void OneExtension_KeepsThatFileAndEveryFolder()
    {
        var filter = DialogFileTypeFilter.Parse("PDF files (*.pdf)");
        Assert.True(filter.Restricts);
        Assert.Equal("<ext:pdf|folder:>", filter.QueryGroup);
        Assert.True(filter.Allows("Alpha.PDF", false));
        Assert.True(filter.Allows(@"C:\Work\Alpha.pdf", false));
        Assert.False(filter.Allows("Alpha.txt", false));
        Assert.False(filter.Allows("Alpha.pdf.bak", false));
        Assert.False(filter.Allows("readme", false));
        Assert.False(filter.Allows("Alpha.", false));
        Assert.True(filter.Allows("notes.docx", true));
    }

    [Fact]
    public void SeveralExtensions_AreSortedAndCaseInsensitive()
    {
        var filter = DialogFileTypeFilter.Parse("Word (*.DOC; *.docx)");
        Assert.Equal("<ext:doc;docx|folder:>", filter.QueryGroup);
        Assert.True(filter.Allows("a.doc", false));
        Assert.True(filter.Allows("a.DOCX", false));
        Assert.False(filter.Allows("a.pdf", false));
    }

    [Fact]
    public void LastParenthesisWins()
    {
        var filter = DialogFileTypeFilter.Parse("Note (draft) (*.txt)");
        Assert.Equal("<ext:txt|folder:>", filter.QueryGroup);
        Assert.True(filter.Allows("a.txt", false));
        Assert.False(filter.Allows("a.pdf", false));
    }

    [Fact]
    public void DigitExtension_IsKept()
    {
        var filter = DialogFileTypeFilter.Parse("Archives (*.7z)");
        Assert.Equal("<ext:7z|folder:>", filter.QueryGroup);
        Assert.True(filter.Allows("pack.7z", false));
    }

    [Fact]
    public void WildcardExtensionToken_IsAHonoredGlob()
    {
        var filter = DialogFileTypeFilter.Parse("Excel (*.xl*;*.xlsx)");
        Assert.True(filter.Restricts);
        Assert.Equal("<ext:xl*;xlsx|folder:>", filter.QueryGroup);
        Assert.True(filter.Allows("book.xlsx", false));
        Assert.True(filter.Allows("book.xlsb", false));
        Assert.True(filter.Allows("book.xl", false));
        Assert.False(filter.Allows("book.txt", false));
        Assert.False(filter.Allows("book", false));
        Assert.True(filter.Allows("papers", true));
    }

    // The exact caption Excel's Open dialog reports on this machine (read
    // live on 2026-10-11). The leading `*.xl*` wildcard used to fail the
    // whole caption closed to "show every file"; it must now restrict.
    [Fact]
    public void ExcelAllFilesCaption_KeepsExcelFilesAndDropsEverythingElse()
    {
        var filter = DialogFileTypeFilter.Parse(
            "All Excel Files (*.xl*;*.xlsx;*.xlsm;*.xlsb;*.xlam;*.xltx;*.xltm;" +
            "*.xls;*.xlt;*.htm;*.html;*.mht;*.mhtml;*.xml;*.xla;*.xlm;*.xlw;*.odc;*.ods)");
        Assert.True(filter.Restricts);
        Assert.Contains("xl*", filter.QueryGroup);
        Assert.True(filter.Allows("Tally Day Book.xlsb", false));
        Assert.True(filter.Allows("tally schedule.xlsx", false));
        Assert.True(filter.Allows("old.xls", false));
        Assert.True(filter.Allows("addin.xlam", false));
        Assert.False(filter.Allows("manual.pdf", false));
        Assert.False(filter.Allows("setup.exe", false));
        Assert.False(filter.Allows("bundle.rar", false));
        Assert.True(filter.Allows("Downloads", true));
    }

    [Fact]
    public void FromQueryGroup_RoundTripsAWildcardPattern()
    {
        var filter = DialogFileTypeFilter.FromQueryGroup("<ext:xl*;xlsx|folder:>");
        Assert.True(filter.Restricts);
        Assert.True(filter.Allows("a.xlsx", false));
        Assert.True(filter.Allows("a.xlsb", false));
        Assert.False(filter.Allows("a.pdf", false));
    }

    [Fact]
    public void OverlongWildcardToken_ShowsEveryFile()
    {
        var filter = DialogFileTypeFilter.Parse("Odd (*." + new string('a', 16) + "*)");
        Assert.False(filter.Restricts);
    }

    [Fact]
    public void ExtensionLongerThan16_ShowsEveryFile()
    {
        string ext = new string('a', 17);
        var filter = DialogFileTypeFilter.Parse("Odd (*." + ext + ")");
        Assert.False(filter.Restricts);
    }

    [Fact]
    public void ExtensionOfLength16_IsKept()
    {
        string ext = new string('b', 16);
        var filter = DialogFileTypeFilter.Parse("Odd (*." + ext + ")");
        Assert.Equal("<ext:" + ext + "|folder:>", filter.QueryGroup);
    }

    [Fact]
    public void MoreThan32Extensions_ShowsEveryFile()
    {
        var parts = new string[33];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = "*." + ((char)('a' + (i % 26))) + i.ToString("00");
        var filter = DialogFileTypeFilter.Parse("Many (" + string.Join(";", parts) + ")");
        Assert.False(filter.Restricts);
    }

    [Fact]
    public void Keep_DropsOtherFilesAndKeepsFolders()
    {
        var filter = DialogFileTypeFilter.Parse("PDF (*.pdf)");
        IReadOnlyList<SearchResult> rows = new[]
        {
            new SearchResult("alpha.pdf", @"C:\Work\alpha.pdf", false),
            new SearchResult("alpha.txt", @"C:\Work\alpha.txt", false),
            new SearchResult("papers", @"C:\Work\papers", true),
        };
        var kept = filter.Keep(rows);
        Assert.Equal(2, kept.Count);
        Assert.Contains(kept, row => row.Name == "alpha.pdf");
        Assert.Contains(kept, row => row.IsFolder);
        Assert.Same(rows, DialogFileTypeFilter.ShowAll.Keep(rows));
    }

    [Fact]
    public void FolderPicker_IsFoldersOnly_WhateverTheTypeBoxSays()
    {
        var filter = DialogFileTypeFilter.ForPicker(FileDialogKind.FolderPicker, "PDF files (*.pdf)");
        Assert.Same(DialogFileTypeFilter.FoldersOnly, filter);
        Assert.True(filter.Restricts);
        Assert.Equal("folder:", filter.QueryGroup);
        Assert.Equal("folder:", filter.Key);
        Assert.True(filter.Allows("Papers", true));
        Assert.False(filter.Allows("Alpha.pdf", false));
        Assert.False(filter.Allows("readme", false));
    }

    [Fact]
    public void FolderPicker_Keep_DropsEveryFile()
    {
        IReadOnlyList<SearchResult> rows = new[]
        {
            new SearchResult("alpha.pdf", @"C:\Work\alpha.pdf", false),
            new SearchResult("papers", @"C:\Work\papers", true),
        };
        var kept = DialogFileTypeFilter.FoldersOnly.Keep(rows);
        Assert.Single(kept);
        Assert.True(kept[0].IsFolder);
    }

    [Fact]
    public void OpenAndSaveAndUnknown_FollowTheCaption()
    {
        Assert.Equal(
            "<ext:pdf|folder:>",
            DialogFileTypeFilter.ForPicker(FileDialogKind.Open, "PDF files (*.pdf)").QueryGroup);
        Assert.False(DialogFileTypeFilter.ForPicker(FileDialogKind.Save, "All files (*.*)").Restricts);
        Assert.False(DialogFileTypeFilter.ForPicker(FileDialogKind.Unknown, null).Restricts);
    }

    [Fact]
    public void FromQueryGroup_FolderMacro_IsTheFoldersOnlyFilter()
    {
        var filter = DialogFileTypeFilter.FromQueryGroup("folder:");
        Assert.Same(DialogFileTypeFilter.FoldersOnly, filter);
        Assert.True(filter.Allows("Papers", true));
        Assert.False(filter.Allows("alpha.pdf", false));
    }

    [Fact]
    public void QueryBuilder_InsertsASafeGroupAndIgnoresAnythingElse()
    {
        string plain = EverythingQueryBuilder.Build(@"C:\Test\A", "invoice");
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" <ext:pdf|folder:> invoice",
            EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "<ext:pdf|folder:>"));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", null));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", ""));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "ext:pdf|folder:"));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "<ext:pdf|folder:> | c:\\"));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "<ext:PDF|folder:>"));
    }

    [Fact]
    public void QueryBuilder_KeepsAWildcardInTheGroup()
    {
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" <ext:xl*;xlsx|folder:> invoice",
            EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "<ext:xl*;xlsx|folder:>"));
    }

    [Fact]
    public void QueryBuilder_InsertsTheFolderMacroForAFolderPicker()
    {
        Assert.Equal(
            "parent:\"C:\\Test\\A\\\" folder: invoice",
            EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "folder:"));
        string plain = EverythingQueryBuilder.Build(@"C:\Test\A", "invoice");
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "folderx:"));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", " folder: "));
        Assert.Equal(plain, EverythingQueryBuilder.Build(@"C:\Test\A", "invoice", "folder: file:"));
    }

    [Theory]
    [InlineData(0, 0, 0, false)]
    [InlineData(5, 5, 9, true)]
    [InlineData(9, 5, 9, true)]
    [InlineData(7, 5, 9, false)]
    [InlineData(8, 5, 9, true)]
    [InlineData(3, 5, 9, true)]
    public void ClickTargets_OnlyTheTypeComboAndItsList(int hit, int combo, int list, bool expected)
    {
        bool isChild(IntPtr parent, IntPtr child) =>
            (parent == new IntPtr(combo) && child == new IntPtr(8))
            || (parent == new IntPtr(list) && child == new IntPtr(3));
        Assert.Equal(
            expected,
            DialogFileType.ClickTargets(new IntPtr(hit), new IntPtr(combo), new IntPtr(list), isChild));
    }

    [Theory]
    [InlineData("Excel workbook (*.xlsx)", true)]
    [InlineData("All files (*.*)", true)]
    [InlineData("PDF files (*.pdf)", true)]
    [InlineData("Budget.xlsx", false)]
    [InlineData("Note (draft)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TypeCaption_IsThePatternNotTheFileName(string? text, bool expected) =>
        Assert.Equal(expected, DialogFileType.IsTypeCaption(text));

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(@"C:\Work", "C:\\\u200BWork")]
    [InlineData(@"C:\Work\", "C:\\\u200BWork\\\u200B")]
    [InlineData(@"C:\My Documents\Tax", "C:\\\u200BMy Documents\\\u200BTax")]
    public void FolderPath_BreaksOnlyAfterASeparator(string? folder, string expected)
    {
        Assert.Equal(expected, FolderPathText.ForDisplay(folder));
    }
}
