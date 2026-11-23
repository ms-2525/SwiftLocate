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
    /// <summary>
    /// One folder read: the matching direct children, and whether the WHOLE
    /// folder could be walked. <see cref="Complete"/> is the input to
    /// <see cref="AnswersWholeQuery"/> — a folder read that finished is the
    /// whole answer for a wildcard-free query, so the engine need not be asked.
    /// </summary>
    public readonly record struct FolderRead(IReadOnlyList<SearchResult> Rows, bool Complete);

    public static List<SearchResult> Read(
        string folder, ParsedSearch parsed, DialogFileTypeFilter type,
        SearchMatchMode mode = SearchMatchMode.And, bool showHidden = false) =>
        ReadCore(folder, parsed, type, mode, showHidden, out _);

    /// <summary>
    /// The read, plus whether the WHOLE folder could be walked. False means
    /// the answer is incomplete — the folder is missing, unreadable, or the
    /// walk threw part-way — so a caller that has another source must still
    /// use it. A wildcard word is reported false as well: the read adds
    /// nothing for it by design (Everything owns glob), so it is not an
    /// answer to the query at all.
    /// <para>
    /// <paramref name="showHidden"/> keeps a Hidden item (Global Search's own
    /// opt-in, owner requirement 2026-11-22); the other surfaces leave it
    /// false.
    /// </para>
    /// </summary>
    public static FolderRead ReadFolder(
        string folder, ParsedSearch parsed, DialogFileTypeFilter type,
        SearchMatchMode mode = SearchMatchMode.And, bool showHidden = false)
    {
        List<SearchResult> rows = ReadCore(folder, parsed, type, mode, showHidden, out bool complete);
        return new FolderRead(rows, complete);
    }

    private static List<SearchResult> ReadCore(
        string folder, ParsedSearch parsed, DialogFileTypeFilter type,
        SearchMatchMode mode, bool showHidden, out bool complete)
    {
        complete = false;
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
                SearchResult? row = TryRow(info, parsed, type, mode, showHidden);
                if (row is not null)
                    rows.Add(row);
            }
            complete = true;
        }
        catch (Exception ex) when (IsSkip(ex))
        {
            // A partial list is still the files we could read — but it is not
            // the whole folder, so Complete stays false and the caller keeps
            // its second source.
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

    /// <summary>
    /// True when this folder read is the WHOLE answer to the query, so asking
    /// the engine as well can only add a phantom (a direct child deleted after
    /// the index was written) or a duplicate. Every row a direct search can
    /// match IS a direct child, which is exactly what <see cref="Read"/> just
    /// returned — so a readable folder that matched nothing is a real "no
    /// match", not a reason to ask again.
    /// <para>
    /// Never the whole answer: a word with <c>*</c>/<c>?</c> (Everything owns
    /// glob; the read adds nothing for it) and an UNREADABLE folder (the walk
    /// is incomplete or never happened, so the engine stays the fail-soft
    /// second source).
    /// </para>
    /// <para>
    /// Why this rule exists (measured 2026-11-16, Everything 1.4.1, 6.4M
    /// items): <c>parent:"&lt;folder&gt;\"</c> is a 250-500 ms full property
    /// scan on this engine, while the equivalent <c>path:</c> prefix answers
    /// in 46-90 ms. It was the most expensive thing a keystroke could trigger,
    /// paid for rows the folder read already had — including every keystroke
    /// of a name that does not exist yet.
    /// </para>
    /// </summary>
    public static bool AnswersWholeQuery(
        IReadOnlyList<SearchResult>? disk, ParsedSearch parsed, bool readable)
    {
        if (!readable || disk is null || !parsed.CanSearch || parsed.IsConflict)
            return false;
        foreach (string word in parsed.Words)
        {
            if (NameMatcher.ContainsWildcard(word))
                return false;
        }
        return true;
    }

    private static SearchResult? TryRow(
        FileSystemInfo info, ParsedSearch parsed, DialogFileTypeFilter type,
        SearchMatchMode mode, bool showHidden)
    {
        bool isFolder;
        string name;
        string full;
        bool hidden;
        try
        {
            FileAttributes attributes = info.Attributes;
            hidden = IsHidden(attributes);
            if (!showHidden && hidden)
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

        // The attributes were already read above, so carrying the answer to
        // the row costs nothing — the view needs it to mark the row.
        return new SearchResult(name, full, isFolder) { IsHidden = hidden };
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

    /// <summary>
    /// The first <paramref name="cap"/> rows of an already-ranked list that are
    /// not hidden, read from disk for that shortlist only. This is how a wide
    /// engine window stays affordable: the SDK charges ~85 µs per row for the
    /// attributes request, so the whole answer is fetched without it and only
    /// the few dozen rows that could be painted are asked about here. An
    /// unreadable path is kept (fail-open, exactly like
    /// <see cref="IsHiddenResult"/>).
    /// <para>
    /// <paramref name="showHidden"/> is Global Search's own opt-in (owner
    /// requirement 2026-11-22): true keeps a Hidden row, so a folder Windows
    /// marks Hidden — <c>C:\Users\&lt;name&gt;\AppData</c> — can be found. The
    /// Explorer popup and dialog searches leave it false and stay exactly as
    /// they were. Never throws.
    /// </para>
    /// <para>
    /// A kept row carries the answer in <see cref="SearchResult.IsHidden"/>, so
    /// the view can mark it without asking the disk a second time (owner
    /// request 2026-11-23). One read, one owner: this is the only place the
    /// shortlist's attributes are asked for. The caller's own list instance is
    /// still returned when nothing is hidden and nothing is dropped.
    /// </para>
    /// </summary>
    public static IReadOnlyList<SearchResult> KeepVisible(
        IReadOnlyList<SearchResult>? ranked, int cap, bool showHidden = false)
    {
        if (ranked is null || ranked.Count == 0 || cap <= 0)
            return Array.Empty<SearchResult>();
        if (!showHidden && ranked.Count <= cap && !AnyHidden(ranked, cap))
            return ranked;
        var kept = new List<SearchResult>(Math.Min(cap, ranked.Count));
        foreach (SearchResult row in ranked)
        {
            if (row is null)
                continue;
            bool hidden = IsHiddenResult(0, row.FullPath);
            if (hidden && !showHidden)
                continue;
            // Only a kept hidden row needs a new instance: that flag is the one
            // thing the two lists can disagree about, and every visible row is
            // passed through untouched.
            kept.Add(hidden ? row with { IsHidden = true } : row);
            if (kept.Count >= cap)
                break;
        }
        return kept;
    }

    /// <summary>
    /// True when any of the first <paramref name="cap"/> rows is hidden — the
    /// cheap check <see cref="KeepVisible"/> uses to return the caller's own
    /// list instance when nothing has to be dropped. Never throws.
    /// </summary>
    private static bool AnyHidden(IReadOnlyList<SearchResult> ranked, int cap)
    {
        for (int i = 0; i < ranked.Count && i < cap; i++)
        {
            SearchResult? row = ranked[i];
            if (row is not null && IsHiddenResult(0, row.FullPath))
                return true;
        }
        return false;
    }

    private static bool IsSkip(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
