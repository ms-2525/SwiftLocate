namespace ExplorerTypeSearch.Services;

/// <summary>
/// What an Open or Save file-type box is allowing. Pure: the caption is
/// the text the box is showing, such as "PDF files (*.pdf)". Folders are
/// always allowed so a folder can still be opened. "All files", a missing
/// pattern, or a pattern this cannot express shows every file.
/// </summary>
public sealed class DialogFileTypeFilter
{
    public const int MaxExtensions = 32;
    public const int MaxExtensionLength = 16;

    public static readonly DialogFileTypeFilter ShowAll = new(null);

    private readonly IReadOnlySet<string>? _extensions;

    private DialogFileTypeFilter(SortedSet<string>? extensions)
    {
        _extensions = extensions;
        QueryGroup = extensions is null ? null : BuildGroup(extensions);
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
    /// The group Everything was given (<c>&lt;ext:pdf;xlsx|folder:&gt;</c>).
    /// Anything that is not that grammar shows every file.
    /// </summary>
    internal static DialogFileTypeFilter FromQueryGroup(string? group)
    {
        if (!EverythingQueryBuilder.IsSafeTypeGroup(group))
            return ShowAll;
        const string prefix = "<ext:";
        const string suffix = "|folder:>";
        string body = group!.Substring(prefix.Length, group.Length - prefix.Length - suffix.Length);
        var extensions = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string ext in body.Split(';'))
            extensions.Add(ext);
        return new DialogFileTypeFilter(extensions);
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
        return new DialogFileTypeFilter(extensions);
    }

    public bool Allows(string? name, bool isFolder)
    {
        if (!Restricts)
            return true;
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
