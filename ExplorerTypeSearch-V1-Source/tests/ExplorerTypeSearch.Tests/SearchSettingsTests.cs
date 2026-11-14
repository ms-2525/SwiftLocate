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

        new SearchSettings { PopupScale = 0.65 }.Save(file);
        Assert.Equal(0.65, SearchSettings.Load(file).PopupScale);

        new SearchSettings { PopupScale = 0.8 }.Save(file);
        Assert.Equal(0.8, SearchSettings.Load(file).PopupScale);

        new SearchSettings { PopupScale = 0.73 }.Save(file);
        Assert.Equal(0.73, SearchSettings.Load(file).PopupScale);

        new SearchSettings { PopupScale = 1.0 }.Save(file);
        Assert.Equal(1.0, SearchSettings.Load(file).PopupScale);
    }

    [Fact]
    public void RoundTrip_PreservesRecentItems()
    {
        string file = FilePath("recent.json");

        new SearchSettings
        {
            RecentItems =
            [
                new RecentItem(@"C:\Work\GST\Notice.pdf", false, 3, 1_763_100_000_000),
                new RecentItem(@"D:\OneDrive\GST", true, 2, 1_763_000_000_000),
            ],
        }.Save(file);

        SearchSettings loaded = SearchSettings.Load(file);
        Assert.Equal(2, loaded.RecentItems.Count);
        Assert.Equal(@"C:\Work\GST\Notice.pdf", loaded.RecentItems[0].Path);
        Assert.False(loaded.RecentItems[0].IsFolder);
        Assert.Equal(3, loaded.RecentItems[0].Opens);
        Assert.Equal(1_763_100_000_000, loaded.RecentItems[0].LastOpenedMs);
        Assert.True(loaded.RecentItems[1].IsFolder);
    }

    [Fact]
    public void EmptyRecentList_WritesNoKey()
    {
        string file = FilePath("recent-empty.json");

        new SearchSettings().Save(file);

        Assert.DoesNotContain(
            "globalSearchRecent", File.ReadAllText(file), StringComparison.Ordinal);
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
    public void UnknownPopupScale_ClampsTo65To100_NeverThrows()
    {
        // Setter clamps to the 65–100% slider range (fail-soft, like the
        // rest of this class).
        Assert.Equal(0.65, new SearchSettings { PopupScale = 0.6 }.PopupScale);
        Assert.Equal(0.7, new SearchSettings { PopupScale = 0.7 }.PopupScale);
        Assert.Equal(0.73, new SearchSettings { PopupScale = 0.73 }.PopupScale);
        Assert.Equal(1.0, new SearchSettings { PopupScale = 7 }.PopupScale);
        Assert.Equal(
            SearchSettings.DefaultPopupScale,
            SearchSettings.NormalizePopupScale(double.NaN));

        // Hand-edited files clamp too; garbage types fall to 100%.
        string file = FilePath("scale-snap.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":0.6}");
        Assert.Equal(0.65, SearchSettings.Load(file).PopupScale);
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
    [InlineData(1.0, 1.0)]
    [InlineData(0.9, 0.9)]
    [InlineData(0.8, 0.8)]
    [InlineData(0.73, 0.73)]
    [InlineData(0.65, 0.65)]
    [InlineData(0.6, 0.65)] // clamps to the 65% floor
    [InlineData(7.0, 1.0)] // clamps to the 100% ceiling
    public void NormalizePopupScale_ClampsTo65To100(double current, double expected)
    {
        Assert.Equal(expected, SearchSettings.NormalizePopupScale(current));
    }

    [Theory]
    [InlineData(1.0, "100%")]
    [InlineData(0.9, "90%")]
    [InlineData(0.8, "80%")]
    [InlineData(0.73, "73%")]
    [InlineData(0.65, "65%")]
    [InlineData(0.6, "65%")] // clamped before labelling
    [InlineData(7.0, "100%")] // clamped before labelling
    public void PopupScaleLabels_MatchNormalizedValue(double scale, string percent)
    {
        Assert.Equal(percent, SearchSettings.PopupScalePercent(scale));
    }

    [Theory]
    [InlineData(1.0, 0.9)]
    [InlineData(0.9, 0.8)]
    [InlineData(0.8, 0.75)]
    [InlineData(0.75, 1.0)] // wraps
    [InlineData(0.73, 1.0)] // custom slider value resets to 100%
    [InlineData(0.65, 1.0)] // floor is not a preset: resets to 100%
    public void NextPresetPopupScale_CyclesPresets(double current, double expected)
    {
        Assert.Equal(expected, SearchSettings.NextPresetPopupScale(current));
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

    [Theory]
    [InlineData(double.PositiveInfinity, 1.0)]
    [InlineData(double.NegativeInfinity, 1.0)]
    [InlineData(0.665, 0.66)] // 66.5 → ToEven 66
    [InlineData(0.675, 0.68)] // 67.5 → ToEven 68
    public void NormalizePopupScale_NonFiniteAndMidpoint(double value, double expected)
    {
        Assert.Equal(expected, SearchSettings.NormalizePopupScale(value));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"and\"")]
    [InlineData("")]
    public void Load_NonObjectOrEmptyJson_Defaults(string json)
    {
        string file = FilePath("non-object.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, json);

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.And, settings.MatchMode);
        Assert.Equal(SearchSettings.DefaultMaxResults, settings.MaxResults);
        Assert.Equal(SearchSettings.DefaultPopupScale, settings.PopupScale);
    }

    [Fact]
    public void Load_MatchMode_IsCaseInsensitive()
    {
        string file = FilePath("mode-case.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"OR\"}");
        Assert.Equal(SearchMatchMode.Or, SearchSettings.Load(file).MatchMode);

        File.WriteAllText(file, "{\"matchMode\":\"And\"}");
        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(file).MatchMode);
    }

    [Fact]
    public void Load_MaxResultsFractionalNumber_Defaults()
    {
        string file = FilePath("frac.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\",\"maxResults\":20.5}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(SearchSettings.DefaultMaxResults, settings.MaxResults);
    }

    [Fact]
    public void Load_PopupScaleOverflowNumber_DefaultsTo100()
    {
        // JSON has no Infinity token; 1e309 parses as +∞ and must snap to 100%.
        string file = FilePath("scale-inf.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"popupScale\":1e309}");
        Assert.Equal(SearchSettings.DefaultPopupScale, SearchSettings.Load(file).PopupScale);
    }

    [Fact]
    public void Load_UnknownExtraKeys_Ignored_KnownKeysSurvive()
    {
        string file = FilePath("extra.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"matchMode\":\"or\",\"maxResults\":7,\"popupScale\":0.8,\"futureKey\":true}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(7, settings.MaxResults);
        Assert.Equal(0.8, settings.PopupScale);
    }

    [Fact]
    public void DefaultPath_NeverThrows_EndsWithSettingsJson()
    {
        string path = SearchSettings.DefaultPath();
        Assert.False(string.IsNullOrWhiteSpace(path));
        Assert.EndsWith("settings.json", path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ClampMaxResults_IntMinValue_IsMin()
    {
        Assert.Equal(SearchSettings.MinMaxResults, SearchSettings.ClampMaxResults(int.MinValue));
    }

    [Fact]
    public void NextPresetPopupScale_AfterNonFinite_CyclesFrom100()
    {
        Assert.Equal(0.9, SearchSettings.NextPresetPopupScale(double.NaN));
        Assert.Equal(0.9, SearchSettings.NextPresetPopupScale(double.PositiveInfinity));
    }

    [Theory]
    [InlineData(600, 600)]
    [InlineData(600.4, 600)]
    [InlineData(600.5, 600)]
    [InlineData(100, 240)]
    [InlineData(2000, 800)]
    public void NormalizePopupHeight_ClampsToWholeDips(double input, double expected)
    {
        Assert.Equal(expected, SearchSettings.NormalizePopupHeight(input));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NormalizePopupHeight_NonFinite_IsDefault(double input)
    {
        Assert.Null(SearchSettings.NormalizePopupHeight(input));
        Assert.Null(SearchSettings.NormalizePopupHeight(null));
    }

    [Fact]
    public void RoundTrip_PreservesPopupHeight()
    {
        string file = FilePath("popup-height.json");

        var saved = new SearchSettings { PopupHeightDip = 600 };
        saved.Save(file);

        Assert.Contains("\"popupHeight\":600", File.ReadAllText(file));
        Assert.Equal(600, SearchSettings.Load(file).PopupHeightDip);
    }

    [Fact]
    public void HeightAbsent_Saves_OmitsKey()
    {
        // Null (never dragged) keeps the factory file byte-identical.
        string file = FilePath("no-height.json");
        new SearchSettings().Save(file);

        string json = File.ReadAllText(file);
        Assert.Equal(
            "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1}",
            json);
    }

    [Fact]
    public void OutOfRangeHeight_SnapsOnLoad()
    {
        string file = FilePath("height-snap.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"popupHeight\":2000}");
        Assert.Equal(800, SearchSettings.Load(file).PopupHeightDip);

        File.WriteAllText(file, "{\"popupHeight\":100}");
        Assert.Equal(240, SearchSettings.Load(file).PopupHeightDip);
    }

    [Fact]
    public void LegacyFile_WithoutHeight_LoadsNull()
    {
        string file = FilePath("legacy-height.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\",\"maxResults\":33,\"popupScale\":0.8}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(0.8, settings.PopupScale);
        Assert.Null(settings.PopupHeightDip);
    }

    [Theory]
    [InlineData("{\"popupHeight\":\"tall\"}")]
    [InlineData("{\"popupHeight\":null}")]
    [InlineData("{\"popupHeight\":[600]}")]
    public void BadHeight_Ignored_NeverThrows(string json)
    {
        string file = FilePath("bad-height.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, json);

        var exception = Record.Exception(() =>
        {
            Assert.Null(SearchSettings.Load(file).PopupHeightDip);
        });
        Assert.Null(exception);
    }
}
