using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Direct children of the open folder, read from the folder itself.
/// Everything's index can lag behind a folder the person is looking at
/// (new files, a monitor that has not caught up). A name that is in the
/// folder must still be found. Subfolders are not walked. A word with
/// <c>*</c> or <c>?</c> adds nothing — Everything owns those.
/// A protected operating-system item (Hidden and System together) is
/// left out. Documents uses that for the My Music, My Pictures, and
/// My Videos links, which the folder window does not show.
/// Never throws.
/// </summary>
public static class DirectFolderListing
{
    public static List<SearchResult> Read(string folder, ParsedSearch parsed, DialogFileTypeFilter type)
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
                SearchResult? row = TryRow(info, parsed, type);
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

    private static SearchResult? TryRow(FileSystemInfo info, ParsedSearch parsed, DialogFileTypeFilter type)
    {
        bool isFolder;
        string name;
        string full;
        try
        {
            FileAttributes attributes = info.Attributes;
            if (IsProtectedOperatingSystemItem(attributes))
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
        foreach (string word in parsed.Words)
        {
            if (!NameMatcher.Matches(name, word))
                return null;
        }

        return new SearchResult(name, full, isFolder);
    }

    // Explorer's "Hide protected operating system files" is on by default.
    // Those items carry both Hidden and System. A file that is only hidden
    // stays listed.
    private static bool IsProtectedOperatingSystemItem(FileAttributes attributes)
    {
        const FileAttributes both = FileAttributes.Hidden | FileAttributes.System;
        return (attributes & both) == both;
    }

    private static bool IsSkip(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
