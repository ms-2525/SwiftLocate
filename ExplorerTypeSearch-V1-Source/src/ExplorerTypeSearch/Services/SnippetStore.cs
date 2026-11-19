namespace ExplorerTypeSearch.Services;

/// <summary>
/// One saved snippet: the exact trigger typed in any app, the text it expands
/// to, and whether it fires. Immutable so a snapshot can never be edited in
/// place (mirrors <see cref="FavouriteEntry"/>).
/// </summary>
public sealed record SnippetItem(string Trigger, string Text, bool Enabled);

/// <summary>
/// Ordered snippet list (docs/Snippets-Logic.md): add / edit / remove /
/// reorder / pause with validation (one trigger per snippet ignoring case, no
/// whitespace in a trigger, 1–32 characters, expansion ≤ 4000, ≤ 200
/// snippets). Persistence lives in <see cref="SnippetSettings"/>; matching
/// lives in <see cref="SnippetMatcher"/>. Never throws.
/// </summary>
public sealed class SnippetStore
{
    /// <summary>Longest accepted trigger (also the typing-buffer length).</summary>
    public const int MaxTriggerLength = 32;

    /// <summary>Longest accepted expansion text.</summary>
    public const int MaxTextLength = 4000;

    /// <summary>Most snippets the owner can save.</summary>
    public const int MaxItems = 200;

    /// <summary>Yellow Bucket 2 note for a trigger ending in a letter or digit.</summary>
    public const string MidWordWarning =
        "This trigger fires the moment you finish typing it — it will also fire inside a longer word.";

    private readonly List<SnippetItem> _items = new();

    /// <summary>
    /// Loads saved snippets (trims triggers, drops empty/invalid/duplicate
    /// entries, preserves order, cuts at <see cref="MaxItems"/>). Never throws.
    /// </summary>
    public SnippetStore(IEnumerable<SnippetItem?>? saved = null)
    {
        try
        {
            if (saved is null)
                return;
            foreach (SnippetItem? raw in saved)
            {
                if (raw is null)
                    continue;
                if (_items.Count >= MaxItems)
                    break;
                string trigger = (raw.Trigger ?? string.Empty).Trim();
                string text = raw.Text ?? string.Empty;
                if (!IsValidTrigger(trigger) || text.Length > MaxTextLength || Contains(trigger))
                    continue;
                _items.Add(new SnippetItem(trigger, text, raw.Enabled));
            }
        }
        catch { }
    }

    /// <summary>Snapshot in saved order (mutating it changes nothing).</summary>
    public IReadOnlyList<SnippetItem> Items
    {
        get
        {
            lock (_items) { return _items.ToList(); }
        }
    }

    /// <summary>Number of saved snippets.</summary>
    public int Count
    {
        get { lock (_items) { return _items.Count; } }
    }

    /// <summary>Save outcome (drives the exact plain message).</summary>
    public enum SaveResult
    {
        Added,
        Updated,
        Duplicate,
        EmptyTrigger,
        TriggerHasSpaces,
        TriggerTooLong,
        TextTooLong,
        LimitReached,
        NotFound,
        /// <summary>A saved folder alias already uses this word (rule 19).</summary>
        ReservedByAlias,
        /// <summary>A saved list alias already uses this word (rule 19).</summary>
        ReservedByListAlias,
    }

    /// <summary>
    /// The exact owner-facing sentence for a refusal, or null for
    /// <see cref="SaveResult.Added"/> / <see cref="SaveResult.Updated"/>.
    /// </summary>
    public static string? Message(SaveResult result) => result switch
    {
        SaveResult.Duplicate => "That trigger is already used.",
        SaveResult.EmptyTrigger => "Type a trigger first.",
        SaveResult.TriggerHasSpaces => "A trigger cannot contain spaces.",
        SaveResult.TriggerTooLong => "Keep the trigger to 32 characters or fewer.",
        SaveResult.TextTooLong => "Keep the expansion to 4000 characters or fewer.",
        SaveResult.LimitReached => "200 snippets is the limit.",
        SaveResult.NotFound => "That snippet is no longer in the list.",
        SaveResult.ReservedByAlias => "That word is a folder alias — pick a different trigger.",
        SaveResult.ReservedByListAlias => "That word is a list alias — pick a different trigger.",
        _ => null,
    };

    /// <summary>
    /// Appends at the end. A new snippet starts unpaused.
    /// <paramref name="reserved"/> answers "does another feature already own
    /// this word?" (a saved folder alias, rule 19); <paramref name="listReserved"/>
    /// answers the same for a saved list alias. Never throws.
    /// </summary>
    public SaveResult TryAdd(
        string? trigger, string? text, Func<string, bool>? reserved = null,
        Func<string, bool>? listReserved = null)
    {
        try
        {
            string trimmed = (trigger ?? string.Empty).Trim();
            string expansion = text ?? string.Empty;
            SaveResult shape = Validate(trimmed, expansion);
            if (shape != SaveResult.Added)
                return shape;
            if (IsReservedByAlias(trimmed, reserved))
                return SaveResult.ReservedByAlias;
            if (IsReservedByListAlias(trimmed, listReserved))
                return SaveResult.ReservedByListAlias;
            lock (_items)
            {
                if (_items.Count >= MaxItems)
                    return SaveResult.LimitReached;
                if (Contains(trimmed))
                    return SaveResult.Duplicate;
                _items.Add(new SnippetItem(trimmed, expansion, true));
                return SaveResult.Added;
            }
        }
        catch
        {
            return SaveResult.EmptyTrigger;
        }
    }

    /// <summary>
    /// Replaces the snippet found at <paramref name="originalTrigger"/> in
    /// place (order and pause state kept). Saving its own unchanged trigger is
    /// never a duplicate, and a word it already owns stays allowed.
    /// Never throws.
    /// </summary>
    public SaveResult TryUpdate(
        string? originalTrigger, string? trigger, string? text,
        Func<string, bool>? reserved = null,
        Func<string, bool>? listReserved = null)
    {
        try
        {
            string trimmed = (trigger ?? string.Empty).Trim();
            string expansion = text ?? string.Empty;
            SaveResult shape = Validate(trimmed, expansion);
            if (shape != SaveResult.Added)
                return shape;
            bool sameAsBefore =
                string.Equals(trimmed, (originalTrigger ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
            if (!sameAsBefore && IsReservedByAlias(trimmed, reserved))
                return SaveResult.ReservedByAlias;
            if (!sameAsBefore && IsReservedByListAlias(trimmed, listReserved))
                return SaveResult.ReservedByListAlias;
            lock (_items)
            {
                int at = IndexOf(originalTrigger);
                if (at < 0)
                    return SaveResult.NotFound;
                int other = IndexOf(trimmed);
                if (other >= 0 && other != at)
                    return SaveResult.Duplicate;
                _items[at] = _items[at] with { Trigger = trimmed, Text = expansion };
                return SaveResult.Updated;
            }
        }
        catch
        {
            return SaveResult.EmptyTrigger;
        }
    }

    /// <summary>Removes. False when missing. Never throws.</summary>
    public bool Remove(string? trigger)
    {
        try
        {
            lock (_items)
            {
                int at = IndexOf(trigger);
                if (at < 0)
                    return false;
                _items.RemoveAt(at);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Moves one place up among snippets in the same state. False at the top
    /// of its group or when missing. Never throws.
    /// </summary>
    public bool MoveUp(string? trigger) => MoveWithinGroup(trigger, -1);

    /// <summary>
    /// Moves one place down among snippets in the same state. False at the
    /// bottom of its group or when missing. Never throws.
    /// </summary>
    public bool MoveDown(string? trigger) => MoveWithinGroup(trigger, 1);

    /// <summary>
    /// Swaps with the nearest neighbour that shares this snippet's pause
    /// state. The page draws ON and PAUSED as two groups, so a cross-group
    /// swap would move a row with no visible effect (owner decision
    /// 2026-11-19). Never throws.
    /// </summary>
    private bool MoveWithinGroup(string? trigger, int direction)
    {
        try
        {
            lock (_items)
            {
                int at = IndexOf(trigger);
                if (at < 0)
                    return false;
                bool enabled = _items[at].Enabled;
                int neighbour = at + direction;
                while (neighbour >= 0 && neighbour < _items.Count
                       && _items[neighbour].Enabled != enabled)
                {
                    neighbour += direction;
                }
                if (neighbour < 0 || neighbour >= _items.Count)
                    return false;
                (_items[neighbour], _items[at]) = (_items[at], _items[neighbour]);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Flips the per-snippet pause switch. False when missing. Never throws.</summary>
    public bool Toggle(string? trigger)
    {
        try
        {
            lock (_items)
            {
                int at = IndexOf(trigger);
                if (at < 0)
                    return false;
                _items[at] = _items[at] with { Enabled = !_items[at].Enabled };
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Snapshot for <see cref="SnippetSettings"/>. Never throws.</summary>
    public List<SnippetItem> ToSaved()
    {
        try
        {
            lock (_items) { return _items.ToList(); }
        }
        catch
        {
            return new List<SnippetItem>();
        }
    }

    /// <summary>
    /// True when a saved trigger is alias-shaped and names
    /// <paramref name="aliasName"/> (rule 19: an alias and a snippet can never
    /// be the same word). The alias store's one question. Never throws.
    /// </summary>
    public bool OwnsAliasWord(string? aliasName)
    {
        try
        {
            string needle = FolderAliases.NormalizeAlias(aliasName);
            if (!FolderAliases.IsAliasNameValid(needle))
                return false;
            lock (_items)
            {
                foreach (SnippetItem item in _items)
                {
                    if (string.Equals(AliasToken.NameOf(item.Trigger), needle, StringComparison.Ordinal))
                        return true;
                }
            }
        }
        catch { }
        return false;
    }

    /// <summary>
    /// True when <paramref name="trigger"/> is alias-shaped and the alias
    /// store already owns that word. The one shared check for the store's
    /// refusal and the page's live hint, so they can never disagree.
    /// Never throws.
    /// </summary>
    public static bool IsReservedByAlias(string? trigger, Func<string, bool>? aliasOwner)
    {
        string? name = AliasToken.NameOf(trigger);
        if (name is null || aliasOwner is null)
            return false;
        try { return aliasOwner(name); }
        catch { return false; }
    }

    /// <summary>
    /// True when <paramref name="trigger"/> is alias-shaped and the list
    /// store already owns that word. The one shared check for the store's
    /// refusal and the page's live hint, so they can never disagree.
    /// Never throws.
    /// </summary>
    public static bool IsReservedByListAlias(string? trigger, Func<string, bool>? listOwner)
    {
        string? name = AliasToken.NameOf(trigger);
        if (name is null || listOwner is null)
            return false;
        try { return listOwner(name); }
        catch { return false; }
    }

    /// <summary>
    /// True when a saved trigger ends in a letter or digit, so the owner gets
    /// the mid-word warning (Bucket 2). Never throws.
    /// </summary>
    public static bool EndsMidWord(string? trigger)
    {
        string trimmed = (trigger ?? string.Empty).Trim();
        return trimmed.Length != 0 && char.IsLetterOrDigit(trimmed[trimmed.Length - 1]);
    }

    private static SaveResult Validate(string trigger, string text)
    {
        if (trigger.Length == 0)
            return SaveResult.EmptyTrigger;
        foreach (char c in trigger)
        {
            if (char.IsWhiteSpace(c))
                return SaveResult.TriggerHasSpaces;
        }
        if (trigger.Length > MaxTriggerLength)
            return SaveResult.TriggerTooLong;
        if (text.Length > MaxTextLength)
            return SaveResult.TextTooLong;
        return SaveResult.Added;
    }

    private static bool IsValidTrigger(string trigger) =>
        trigger.Length is > 0 and <= MaxTriggerLength
        && !trigger.Any(char.IsWhiteSpace);

    private bool Contains(string trigger) => IndexOf(trigger) >= 0;

    private int IndexOf(string? trigger)
    {
        string needle = (trigger ?? string.Empty).Trim();
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].Trigger, needle, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
