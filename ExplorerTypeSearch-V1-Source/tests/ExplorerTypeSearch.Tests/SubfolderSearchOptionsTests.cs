using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Saved subfolder choices. Missing key, explicit off, and a stored on
/// all load. A stored on does not change search until the switch exists
/// (see <see cref="SubfolderSearchDecoratorTests"/>). Default saves keep
/// today's three-key settings file.
/// </summary>
public sealed class SubfolderSearchOptionsTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ets-subfolder-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private string FilePath(string name) => Path.Combine(_directory, name);

    private static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    [Fact]
    public void MissingFile_SubfoldersStayOff()
    {
        var settings = SearchSettings.Load(FilePath("missing.json"));

        Assert.False(settings.Subfolders.IncludeSubfolders);
        Assert.Equal(SubfolderSearchOptions.DefaultShare, settings.Subfolders.SubfolderShare);
    }

    [Fact]
    public void LegacyFile_WithoutSubfoldersKey_StaysOff_AndKeepsOtherKeys()
    {
        string file = FilePath("legacy.json");
        Write(file, "{\"matchMode\":\"or\",\"maxResults\":33,\"popupScale\":0.8}");

        var settings = SearchSettings.Load(file);

        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(33, settings.MaxResults);
        Assert.Equal(0.8, settings.PopupScale);
        Assert.False(settings.Subfolders.IncludeSubfolders);
        Assert.Equal(SubfolderSearchOptions.DefaultShare, settings.Subfolders.SubfolderShare);
    }

    [Fact]
    public void ExplicitOff_LoadsOff()
    {
        string file = FilePath("off.json");
        Write(file, "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1,\"subfolders\":{\"include\":false,\"share\":0.5}}");

        var settings = SearchSettings.Load(file);

        Assert.False(settings.Subfolders.IncludeSubfolders);
        Assert.Equal(0.5, settings.Subfolders.SubfolderShare);
    }

    [Fact]
    public void StoredOn_LoadsOn_WithoutChangingOtherKeys()
    {
        string file = FilePath("on.json");
        Write(file, "{\"matchMode\":\"or\",\"maxResults\":7,\"popupScale\":0.9,\"subfolders\":{\"include\":true}}");

        var settings = SearchSettings.Load(file);

        Assert.True(settings.Subfolders.IncludeSubfolders);
        Assert.Equal(SubfolderSearchOptions.DefaultShare, settings.Subfolders.SubfolderShare);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(7, settings.MaxResults);
        Assert.Equal(0.9, settings.PopupScale);
    }

    [Theory]
    [InlineData("{\"matchMode\":\"or\",\"maxResults\":12,\"subfolders\":{}}")]
    [InlineData("{\"matchMode\":\"or\",\"maxResults\":12,\"subfolders\":null}")]
    [InlineData("{\"matchMode\":\"or\",\"maxResults\":12,\"subfolders\":\"yes\"}")]
    [InlineData("{\"matchMode\":\"or\",\"maxResults\":12,\"subfolders\":[]}")]
    [InlineData("{\"matchMode\":\"or\",\"maxResults\":12,\"subfolders\":{\"include\":\"true\",\"share\":\"half\"}}")]
    [InlineData("{\"matchMode\":\"or\",\"maxResults\":12,\"subfolders\":{\"include\":1,\"share\":true}}")]
    public void UnreadableSubfolders_StayDefault_AndDoNotDropOtherKeys(string json)
    {
        string file = FilePath("bad-sub.json");
        Write(file, json);

        var settings = SearchSettings.Load(file);

        Assert.False(settings.Subfolders.IncludeSubfolders);
        Assert.Equal(SubfolderSearchOptions.DefaultShare, settings.Subfolders.SubfolderShare);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(12, settings.MaxResults);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.9, 0.9)]
    [InlineData(0.91, 0.9)]
    [InlineData(1, 0.9)]
    [InlineData(40, 0.9)]
    public void Share_ClampsIntoSpecRange(double input, double expected)
    {
        var options = new SubfolderSearchOptions { SubfolderShare = input };

        Assert.Equal(expected, options.SubfolderShare);
    }

    [Fact]
    public void Share_NonFinite_ReadsAsDefault()
    {
        Assert.Equal(SubfolderSearchOptions.DefaultShare, SubfolderSearchOptions.NormalizeShare(double.NaN));
        Assert.Equal(SubfolderSearchOptions.DefaultShare, SubfolderSearchOptions.NormalizeShare(double.PositiveInfinity));
        Assert.Equal(SubfolderSearchOptions.DefaultShare, SubfolderSearchOptions.NormalizeShare(double.NegativeInfinity));
    }

    [Fact]
    public void ShareInFile_Clamps_AndNonFiniteFallsBack()
    {
        string file = FilePath("share.json");
        Write(file, "{\"subfolders\":{\"include\":false,\"share\":2}}");
        Assert.Equal(0.9, SearchSettings.Load(file).Subfolders.SubfolderShare);

        Write(file, "{\"subfolders\":{\"include\":false,\"share\":-4}}");
        Assert.Equal(0, SearchSettings.Load(file).Subfolders.SubfolderShare);

        Write(file, "{\"subfolders\":{\"share\":1e309}}");
        Assert.Equal(SubfolderSearchOptions.DefaultShare, SearchSettings.Load(file).Subfolders.SubfolderShare);
    }

    [Fact]
    public void DefaultSave_OmitsSubfolders_SoTodaysFileStaysExact()
    {
        string file = FilePath("shape.json");
        new SearchSettings().Save(file);

        Assert.Equal(
            "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1}",
            File.ReadAllText(file));
    }

    [Fact]
    public void StoredOn_RoundTrips_AndKeepsTheOriginalKeys()
    {
        string file = FilePath("round.json");
        var settings = new SearchSettings
        {
            MatchMode = SearchMatchMode.Or,
            MaxResults = 33,
            PopupScale = 0.9,
        };
        settings.Subfolders.IncludeSubfolders = true;
        settings.Subfolders.SubfolderShare = 0;

        settings.Save(file);
        string json = File.ReadAllText(file);
        Assert.Equal(
            "{\"matchMode\":\"or\",\"maxResults\":33,\"popupScale\":0.9,\"subfolders\":{\"include\":true,\"share\":0}}",
            json);

        var loaded = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, loaded.MatchMode);
        Assert.Equal(33, loaded.MaxResults);
        Assert.Equal(0.9, loaded.PopupScale);
        Assert.True(loaded.Subfolders.IncludeSubfolders);
        Assert.Equal(0, loaded.Subfolders.SubfolderShare);
    }
}
