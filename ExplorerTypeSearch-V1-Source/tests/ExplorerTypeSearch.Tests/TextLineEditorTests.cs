using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The shared text line: caret movement, selection, and edits. Every text
/// box (search, folder-panel filter, favourites) uses this and nothing else.
/// </summary>
public sealed class TextLineEditorTests
{
    [Fact]
    public void FromEnd_CaretSitsAfterTheText()
    {
        var line = TextLineEditor.FromEnd("gst");

        Assert.Equal("gst", line.Text);
        Assert.Equal(3, line.Caret);
        Assert.False(line.HasSelection);
    }

    [Theory]
    [InlineData("gst", 3, TextCaretMove.Left, false, 2, 0)]
    [InlineData("gst", 0, TextCaretMove.Left, false, 0, 0)]
    [InlineData("gst", 1, TextCaretMove.Right, false, 2, 0)]
    [InlineData("gst", 3, TextCaretMove.Right, false, 3, 0)]
    [InlineData("gst", 2, TextCaretMove.Home, false, 0, 0)]
    [InlineData("gst", 1, TextCaretMove.End, false, 3, 0)]
    [InlineData("gst", 1, TextCaretMove.Right, true, 2, 1)]
    [InlineData("annual report", 13, TextCaretMove.WordLeft, false, 7, 0)]
    [InlineData("annual report", 0, TextCaretMove.WordRight, false, 7, 0)]
    public void Move_PlacesTheCaret(
        string text, int caret, TextCaretMove move, bool extend, int expectedCaret, int expectedSelection)
    {
        var line = new TextLineEditor(text, caret, caret).Move(move, extend);

        Assert.Equal(text, line.Text);
        Assert.Equal(expectedCaret, line.Caret);
        Assert.Equal(expectedSelection, line.SelectionLength);
    }

    [Fact]
    public void Insert_ReplacesASelection_AndLandsAfterTheNewText()
    {
        var line = new TextLineEditor("goat", 1, 3).Insert('u');

        Assert.Equal("gut", line.Text);
        Assert.Equal(2, line.Caret);
        Assert.False(line.HasSelection);
    }

    [Fact]
    public void Backspace_DeletesTheCharacterBeforeTheCaret()
    {
        var line = new TextLineEditor("gst", 2, 2).Backspace();

        Assert.Equal("gt", line.Text);
        Assert.Equal(1, line.Caret);
    }

    [Fact]
    public void Backspace_AtTheStart_ChangesNothing()
    {
        var line = new TextLineEditor("gst", 0, 0).Backspace();

        Assert.Equal("gst", line.Text);
        Assert.Equal(0, line.Caret);
    }

    [Fact]
    public void Delete_RemovesTheCharacterAfterTheCaret()
    {
        var line = new TextLineEditor("gst", 1, 1).Delete();

        Assert.Equal("gt", line.Text);
        Assert.Equal(1, line.Caret);
    }

    [Fact]
    public void Delete_AtTheEnd_ChangesNothing()
    {
        var line = TextLineEditor.FromEnd("gst").Delete();

        Assert.Equal("gst", line.Text);
        Assert.Equal(3, line.Caret);
    }

    [Fact]
    public void Backspace_WithASelection_RemovesTheSelection()
    {
        var line = new TextLineEditor("goat", 1, 3).Backspace();

        Assert.Equal("gt", line.Text);
        Assert.Equal(1, line.Caret);
        Assert.False(line.HasSelection);
    }

    [Fact]
    public void DeleteWordBackward_DropsTheWordLeftOfTheCaret()
    {
        var line = TextLineEditor.FromEnd("annual report").DeleteWordBackward();

        Assert.Equal("annual ", line.Text);
        Assert.Equal("annual ".Length, line.Caret);
    }

    [Fact]
    public void DeleteWordForward_DropsTheWordAndTheSpacesAfterIt()
    {
        var line = new TextLineEditor("annual report", 0, 0).DeleteWordForward();

        Assert.Equal("report", line.Text);
        Assert.Equal(0, line.Caret);
    }

    [Fact]
    public void SelectAll_ThenInsert_ReplacesTheWholeLine()
    {
        var line = TextLineEditor.FromEnd("gst").SelectAll().Insert('a');

        Assert.Equal("a", line.Text);
        Assert.Equal(1, line.Caret);
    }

    [Fact]
    public void EmptyLine_MovesAndDeletes_StayEmpty()
    {
        var line = TextLineEditor.Empty
            .Move(TextCaretMove.End, false)
            .Backspace()
            .Delete()
            .SelectAll();

        Assert.Equal(string.Empty, line.Text);
        Assert.Equal(0, line.Caret);
    }
}
