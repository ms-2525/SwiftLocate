namespace ExplorerTypeSearch.Services;

/// <summary>Where a text caret moves. One line, so Home and Ctrl+Home match.</summary>
public enum TextCaretMove
{
    Left = 1,
    Right = 2,
    Home = 3,
    End = 4,
    WordLeft = 5,
    WordRight = 6,
}

/// <summary>
/// One line of text plus the caret and selection. Shared by the search
/// query, the folder-panel filter, and the add-favourite box. Immutable:
/// every edit returns the next line. The caret is always inside the text.
/// A selection runs from <see cref="Anchor"/> to <see cref="Caret"/>.
/// </summary>
public readonly record struct TextLineEditor
{
    public TextLineEditor(string? text, int caret, int anchor)
    {
        Text = text ?? string.Empty;
        Caret = Math.Clamp(caret, 0, Text.Length);
        Anchor = Math.Clamp(anchor, 0, Text.Length);
    }

    public string Text { get; }

    public int Caret { get; }

    public int Anchor { get; }

    public static TextLineEditor Empty { get; } = new(string.Empty, 0, 0);

    public int SelectionStart => Math.Min(Caret, Anchor);

    public int SelectionLength => Math.Abs(Caret - Anchor);

    public bool HasSelection => Caret != Anchor;

    /// <summary>Caret at the end, nothing selected. Typing so far works this way.</summary>
    public static TextLineEditor FromEnd(string? text)
    {
        string value = text ?? string.Empty;
        return new TextLineEditor(value, value.Length, value.Length);
    }

    public TextLineEditor Insert(char ch) => Insert(ch.ToString());

    public TextLineEditor Insert(string? value)
    {
        value ??= string.Empty;
        int start = SelectionStart;
        string next = Text.Remove(start, SelectionLength).Insert(start, value);
        int at = start + value.Length;
        return new TextLineEditor(next, at, at);
    }

    public TextLineEditor Backspace()
    {
        if (HasSelection)
            return DeleteSelection();
        if (Caret == 0)
            return this;
        return new TextLineEditor(Text.Remove(Caret - 1, 1), Caret - 1, Caret - 1);
    }

    public TextLineEditor Delete()
    {
        if (HasSelection)
            return DeleteSelection();
        if (Caret >= Text.Length)
            return this;
        return new TextLineEditor(Text.Remove(Caret, 1), Caret, Caret);
    }

    public TextLineEditor DeleteWordBackward() =>
        HasSelection ? DeleteSelection() : DeleteRange(WordLeft(Text, Caret), Caret);

    public TextLineEditor DeleteWordForward() =>
        HasSelection ? DeleteSelection() : DeleteRange(Caret, WordRight(Text, Caret));

    public TextLineEditor Move(TextCaretMove move, bool extend)
    {
        int next = move switch
        {
            TextCaretMove.Left => Math.Max(0, Caret - 1),
            TextCaretMove.Right => Math.Min(Text.Length, Caret + 1),
            TextCaretMove.Home => 0,
            TextCaretMove.End => Text.Length,
            TextCaretMove.WordLeft => WordLeft(Text, Caret),
            TextCaretMove.WordRight => WordRight(Text, Caret),
            _ => Caret,
        };
        return new TextLineEditor(Text, next, extend ? Anchor : next);
    }

    public TextLineEditor SelectAll() =>
        Text.Length == 0 ? this : new TextLineEditor(Text, Text.Length, 0);

    public TextLineEditor Collapse() => new(Text, Caret, Caret);

    private TextLineEditor DeleteSelection() => DeleteRange(SelectionStart, SelectionStart + SelectionLength);

    private TextLineEditor DeleteRange(int start, int end)
    {
        if (end < start)
            (start, end) = (end, start);
        start = Math.Clamp(start, 0, Text.Length);
        end = Math.Clamp(end, 0, Text.Length);
        if (start == end)
            return new TextLineEditor(Text, start, start);
        return new TextLineEditor(Text.Remove(start, end - start), start, start);
    }

    /// <summary>Start of the word the caret is in, or the previous word.</summary>
    public static int WordLeft(string text, int caret)
    {
        int i = Math.Clamp(caret, 0, text.Length);
        if (i > 0 && char.IsWhiteSpace(text[i - 1]))
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1]))
                i--;
        }
        while (i > 0 && !char.IsWhiteSpace(text[i - 1]))
            i--;
        return i;
    }

    /// <summary>Start of the next word, after the spaces that follow this one.</summary>
    public static int WordRight(string text, int caret)
    {
        int i = Math.Clamp(caret, 0, text.Length);
        while (i < text.Length && !char.IsWhiteSpace(text[i]))
            i++;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
            i++;
        return i;
    }
}
