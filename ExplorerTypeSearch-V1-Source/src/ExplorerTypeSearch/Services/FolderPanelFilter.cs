namespace ExplorerTypeSearch.Services;

/// <summary>Panel section identity. Fixed order: Open, Favourites, History.</summary>
public enum FolderPanelSectionKind
{
    Open,
    Favourites,
    History,
}

/// <summary>
/// One visible folder row (full path; the view splits the name).
/// <see cref="Missing"/> is true for a favourite whose folder no longer
/// exists: it stays on screen so it can be managed, but it is flagged and
/// never opened (docs/Favourites-Logic.md §2 rule: "A dead pin still shows
/// Folder not found, Enter does nothing"). Always false for Open and History:
/// a missing History folder is not shown at all (owner decision 2026-11-14).
/// </summary>
public sealed record FolderPanelRow(
    string Path, FolderPanelSectionKind Kind, bool Missing = false);

/// <summary>
/// One visible section: header text plus its matching rows. Empty sections
/// are omitted by <see cref="FolderPanelFilter.Apply"/> (never returned),
/// except the Favourites header when the list is empty and nothing is being
/// filtered: the manage-favourites button must stay reachable
/// (<see cref="FolderPanelFilter.Apply"/>).
/// </summary>
public sealed record FolderPanelSection(
    FolderPanelSectionKind Kind,
    string Title,
    string HeaderText,
    IReadOnlyList<FolderPanelRow> Rows,
    bool ShowWhenEmpty = false);

/// <summary>Filter output: visible sections in fixed order plus the flat selection order.</summary>
public sealed record FolderPanelFilterResult(
    IReadOnlyList<FolderPanelSection> Sections,
    IReadOnlyList<FolderPanelRow> FlatRows,
    int VisibleCount);

/// <summary>
/// Pure panel filter: one query over all three sections. Matching is
/// case-insensitive contains over the full path via
/// <see cref="NameMatcher"/> (the one match owner — a word with
/// <c>*</c>/<c>?</c> matches everything there, and therefore here too).
/// A folder that qualifies for more than one section appears in each
/// (no cross-section dedupe, on purpose). Headers carry counts:
/// <c>N</c>, or <c>N of M</c> while filtering. Never throws.
/// </summary>
public static class FolderPanelFilter
{
    /// <summary>
    /// Display name for a row (last segment; drive roots keep the full
    /// path). Never throws.
    /// </summary>
    public static string NameOfPath(string? path)
    {
        try
        {
            string p = (path ?? string.Empty).Trim();
            if (p.Length == 0)
                return string.Empty;
            string s = p.TrimEnd(
                System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            if (s.Length == 0)
                return p;
            int cut = s.LastIndexOfAny(new[]
            {
                System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar,
            });
            // No separator left (a bare name, or a drive root like C:\ whose
            // only separator was trailing): show the path itself.
            if (cut < 0)
                return p.Trim();
            return s.Substring(cut + 1);
        }
        catch
        {
            return path ?? string.Empty;
        }
    }

    /// <summary>
    /// Filters the three sections. <paramref name="query"/> is the raw panel
    /// text (trimmed here; empty shows everything). <paramref name="exists"/>
    /// flags a favourite whose folder has vanished (<see cref="FolderPanelRow.Missing"/>)
    /// and HIDES a History folder that no longer exists; null means "assume
    /// every saved folder is still there". Never throws.
    /// </summary>
    public static FolderPanelFilterResult Apply(
        IReadOnlyList<string>? open,
        IReadOnlyList<string>? favourites,
        IReadOnlyList<string>? history,
        string? query,
        Func<string, bool>? exists = null)
    {
        try
        {
            string word = (query ?? string.Empty).Trim();
            var sections = new List<FolderPanelSection>(3);
            var flat = new List<FolderPanelRow>();
            AddSection(sections, flat, FolderPanelSectionKind.Open, "Open", open, word);
            AddSection(sections, flat, FolderPanelSectionKind.Favourites, "Favourites", favourites, word,
                emptyHeader: favourites is not null, exists: exists);
            AddSection(sections, flat, FolderPanelSectionKind.History, "History", history, word,
                exists: exists, hideMissing: true);
            return new FolderPanelFilterResult(sections, flat, flat.Count);
        }
        catch
        {
            return new FolderPanelFilterResult(
                Array.Empty<FolderPanelSection>(),
                Array.Empty<FolderPanelRow>(), 0);
        }
    }

    private static void AddSection(
        List<FolderPanelSection> sections,
        List<FolderPanelRow> flat,
        FolderPanelSectionKind kind,
        string title,
        IReadOnlyList<string>? paths,
        string word,
        bool emptyHeader = false,
        Func<string, bool>? exists = null,
        bool hideMissing = false)
    {
        // Total excludes rows the section refuses to show (a missing History
        // folder), so the header never counts an invisible row.
        int total = 0;
        var rows = new List<FolderPanelRow>();
        if (paths is not null)
        {
            foreach (string path in paths)
            {
                if (string.IsNullOrWhiteSpace(path))
                    continue;
                bool present = true;
                if (exists is not null)
                {
                    try { present = exists(path); }
                    catch { present = true; }
                }
                if (hideMissing && !present)
                    continue;
                total++;
                if (word.Length != 0 && !NameMatcher.Matches(path, word))
                    continue;
                bool missing = kind == FolderPanelSectionKind.Favourites && !present;
                rows.Add(new FolderPanelRow(path, kind, missing));
            }
        }
        if (rows.Count == 0)
        {
            // The manage-favourites button must stay reachable before the
            // first favourite is added: an empty, unfiltered Favourites shows
            // its header alone ("Favourites · 0"). While filtering it hides
            // like every other empty section. A missing list (null) stays
            // hidden.
            if (kind == FolderPanelSectionKind.Favourites && emptyHeader && total == 0 && word.Length == 0)
                sections.Add(new FolderPanelSection(kind, title, $"{title} · 0", rows, ShowWhenEmpty: true));
            return;
        }
        string header = word.Length != 0
            ? $"{title} · {rows.Count} of {total}"
            : $"{title} · {total}";
        sections.Add(new FolderPanelSection(kind, title, header, rows));
        flat.AddRange(rows);
    }
}
