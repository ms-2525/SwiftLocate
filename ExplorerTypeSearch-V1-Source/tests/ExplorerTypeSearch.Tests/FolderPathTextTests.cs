using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the two folder-path display forms: the whole display text and the
/// per-part form Global Search uses so one split can still highlight and wrap.
/// </summary>
public sealed class FolderPathTextTests
{
    [Fact]
    public void WithBreaks_InsertsABreakAfterEachSeparator_WithoutChangingCharacters()
    {
        string shown = FolderPathText.WithBreaks(@"D:\Work\GST Returns");

        Assert.Equal("D:\\\u200BWork\\\u200BGST Returns", shown);
        Assert.Equal(@"D:\Work\GST Returns", shown.Replace("\u200B", string.Empty));
    }

    [Fact]
    public void ForDisplay_TrimsOnce_ThenInsertsTheSameBreaks()
    {
        Assert.Equal(
            FolderPathText.WithBreaks(@"D:\Work\GST Returns"),
            FolderPathText.ForDisplay("  D:\\Work\\GST Returns  "));
    }

    [Fact]
    public void PartsRejoinToTheWholeDisplayText()
    {
        // Global Search splits the RAW path for highlighting, then adds break
        // points per part; the rejoined text must equal the normal display.
        IReadOnlyList<MatchHighlighter.NamePart> parts =
            MatchHighlighter.MultiSplit(@"D:\Work\GST Returns\Notices", ["gst", "returns"]);
        string rejoined = string.Concat(
            parts.Select(part => FolderPathText.WithBreaks(part.Text)));

        Assert.Equal(
            FolderPathText.ForDisplay(@"D:\Work\GST Returns\Notices"),
            rejoined);
    }

    [Fact]
    public void BlankInput_StaysEmpty()
    {
        Assert.Equal(string.Empty, FolderPathText.WithBreaks(null));
        Assert.Equal(string.Empty, FolderPathText.WithBreaks(""));
        Assert.Equal(string.Empty, FolderPathText.ForDisplay("   "));
    }

    [Fact]
    public void MayWrap_OnlyAPathThatCouldOverflowItsLineNeedsBreaks()
    {
        string path = @"C:\Users\someone\OneDrive\Documents\Clients\FY 2025-26\report.xlsx"; // 66 chars

        // 66 x 0.7 em x 12 = 554 DIP: fits a wide line, overflows a narrow one.
        Assert.False(FolderPathText.MayWrap(path, 1200, 12));
        Assert.True(FolderPathText.MayWrap(path, 500, 12));
        // Unknown width keeps the old behaviour: always break.
        Assert.True(FolderPathText.MayWrap(path, 0, 12));
        Assert.True(FolderPathText.MayWrap(path, double.NaN, 12));
        // A non-ASCII name may fall back to a wider font, so it counts wider.
        Assert.True(FolderPathText.MayWrap(new string('क', 40), 500, 12));
        Assert.False(FolderPathText.MayWrap(new string('k', 40), 500, 12));
        Assert.False(FolderPathText.MayWrap(null, 500, 12));
    }
}
