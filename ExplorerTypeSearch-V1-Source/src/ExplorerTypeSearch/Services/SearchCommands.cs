namespace ExplorerTypeSearch.Services;

/// <summary>The page a typed command word opens (docs/Search-Commands-Logic.md).</summary>
public enum SearchCommandPage
{
    Snippets,
    MyLists,
    FolderAliases,
    Favourites,
    ExcludedFolders,
    Settings,
}

/// <summary>
/// One built-in command word: the word typed as the WHOLE Global Search box,
/// the page it opens, and the two lines the command row shows.
/// </summary>
public sealed record SearchCommand(
    string Word, string Title, string Description, SearchCommandPage Page);

/// <summary>
/// The six command words (docs/Search-Commands-Logic.md). They are built in:
/// never saved, never editable, never reserved, and never painted while the
/// box is empty. Rule 2 is the whole of <see cref="Match"/>: only the whole
/// box, one word, capitals and surrounding spaces ignored — so "snip",
/// "snippets gst", "snippets~" and "@snippets" stay ordinary searches.
/// Never throws.
/// </summary>
public static class SearchCommands
{
    /// <summary>
    /// Every command in the owner's order (also the settings reference). One
    /// entry per word; a second spelling would be a second thing to remember.
    /// </summary>
    public static IReadOnlyList<SearchCommand> All { get; } = new SearchCommand[]
    {
        new("snippets", "Snippets",
            "Add, edit, pause or delete saved snippets", SearchCommandPage.Snippets),
        new("mylists", "My lists",
            "Add, rename or remove saved lists and their items", SearchCommandPage.MyLists),
        new("myaliases", "Folder aliases",
            "Add or remove saved folder aliases", SearchCommandPage.FolderAliases),
        new("favourites", "Favourites",
            "Add, remove or sort favourites", SearchCommandPage.Favourites),
        new("excluded", "Excluded folders",
            "Add or remove folders hidden from search", SearchCommandPage.ExcludedFolders),
        new("settings", "Settings",
            "Open Global Search settings", SearchCommandPage.Settings),
    };

    /// <summary>
    /// The command the box names, or null. Only a whole box holding exactly one
    /// of the six words matches, ignoring case; a part of a word, a second
    /// word, an <c>@word</c> or a keyword never does.
    /// </summary>
    public static SearchCommand? Match(string? box)
    {
        try
        {
            string word = (box ?? string.Empty).Trim();
            if (word.Length == 0)
                return null;
            foreach (char c in word)
            {
                if (char.IsWhiteSpace(c))
                    return null;
            }
            foreach (SearchCommand command in All)
            {
                if (string.Equals(command.Word, word, StringComparison.OrdinalIgnoreCase))
                    return command;
            }
            return null;
        }
        catch
        {
            return null;
        }
    }
}
