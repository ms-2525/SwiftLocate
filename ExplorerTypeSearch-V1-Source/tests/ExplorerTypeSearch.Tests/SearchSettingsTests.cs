using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the settings persistence contract: missing/corrupt/unknown files
/// degrade to defaults (AND) without throwing, and round-trips preserve
/// the mode. All files live under a per-run temp directory.
/// </summary>
public sealed class SearchSettingsTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ets-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private string FilePath(string name = "settings.json") => Path.Combine(_directory, name);

    [Fact]
    public void MissingFile_LoadsAndDefault()
    {
        var settings = SearchSettings.Load(FilePath("does-not-exist.json"));

        Assert.Equal(SearchMatchMode.And, settings.MatchMode);
        Assert.Equal(SearchSettings.DefaultMaxResults, settings.MaxResults);
        Assert.Equal(SearchSettings.DefaultPopupScale, settings.PopupScale);
    }

    [Fact]
    public void RoundTrip_PreservesMode()
    {
        string file = FilePath();

        new SearchSettings { MatchMode = SearchMatchMode.Or }.Save(file);
        Assert.Equal(SearchMatchMode.Or, SearchSettings.Load(file).MatchMode);

        new SearchSettings { MatchMode = SearchMatchMode.And }.Save(file);
        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(file).MatchMode);
    }

    [Fact]
    public void RoundTrip_PreservesMaxResults()
    {
        string file = FilePath("max-results.json");

        new SearchSettings { MaxResults = 7 }.Save(file);
        Assert.Equal(7, SearchSettings.Load(file).MaxResults);

        new SearchSettings { MaxResults = SearchSettings.MinMaxResults }.Save(file);
        Assert.Equal(SearchSettings.MinMaxResults, SearchSettings.Load(file).MaxResults);

        new SearchSettings { MaxResults = SearchSettings.MaxMaxResults }.Save(file);
        Assert.Equal(SearchSettings.MaxMaxResults, SearchSettings.Load(file).MaxResults);
    }

    [Fact]
    public void Save_WritesFlatShape_AndRoundTrips()
    {
        // The writer contract: serializer-built flat JSON in key order
        // matchMode/maxResults/popupScale (never string-concatenated).
        string file = FilePath("shape.json");

        new SearchSettings().Save(file);
        Assert.Equal(
            "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1}",
            File.ReadAllText(file));

        new SearchSettings { MatchMode = SearchMatchMode.Or, MaxResults = 33, PopupScale = 0.9 }.Save(file);
        Assert.Equal(
            "{\"matchMode\":\"or\",\"maxResults\":33,\"popupScale\":0.9}",
            File.ReadAllText(file));
    }

    [Fact]
    public void RoundTrip_PreservesBothKeys()
    {
        string file = FilePath("both-keys.json");

        new SearchSettings { MatchMode = SearchMatchMode.Or, MaxResults = 33 }.Save(file);
        var reloaded = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, reloaded.MatchMode);
        Assert.Equal(33, reloaded.MaxResults);
    }

    [Fact]
    public void RoundTrip_PreservesPopupScale()
    {
        string file = FilePath("popup-scale.json");

        new SearchSettings { PopupScale = 0.8 }.Save(file);
        Assert.Equal(0.8, SearchSettings.Load(file).PopupScale);

        new SearchSettings { PopupScale = 0.9 }.Save(file);
        Assert.Equal(0.9, SearchSettings.Load(file).PopupScale);

        new SearchSettings { PopupScale = 1.0 }.Save(file);
        Assert.Equal(1.0, SearchSettings.Load(file).PopupScale);
    }

    [Fact]
    public void LegacyFile_WithoutPopupScale_KeepsKeys_AndDefaultsTo100()
    {
        // Pre-size files carry only matchMode/maxResults: both must survive
        // and the popup must render today's exact tree (100%).
        string file = FilePath("legacy-scale.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\",\"maxResults\":33}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(33, settings.MaxResults);
        Assert.Equal(SearchSettings.DefaultPopupScale, settings.PopupScale);
    }

    [Fact]
    public void UnknownPopupScale_SnapsToNearest_NeverThrows()
    {
        // Setter snaps (fail-soft, like the rest of this class).
        Assert.Equal(0.8, new SearchSettings { PopupScale = 0.6 }.PopupScale);
        Assert.Equal(0.8, new SearchSettings { PopupScale = 0.7 }.PopupScale);
        Assert.Equal(1.0, new SearchSettings { PopupScale = 7 }.PopupScale);
        Assert.Equal(
            SearchSettings.DefaultPopupScale,
            SearchSettings.NormalizePopupScale(double.NaN));

        // Hand-edited files snap too; garbage types fall to 100%.
        string file = FilePath("scale-snap.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":0.6}");
        Assert.Equal(0.8, SearchSettings.Load(file).PopupScale);
        File.WriteAllText(file, "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":\"huge\"}");
        Assert.Equal(SearchSettings.DefaultPopupScale, SearchSettings.Load(file).PopupScale);
    }

    [Fact]
    public void LegacyFile_WithoutMaxResults_KeepsMode_AndDefaultsLimit()
    {
        // Pre-limit files carry only matchMode: the mode must survive and
        // the limit must fall back to the default (never 0/throw).
        string file = FilePath("legacy.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\"}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(SearchSettings.DefaultMaxResults, settings.MaxResults);
    }

    [Fact]
    public void OutOfRange_Clamps_NeverThrows()
    {
        // Setter clamps (fail-soft, like the rest of this class).
        Assert.Equal(SearchSettings.MaxMaxResults, new SearchSettings { MaxResults = 200 }.MaxResults);
        Assert.Equal(SearchSettings.MinMaxResults, new SearchSettings { MaxResults = 2 }.MaxResults);
        Assert.Equal(
            SearchSettings.MinMaxResults,
            SearchSettings.ClampMaxResults(0));
        Assert.Equal(
            SearchSettings.MaxMaxResults,
            SearchSettings.ClampMaxResults(int.MaxValue));

        // Hand-edited files clamp too (200 still means "max", 2 means "min").
        string file = FilePath("clamp.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"and\",\"maxResults\":200}");
        Assert.Equal(SearchSettings.MaxMaxResults, SearchSettings.Load(file).MaxResults);
        File.WriteAllText(file, "{\"matchMode\":\"and\",\"maxResults\":2}");
        Assert.Equal(SearchSettings.MinMaxResults, SearchSettings.Load(file).MaxResults);
    }

    [Fact]
    public void InvalidMaxResultsType_LoadsDefault_NeverThrows()
    {
        string file = FilePath("bad-type.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\",\"maxResults\":\"many\"}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(SearchSettings.DefaultMaxResults, settings.MaxResults);
    }

    [Fact]
    public void CorruptOrUnknownFile_LoadsDefault_NeverThrows()
    {
        string corrupt = FilePath("corrupt.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(corrupt, "not json at all {{{");

        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(corrupt).MatchMode);

        string unknown = FilePath("unknown.json");
        File.WriteAllText(unknown, "{\"matchMode\":\"xor\"}");

        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(unknown).MatchMode);
    }

    [Theory]
    [InlineData(1.0, 0.9)]
    [InlineData(0.9, 0.8)]
    [InlineData(0.8, 1.0)]
    [InlineData(0.6, 1.0)] // snaps to 0.8 first, then steps down-with-wrap to 100%
    public void NextPopupScale_StepsDownAndWraps(double current, double expected)
    {
        Assert.Equal(expected, SearchSettings.NextPopupScale(current));
    }

    [Theory]
    [InlineData(1.0, "100%", "Regular")]
    [InlineData(0.9, "90%", "Medium")]
    [InlineData(0.8, "80%", "Compact")]
    [InlineData(0.6, "80%", "Compact")] // snapped before labelling
    public void PopupScaleLabels_MatchSnappedValue(double scale, string percent, string name)
    {
        Assert.Equal(percent, SearchSettings.PopupScalePercent(scale));
        Assert.Equal(name, SearchSettings.PopupScaleName(scale));
    }

    [Fact]
    public void Save_NeverThrows()
    {
        var settings = new SearchSettings { MatchMode = SearchMatchMode.Or };

        var exception = Record.Exception(() =>
            settings.Save(Path.Combine(_directory, "sub", "settings.json")));
        Assert.Null(exception);

        // Unwritable location degrades silently instead of breaking search.
        char bad = Path.GetInvalidFileNameChars()[0];
        exception = Record.Exception(() =>
            settings.Save(Path.Combine(_directory, $"bad{bad}.json")));
        Assert.Null(exception);
    }
}
