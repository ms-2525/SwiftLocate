using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Which item File Explorer should select for the highlighted result.
/// A direct child selects itself. A deeper file selects the first folder
/// under the open folder, so both <c>DOC\BRD</c> and
/// <c>DOC\Final-DOC\BRD</c> select <c>DOC</c>. The window stays put.
/// </summary>
public static class SubfolderMirror
{
    public static string Target(string? folder, SearchResult selected)
    {
        if (selected is null)
            throw new ArgumentNullException(nameof(selected));
        if (string.IsNullOrEmpty(selected.FullPath)
            || string.IsNullOrEmpty(folder)
            || string.IsNullOrEmpty(selected.RelativeDir))
            return selected.FullPath ?? "";

        string relative = selected.RelativeDir.Replace('/', '\\').Trim('\\');
        int cut = relative.IndexOf('\\');
        string first = cut < 0 ? relative : relative.Substring(0, cut);
        if (!IsSafeSegment(first))
            return selected.FullPath;

        string root = folder.Replace('/', '\\').TrimEnd('\\');
        if (root.Length == 0)
            return selected.FullPath;
        string child = root + "\\" + first;
        string full = selected.FullPath.Replace('/', '\\');
        if (full.StartsWith(child + "\\", StringComparison.OrdinalIgnoreCase)
            || string.Equals(full.TrimEnd('\\'), child, StringComparison.OrdinalIgnoreCase))
            return child;
        return selected.FullPath;
    }

    private static bool IsSafeSegment(string segment)
    {
        if (segment.Length == 0 || segment == "." || segment == "..")
            return false;
        return segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }
}
