using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Saved folder-panel choices. Default OFF: with it off the app is today's
/// app (no panel window, no Explorer reading, no timers, no keyboard
/// changes). The nested settings shape is
/// <c>{"enabled":bool,"history":[...],"favourites":[...],"panelHeight":number}</c>.
/// While every value is the factory default the key is omitted, so a save
/// still writes today's file byte-identical. Old files with no key load as
/// off with empty lists. Never throws. Mirrors
/// <see cref="SubfolderSearchOptions"/>.
/// </summary>
public sealed class FolderPanelSettings
{
    /// <summary>False until the owner turns the switch on in the lens menu.</summary>
    public bool Enabled { get; set; }

    /// <summary>Saved history, newest first (capped by the history owner on load).</summary>
    public List<string> History { get; set; } = new();

    /// <summary>Saved favourites, in user order (cleaned by the favourites owner on load).</summary>
    public List<string> Favourites { get; set; } = new();

    /// <summary>
    /// Per-favourite display flags, keyed by folder path. A path missing here
    /// is shown in both surfaces. Only non-default entries are written.
    /// </summary>
    public Dictionary<string, FavouriteDisplay> FavouriteDisplay { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The old section-level favourites switch read from an upgraded file.
    /// Applied once to entries that have no per-entry flags, then ignored and
    /// never written again. True when missing.
    /// </summary>
    public bool LegacyShowFavourites { get; set; } = true;

    /// <summary>
    /// Show the shared History list in the Open/Save panel. True when missing
    /// so an upgraded file shows exactly today's panel.
    /// </summary>
    public bool ShowHistory { get; set; } = true;

    /// <summary>
    /// User-dragged panel height in DIPs at 100% (top-border resize). Null
    /// means the factory default (the <c>FolderPanelHeight</c> theme token):
    /// the key is then omitted so today's file stays byte-identical. Always
    /// kept inside [<see cref="MinPanelHeightDip"/>,
    /// <see cref="MaxPanelHeightDip"/>] via <see cref="NormalizePanelHeight"/>;
    /// non-finite values read as null. Never throws.
    /// </summary>
    public double? PanelHeightDip { get; set; }

    /// <summary>Smallest draggable panel height in DIPs (search bar + footer + a row).</summary>
    public const double MinPanelHeightDip = 240;

    /// <summary>Largest draggable panel height in DIPs (small screens still shrink via placement fit).</summary>
    public const double MaxPanelHeightDip = 800;

    /// <summary>
    /// Clamps a dragged height into range at whole-DIP resolution. Non-finite
    /// values read as null (factory default). Single height owner: the view,
    /// the controller, and load all funnel through here so no second clamp
    /// rule can diverge.
    /// </summary>
    public static double? NormalizePanelHeight(double? value)
    {
        if (value is not double v || double.IsNaN(v) || double.IsInfinity(v))
            return null;
        return Math.Clamp(Math.Round(v), MinPanelHeightDip, MaxPanelHeightDip);
    }

    /// <summary>True when a save must not add the nested key.</summary>
    public static bool IsFactoryDefault(FolderPanelSettings? options) =>
        options is null || (!options.Enabled && options.History.Count == 0 && options.Favourites.Count == 0
            && options.FavouriteDisplay.Count == 0 && options.ShowHistory
            && NormalizePanelHeight(options.PanelHeightDip) is null);

    /// <summary>
    /// Reads <c>folderPanel</c> from a settings object. Missing, null, or
    /// the wrong shape is the factory default. A bad <c>enabled</c> leaves
    /// the field at its default. Never throws.
    /// </summary>
    public static FolderPanelSettings Read(JsonElement root)
    {
        var options = new FolderPanelSettings();
        try
        {
            if (root.ValueKind != JsonValueKind.Object)
                return options;
            if (!root.TryGetProperty("folderPanel", out JsonElement node) ||
                node.ValueKind != JsonValueKind.Object)
                return options;

            if (node.TryGetProperty("enabled", out JsonElement enabled) &&
                (enabled.ValueKind == JsonValueKind.True || enabled.ValueKind == JsonValueKind.False))
            {
                options.Enabled = enabled.GetBoolean();
            }

            if (node.TryGetProperty("history", out JsonElement history) &&
                history.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in history.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.String)
                    {
                        string path = (entry.GetString() ?? string.Empty).Trim();
                        if (path.Length != 0)
                            options.History.Add(path);
                    }
                }
            }

            if (node.TryGetProperty("favourites", out JsonElement favourites) &&
                favourites.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in favourites.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.String)
                    {
                        string path = (entry.GetString() ?? string.Empty).Trim();
                        if (path.Length != 0)
                            options.Favourites.Add(path);
                    }
                }
            }

            if (node.TryGetProperty("favouriteDisplay", out JsonElement display) &&
                display.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty entry in display.EnumerateObject())
                {
                    if (entry.Value.ValueKind != JsonValueKind.Object)
                        continue;
                    var value = new FavouriteDisplay();
                    if (entry.Value.TryGetProperty("panel", out JsonElement panel) &&
                        (panel.ValueKind == JsonValueKind.True || panel.ValueKind == JsonValueKind.False))
                    {
                        value.Panel = panel.GetBoolean();
                    }
                    if (entry.Value.TryGetProperty("globalSearch", out JsonElement global) &&
                        (global.ValueKind == JsonValueKind.True || global.ValueKind == JsonValueKind.False))
                    {
                        value.GlobalSearch = global.GetBoolean();
                    }
                    // The dictionary is case-insensitive, so a hand-edited file
                    // carrying "D:\A" and "d:\a" would throw here and cost every
                    // key after this block. First spelling wins.
                    if (options.FavouriteDisplay.ContainsKey(entry.Name))
                        continue;
                    options.FavouriteDisplay[entry.Name] = value;
                }
            }

            if (node.TryGetProperty("showFavourites", out JsonElement legacyShowFavourites) &&
                (legacyShowFavourites.ValueKind == JsonValueKind.True ||
                 legacyShowFavourites.ValueKind == JsonValueKind.False))
            {
                options.LegacyShowFavourites = legacyShowFavourites.GetBoolean();
            }

            if (node.TryGetProperty("showHistory", out JsonElement showHistory) &&
                (showHistory.ValueKind == JsonValueKind.True || showHistory.ValueKind == JsonValueKind.False))
            {
                options.ShowHistory = showHistory.GetBoolean();
            }

            if (node.TryGetProperty("panelHeight", out JsonElement height) &&
                height.ValueKind == JsonValueKind.Number &&
                height.TryGetDouble(out double panelHeight))
            {
                // Snap (not default): a hand-edited 100 still means "min",
                // a 2000 still means "max" — only garbage types fall to null.
                options.PanelHeightDip = NormalizePanelHeight(panelHeight);
            }
        }
        catch { }
        return options;
    }

    /// <summary>
    /// Appends the nested object to serializer-built settings JSON.
    /// Factory defaults return <paramref name="settingsJson"/> unchanged
    /// so today's file stays byte-identical. Never throws.
    /// </summary>
    public static string MergeSavedJson(string settingsJson, FolderPanelSettings? options)
    {
        try
        {
            if (IsFactoryDefault(options))
                return settingsJson;

            var payload = new Dictionary<string, object?>
            {
                ["enabled"] = options!.Enabled,
                ["history"] = options.History,
                ["favourites"] = options.Favourites,
                ["showHistory"] = options.ShowHistory,
                ["panelHeight"] = NormalizePanelHeight(options.PanelHeightDip),
            };
            if (options.FavouriteDisplay.Count != 0)
                payload["favouriteDisplay"] = options.FavouriteDisplay;
            return SettingsJson.Append(settingsJson, "folderPanel", payload);
        }
        catch
        {
            return settingsJson;
        }
    }
}

/// <summary>
/// One favourite's two display switches. Both default true so a path missing
/// from the saved map is shown everywhere. Serialized as
/// <c>{"panel":true,"globalSearch":false}</c>.
/// </summary>
public sealed class FavouriteDisplay
{
    [JsonPropertyName("panel")]
    public bool Panel { get; set; } = true;

    [JsonPropertyName("globalSearch")]
    public bool GlobalSearch { get; set; } = true;
}
