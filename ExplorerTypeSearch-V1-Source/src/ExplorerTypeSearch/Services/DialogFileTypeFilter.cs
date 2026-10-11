namespace ExplorerTypeSearch.Services;

/// <summary>
/// What an Open, Save, or folder-pick dialog is accepting. Pure: from the
/// file-type box caption ("PDF files (*.pdf)") or the picker kind. Folders
/// are always allowed so a folder can still be opened; a folder pick
/// (<see cref="FoldersOnly"/>) accepts NOTHING but folders — that window
/// has no file-name box, so a file choice cannot be taken. "All files", a
/// missing pattern, or a pattern this cannot express shows every file.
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

    private readonly IReadOnlySet<string>? _extensions;
    private readonly bool _foldersOnly;

    private DialogFileTypeFilter(SortedSet<string>? extensions, bool foldersOnly)
    {
        _extensions = extensions;
        _foldersOnly = foldersOnly;
        QueryGroup = foldersOnly
            ? SearchKindWords.EngineFolder
            : extensions is null
                ? null
                : BuildGroup(extensions);
    }

    /// <summary>
    /// Everything group inserted after the folder scope, or null when
    /// every file is allowed. Shape is owned here and checked again by
    /// <see cref="EverythingQueryBuilder"/> before it is appended.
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
    /// that grammar shows every file.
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
        var extensions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string ext in body.Split(';'))
            extensions.Add(ext);
        return new DialogFileTypeFilter(extensions, foldersOnly: false);
    }

    public static DialogFileTypeFilter Parse(string? caption)
    {
        if (string.IsNullOrWhiteSpace(caption))
            return ShowAll;
        string spec = LastParenthesis(caption);
        if (spec.Length == 0)
            return ShowAll;

        var extensions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string raw in spec.Split(';'))
        {
            string token = raw.Trim();
            if (token.Length == 0)
                continue;
            if (token is "*" or "*.*")
                return ShowAll;
            if (!TryExtension(token, out string ext))
                return ShowAll;
            extensions.Add(ext);
            if (extensions.Count > MaxExtensions)
                return ShowAll;
        }
        if (extensions.Count == 0)
            return ShowAll;
        return new DialogFileTypeFilter(extensions, foldersOnly: false);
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
        return ext.Length > 0 && _extensions!.Contains(ext);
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

    private static bool TryExtension(string token, out string ext)
    {
        ext = string.Empty;
        if (token.Length < 3 || !token.StartsWith("*.", StringComparison.Ordinal))
            return false;
        string body = token[2..];
        if (body.Length is < 1 or > MaxExtensionLength)
            return false;
        foreach (char c in body)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9')))
                return false;
        }
        ext = body.ToLowerInvariant();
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

    private static string BuildGroup(SortedSet<string> extensions)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("<ext:");
        bool first = true;
        foreach (string ext in extensions)
        {
            if (!first)
                sb.Append(';');
            first = false;
            sb.Append(ext);
        }
        sb.Append("|folder:>");
        return sb.ToString();
    }
}
