namespace ExplorerTypeSearch.Services;

/// <summary>
/// The one owner of the reserved <c>@recent</c> word
/// (docs/Recent-Logic.md rule 10). The parser, the Aliases page, and the
/// Snippets controller ask this type, so the word can never mean two things.
/// Only the exact token is built in: <c>@recent2</c> and <c>@recently</c> stay
/// ordinary aliases, and <c>@recent~</c> is not the mode (that tilde belongs
/// to the alias grammar). Never throws.
/// </summary>
public static class RecentScope
{
    /// <summary>The typed token that opens the Recent list.</summary>
    public const string Token = "@recent";

    /// <summary>The reserved word, without the <c>@</c>.</summary>
    public const string Name = "recent";

    /// <summary>Exact refusal when the word is added as a folder alias.</summary>
    public const string AliasReservedSentence =
        "That word is the built-in @recent command — pick a different alias.";

    /// <summary>Exact refusal when the word is added as a snippet trigger.</summary>
    public const string TriggerReservedSentence =
        "That trigger is the built-in @recent command — pick a different trigger.";

    /// <summary>
    /// True when the box's first word is exactly <c>@recent</c>, ignoring case
    /// and leading whitespace. Never throws.
    /// </summary>
    public static bool IsToken(string? firstWord)
    {
        try
        {
            return string.Equals(
                (firstWord ?? string.Empty).Trim(), Token, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when <paramref name="name"/> is the reserved alias word, ignoring
    /// case and a leading <c>@</c>. Never throws.
    /// </summary>
    public static bool IsReservedAlias(string? name)
    {
        try
        {
            return string.Equals(
                FolderAliases.NormalizeAlias(name), Name, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True only for the two snippet triggers the built-in owns: <c>@recent</c>
    /// and <c>@recent~</c>, exactly, ignoring case. Never throws.
    /// </summary>
    public static bool IsReservedTrigger(string? trigger)
    {
        try
        {
            string text = (trigger ?? string.Empty).Trim();
            return string.Equals(text, Token, StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, Token + "~", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
