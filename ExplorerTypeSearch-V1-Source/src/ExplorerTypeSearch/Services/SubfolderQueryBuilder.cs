namespace ExplorerTypeSearch.Services;

/// <summary>
/// One recursive Everything query for a folder. Same escaping and kind
/// words as the direct search. By default each name word matches the file
/// name or a folder name underneath the open folder; with
/// <paramref name="pathSearch"/> false (Global Search's <c>~</c> name-only
/// mode) each word matches the file name only. The open folder's own name is
/// the scope, not a match. Still one query: no second deeper search.
/// </summary>
public static class SubfolderQueryBuilder
{
    public static string Build(string folder, string text, bool pathSearch = true)
    {
        string direct = EverythingQueryBuilder.Build(folder, text);
        const string ParentPrefix = "parent:";
        if (!direct.StartsWith(ParentPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("Direct query did not start with the parent scope.");
        string body = direct[ParentPrefix.Length..];
        ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
        if (parsed.Words.Count == 0)
            return body;

        string root = folder.TrimEnd('\\', '/') + "\\";
        var tokens = SplitTokens(body);
        if (tokens.Count < parsed.Words.Count + 1)
            throw new InvalidOperationException("Deeper query lost a name word.");

        var sb = new System.Text.StringBuilder();
        int nameAt = tokens.Count - parsed.Words.Count;
        if (!pathSearch)
        {
            // Name-only mode: one recursive scope, then the same kind macro
            // and escaped words the direct builder produced. Everything matches
            // names because match-path stays off, and the scope path itself can
            // never satisfy a word.
            sb.Append("path:\"").Append(root).Append('*').Append('"');
            for (int i = 0; i < nameAt; i++)
                sb.Append(' ').Append(tokens[i]);
            for (int w = 0; w < parsed.Words.Count; w++)
                sb.Append(' ').Append(tokens[nameAt + w]);
            return sb.ToString();
        }
        for (int i = 0; i < nameAt; i++)
        {
            if (i > 0)
                sb.Append(' ');
            sb.Append(tokens[i]);
        }
        for (int w = 0; w < parsed.Words.Count; w++)
        {
            sb.Append(' ');
            sb.Append('<').Append(tokens[nameAt + w]).Append(" | ");
            sb.Append(PathUnderFolder(root, parsed.Words[w]));
            sb.Append('>');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Everything <c>path:</c> limited to text under <paramref name="root"/>.
    /// The root itself is the fixed prefix, so its name cannot satisfy the word.
    /// </summary>
    private static string PathUnderFolder(string root, string word)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("path:\"").Append(root).Append('*');
        foreach (char c in word)
        {
            if (c == '"')
                sb.Append("\"\"");
            else
                sb.Append(c);
        }
        sb.Append("*\"");
        return sb.ToString();
    }

    private static List<string> SplitTokens(string body)
    {
        var tokens = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool quote = false;
        int angle = 0;
        for (int i = 0; i < body.Length; i++)
        {
            char c = body[i];
            if (c == '"')
            {
                sb.Append(c);
                if (quote && i + 1 < body.Length && body[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                    quote = !quote;
                continue;
            }
            if (!quote && c == '<')
                angle++;
            if (!quote && c == ' ' && angle == 0)
            {
                if (sb.Length > 0)
                {
                    tokens.Add(sb.ToString());
                    sb.Clear();
                }
                continue;
            }
            if (!quote && c == '>' && angle > 0)
                angle--;
            sb.Append(c);
        }
        if (sb.Length > 0)
            tokens.Add(sb.ToString());
        return tokens;
    }
}
