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
