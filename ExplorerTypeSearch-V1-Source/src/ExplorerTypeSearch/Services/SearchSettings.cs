using System.IO;
using System.Text.Json;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Persisted user search preferences (owner requirement: AND/OR match-mode
/// toggle in the popup's settings menu). Single owner for the setting's
/// storage shape, location, and fail-soft policy.
/// Location mirrors the log sink family:
/// <c>%LocalAppData%\ExplorerTypeSearch\settings.json</c> (temp fallback).
/// Fail-soft everywhere, never throws: a missing/corrupt/unreadable file
/// loads factory defaults (AND), and a failed save is silently dropped —
/// losing a preference must never break searching (same precedent as the
/// popup positioning and icon fallbacks).
/// Shape is intentionally minimal flat JSON (<c>{"matchMode":"and"}</c>);
/// unknown values read as defaults so newer files degrade gracefully.
/// </summary>
public sealed class SearchSettings
{
    /// <summary>Word-combination mode. Default <see cref="SearchMatchMode.And"/>.</summary>
    public SearchMatchMode MatchMode { get; set; } = SearchMatchMode.And;

    /// <summary>Production settings path. Never throws (falls back to temp).</summary>
    public static string DefaultPath()
    {
        try
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ExplorerTypeSearch", "settings.json");
        }
        catch
        {
            try { return Path.Combine(Path.GetTempPath(), "ExplorerTypeSearch-settings.json"); }
            catch { return "ExplorerTypeSearch-settings.json"; }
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
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("matchMode", out var mode) &&
                mode.ValueKind == JsonValueKind.String)
            {
                string value = mode.GetString() ?? string.Empty;
                if (value.Equals("or", StringComparison.OrdinalIgnoreCase))
                    return new SearchSettings { MatchMode = SearchMatchMode.Or };
                if (value.Equals("and", StringComparison.OrdinalIgnoreCase))
                    return new SearchSettings { MatchMode = SearchMatchMode.And };
            }
            return new SearchSettings();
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
            File.WriteAllText(file, "{\"matchMode\":\"" + mode + "\"}");
        }
        catch { }
    }
}
