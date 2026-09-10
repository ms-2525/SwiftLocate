namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single owner of Everything query construction (TDD §9.1).
/// Previously inlined in <see cref="EverythingSearchService"/> as raw
/// string concatenation — user text could break out of the query
/// (a typed <c>"</c> terminated the folder scope; <c>* ? |</c> etc.
/// changed match semantics).
///
/// Contract (verified live against Everything 1.4.1 on 2026-09-10 with a
/// probe fixture: current-folder file, same-token subfolder file,
/// contains-token file — only direct children returned):
/// <code>parent:"&lt;folder&gt;\" &lt;text&gt;</code>
/// where folder is normalized to one trailing backslash and quoted, and
/// text is escaped to match literally. <c>parent:</c> scopes to DIRECT
/// children only — subfolders are excluded (owner requirement 2026-09-10,
/// overriding the BRD's original recursive default). A bare
/// <c>"&lt;folder&gt;\"</c> scope is recursive and must NOT be used.
/// Text escaping:
/// <list type="bullet">
/// <item>Simple tokens (<c>invoice</c>) stay bare — so existing live behavior
/// for the common case is unchanged.</item>
/// <item>Text containing whitespace or Everything operator characters
/// (space <c>" * ? | ! ( ) [ ] { } + - : ; &lt; &gt; = , / \ ' &amp; ^ % $ # @ ~</c>)
/// is wrapped in <c>"..."</c> with inner <c>"</c> doubled to <c>""</c>,
/// so it matches literally instead of altering the query.</item>
/// </list>
/// Control characters are replaced with spaces (a pasted newline must not
/// corrupt the SDK query). Text over <see cref="MaxQueryTextLength"/> is
/// truncated — Everything bounds results anyway and the UI shows 12.
/// Fail-fast: empty folder/text or a folder containing <c>"</c> (illegal
/// on Windows) throws <see cref="ArgumentException"/> instead of
/// emitting a corrupt query.
/// </summary>
public static class EverythingQueryBuilder
{
    public const int MaxQueryTextLength = 256;

    // Note: '.', '-', '_' stay bare (safe in filenames, no operator meaning),
    // so common names like "my-file.pdf" keep the exact pre-builder query.
    private const string OperatorChars = "\"*?|!()[]{}+:;<>_=,/\\'&^%$#@~";

    /// <summary>
    /// Normalizes raw typed text to the literal the query (and the
    /// client-side name filter/ranker) match on: trim, control chars to
    /// spaces, truncate. Shared single owner so the SDK query and the
    /// client-side relevance shaping can never disagree on what was typed.
    /// Throws <see cref="ArgumentException"/> when nothing matchable remains.
    /// </summary>
    public static string NormalizeText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("Query text must be non-empty.", nameof(text));

        string t = text.Trim();
        var sb = new System.Text.StringBuilder(t.Length);
        foreach (char c in t)
            sb.Append(char.IsControl(c) ? ' ' : c);
        t = sb.ToString().Trim();
        if (t.Length == 0)
            throw new ArgumentException("Query text must be non-empty.", nameof(text));
        if (t.Length > MaxQueryTextLength)
            t = t.Substring(0, MaxQueryTextLength);
        return t;
    }

    public static string Build(string folder, string text)
    {
        if (string.IsNullOrWhiteSpace(folder))
            throw new ArgumentException("Folder must be a non-empty path.", nameof(folder));
        if (folder.Contains('"'))
            throw new ArgumentException("Folder must not contain a quote character.", nameof(folder));

        string normalizedFolder = folder.TrimEnd('\\', '/') + "\\";
        string t = NormalizeText(text);

        string doubled = t.Replace("\"", "\"\"");
        bool needsQuoting = false;
        foreach (char c in doubled)
        {
            if (char.IsWhiteSpace(c) || OperatorChars.Contains(c))
            {
                needsQuoting = true;
                break;
            }
        }

        string escapedText = needsQuoting ? "\"" + doubled + "\"" : doubled;
        return "parent:\"" + normalizedFolder + "\" " + escapedText;
    }
}
