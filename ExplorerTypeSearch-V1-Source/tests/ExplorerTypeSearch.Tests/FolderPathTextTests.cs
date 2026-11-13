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
}
