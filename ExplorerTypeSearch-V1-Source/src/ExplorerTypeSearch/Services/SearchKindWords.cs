using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The words a person types to limit a search to folders or to files, plus
/// the saved pair that both surfaces read. The pair is editable from Global
/// Search settings (owner requirement 2026-11-12) and applied process-wide by
/// <see cref="Apply(SearchKeywords)"/>, so the Explorer search popup and
/// Global Search can never disagree on what a keyword is.
/// A keyword is one word of 1–12 letters or numbers ending with <c>:</c>;
/// the colon is added automatically and the two words must differ.
/// <see cref="EngineFolder"/> and <see cref="EngineFile"/> are Everything's
/// own syntax and must stay <c>folder:</c> and <c>file:</c> forever.
/// </summary>
public static class SearchKindWords
{
    /// <summary>Factory word that lists only folders. The colon is part of the word.</summary>
    public const string DefaultFolder = "folder:";

    /// <summary>Factory word that lists only files. The colon is part of the word.</summary>
    public const string DefaultFile = "file:";

    /// <summary>Longest allowed letters/numbers before the colon.</summary>
    public const int MaxWordLetters = 12;

    /// <summary>Plain message for a word that does not fit the keyword shape.</summary>
    public const string ShapeError = "A keyword is one word, letters or numbers, ending with :.";

    /// <summary>Plain message when both boxes end up with the same word.</summary>
    public const string DifferentError = "Those two keywords must be different.";

    /// <summary>Everything macro for folders. Not a typed word. Do not rename.</summary>
    public const string EngineFolder = "folder:";

    /// <summary>Everything macro for files. Not a typed word. Do not rename.</summary>
    public const string EngineFile = "file:";

    private static string _folder = DefaultFolder;
    private static string _file = DefaultFile;

    /// <summary>Typed word that lists only folders (current choice).</summary>
    public static string Folder => _folder;

    /// <summary>Typed word that lists only files (current choice).</summary>
    public static string File => _file;

    /// <summary>The pair in force right now.</summary>
    public static SearchKeywords Current => new(_folder, _file);

    static SearchKindWords()
    {
        RequireTypedWord(DefaultFolder, nameof(DefaultFolder));
        RequireTypedWord(DefaultFile, nameof(DefaultFile));
        if (string.Equals(DefaultFolder, DefaultFile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The folder word and the file word must differ.");
        if (EngineFolder != "folder:" || EngineFile != "file:")
            throw new InvalidOperationException("Everything kind words must stay folder: and file:.");
    }

    /// <summary>
    /// Switches both surfaces to <paramref name="pair"/>. Invalid pairs fall
    /// back to the factory words (fail-soft, never throws). The caller that
    /// saves settings must persist the same pair.
    /// </summary>
    public static void Apply(SearchKeywords pair)
    {
        if (TryNormalize(pair.Folder, pair.File, out SearchKeywords normalized, out _))
        {
            _folder = normalized.Folder;
            _file = normalized.File;
            return;
        }
        _folder = DefaultFolder;
        _file = DefaultFile;
    }

    /// <summary>
    /// Trims, lower-cases, adds the trailing colon when missing, and validates
    /// the pair. A blank box means that slot's factory word. Returns false with
    /// <see cref="ShapeError"/> or <see cref="DifferentError"/>; never throws.
    /// </summary>
    public static bool TryNormalize(
        string? folderRaw, string? fileRaw, out SearchKeywords pair, out string? error)
    {
        pair = SearchKeywords.Default;
        error = null;
        if (!TryNormalizeWord(folderRaw, DefaultFolder, out string folder)
            || !TryNormalizeWord(fileRaw, DefaultFile, out string file))
        {
            error = ShapeError;
            return false;
        }
        if (string.Equals(folder, file, StringComparison.Ordinal))
        {
            error = DifferentError;
            return false;
        }
        pair = new SearchKeywords(folder, file);
        return true;
    }

    private static bool TryNormalizeWord(string? raw, string fallback, out string word)
    {
        word = fallback;
        string text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
            return true;
        text = text.ToLowerInvariant();
        if (!text.EndsWith(':'))
            text += ":";
        int colon = text.IndexOf(':');
        if (colon != text.Length - 1 || colon < 1 || colon > MaxWordLetters)
            return false;
        for (int i = 0; i < colon; i++)
        {
            char c = text[i];
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9')))
                return false;
        }
        word = text;
        return true;
    }

    /// <summary>
    /// Reads <c>"searchKeywords":{"folder":"…","file":"…"}</c> from the settings
    /// root. Missing or invalid values fall back on their own; an invalid pair
    /// falls back to both factory words. Never throws.
    /// </summary>
    public static SearchKeywords Read(JsonElement root)
    {
        try
        {
            if (root.ValueKind != JsonValueKind.Object)
                return SearchKeywords.Default;
            if (!root.TryGetProperty("searchKeywords", out JsonElement node) ||
                node.ValueKind != JsonValueKind.Object)
                return SearchKeywords.Default;
            string? folder = node.TryGetProperty("folder", out JsonElement f) &&
                f.ValueKind == JsonValueKind.String ? f.GetString() : null;
            string? file = node.TryGetProperty("file", out JsonElement g) &&
                g.ValueKind == JsonValueKind.String ? g.GetString() : null;
            // Each bad field falls back on its own; only the pair itself
            // (equal words) collapses to both factory words.
            if (!TryNormalizeWord(folder, DefaultFolder, out string folderWord))
                folderWord = DefaultFolder;
            if (!TryNormalizeWord(file, DefaultFile, out string fileWord))
                fileWord = DefaultFile;
            return string.Equals(folderWord, fileWord, StringComparison.Ordinal)
                ? SearchKeywords.Default
                : new SearchKeywords(folderWord, fileWord);
        }
        catch
        {
            return SearchKeywords.Default;
        }
    }

    /// <summary>
    /// Appends the nested object to serializer-built settings JSON. The
    /// factory pair returns <paramref name="settingsJson"/> unchanged so an
    /// untouched file stays byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(string settingsJson, SearchKeywords pair)
    {
        try
        {
            SearchKeywords normalized = TryNormalize(pair.Folder, pair.File, out SearchKeywords checkedPair, out _)
                ? checkedPair
                : SearchKeywords.Default;
            if (normalized == SearchKeywords.Default)
                return settingsJson;
            if (string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}')
                return settingsJson;
            string nested = JsonSerializer.Serialize(new
            {
                folder = normalized.Folder,
                file = normalized.File,
            });
            return string.Concat(
                settingsJson.AsSpan(0, settingsJson.Length - 1),
                ",\"searchKeywords\":",
                nested,
                "}");
        }
        catch
        {
            return settingsJson;
        }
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
    /// Reads kind words out of already-normalized text using the current pair.
    /// </summary>
    public static ParsedSearch Parse(string? text) => Parse(text, Current);

    /// <summary>
    /// Reads kind words out of already-normalized text using an explicit pair.
    /// A kind word matches as its own word, or as the start of a word
    /// (<c>folder:code</c>). Capital letters do not matter. Longer word wins
    /// when one could be the start of the other. The rest of the word is the
    /// name to find.
    /// </summary>
    public static ParsedSearch Parse(string? text, SearchKeywords words)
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
        var kept = new List<string>(Math.Min(parts.Length, EverythingQueryBuilder.MaxWords));
        bool sawFolder = false;
        bool sawFile = false;
        foreach (string part in parts)
        {
            string rest = TakeKind(part, words, ref sawFolder, ref sawFile);
            if (rest.Length > 0 && kept.Count < EverythingQueryBuilder.MaxWords)
                kept.Add(rest);
        }

        SearchKind kind = sawFolder && sawFile
            ? SearchKind.Conflict
            : sawFolder
                ? SearchKind.Folders
                : sawFile
                    ? SearchKind.Files
                    : SearchKind.Any;
        IReadOnlyList<string> result = kept.Count == 0 ? Array.Empty<string>() : kept;
        return new ParsedSearch(kind, result);
    }

    private static string TakeKind(
        string token, SearchKeywords words, ref bool sawFolder, ref bool sawFile)
    {
        string rest = token;
        while (rest.Length > 0)
        {
            if (words.Folder.Length >= words.File.Length && TryTake(ref rest, words.Folder))
            {
                sawFolder = true;
                continue;
            }
            if (TryTake(ref rest, words.File))
            {
                sawFile = true;
                continue;
            }
            if (words.Folder.Length < words.File.Length && TryTake(ref rest, words.Folder))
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
        if (keyword.Length == 0 || rest.Length < keyword.Length)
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

/// <summary>The saved search-keyword pair. <see cref="Default"/> is folder: / file:.</summary>
public readonly record struct SearchKeywords(string Folder, string File)
{
    /// <summary>Factory pair, also the fallback for every bad saved value.</summary>
    public static SearchKeywords Default => new(SearchKindWords.DefaultFolder, SearchKindWords.DefaultFile);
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
