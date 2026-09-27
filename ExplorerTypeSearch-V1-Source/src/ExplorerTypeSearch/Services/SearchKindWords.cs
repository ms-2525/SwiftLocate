namespace ExplorerTypeSearch.Services;

/// <summary>
/// The words a person types to limit a search to folders or to files.
/// To rename them, change <see cref="Folder"/> and <see cref="File"/> and
/// the one test that pins those two spellings. Nothing else hard-codes them.
/// <see cref="EngineFolder"/> and <see cref="EngineFile"/> are Everything's
/// own syntax and must stay <c>folder:</c> and <c>file:</c>.
/// </summary>
public static class SearchKindWords
{
    /// <summary>Typed word that lists only folders. The colon is part of the word.</summary>
    public const string Folder = "folder:";

    /// <summary>Typed word that lists only files. The colon is part of the word.</summary>
    public const string File = "file:";

    /// <summary>Everything macro for folders. Not a typed word. Do not rename.</summary>
    public const string EngineFolder = "folder:";

    /// <summary>Everything macro for files. Not a typed word. Do not rename.</summary>
    public const string EngineFile = "file:";

    static SearchKindWords()
    {
        RequireTypedWord(Folder, nameof(Folder));
        RequireTypedWord(File, nameof(File));
        if (string.Equals(Folder, File, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The folder word and the file word must differ.");
        if (EngineFolder != "folder:" || EngineFile != "file:")
            throw new InvalidOperationException("Everything kind words must stay folder: and file:.");
    }

    /// <summary>
    /// Puts the typed kind word back in front of one name word so a
    /// per-word search still carries the same limit.
    /// </summary>
    public static string Scope(SearchKind kind, string nameWord) => kind switch
    {
        SearchKind.Folders => Folder + " " + nameWord,
        SearchKind.Files => File + " " + nameWord,
        _ => nameWord,
    };

    /// <summary>
    /// Reads kind words out of already-normalized text. A kind word matches
    /// as its own word, or as the start of a word (<c>folder:code</c>).
    /// Capital letters do not matter. Longer word wins when one could be
    /// the start of the other. The rest of the word is the name to find.
    /// </summary>
    public static ParsedSearch Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ParsedSearch.None;
        string normalized;
        try
        {
            normalized = EverythingQueryBuilder.NormalizeText(text);
        }
        catch (ArgumentException)
        {
            return ParsedSearch.None;
        }

        string[] parts = normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var words = new List<string>(Math.Min(parts.Length, EverythingQueryBuilder.MaxWords));
        bool sawFolder = false;
        bool sawFile = false;
        foreach (string part in parts)
        {
            string rest = TakeKind(part, ref sawFolder, ref sawFile);
            if (rest.Length > 0 && words.Count < EverythingQueryBuilder.MaxWords)
                words.Add(rest);
        }

        SearchKind kind = sawFolder && sawFile
            ? SearchKind.Conflict
            : sawFolder
                ? SearchKind.Folders
                : sawFile
                    ? SearchKind.Files
                    : SearchKind.Any;
        IReadOnlyList<string> kept = words.Count == 0 ? Array.Empty<string>() : words;
        return new ParsedSearch(kind, kept);
    }

    private static string TakeKind(string token, ref bool sawFolder, ref bool sawFile)
    {
        string rest = token;
        while (rest.Length > 0)
        {
            if (Folder.Length >= File.Length && TryTake(ref rest, Folder))
            {
                sawFolder = true;
                continue;
            }
            if (TryTake(ref rest, File))
            {
                sawFile = true;
                continue;
            }
            if (Folder.Length < File.Length && TryTake(ref rest, Folder))
            {
                sawFolder = true;
                continue;
            }
            break;
        }
        return rest;
    }

    private static bool TryTake(ref string rest, string keyword)
    {
        if (rest.Length < keyword.Length)
            return false;
        if (!rest.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
            return false;
        rest = rest.Substring(keyword.Length);
        return true;
    }

    private static void RequireTypedWord(string word, string name)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 2 || word[^1] != ':')
            throw new InvalidOperationException(name + " must end with a colon.");
        if (word.IndexOf(':') != word.Length - 1)
            throw new InvalidOperationException(name + " must contain one colon, at the end.");
        foreach (char c in word)
        {
            if (char.IsWhiteSpace(c))
                throw new InvalidOperationException(name + " must be a single word.");
        }
    }
}

/// <summary>Whether a search lists files, folders, both (which lists nothing), or either.</summary>
public enum SearchKind
{
    Any = 0,
    Folders = 1,
    Files = 2,
    Conflict = 3,
}

/// <summary>
/// What the typed text asked for, after kind words are taken out.
/// <see cref="Words"/> is the name to match. Kind words are not name words.
/// </summary>
public readonly struct ParsedSearch
{
    public static readonly ParsedSearch None = new(SearchKind.Any, Array.Empty<string>());

    public ParsedSearch(SearchKind kind, IReadOnlyList<string> words)
    {
        Kind = kind;
        Words = words ?? Array.Empty<string>();
    }

    public SearchKind Kind { get; }

    public IReadOnlyList<string> Words { get; }

    public bool IsConflict => Kind == SearchKind.Conflict;

    /// <summary>False for a blank line and for both kind words together.</summary>
    public bool CanSearch => !IsConflict && (Kind != SearchKind.Any || Words.Count > 0);

    /// <summary>
    /// Drops rows the kind word does not allow. A conflict keeps nothing.
    /// Returns the same list when every row already fits.
    /// </summary>
    public IReadOnlyList<SearchResult> Keep(IReadOnlyList<SearchResult> rows)
    {
        if (rows is null)
            throw new ArgumentNullException(nameof(rows));
        if (IsConflict)
            return Array.Empty<SearchResult>();
        if (Kind == SearchKind.Any || rows.Count == 0)
            return rows;

        bool wantFolder = Kind == SearchKind.Folders;
        var kept = new List<SearchResult>(rows.Count);
        foreach (SearchResult row in rows)
        {
            if (row is not null && row.IsFolder == wantFolder)
                kept.Add(row);
        }
        return kept.Count == rows.Count ? rows : kept;
    }
}
