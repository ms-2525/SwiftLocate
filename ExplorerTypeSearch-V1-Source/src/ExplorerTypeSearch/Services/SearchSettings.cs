using System.IO;
using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Persisted user search preferences (owner requirements: AND/OR match-mode
/// toggle + visible result limit 5–50, both in the popup's settings menu,
/// plus popup size 65–100% slider in the same menu).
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
    /// Minimum popup scale (owner decision): 65%. Pairs with
    /// <see cref="MaxPopupScale"/> (100%). Single range owner alongside
    /// <see cref="ClampMaxResults"/>: the popup slider, the controller, and
    /// load all funnel through <see cref="NormalizePopupScale"/> so no
    /// second scale rule can diverge.
    /// </summary>
    public const double MinPopupScale = 0.65;

    /// <summary>
    /// Maximum popup scale: 100% (today's exact tree). See
    /// <see cref="MinPopupScale"/>.
    /// </summary>
    public const double MaxPopupScale = 1.0;

    /// <summary>Slider floor in percent (mirrors <see cref="MinPopupScale"/>).</summary>
    public const int MinPopupScalePercent = 65;

    /// <summary>Slider ceiling in percent (mirrors <see cref="MaxPopupScale"/>).</summary>
    public const int MaxPopupScalePercent = 100;

    /// <summary>
    /// Factory-default popup height in DIPs at 100% (mirrors the
    /// <c>PopupHeight</c> theme token). Only a user drag changes it.
    /// </summary>
    public const double DefaultPopupHeightDip = 450;

    /// <summary>Smallest draggable popup height in DIPs (same floor as the folder panel).</summary>
    public const double MinPopupHeightDip = 240;

    /// <summary>Largest draggable popup height in DIPs (small screens still shrink via placement fit).</summary>
    public const double MaxPopupHeightDip = 800;

    /// <summary>
    /// User-dragged popup height in DIPs at 100% (top-border resize, shared
    /// by the Explorer and the Open/Save sessions — one window, one value).
    /// Null means the factory default: the key is then omitted so today's
    /// file stays byte-identical. Always kept inside
    /// [<see cref="MinPopupHeightDip"/>, <see cref="MaxPopupHeightDip"/>] via
    /// <see cref="NormalizePopupHeight"/>; non-finite values read as null.
    /// Never throws.
    /// </summary>
    public double? PopupHeightDip { get; set; }

    /// <summary>
    /// Clamps a dragged height into range at whole-DIP resolution. Non-finite
    /// values read as null (factory default). Single popup-height owner: the
    /// view, the controller, and load all funnel through here so no second
    /// clamp rule can diverge (mirrors
    /// <see cref="FolderPanelSettings.NormalizePanelHeight"/>).
    /// </summary>
    public static double? NormalizePopupHeight(double? value)
    {
        if (value is not double v || double.IsNaN(v) || double.IsInfinity(v))
            return null;
        return Math.Clamp(Math.Round(v), MinPopupHeightDip, MaxPopupHeightDip);
    }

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
    /// Popup scale. Always kept inside [<see cref="MinPopupScale"/>,
    /// <see cref="MaxPopupScale"/>]: the setter clamps (fail-soft, like the
    /// rest of this class — never throws). Default
    /// <see cref="DefaultPopupScale"/> (100%, today's exact tree).
    /// </summary>
    public double PopupScale
    {
        get => _popupScale;
        set => _popupScale = NormalizePopupScale(value);
    }

    /// <summary>
    /// Clamps a candidate scale into [<see cref="MinPopupScale"/>,
    /// <see cref="MaxPopupScale"/>] at 1% resolution (slider parity: the
    /// popup slider moves in whole percent, so the stored value is always a
    /// whole percent). Non-finite values read as
    /// <see cref="DefaultPopupScale"/> so a hand-edited file can never park
    /// an unreadable popup. Single scale owner: the popup, the controller,
    /// and load all funnel through here.
    /// </summary>
    public static double NormalizePopupScale(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return DefaultPopupScale;
        double percent = Math.Round(value * 100);
        percent = Math.Clamp(percent, MinPopupScalePercent, MaxPopupScalePercent);
        return percent / 100.0;
    }

    /// <summary>
    /// Pill text for a scale (e.g. <c>1.0 → "100%"</c>, <c>0.65 → "65%"</c>).
    /// Computed from the normalized value so it cannot disagree with
    /// <see cref="NormalizePopupScale"/>.
    /// </summary>
    public static string PopupScalePercent(double value) =>
        ((int)Math.Round(NormalizePopupScale(value) * 100)).ToString() + "%";

    /// <summary>
    /// Quick-jump presets for the popup-size pill (owner decision): 100%,
    /// 90%, 80%, 75% in click-cycle order. The slider still picks any
    /// 65–100%; the pill only jumps between these four. Single preset
    /// owner: the popup's pill click funnels through
    /// <see cref="NextPresetPopupScale"/> so no second order can diverge.
    /// </summary>
    public static IReadOnlyList<double> PopupSizePresets { get; } =
        new[] { 1.0, 0.9, 0.8, 0.75 };

    /// <summary>
    /// Next preset after <paramref name="value"/> in
    /// <see cref="PopupSizePresets"/> order (100 → 90 → 80 → 75 → 100).
    /// An exact preset hit steps to the next entry and wraps; any custom
    /// slider value jumps to 100% first (predictable reset, never a
    /// nearest-neighbour surprise). Never throws.
    /// </summary>
    public static double NextPresetPopupScale(double value)
    {
        double current = NormalizePopupScale(value);
        for (int i = 0; i < PopupSizePresets.Count; i++)
        {
            if (Math.Abs(PopupSizePresets[i] - current) < 0.0001)
                return PopupSizePresets[(i + 1) % PopupSizePresets.Count];
        }
        return DefaultPopupScale;
    }

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    /// <summary>
    /// Subfolder switch and slot share. Default off. The live search
    /// wrapper does not follow a stored "on" until that switch exists.
    /// </summary>
    public SubfolderSearchOptions Subfolders { get; set; } = new();
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>
    /// Folder-panel switch. Default off. The panel controller shows nothing
    /// until this switch exists as on.
    /// </summary>
    public FolderPanelSettings FolderPanel { get; set; } = new();

    /// <summary>
    /// Global Search — a separate component with one master switch
    /// (owner requirement 2026-11-11). Default on; off removes its shortcut
    /// and window while the shared Favourites and History lists stay saved.
    /// </summary>
    public GlobalSearchSettings GlobalSearch { get; set; } = new();

    /// <summary>
    /// The one shared search-keyword pair (owner decision 2026-11-12): both
    /// Global Search and the Explorer search popup read it.
    /// Defaults to <c>folder:</c> / <c>file:</c>; an invalid saved pair falls
    /// back to those factory words.
    /// </summary>
    public SearchKeywords Keywords { get; set; } = SearchKeywords.Default;

    /// <summary>
    /// Snippets (docs/Snippets-Logic.md): one master switch plus the ordered
    /// trigger/expansion list. Default off, so a fresh install expands
    /// nothing until the owner turns it on.
    /// </summary>
    public SnippetSettings Snippets { get; set; } = new();

    /// <summary>
    /// App-wide excluded folders (docs/Excluded-Paths-Logic.md), stored at the
    /// root so the Explorer search reads them while Global Search is off.
    /// An empty list omits the key, so today's file stays byte-identical.
    /// The live owner is <see cref="ExcludedPaths"/>.
    /// </summary>
    public List<string> Exclusions { get; set; } = new();

    /// <summary>
    /// Folder aliases (docs/Folder-Aliases-Logic.md), stored at the root as
    /// <c>folderAliases</c>. An alias typed as the first word of Global Search
    /// limits the search to its folder. An empty list omits the key, so
    /// today's file stays byte-identical. The live owner is
    /// <see cref="FolderAliases"/>.
    /// </summary>
    public List<FolderAliasEntry> Aliases { get; set; } = new();

    /// <summary>
    /// List aliases (docs/List-Aliases-Logic.md), stored at the root as
    /// <c>listAliases</c>. An alias typed as the first word of Global Search
    /// shows only its picked files and folders. An empty list omits the key.
    /// The live owner is <see cref="ListAliases"/>.
    /// </summary>
    public List<ListAliasList> ListAliases { get; set; } = new();

    /// <summary>
    /// The <c>@recent</c> list (docs/Recent-Logic.md), stored at the root as
    /// <c>globalSearchRecent</c>. Files and folders opened from Global Search,
    /// with their open count and last-open time. An empty list omits the key,
    /// so today's file stays byte-identical. The live owner is
    /// <see cref="GlobalSearchRecent"/>.
    /// </summary>
    public List<RecentItem> RecentItems { get; set; } = new();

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

    /// <summary>
    /// True when Load hit a file it could neither read nor copy aside: Save
    /// then leaves that file alone, so a passing lock can never turn into a
    /// silent overwrite with defaults.
    /// </summary>
    internal bool SaveBlocked { get; private set; }

    private static bool _saveFailing;

    /// <summary>
    /// Loads settings; missing/unknown content yields defaults. A file that
    /// exists but cannot be read or parsed is copied to
    /// <c>settings.corrupt-yyyyMMdd-HHmmss.json</c> beside it before the
    /// defaults are returned, so the next save can never destroy the owner's
    /// Favourites, aliases, lists, or snippets. Never throws.
    /// </summary>
    public static SearchSettings Load(string? path = null)
    {
        string file = string.IsNullOrWhiteSpace(path) ? DefaultPath() : path;
        try
        {
            if (!File.Exists(file))
                return new SearchSettings();
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("settings root is not an object");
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
            if (doc.RootElement.TryGetProperty("popupHeight", out var popupHeight) &&
                popupHeight.ValueKind == JsonValueKind.Number &&
                popupHeight.TryGetDouble(out double popupHeightDip))
            {
                // Snap (not default): a hand-edited 100 still means "min",
                // a 2000 still means "max" — only garbage types fall to null
                // (factory default), so pre-drag files render today's tree.
                settings.PopupHeightDip = NormalizePopupHeight(popupHeightDip);
            }
            // SUBFOLDER-EXT: start — delete with the Subfolder feature
            settings.Subfolders = SubfolderSearchOptions.Read(doc.RootElement);
            // SUBFOLDER-EXT: end — delete with the Subfolder feature
            settings.FolderPanel = FolderPanelSettings.Read(doc.RootElement);
            settings.GlobalSearch = GlobalSearchSettings.Read(doc.RootElement);
            settings.Keywords = SearchKindWords.Read(doc.RootElement);
            settings.Snippets = SnippetSettings.Read(doc.RootElement);
            if (doc.RootElement.TryGetProperty("excludedPaths", out var excluded) &&
                (excluded.ValueKind == JsonValueKind.Array))
            {
                foreach (JsonElement entry in excluded.EnumerateArray())
                {
                    if (entry.ValueKind == JsonValueKind.String)
                    {
                        string entryPath = (entry.GetString() ?? string.Empty).Trim();
                        if (entryPath.Length != 0)
                            settings.Exclusions.Add(entryPath);
                    }
                }
            }
            if (doc.RootElement.TryGetProperty("folderAliases", out var aliases) &&
                (aliases.ValueKind == JsonValueKind.Array))
            {
                foreach (JsonElement entry in aliases.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object)
                        continue;
                    string alias = entry.TryGetProperty("alias", out JsonElement name) &&
                        name.ValueKind == JsonValueKind.String
                            ? name.GetString() ?? string.Empty
                            : string.Empty;
                    string aliasPath = entry.TryGetProperty("path", out JsonElement target) &&
                        target.ValueKind == JsonValueKind.String
                            ? target.GetString() ?? string.Empty
                            : string.Empty;
                    settings.Aliases.Add(new FolderAliasEntry(alias, aliasPath));
                }
            }
            settings.RecentItems = GlobalSearchRecent.Read(doc.RootElement).ToList();
            if (doc.RootElement.TryGetProperty("listAliases", out var lists) &&
                (lists.ValueKind == JsonValueKind.Array))
            {
                foreach (JsonElement entry in lists.EnumerateArray())
                {
                    if (entry.ValueKind != JsonValueKind.Object)
                        continue;
                    string alias = entry.TryGetProperty("alias", out JsonElement name) &&
                        name.ValueKind == JsonValueKind.String
                            ? name.GetString() ?? string.Empty
                            : string.Empty;
                    var items = new List<ListAliasItem>();
                    if (entry.TryGetProperty("items", out JsonElement rows) &&
                        rows.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement row in rows.EnumerateArray())
                        {
                            if (row.ValueKind != JsonValueKind.Object)
                                continue;
                            string rowPath = row.TryGetProperty("path", out JsonElement target) &&
                                target.ValueKind == JsonValueKind.String
                                    ? target.GetString() ?? string.Empty
                                    : string.Empty;
                            bool isFolder = row.TryGetProperty("isFolder", out JsonElement kind) &&
                                kind.ValueKind == JsonValueKind.True;
                            items.Add(new ListAliasItem(rowPath, isFolder));
                        }
                    }
                    settings.ListAliases.Add(new ListAliasList(alias, items.ToArray()));
                }
            }
            return settings;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("settings-load", AppLogger.ErrorCategory(ex));
            return new SearchSettings { SaveBlocked = !TryQuarantine(file) };
        }
    }

    /// <summary>
    /// Copies an unreadable settings file aside (bytes unchanged). True when
    /// the copy exists, or when there was no file to protect. Never throws.
    /// </summary>
    private static bool TryQuarantine(string file)
    {
        try
        {
            if (!File.Exists(file))
                return true;
            string copy = Path.Combine(
                Path.GetDirectoryName(file) ?? string.Empty,
                Path.GetFileNameWithoutExtension(file) + ".corrupt-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture)
                    + Path.GetExtension(file));
            File.Copy(file, copy, overwrite: false);
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("settings-quarantine", AppLogger.ErrorCategory(ex));
            return false;
        }
    }

    /// <summary>
    /// Persists settings. Never throws; a failure is logged once per failing
    /// streak (the folder panel saves on every visit).
    /// </summary>
    public void Save(string? path = null)
    {
        if (SaveBlocked)
            return;
        try
        {
            string file = string.IsNullOrWhiteSpace(path) ? DefaultPath() : path;
            string? directory = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string mode = MatchMode == SearchMatchMode.Or ? "or" : "and";
            // Serializer-built (never string-concatenated): same flat shape
            // {"matchMode","maxResults","popupScale"} the Load path parses.
            string json = JsonSerializer.Serialize(
                new { matchMode = mode, maxResults = MaxResults, popupScale = PopupScale });
            // A dragged popup height appends a flat key (same shape Load
            // parses); null stays omitted so the factory file is
            // byte-identical. One splice owner: SettingsJson.Append (a
            // hand-rolled concat here once evaded the splice guard, which
            // only matched the variable name "settingsJson").
            if (NormalizePopupHeight(PopupHeightDip) is double popupHeight)
            {
                json = SettingsJson.Append(json, "popupHeight", popupHeight);
            }
            // SUBFOLDER-EXT: start — delete with the Subfolder feature
            json = SubfolderSearchOptions.MergeSavedJson(json, Subfolders);
            // SUBFOLDER-EXT: end — delete with the Subfolder feature
            json = FolderPanelSettings.MergeSavedJson(json, FolderPanel);
            json = GlobalSearchSettings.MergeSavedJson(json, GlobalSearch);
            json = SearchKindWords.MergeSavedJson(json, Keywords);
            json = SnippetSettings.MergeSavedJson(json, Snippets);
            json = ExcludedPaths.MergeSavedJson(json, Exclusions);
            json = FolderAliases.MergeSavedJson(json, Aliases);
            json = global::ExplorerTypeSearch.Services.ListAliases.MergeSavedJson(json, ListAliases);
            json = GlobalSearchRecent.MergeSavedJson(json, RecentItems);
            // Atomic replace: a crash mid-write must never leave a truncated
            // file (Load fail-softs to defaults, so that meant lost
            // preferences). Same directory: one volume, so the move is atomic.
            string staged = file + ".tmp";
            // Same bytes as File.WriteAllText (UTF-8, no BOM), flushed to the
            // disk so a power cut after the swap cannot leave an empty file.
            using (var stream = new FileStream(staged, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(new System.Text.UTF8Encoding(false).GetBytes(json));
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(file))
                File.Replace(staged, file, null);
            else
                File.Move(staged, file);
            _saveFailing = false;
        }
        catch (Exception ex)
        {
            if (!_saveFailing)
            {
                _saveFailing = true;
                AppLogger.Unexpected("settings-save", AppLogger.ErrorCategory(ex));
            }
            try
            {
                string staged = (string.IsNullOrWhiteSpace(path) ? DefaultPath() : path) + ".tmp";
                if (File.Exists(staged))
                    File.Delete(staged);
            }
            catch { }
        }
    }
}
