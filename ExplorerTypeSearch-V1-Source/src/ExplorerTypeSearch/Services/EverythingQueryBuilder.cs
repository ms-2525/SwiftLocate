namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single owner of Everything query construction (TDD §9.1).
/// Previously inlined in <see cref="EverythingSearchService"/> as raw
/// string concatenation — user text could break out of the query
/// (a typed <c>"</c> terminated the folder scope; <c>| ! ( )</c> etc.
/// changed match semantics). <c>*</c> and <c>?</c> stay unquoted as glob helpers.
///
/// Contract (verified live against Everything 1.4.1 on 2026-09-10 with a
/// probe fixture: current-folder file, same-token subfolder file,
/// contains-token file — only direct children returned):
/// <code>parent:"&lt;folder&gt;\" &lt;word1&gt; &lt;word2&gt; …</code>
/// where folder is normalized to one trailing backslash and quoted, and the
/// typed text is TOKENIZED: each whitespace-separated word is escaped
/// individually and joined with bare spaces, so Everything applies its
/// native AND semantics (a file must contain every word). <c>parent:</c>
/// scopes to DIRECT children only — subfolders are excluded (owner
/// requirement 2026-09-10, overriding the BRD's original recursive default).
/// A bare <c>"&lt;folder&gt;\"</c> scope is recursive and must NOT be used.
/// Word escaping (per word, same rules as the old whole-text escaping):
/// <list type="bullet">
/// <item>Simple tokens (<c>invoice</c>) stay bare — so existing live behavior
/// for the common case is unchanged.</item>
/// <item>A word containing Everything operator characters
/// (space cannot occur inside a word; <c>" | ! ( ) [ ] { } + - : ; &lt; &gt; = , / \ ' &amp; ^ % $ # @ ~</c>)
/// is wrapped in <c>"..."</c> with inner <c>"</c> doubled to <c>""</c>,
/// so it matches literally instead of altering the query. <c>*</c> and
/// <c>?</c> are NOT quoted — Everything already treats them as wildcards.
/// The typed kind words in <see cref="SearchKindWords"/> are removed
/// first and emitted as Everything's own <c>folder:</c> or <c>file:</c>,
/// not as a quoted name.</item>
/// </list>
/// Interior multi-space runs collapse to one separator (tokenization splits
/// on whitespace runs), so pasted double spaces can never emit a fragile
/// empty SDK term. Words beyond <see cref="MaxWords"/> are dropped (bounded
/// work for OR fan-out; documented, tested).
/// Control characters are replaced with spaces (a pasted newline must not
/// corrupt the SDK query). Text over <see cref="MaxQueryTextLength"/> is
/// truncated — Everything bounds results anyway and the UI shows at most
/// <see cref="SearchResultRanker.VisibleCap"/>.
/// Fail-fast: empty folder/text or a folder containing <c>"</c> (illegal
/// on Windows) throws <see cref="ArgumentException"/> instead of
/// emitting a corrupt query.
public static class EverythingQueryBuilder
{
    public const int MaxQueryTextLength = 256;

    /// <summary>Maximum words per query (tokenizer drops the rest).</summary>
    public const int MaxWords = 8;

    // Note: '.', '-', '_' stay bare (safe in filenames, no operator meaning),
    // so common names like "my-file.pdf" keep the exact pre-builder query.
    // '_' stays bare (same as '.' and '-'): it has no Everything-operator
    // meaning, so names like my_file keep the unquoted query.
    // '*' and '?' stay bare on purpose (glob helpers; illegal in Windows
    // names) — EscapeWord skips them even though they sit in this set for
    // the "other operator in the same word" quoting path.
    private const string OperatorChars = "\"*?|!()[]{}+:;<>=,/\\'&^%$#@~";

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

    public static string Build(string folder, string text, string? fileTypeGroup = null)
    {
        if (string.IsNullOrWhiteSpace(folder))
            throw new ArgumentException("Folder must be a non-empty path.", nameof(folder));
        if (folder.Contains('"'))
            throw new ArgumentException("Folder must not contain a quote character.", nameof(folder));

        string normalizedFolder = folder.TrimEnd('\\', '/') + "\\";
        ParsedSearch parsed = Parse(text);
        if (!parsed.CanSearch)
        {
            throw new ArgumentException(
                parsed.IsConflict
                    ? "Query asks for both files and folders."
                    : "Query text must be non-empty.",
                nameof(text));
        }

        var sb = new System.Text.StringBuilder();
        sb.Append("parent:\"").Append(normalizedFolder).Append('"');
        // Only the closed file-type grammar (or the folder: macro of a
        // folder-pick dialog). Anything else is ignored so a caption can
        // never change the query into a search of every folder.
        // file: still ANDs with this group, so folders in the group drop out.
        // folder: ANDs with it too, so only folders remain.
        if (IsSafeTypeGroup(fileTypeGroup))
            sb.Append(' ').Append(fileTypeGroup);
        if (parsed.Kind == SearchKind.Folders)
            sb.Append(' ').Append(SearchKindWords.EngineFolder);
        else if (parsed.Kind == SearchKind.Files)
            sb.Append(' ').Append(SearchKindWords.EngineFile);
        foreach (string word in parsed.Words)
            sb.Append(' ').Append(EscapeWord(word));
        return sb.ToString();
    }

    /// <summary>
    /// Kind words plus the name words. Same split as <see cref="Tokenize"/>.
    /// Never throws: blank text is <see cref="SearchKind.Any"/> and no words.
    /// </summary>
    public static ParsedSearch Parse(string? text) => SearchKindWords.Parse(text);

    /// <summary>
    /// <c>&lt;ext:pdf;docx|folder:&gt;</c>, or the exact <c>folder:</c>
    /// macro of a folder-pick dialog. Lower-case extensions, grouped so the
    /// OR cannot escape the parent folder; the macro is a fixed literal, so
    /// it can only narrow. A token may carry <c>*</c>/<c>?</c> wildcards
    /// (Excel's <c>*.xl*</c>) and is accepted as-is. Everything 1.5 applies
    /// <c>ext:</c> wildcards; the installed 1.4 matches nothing for such a
    /// token, which only ever under-narrows the query — never widens it —
    /// and the client-side row filter (see <see cref="DialogFileTypeFilter"/>)
    /// restores the missing rows. No other character is allowed, so a
    /// caption can never inject query operators.
    /// </summary>
    internal static bool IsSafeTypeGroup(string? group)
    {
        if (string.IsNullOrEmpty(group) || group.Length > 600)
            return false;
        if (string.Equals(group, SearchKindWords.EngineFolder, StringComparison.Ordinal))
            return true;
        const string prefix = "<ext:";
        const string suffix = "|folder:>";
        if (!group.StartsWith(prefix, StringComparison.Ordinal)
            || !group.EndsWith(suffix, StringComparison.Ordinal))
            return false;
        string body = group.Substring(prefix.Length, group.Length - prefix.Length - suffix.Length);
        if (body.Length == 0 || body.Contains('|') || body.Contains('<') || body.Contains('>'))
            return false;
        foreach (string ext in body.Split(';'))
        {
            if (ext.Length is < 1 or > DialogFileTypeFilter.MaxExtensionLength)
                return false;
            foreach (char c in ext)
            {
                if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '*' or '?'))
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Name words in raw typed text: trim + control-chars-to-spaces
    /// + truncate (via <see cref="NormalizeText"/>) then split on whitespace
    /// runs, capped at <see cref="MaxWords"/>. Kind words are not name words.
    /// NEVER throws: blank or unmatchable input yields an empty list
    /// (callers decide fail-fast vs park). Single owner, so the SDK query,
    /// the ranker, and the highlight can never disagree on what the words are.
    /// </summary>
    public static IReadOnlyList<string> Tokenize(string? text) => Parse(text).Words;

    /// <summary>
    /// Escapes ONE normalized word: bare unless it holds an operator
    /// character other than <c>*</c>/<c>?</c>, else <c>"..."</c> with inner
    /// quotes doubled. Wildcards stay unquoted so Everything can glob.
    /// Words never contain whitespace (the tokenizer split on it), so no
    /// phrase quoting happens here — AND semantics come from bare-space joining.
    /// </summary>
    private static string EscapeWord(string word)
    {
        // Skip the doubling allocation for the common quoteless word:
        // Replace is a no-op without quotes, so only pay for it when needed.
        string doubled = word.Contains('"') ? word.Replace("\"", "\"\"") : word;
        foreach (char c in doubled)
        {
            if (c is '*' or '?')
                continue;
            if (OperatorChars.Contains(c))
                return "\"" + doubled + "\"";
        }
        return doubled;
    }
}
