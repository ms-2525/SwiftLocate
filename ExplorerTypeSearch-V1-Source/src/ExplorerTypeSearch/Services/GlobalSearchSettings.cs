using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Saved global-Global Search choices — a separate component with ONE
/// master switch (owner requirement 2026-11-11). Default ON, because the
/// owner asked for this feature; turning it off removes the shortcut and the
/// window without touching the shared lists.
/// The nested shape is
/// <c>{"enabled":bool,"shortcut":"...","showHistory":bool}</c>.
/// Missing switches read as <c>true</c> so an upgraded file looks exactly like
/// today; favourites are per entry in <see cref="FolderPanelSettings"/>.
/// Never throws. Mirrors <see cref="FolderPanelSettings"/>.
/// </summary>
public sealed class GlobalSearchSettings
{
    /// <summary>True until the owner turns the component off.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Persisted gesture label (see <see cref="ShortcutGesture"/>). An
    /// unreadable value reads as the factory default (Ctrl twice).
    /// </summary>
    public string Shortcut { get; set; } = ShortcutGesture.DefaultText;

    /// <summary>
    /// The old section-level favourites switch read from an upgraded file.
    /// Applied once to favourites that have no per-entry flags, then ignored
    /// and never written again. True when missing.
    /// </summary>
    public bool LegacyShowFavourites { get; set; } = true;

    /// <summary>Show the shared History list in Global Search.</summary>
    public bool ShowHistory { get; set; } = true;

    /// <summary>
    /// Include Hidden files and folders in Global Search's whole-disk results
    /// (owner requirement 2026-11-22: <c>C:\Users\&lt;name&gt;\AppData</c>
    /// never matched). Windows marks AppData Hidden, and every search surface
    /// drops hidden rows, so it could not be found. Default OFF keeps today's
    /// behaviour exactly; ON applies to Global Search only.
    /// </summary>
    public bool ShowHidden { get; set; }

    /// <summary>
    /// How the whole-disk <c>Search results</c> are ordered. Default
    /// <see cref="GlobalSearchOrder.Relevance"/> is today's order.
    /// </summary>
    public GlobalSearchOrder Order { get; set; } = GlobalSearchOrder.Relevance;

    /// <summary>
    /// Minimum whole-disk rows (owner decision: the same 5 the Explorer popup
    /// offers, so neither surface can be set to an unusable one-row list).
    /// </summary>
    public const int MinMaxResults = 5;

    /// <summary>
    /// Maximum whole-disk rows. Deliberately HIGHER than the Explorer popup's
    /// ceiling: Global Search is a dedicated surface with a full scroll view,
    /// while the popup is a floating list over Explorer. This is the whole-disk
    /// row cap, so <see cref="GlobalSearchController.DiskResultCap"/> aliases
    /// it — never re-declare 100 elsewhere.
    /// </summary>
    public const int MaxMaxResults = 100;

    /// <summary>Factory default whole-disk rows.</summary>
    public const int DefaultMaxResults = 20;

    private int _maxResults = DefaultMaxResults;

    /// <summary>
    /// Visible whole-disk rows in Global Search. Independent of
    /// <see cref="SearchSettings.MaxResults"/>: changing the Explorer popup's
    /// Max results row no longer moves Global Search. Always kept inside
    /// [<see cref="MinMaxResults"/>, <see cref="MaxMaxResults"/>]; the setter
    /// clamps (fail-soft like the rest of this class — never throws).
    /// </summary>
    public int MaxResults
    {
        get => _maxResults;
        set => _maxResults = ClampMaxResults(value);
    }

    /// <summary>
    /// Clamps a candidate whole-disk limit into
    /// [<see cref="MinMaxResults"/>, <see cref="MaxMaxResults"/>]. Single range
    /// owner: the settings page slider, the controller, and load all funnel
    /// through here so no second clamp rule can diverge.
    /// </summary>
    public static int ClampMaxResults(int value) =>
        Math.Clamp(value, MinMaxResults, MaxMaxResults);

    /// <summary>The gesture this object represents (never null).</summary>
    public ShortcutGesture Gesture() => ShortcutGesture.Parse(Shortcut);

    /// <summary>
    /// Reads <c>globalSearch</c> from a settings object. Missing, null, or
    /// the wrong shape is the factory default. Each bad field falls back on
    /// its own. Never throws.
    /// </summary>
    public static GlobalSearchSettings Read(JsonElement root)
    {
        var options = new GlobalSearchSettings();
        try
        {
            if (root.ValueKind != JsonValueKind.Object)
                return options;
            if (!root.TryGetProperty("globalSearch", out JsonElement node) ||
                node.ValueKind != JsonValueKind.Object)
                return options;

            if (node.TryGetProperty("enabled", out JsonElement enabled) &&
                (enabled.ValueKind == JsonValueKind.True || enabled.ValueKind == JsonValueKind.False))
            {
                options.Enabled = enabled.GetBoolean();
            }

            if (node.TryGetProperty("shortcut", out JsonElement shortcut) &&
                shortcut.ValueKind == JsonValueKind.String)
            {
                // Parse, not trust: a corrupt value becomes Ctrl twice.
                options.Shortcut = ShortcutGesture.Parse(shortcut.GetString()).ToSaved();
            }

            if (node.TryGetProperty("showFavourites", out JsonElement fav) &&
                (fav.ValueKind == JsonValueKind.True || fav.ValueKind == JsonValueKind.False))
            {
                options.LegacyShowFavourites = fav.GetBoolean();
            }

            if (node.TryGetProperty("showHistory", out JsonElement hist) &&
                (hist.ValueKind == JsonValueKind.True || hist.ValueKind == JsonValueKind.False))
            {
                options.ShowHistory = hist.GetBoolean();
            }

            if (node.TryGetProperty("showHidden", out JsonElement hidden) &&
                (hidden.ValueKind == JsonValueKind.True || hidden.ValueKind == JsonValueKind.False))
            {
                options.ShowHidden = hidden.GetBoolean();
            }

            if (node.TryGetProperty("order", out JsonElement order) &&
                order.ValueKind == JsonValueKind.String)
            {
                // Parse, not trust: an unknown word is the default order.
                options.Order = order.GetString() == "shortestPath"
                    ? GlobalSearchOrder.ShortestPath
                    : GlobalSearchOrder.Relevance;
            }

            if (node.TryGetProperty("maxResults", out JsonElement limit) &&
                limit.ValueKind == JsonValueKind.Number &&
                limit.TryGetInt32(out int saved))
            {
                // Clamp, not default: a hand-edited 500 still means "max".
                options.MaxResults = saved;
            }
        }
        catch { }
        return options;
    }

    /// <summary>
    /// Appends the nested object to serializer-built settings JSON. All
    /// factory defaults (on, default shortcut, both sections shown) return
    /// <paramref name="settingsJson"/> unchanged so an untouched file stays
    /// byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(string settingsJson, GlobalSearchSettings? options)
    {
        try
        {
            if (options is null)
                return settingsJson;
            bool factory = options.Enabled
                && options.Gesture().ToSaved() == ShortcutGesture.DefaultText
                && options.ShowHistory
                && !options.ShowHidden
                && options.Order == GlobalSearchOrder.Relevance
                && options.MaxResults == DefaultMaxResults;
            if (factory)
                return settingsJson;
            // Key order is the file's existing order, with maxResults last and
            // present only when the owner moved it: a default limit writes no
            // new key, so an upgraded file stays recognisably the same shape.
            var saved = new Dictionary<string, object>
            {
                ["enabled"] = options.Enabled,
                ["shortcut"] = options.Gesture().ToSaved(),
                ["showHistory"] = options.ShowHistory,
            };
            if (options.ShowHidden)
                saved["showHidden"] = true;
            if (options.Order == GlobalSearchOrder.ShortestPath)
                saved["order"] = "shortestPath";
            if (options.MaxResults != DefaultMaxResults)
                saved["maxResults"] = options.MaxResults;
            return SettingsJson.Append(settingsJson, "globalSearch", saved);
        }
        catch
        {
            return settingsJson;
        }
    }
}
