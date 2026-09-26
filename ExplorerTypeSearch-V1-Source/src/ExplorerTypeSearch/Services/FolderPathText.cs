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
        string path = folder.Trim();
        var sb = new StringBuilder(path.Length + 8);
        foreach (char c in path)
        {
            sb.Append(c);
            if (c is '\\' or '/')
                sb.Append(Break);
        }
        return sb.ToString();
    }
}
