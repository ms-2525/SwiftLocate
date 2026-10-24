using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Direct children of the open folder, read from the folder itself.
/// Everything's index can lag behind a folder the person is looking at
/// (new files, a monitor that has not caught up). A name that is in the
/// folder must still be found. Subfolders are not walked. A word with
/// <c>*</c> or <c>?</c> adds nothing — Everything owns those.
/// A hidden item is left out, including a file the person marked
/// hidden and the Documents links Windows hides (My Music, My Pictures,
/// and My Videos). An item that is only System stays listed.
/// Never throws.
/// </summary>
public static class DirectFolderListing
{
    public static List<SearchResult> Read(
        string folder, ParsedSearch parsed, DialogFileTypeFilter type,
        SearchMatchMode mode = SearchMatchMode.And)
    {
        var rows = new List<SearchResult>();
        if (!parsed.CanSearch || string.IsNullOrWhiteSpace(folder))
            return rows;
        type ??= DialogFileTypeFilter.ShowAll;
        foreach (string word in parsed.Words)
        {
            if (NameMatcher.ContainsWildcard(word))
                return rows;
        }

        DirectoryInfo dir;
        try
        {
            dir = new DirectoryInfo(folder);
            if (!dir.Exists)
                return rows;
        }
        catch (Exception ex) when (IsSkip(ex))
        {
            return rows;
        }

        try
        {
            foreach (FileSystemInfo info in dir.EnumerateFileSystemInfos())
            {
                SearchResult? row = TryRow(info, parsed, type, mode);
                if (row is not null)
                    rows.Add(row);
            }
        }
        catch (Exception ex) when (IsSkip(ex))
        {
            // A partial list is still the files we could read.
        }

        return rows;
    }

    /// <summary>
    /// Adds disk rows whose full path is not already in <paramref name="into"/>.
    /// Comparison ignores case. Existing rows stay in their original order.
    /// </summary>
    public static void Merge(List<SearchResult> into, IReadOnlyList<SearchResult> disk)
    {
        if (into is null)
            throw new ArgumentNullException(nameof(into));
        if (disk is null || disk.Count == 0)
            return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SearchResult row in into)
        {
            if (row is not null && !string.IsNullOrEmpty(row.FullPath))
                seen.Add(row.FullPath);
        }

        foreach (SearchResult row in disk)
        {
            if (row is null || string.IsNullOrEmpty(row.FullPath))
                continue;
            if (seen.Add(row.FullPath))
                into.Add(row);
        }
    }

    private static SearchResult? TryRow(
        FileSystemInfo info, ParsedSearch parsed, DialogFileTypeFilter type, SearchMatchMode mode)
    {
        bool isFolder;
        string name;
        string full;
        try
        {
            FileAttributes attributes = info.Attributes;
            if (IsHidden(attributes))
                return null;
            isFolder = (attributes & FileAttributes.Directory) != 0;
            name = info.Name;
            full = info.FullName;
        }
        catch (Exception ex) when (IsSkip(ex))
        {
            return null;
        }

        if (name.Length == 0 || full.Length == 0)
            return null;
        if (parsed.Kind == SearchKind.Folders && !isFolder)
            return null;
        if (parsed.Kind == SearchKind.Files && isFolder)
            return null;
        if (!type.Allows(name, isFolder))
            return null;
        if (!WordsMatch(name, parsed, mode))
            return null;

        return new SearchResult(name, full, isFolder);
    }

    /// <summary>
    /// AND, the default when a caller omits the mode, requires every word.
    /// OR requires one word. The orchestrator passes the saved mode.
    /// `EverythingSearchService` omits it and stays AND, because an any-word
    /// search asks once per word above this read. A kind-only query has no
    /// words and matches.
    /// </summary>
    private static bool WordsMatch(string name, ParsedSearch parsed, SearchMatchMode mode)
    {
        if (parsed.Words.Count == 0)
            return true;
        if (mode == SearchMatchMode.Or)
        {
            foreach (string word in parsed.Words)
            {
                if (NameMatcher.Matches(name, word))
                    return true;
            }
            return false;
        }

        foreach (string word in parsed.Words)
        {
            if (!NameMatcher.Matches(name, word))
                return false;
        }
        return true;
    }

    /// <summary>
    /// True when the item is hidden. <paramref name="sdkAttributes"/> is
    /// Everything's attribute value from the same query. Zero means that
    /// value was not supplied, so <paramref name="path"/> is read instead.
    /// An unreadable path is kept.
    /// </summary>
    public static bool IsHiddenResult(uint sdkAttributes, string? path)
    {
        if (sdkAttributes != 0)
            return IsHidden((FileAttributes)sdkAttributes);
        if (string.IsNullOrEmpty(path))
            return false;
        try
        {
            return IsHidden(File.GetAttributes(path));
        }
        catch (Exception ex) when (IsSkip(ex))
        {
            return false;
        }
    }

    public static bool IsHidden(FileAttributes attributes) =>
        (attributes & FileAttributes.Hidden) != 0;

    private static bool IsSkip(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
