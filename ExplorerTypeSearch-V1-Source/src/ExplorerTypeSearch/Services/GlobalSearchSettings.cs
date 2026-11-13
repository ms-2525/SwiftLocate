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

    /// <summary>Show the shared recent list in Global Search.</summary>
    public bool ShowHistory { get; set; } = true;

    /// <summary>The gesture this object represents (never null).</summary>
    public ShortcutGesture Gesture() => ShortcutGesture.Parse(Shortcut);

    /// <summary>True when a save must not add the nested key.</summary>
    public static bool IsFactoryDefault(GlobalSearchSettings? options) =>
        options is null || options.Enabled;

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
                && options.ShowHistory;
            if (factory || string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}')
                return settingsJson;

            string nested = JsonSerializer.Serialize(new
            {
                enabled = options.Enabled,
                shortcut = options.Gesture().ToSaved(),
                showHistory = options.ShowHistory,
            });
            return string.Concat(
                settingsJson.AsSpan(0, settingsJson.Length - 1),
                ",\"globalSearch\":",
                nested,
                "}");
        }
        catch
        {
            return settingsJson;
        }
    }
}
