using System.Text;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Display text for the folder path above a file-picker search box.
/// A zero-width space after each separator lets the line wrap on a long
/// path that has no ordinary spaces. The characters of the path are unchanged.
/// </summary>
public static class FolderPathText
{
    public const char Break = '\u200B';

    public static string ForDisplay(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return string.Empty;
        return WithBreaks(folder.Trim());
    }

    /// <summary>
    /// True when <paramref name="text"/> could be wider than one line of
    /// <paramref name="width"/> DIPs at <paramref name="fontSize"/>, so it may
    /// need the break points. A path that surely fits renders the same without
    /// them, and they are not free: each one pushes WPF off its fast text path
    /// (85 Global Search rows: 270-300 ms of layout with breaks, 90-100 ms
    /// without, measured 18/11/2026). The estimate is deliberately wide: the
    /// mono font is 0.6 em per ASCII character (Display mode can round it up
    /// to ~0.67 em at 100 %), and a fallback glyph for any other character is
    /// counted at 1.3 em. Unknown width means "may wrap" (the old behaviour).
    /// </summary>
    public static bool MayWrap(string? text, double width, double fontSize)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        if (!(width > 0) || !(fontSize > 0))
            return true;
        double ems = 0;
        foreach (char c in text)
            ems += c < 128 ? 0.7 : 1.3;
        return ems * fontSize > width;
    }

    /// <summary>
    /// Inserts the same break points without trimming or otherwise changing
    /// the characters, so highlighted parts rejoin into the display text.
    /// </summary>
    public static string WithBreaks(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        var sb = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            sb.Append(c);
            if (c is '\\' or '/')
                sb.Append(Break);
        }
        return sb.ToString();
    }
}
