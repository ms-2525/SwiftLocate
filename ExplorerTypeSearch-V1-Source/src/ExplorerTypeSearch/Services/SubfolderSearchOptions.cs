using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Saved subfolder-search choices. Default off, half the result slots.
/// The nested settings shape is <c>{"include":bool,"share":double}</c>.
/// While both values are the factory default the key is omitted, so a
/// save still writes today's three-key file. Old files with no key load
/// as off. Never throws.
/// </summary>
public sealed class SubfolderSearchOptions
{
    /// <summary>Half the visible slots, the spec default.</summary>
    public const double DefaultShare = 0.5;

    /// <summary>Overflow mode: deeper rows use only leftover slots.</summary>
    public const double MinShare = 0;

    /// <summary>Spec ceiling. Above this clamps here.</summary>
    public const double MaxShare = 0.9;

    /// <summary>False until the owner turns the switch on.</summary>
    public bool IncludeSubfolders { get; set; }

    private double _share = DefaultShare;

    /// <summary>
    /// Fraction of <c>MaxResults</c> reserved for deeper rows.
    /// Clamped to [<see cref="MinShare"/>, <see cref="MaxShare"/>].
    /// A non-finite value reads as <see cref="DefaultShare"/>.
    /// </summary>
    public double SubfolderShare
    {
        get => _share;
        set => _share = NormalizeShare(value);
    }

    /// <summary>Single clamp for the share. Non-finite values are the default.</summary>
    public static double NormalizeShare(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return DefaultShare;
        return Math.Clamp(value, MinShare, MaxShare);
    }

    public readonly record struct SubfolderSplit(int DirectCap, int SubCap);

    /// <summary>
    /// Slot split. Share above zero reserves <c>floor(max * share)</c>
    /// deeper slots. Share zero gives deeper rows only the slots the
    /// direct group did not use.
    /// </summary>
    public static SubfolderSplit Split(int maxResults, double share, int directShown)
    {
        if (maxResults < 0)
            maxResults = 0;
        if (directShown < 0)
            directShown = 0;
        double normalized = NormalizeShare(share);
        if (normalized == 0)
        {
            int used = Math.Min(directShown, maxResults);
            return new SubfolderSplit(maxResults, maxResults - used);
        }

        int subCap = (int)Math.Floor(maxResults * normalized);
        return new SubfolderSplit(maxResults - subCap, subCap);
    }

    /// <summary>True when a save must not add the nested key.</summary>
    public static bool IsFactoryDefault(SubfolderSearchOptions? options) =>
        options is null || (!options.IncludeSubfolders && options.SubfolderShare == DefaultShare);

    /// <summary>
    /// Reads <c>subfolders</c> from a settings object. Missing, null, or
    /// the wrong shape is the factory default. A bad <c>include</c> or
    /// <c>share</c> leaves that one field at its default. Never throws.
    /// </summary>
    public static SubfolderSearchOptions Read(JsonElement root)
    {
        var options = new SubfolderSearchOptions();
        if (root.ValueKind != JsonValueKind.Object)
            return options;
        if (!root.TryGetProperty("subfolders", out JsonElement node) ||
            node.ValueKind != JsonValueKind.Object)
            return options;

        if (node.TryGetProperty("include", out JsonElement include) &&
            (include.ValueKind == JsonValueKind.True || include.ValueKind == JsonValueKind.False))
        {
            options.IncludeSubfolders = include.GetBoolean();
        }

        if (node.TryGetProperty("share", out JsonElement share) &&
            share.ValueKind == JsonValueKind.Number &&
            share.TryGetDouble(out double shareValue))
        {
            options.SubfolderShare = shareValue;
        }

        return options;
    }

    /// <summary>
    /// Appends the nested object to serializer-built settings JSON.
    /// Factory defaults return <paramref name="settingsJson"/> unchanged
    /// so today's file stays byte-identical. The nested object is
    /// serializer-built; user text is never concatenated.
    /// </summary>
    public static string MergeSavedJson(string settingsJson, SubfolderSearchOptions? options)
    {
        if (IsFactoryDefault(options) || string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}')
            return settingsJson;

        string nested = JsonSerializer.Serialize(new
        {
            include = options!.IncludeSubfolders,
            share = options.SubfolderShare,
        });
        return string.Concat(
            settingsJson.AsSpan(0, settingsJson.Length - 1),
            ",\"subfolders\":",
            nested,
            "}");
    }
}
