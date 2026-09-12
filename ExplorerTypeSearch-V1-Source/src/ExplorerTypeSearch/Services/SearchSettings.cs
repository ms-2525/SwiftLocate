using System.IO;
using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Persisted user search preferences (owner requirements: AND/OR match-mode
/// toggle + visible result limit 5–50, both in the popup's settings menu,
/// plus popup size 50/75/100% in the same menu).
/// Single owner for the settings' storage shape, location, range policy,
/// and fail-soft policy.
/// Location mirrors the log sink family:
/// <c>%LocalAppData%\SwiftLocate\settings.json</c> (temp fallback).
/// Fail-soft everywhere, never throws: a missing/corrupt/unreadable file
/// loads factory defaults (AND, 20 results, 100% size), and a failed save is
/// silently dropped — losing a preference must never break searching (same
/// precedent as the popup positioning and icon fallbacks).
/// Shape is intentionally minimal flat JSON
/// (<c>{"matchMode":"and","maxResults":20,"popupScale":1}</c>); unknown values
/// read as defaults so newer files degrade gracefully. Out-of-range
/// <c>maxResults</c> values clamp into range (see
/// <see cref="ClampMaxResults"/>); a missing/unparsable value reads as the
/// default, so pre-limit files keep working. The same holds for
/// <c>popupScale</c> (see <see cref="NormalizePopupScale"/>): pre-size files
/// keep working at 100% — today's exact tree.
/// </summary>
public sealed class SearchSettings
{
    /// <summary>
    /// Minimum visible result limit (owns the range floor with
    /// <see cref="MaxMaxResults"/>).
    /// </summary>
    public const int MinMaxResults = 5;

    /// <summary>
    /// Maximum visible result limit. Aliases the ranker's absolute ceiling
    /// (<see cref="SearchResultRanker.VisibleCap"/>) so one constant owns
    /// the ceiling — never re-declare 50 here.
    /// </summary>
    public const int MaxMaxResults = SearchResultRanker.VisibleCap;

    /// <summary>Factory-default visible result limit (owner decision).</summary>
    public const int DefaultMaxResults = 20;

    /// <summary>
    /// Factory-default popup scale: 100% — today's exact tree (same window
    /// size, no transform). Pre-size settings files land here.
    /// </summary>
    public const double DefaultPopupScale = 1.0;

    /// <summary>
    /// Allowed popup scales (owner decision): 50% compact, 75% medium, 100%
    /// regular. Single owner: the popup, the controller, and load all funnel
    /// through <see cref="NormalizePopupScale"/> so no second scale rule can
    /// diverge.
    /// </summary>
    public static IReadOnlyList<double> AllowedPopupScales { get; } =
        new[] { 0.5, 0.75, 1.0 };

    /// <summary>Word-combination mode. Default <see cref="SearchMatchMode.And"/>.</summary>
    public SearchMatchMode MatchMode { get; set; } = SearchMatchMode.And;

    private int _maxResults = DefaultMaxResults;

    /// <summary>
    /// Visible result limit. Always kept inside
    /// [<see cref="MinMaxResults"/>, <see cref="MaxMaxResults"/>]: the
    /// setter clamps (fail-soft, like the rest of this class — never throws).
    /// Default <see cref="DefaultMaxResults"/>.
    /// </summary>
    public int MaxResults
    {
        get => _maxResults;
        set => _maxResults = ClampMaxResults(value);
    }

    /// <summary>
    /// Clamps a candidate limit into
    /// [<see cref="MinMaxResults"/>, <see cref="MaxMaxResults"/>]. Single
    /// range owner: the popup, the orchestrator, and load all funnel through
    /// here so no second clamp rule can diverge.
    /// </summary>
    public static int ClampMaxResults(int value) =>
        Math.Clamp(value, MinMaxResults, MaxMaxResults);

    private double _popupScale = DefaultPopupScale;

    /// <summary>
    /// Popup scale. Always kept inside <see cref="AllowedPopupScales"/>: the
    /// setter snaps (fail-soft, like the rest of this class — never throws).
    /// Default <see cref="DefaultPopupScale"/> (100%, today's exact tree).
    /// </summary>
    public double PopupScale
    {
        get => _popupScale;
        set => _popupScale = NormalizePopupScale(value);
    }

    /// <summary>
    /// Snaps a candidate scale to the nearest entry of
    /// <see cref="AllowedPopupScales"/>. Non-finite values read as
    /// <see cref="DefaultPopupScale"/> so a hand-edited file can never park
    /// an unreadable popup. Single scale owner: the popup, the controller,
    /// and load all funnel through here.
    /// </summary>
    public static double NormalizePopupScale(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return DefaultPopupScale;
        double best = DefaultPopupScale;
        double bestGap = double.MaxValue;
        foreach (double allowed in AllowedPopupScales)
        {
            double gap = Math.Abs(allowed - value);
            if (gap < bestGap)
            {
                bestGap = gap;
                best = allowed;
            }
        }
        return best;
    }

    /// <summary>Production settings path. Never throws (falls back to temp).</summary>
    public static string DefaultPath()
    {
        try
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SwiftLocate", "settings.json");
        }
        catch
        {
            try { return Path.Combine(Path.GetTempPath(), "SwiftLocate-settings.json"); }
            catch { return "SwiftLocate-settings.json"; }
        }
    }

    /// <summary>Loads settings; missing/corrupt/unknown content yields defaults. Never throws.</summary>
    public static SearchSettings Load(string? path = null)
    {
        try
        {
            string file = string.IsNullOrWhiteSpace(path) ? DefaultPath() : path;
            if (!File.Exists(file))
                return new SearchSettings();
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return new SearchSettings();
            var settings = new SearchSettings();
            if (doc.RootElement.TryGetProperty("matchMode", out var mode) &&
                mode.ValueKind == JsonValueKind.String)
            {
                string value = mode.GetString() ?? string.Empty;
                if (value.Equals("or", StringComparison.OrdinalIgnoreCase))
                    settings.MatchMode = SearchMatchMode.Or;
                else if (value.Equals("and", StringComparison.OrdinalIgnoreCase))
                    settings.MatchMode = SearchMatchMode.And;
            }
            if (doc.RootElement.TryGetProperty("maxResults", out var max) &&
                max.ValueKind == JsonValueKind.Number &&
                max.TryGetInt32(out int maxResults))
            {
                // Clamp (not default): a hand-edited 200 still means "max",
                // a 2 still means "min" — only garbage types fall to default.
                settings.MaxResults = maxResults;
            }
            if (doc.RootElement.TryGetProperty("popupScale", out var scale) &&
                scale.ValueKind == JsonValueKind.Number &&
                scale.TryGetDouble(out double popupScale))
            {
                // Snap (not default): a hand-edited 0.6 still means "nearest
                // allowed" — only garbage types fall to 100%. Missing key
                // keeps the default, so pre-size files render today's tree.
                settings.PopupScale = popupScale;
            }
            return settings;
        }
        catch
        {
            return new SearchSettings();
        }
    }

    /// <summary>Persists settings. Never throws (failures are dropped).</summary>
    public void Save(string? path = null)
    {
        try
        {
            string file = string.IsNullOrWhiteSpace(path) ? DefaultPath() : path;
            string? directory = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string mode = MatchMode == SearchMatchMode.Or ? "or" : "and";
            string scale = PopupScale.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(file,
                "{\"matchMode\":\"" + mode + "\",\"maxResults\":" + MaxResults.ToString()
                + ",\"popupScale\":" + scale + "}");
        }
        catch { }
    }
}
