using System.IO.Enumeration;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// What an Open, Save, or folder-pick dialog is accepting. Pure: from the
/// file-type box caption ("PDF files (*.pdf)") or the picker kind. Folders
/// are always allowed so a folder can still be opened; a folder pick
/// (<see cref="FoldersOnly"/>) accepts NOTHING but folders — that window
/// has no file-name box, so a file choice cannot be taken. "All files", a
/// missing pattern, or a pattern this cannot express shows every file.
/// <para/>
/// A <c>*.</c> token may carry <c>*</c>/<c>?</c> wildcards in the extension
/// (Excel's "All Excel Files" filter starts with <c>*.xl*</c>). Such a
/// token is matched CLIENT-SIDE as a glob against the file's extension, so
/// the direct-children disk listing and the final row filter both honour
/// it, and it is also passed to Everything unchanged. Everything 1.5
/// applies <c>ext:</c> wildcards (<c>ext:mp*</c>); the installed 1.4 treats
/// the wildcard token as matching nothing in the query, which is harmless —
/// the concrete extensions in the same group and the client-side filter do
/// the real work. A token that is not a <c>*.</c> pattern, or a bare
/// <c>*</c>/<c>*.*</c>, still means "show every file" (fail safe: never
/// hide a file the dialog would accept).
/// </summary>
public sealed class DialogFileTypeFilter
{
    public const int MaxExtensions = 32;
    public const int MaxExtensionLength = 16;

    public static readonly DialogFileTypeFilter ShowAll = new(null, foldersOnly: false);

    /// <summary>
    /// A folder-pick dialog: folders only. Files are left out of the query,
    /// the disk listing, and any row that still arrives.
    /// </summary>
    public static readonly DialogFileTypeFilter FoldersOnly = new(null, foldersOnly: true);

    // Extension tokens without the leading "*." — a lowercase whole
    // extension ("pdf") or a lowercase extension glob ("xl*", "htm?").
    private readonly IReadOnlySet<string>? _patterns;
    private readonly bool _foldersOnly;

    private DialogFileTypeFilter(SortedSet<string>? patterns, bool foldersOnly)
    {
        _patterns = patterns;
        _foldersOnly = foldersOnly;
        QueryGroup = foldersOnly
            ? SearchKindWords.EngineFolder
            : patterns is null
                ? null
                : BuildGroup(patterns);
    }

    /// <summary>
    /// Everything group inserted after the folder scope, or null when
    /// every file is allowed. Shape is owned here and checked again by
    /// <see cref="EverythingQueryBuilder"/> before it is appended. A
    /// wildcard token keeps its <c>*</c>/<c>?</c>
    /// (<c>&lt;ext:xl*;xlsx|folder:&gt;</c>); the client-side
    /// <see cref="Allows"/> is the authority for it, since the engine may
    /// or may not apply <c>ext:</c> wildcards.
    /// </summary>
    public string? QueryGroup { get; }

    /// <summary>Stable identity for "did the box change". Empty means show all.</summary>
    public string Key => QueryGroup ?? string.Empty;

    public bool Restricts => QueryGroup is not null;

    /// <summary>
    /// What this dialog accepts, from its picker kind and file-type box
    /// caption. A folder pick accepts folders only; every other picker
    /// follows its caption.
    /// </summary>
    public static DialogFileTypeFilter ForPicker(FileDialogKind kind, string? typeCaption) =>
        kind == FileDialogKind.FolderPicker ? FoldersOnly : Parse(typeCaption);

    /// <summary>
    /// The group Everything was given (<c>&lt;ext:pdf;xlsx|folder:&gt;</c>,
    /// or the <c>folder:</c> macro for a folder pick). Anything that is not
    /// that grammar shows every file. Tokens are bare lowercase extensions
    /// or extension globs; the query and this row filter use the same set.
    /// </summary>
    internal static DialogFileTypeFilter FromQueryGroup(string? group)
    {
        if (!EverythingQueryBuilder.IsSafeTypeGroup(group))
            return ShowAll;
        if (string.Equals(group, SearchKindWords.EngineFolder, StringComparison.Ordinal))
            return FoldersOnly;
        const string prefix = "<ext:";
        const string suffix = "|folder:>";
        string body = group!.Substring(prefix.Length, group.Length - prefix.Length - suffix.Length);
        var patterns = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string pattern in body.Split(';'))
            patterns.Add(pattern);
        return new DialogFileTypeFilter(patterns, foldersOnly: false);
    }

    public static DialogFileTypeFilter Parse(string? caption)
    {
        if (string.IsNullOrWhiteSpace(caption))
            return ShowAll;
        string spec = LastParenthesis(caption);
        if (spec.Length == 0)
            return ShowAll;

        var patterns = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string raw in spec.Split(';'))
        {
            string token = raw.Trim();
            if (token.Length == 0)
                continue;
            if (token is "*" or "*.*")
                return ShowAll;
            if (!TryExtension(token, out string pattern))
                return ShowAll;
            patterns.Add(pattern);
            if (patterns.Count > MaxExtensions)
                return ShowAll;
        }
        if (patterns.Count == 0)
            return ShowAll;
        return new DialogFileTypeFilter(patterns, foldersOnly: false);
    }

    public bool Allows(string? name, bool isFolder)
    {
        if (!Restricts)
            return true;
        if (_foldersOnly)
            return isFolder;
        if (isFolder)
            return true;
        string ext = ExtensionOf(name);
        if (ext.Length == 0)
            return false;
        foreach (string pattern in _patterns!)
        {
            // This row filter (also behind the disk listing) is the
            // authority: a plain token is an exact case-insensitive match,
            // a token with * / ? is a glob. Never assume the Everything
            // query already narrowed a wildcard — Everything 1.4 does not.
            if (FileSystemName.MatchesSimpleExpression(pattern, ext, ignoreCase: true))
                return true;
        }
        return false;
    }

    public IReadOnlyList<SearchResult> Keep(IReadOnlyList<SearchResult> rows)
    {
        if (!Restricts || rows.Count == 0)
            return rows;
        var kept = new List<SearchResult>(rows.Count);
        foreach (SearchResult row in rows)
        {
            if (Allows(row.Name, row.IsFolder))
                kept.Add(row);
        }
        return kept;
    }

    /// <summary>The part after the last dot, without the dot. Empty when there is none.</summary>
    public static string ExtensionOf(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return string.Empty;
        int slash = name.LastIndexOf('\\');
        int alt = name.LastIndexOf('/');
        if (alt > slash)
            slash = alt;
        int dot = name.LastIndexOf('.');
        if (dot <= slash || dot == name.Length - 1)
            return string.Empty;
        return name[(dot + 1)..].ToLowerInvariant();
    }

    /// <summary>
    /// One <c>*.body</c> token to its bare lowercase pattern. The body may
    /// be alphanumeric or carry <c>*</c>/<c>?</c> wildcards ("xl*"); any
    /// other character (a dot, a space, an operator) is not an extension
    /// pattern and fails the whole caption closed to "show every file".
    /// </summary>
    private static bool TryExtension(string token, out string pattern)
    {
        pattern = string.Empty;
        if (token.Length < 3 || !token.StartsWith("*.", StringComparison.Ordinal))
            return false;
        string body = token[2..];
        if (body.Length is < 1 or > MaxExtensionLength)
            return false;
        foreach (char c in body)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z')
                or (>= '0' and <= '9') or '*' or '?'))
                return false;
        }
        pattern = body.ToLowerInvariant();
        return true;
    }

    private static string LastParenthesis(string caption)
    {
        int close = caption.LastIndexOf(')');
        if (close < 0)
            return string.Empty;
        int open = caption.LastIndexOf('(', close);
        if (open < 0 || open + 1 >= close)
            return string.Empty;
        return caption.Substring(open + 1, close - open - 1);
    }

    private static string BuildGroup(SortedSet<string> patterns)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<ext:");
        bool first = true;
        foreach (string pattern in patterns)
        {
            if (!first)
                sb.Append(';');
            first = false;
            sb.Append(pattern);
        }
        sb.Append("|folder:>");
        return sb.ToString();
    }
}
