namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole owner of Global Search's whole-disk query text. Unlike the Explorer
/// search this is NOT scoped to a folder: it asks Everything for files and
/// folders anywhere on the machine, one required word per typed word.
/// <b>Path matching is the default</b> (owner decision 2026-11-15, inverting
/// the original marker): every word may match anywhere in the row's full
/// path. Typing <c>~</c> anywhere in the box switches the whole query to the
/// row's own NAME only; the marker itself is never searched.
/// The typed kind word (shared with the Explorer popup, see
/// <see cref="SearchKindWords"/>) picks the Everything macro: no keyword means
/// both kinds, the folder keyword means <c>folder:</c>, the file keyword means
/// <c>file:</c>. Both keywords at once emit no query (the controller shows the
/// refusal sentence). Wildcards (<c>*</c>/<c>?</c>) are passed through
/// unquoted so Everything owns globbing, exactly like
/// <see cref="EverythingQueryBuilder"/>. Never emits <c>parent:</c>.
/// The exact first word <c>@recent</c> is the closed remembered list
/// (<see cref="ParsedQuery.RecentOnly"/>): it emits no query at all.
/// Never throws.
/// </summary>
public static class GlobalSearchQuery
{
    /// <summary>Word cap (matches the Explorer builder's own cap).</summary>
    public const int MaxWords = 8;

    /// <summary>Everything's folder-only macro. Not a typed word.</summary>
    public const string FolderMacro = SearchKindWords.EngineFolder;

    /// <summary>Everything's file-only macro. Not a typed word.</summary>
    public const string FileMacro = SearchKindWords.EngineFile;

    /// <summary>
    /// Whole-query name-only marker (docs/Global-Search-Path-Logic.md). The
    /// disk query matches the full PATH by default; a <c>~</c> anywhere in the
    /// box switches it to the row's own NAME only. The marker only switches
    /// that mode and is never part of a match word.
    /// </summary>
    public const string NameOnlyMarker = "~";

    /// <summary>
    /// One parsed box: whether the disk query matches the full path
    /// (<see cref="PathSearch"/>, the default), the kind the keywords asked
    /// for, and the match words with every marker and keyword removed.
    /// <see cref="Alias"/> is the resolved folder alias (lower-case, no
    /// <c>@</c>) when the first word named a saved alias with an existing
    /// folder; it is null for every ordinary search. <see cref="ScopedText"/>
    /// is the box with the alias token removed, which is what a scoped query
    /// is built from.
    /// </summary>
    public readonly record struct ParsedQuery(
        bool PathSearch, SearchKind Kind, IReadOnlyList<string> Words)
    {
        /// <summary>True when both keywords were typed.</summary>
        public bool IsConflict => Kind == SearchKind.Conflict;

        /// <summary>
        /// The resolved alias name (lower-case, no <c>@</c>), or null when the
        /// first word did not name a saved alias. Set by
        /// <see cref="Parse(string, Func{string, bool}?)"/> only.
        /// </summary>
        public string? Alias { get; init; }

        /// <summary>
        /// True when the alias was typed with an attached <c>~</c>
        /// (<c>@od~</c>): that folder's own files and folders, no subfolders.
        /// </summary>
        public bool AliasDirectOnly { get; init; }

        /// <summary>
        /// The box with the alias token removed. Null when no alias resolved,
        /// so an ordinary search keeps parsing the whole box.
        /// </summary>
        public string? ScopedText { get; init; }

        /// <summary>
        /// True when the first word is exactly <c>@recent</c>: the closed
        /// remembered list, never a whole-disk query (docs/Recent-Logic.md).
        /// </summary>
        public bool RecentOnly { get; init; }

        /// <summary>
        /// The box with the <c>@recent</c> token removed — the text that
        /// narrows the remembered list. Null when the mode is not active.
        /// </summary>
        public string? RecentText { get; init; }

        /// <summary>
        /// The resolved list-alias name (lower-case, no <c>@</c>), or null
        /// when the first word did not name a saved list
        /// (docs/List-Aliases-Logic.md). A trailing <c>~</c> is ignored.
        /// </summary>
        public string? ListAlias { get; init; }

        /// <summary>
        /// The box with the list-alias token removed — the text that narrows
        /// the list. Null when the mode is not active.
        /// </summary>
        public string? ListText { get; init; }
    }

    /// <summary>
    /// Parses the box: marker detection, kind words, and marker-stripped name
    /// words. A lone marker yields no words, so the caller sends no query.
    /// Never throws.
    /// </summary>
    public static ParsedQuery Parse(string? text) => Parse(text, null);

    /// <summary>
    /// Alias-aware parse (docs/Folder-Aliases-Logic.md). When the FIRST word
    /// starts with <c>@</c>, an attached <c>~</c> is split off and the name is
    /// offered to <paramref name="aliasExists"/>; a saved alias records the
    /// name, the direct-only flag, and the remainder of the box as
    /// <see cref="ParsedQuery.ScopedText"/>. Anything else — no alias
    /// predicate, an unknown name, an invalid shape — parses the WHOLE box
    /// exactly as today, so an unknown <c>@word</c> stays an ordinary search
    /// word and is never a refusal. The alias <c>~</c> is consumed with the
    /// token, so it can never turn into the path marker. Never throws.
    /// </summary>
    public static ParsedQuery Parse(string? text, Func<string, bool>? aliasExists) =>
        Parse(text, aliasExists, null);

    /// <summary>
    /// List-and-folder parse (docs/List-Aliases-Logic.md). A saved list alias
    /// wins over a folder alias when a hand-edited file holds both under one
    /// name; a trailing <c>~</c> on a list token is ignored. Never throws.
    /// </summary>
    public static ParsedQuery Parse(
        string? text, Func<string, bool>? folderAliasExists, Func<string, bool>? listExists)
    {
        try
        {
            string raw = text ?? string.Empty;
            // The reserved word is checked FIRST and independently of the
            // alias predicate: a saved alias named `recent` must never win
            // over the built-in list on the exact token (rule 10).
            if (TryFirstWord(raw, out string firstWord) &&
                RecentScope.IsToken(firstWord))
            {
                string recentRemainder = Remainder(raw);
                ParsedQuery recentScope = ParseCore(recentRemainder);
                return recentScope with
                {
                    RecentOnly = true,
                    RecentText = recentRemainder.Trim(),
                };
            }
            if (TrySplitAliasToken(raw, out string typedName, out bool directOnly))
            {
                // One shape owner: the store's rule, applied to the stored
                // form of the name (lower-case, no @), so "@OD" is "@od".
                string name = FolderAliases.NormalizeAlias(typedName);
                if (IsAliasNameValid(name))
                {
                    bool listed = false;
                    try { listed = listExists?.Invoke(name) == true; }
                    catch { listed = false; }
                    if (listed)
                    {
                        string listRemainder = Remainder(raw);
                        ParsedQuery listed2 = ParseCore(listRemainder);
                        return listed2 with
                        {
                            ListAlias = name,
                            ListText = listRemainder.Trim(),
                        };
                    }
                    bool saved = false;
                    try { saved = folderAliasExists?.Invoke(name) == true; }
                    catch { saved = false; }
                    if (saved)
                    {
                        string remainder = Remainder(raw);
                        ParsedQuery scoped = ParseCore(remainder);
                        return scoped with
                        {
                            Alias = name,
                            AliasDirectOnly = directOnly,
                            ScopedText = remainder,
                        };
                    }
                }
            }
            return ParseCore(raw);
        }
        catch
        {
            return new ParsedQuery(false, SearchKind.Any, Array.Empty<string>());
        }
    }

    /// <summary>
    /// Reads the first whitespace-delimited word as typed (no trimming inside
    /// it). False for a blank box. Never throws.
    /// </summary>
    private static bool TryFirstWord(string raw, out string firstWord)
    {
        string trimmed = raw.TrimStart();
        if (trimmed.Length == 0)
        {
            firstWord = string.Empty;
            return false;
        }
        int end = 0;
        while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]))
            end++;
        firstWord = trimmed[..end];
        return true;
    }

    /// <summary>
    /// Reads the first word: true when it starts with <c>@</c>, with the name
    /// (no <c>@</c>, no <c>~</c>) and whether the <c>~</c> was attached.
    /// Never throws.
    /// </summary>
    private static bool TrySplitAliasToken(string raw, out string name, out bool directOnly)
    {
        name = string.Empty;
        directOnly = false;
        string trimmed = raw.TrimStart();
        if (trimmed.Length == 0 || trimmed[0] != '@')
            return false;
        int end = 0;
        while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]))
            end++;
        string token = trimmed[1..end];
        // One @ only: a second @ is not part of a 1-16 name shape.
        if (token.Length == 0 || token[0] == '@')
            return false;
        if (token.EndsWith('~'))
        {
            directOnly = true;
            token = token[..^1];
        }
        name = token;
        return true;
    }

    /// <summary>
    /// Everything after the first word (the alias token), still raw so the
    /// normal marker and keyword rules apply to it. Never throws.
    /// </summary>
    private static string Remainder(string raw)
    {
        string trimmed = raw.TrimStart();
        int end = 0;
        while (end < trimmed.Length && !char.IsWhiteSpace(trimmed[end]))
            end++;
        return end >= trimmed.Length ? string.Empty : trimmed[end..];
    }

    /// <summary>
    /// The pre-alias parse: name-only marker detection, kind words, and
    /// marker-stripped name words. Path matching is the DEFAULT; a marker
    /// (<c>~</c>) anywhere turns it OFF for the whole query. Never throws.
    /// </summary>
    private static ParsedQuery ParseCore(string? text)
    {
        string raw = text ?? string.Empty;
        bool nameOnly = raw.Contains(NameOnlyMarker, StringComparison.Ordinal);
        string stripped = nameOnly
            ? raw.Replace(NameOnlyMarker, string.Empty, StringComparison.Ordinal)
            : raw;
        ParsedSearch parsed = SearchKindWords.Parse(stripped);
        return new ParsedQuery(!nameOnly, parsed.Kind, parsed.Words);
    }

    /// <summary>
    /// True when the parsed box can ask Everything something: a name word, or
    /// a keyword on its own. A conflict (both keywords) never can. A bare
    /// alias cannot either — that is the folder jump. A list alias never can
    /// either — that is the closed picked list. Never throws.
    /// </summary>
    public static bool CanQuery(ParsedQuery parsed) =>
        !parsed.RecentOnly
        && parsed.ListAlias is null
        && !parsed.IsConflict
        && (parsed.Words.Count > 0 || parsed.Kind is SearchKind.Folders or SearchKind.Files);

    /// <summary>
    /// True for 1–16 letters, numbers, <c>-</c> or <c>_</c> — the shared alias
    /// shape rule. <see cref="FolderAliases.IsAliasNameValid"/> is the owner;
    /// this forwards so the parser never invents a second rule. Never throws.
    /// </summary>
    private static bool IsAliasNameValid(string alias) =>
        FolderAliases.IsAliasNameValid(alias);

    /// <summary>
    /// Match text for the pinned/History lists: markers and kind words
    /// removed, whitespace runs collapsed (the disk tokenizer splits on
    /// them), trimmed. Empty means "no filter". A conflict filters nothing
    /// because the controller hides every section. Never throws.
    /// </summary>
    public static string MatchText(string? text)
    {
        try
        {
            ParsedQuery parsed = Parse(text);
            if (parsed.IsConflict || parsed.Words.Count == 0)
                return string.Empty;
            return string.Join(" ", parsed.Words);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Builds the query for the typed words. A blank box — including a lone
    /// marker — returns an empty string (the caller must not send a query at
    /// all). A keyword alone returns just its Everything macro so the owner
    /// can list one whole kind. Never throws.
    /// </summary>
    public static string Build(string? text) => Build(Parse(text));

    /// <summary>Builds the Everything text from an already-parsed box. Never throws.</summary>
    public static string Build(ParsedQuery parsed)
    {
        try
        {
            // `@recent` is a closed remembered list: it never asks Everything
            // anything, not even for a keyword-only filter. A list alias is
            // the same kind of closed list (docs/List-Aliases-Logic.md).
            if (parsed.RecentOnly || parsed.ListAlias is not null)
                return string.Empty;
            // Both keywords at once: the controller shows the refusal sentence
            // and no disk query is sent, with or without name words.
            if (parsed.IsConflict)
                return string.Empty;
            if (parsed.Words is null || parsed.Words.Count == 0)
            {
                return parsed.Kind switch
                {
                    SearchKind.Folders => FolderMacro,
                    SearchKind.Files => FileMacro,
                    _ => string.Empty,
                };
            }

            var parts = new List<string>(parsed.Words.Count + 1);
            foreach (string word in parsed.Words)
            {
                string trimmed = word.Trim();
                if (trimmed.Length == 0)
                    continue;
                parts.Add(ContainsWildcard(trimmed)
                    ? trimmed
                    : "\"" + Escape(trimmed) + "\"");
                if (parts.Count >= MaxWords)
                    break;
            }
            if (parts.Count == 0)
                return string.Empty;
            if (parsed.Kind == SearchKind.Folders)
                parts.Add(FolderMacro);
            else if (parsed.Kind == SearchKind.Files)
                parts.Add(FileMacro);
            return string.Join(" ", parts);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>True when the word carries an Everything wildcard.</summary>
    public static bool ContainsWildcard(string? word) =>
        word is not null && (word.Contains('*') || word.Contains('?'));

    private static string Escape(string word) =>
        word.Replace("\"", "\"\"", StringComparison.Ordinal);
}
