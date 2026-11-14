using System.IO;
using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the folder-panel settings contract: the feature starts OFF on fresh
/// and old files, the toggle round-trips, factory defaults keep today's file
/// byte-identical, and corrupt/unknown content degrades to OFF. Never throws.
/// </summary>
public sealed class FolderPanelSettingsTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ets-folderpanel-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private string FilePath(string name = "settings.json") => Path.Combine(_directory, name);

    [Fact]
    public void Default_IsOff()
    {
        Assert.False(new SearchSettings().FolderPanel.Enabled);
        Assert.True(FolderPanelSettings.IsFactoryDefault(new FolderPanelSettings()));
        Assert.True(FolderPanelSettings.IsFactoryDefault(null));
        Assert.False(FolderPanelSettings.IsFactoryDefault(new FolderPanelSettings { Enabled = true }));
    }

    [Fact]
    public void MissingFile_LoadsOff()
    {
        Assert.False(SearchSettings.Load(FilePath("does-not-exist.json")).FolderPanel.Enabled);
    }

    [Fact]
    public void RoundTrip_PreservesToggle()
    {
        string file = FilePath();

        new SearchSettings { FolderPanel = { Enabled = true } }.Save(file);
        Assert.True(SearchSettings.Load(file).FolderPanel.Enabled);

        new SearchSettings { FolderPanel = { Enabled = false } }.Save(file);
        Assert.False(SearchSettings.Load(file).FolderPanel.Enabled);
    }

    [Fact]
    public void RoundTrip_PreservesToggle_AlongsideExistingKeys()
    {
        string file = FilePath("with-keys.json");

        var saved = new SearchSettings
        {
            MatchMode = SearchMatchMode.Or,
            MaxResults = 33,
            PopupScale = 0.8,
        };
        saved.FolderPanel.Enabled = true;
        saved.Save(file);

        var reloaded = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, reloaded.MatchMode);
        Assert.Equal(33, reloaded.MaxResults);
        Assert.Equal(0.8, reloaded.PopupScale);
        Assert.True(reloaded.FolderPanel.Enabled);
    }

    [Fact]
    public void FactoryDefault_Save_OmitsKey_AndKeepsFlatShape()
    {
        // Today's file stays byte-identical while the panel was never on.
        string file = FilePath("shape.json");
        new SearchSettings().Save(file);
        Assert.Equal(
            "{\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1}",
            File.ReadAllText(file));
    }

    [Fact]
    public void Enabled_Save_AppendsNestedKey()
    {
        string file = FilePath("enabled.json");
        Directory.CreateDirectory(_directory);
        new SearchSettings { FolderPanel = { Enabled = true } }.Save(file);

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        Assert.True(doc.RootElement
            .GetProperty("folderPanel")
            .GetProperty("enabled")
            .GetBoolean());
        // Existing keys still lead the file.
        Assert.Equal("and", doc.RootElement.GetProperty("matchMode").GetString());
    }

    [Fact]
    public void LegacyFile_WithoutFolderPanel_KeepsKeys_AndDefaultsToOff()
    {
        string file = FilePath("legacy.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\",\"maxResults\":33,\"popupScale\":0.8}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.Equal(33, settings.MaxResults);
        Assert.Equal(0.8, settings.PopupScale);
        Assert.False(settings.FolderPanel.Enabled);
    }

    [Theory]
    [InlineData("{\"folderPanel\":null}")]
    [InlineData("{\"folderPanel\":true}")]
    [InlineData("{\"folderPanel\":{\"enabled\":\"yes\"}}")]
    [InlineData("{\"folderPanel\":{\"enabled\":1}}")]
    [InlineData("{\"folderPanel\":{}}")]
    public void BadShape_LoadsOff_NeverThrows(string json)
    {
        string file = FilePath("bad.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, json);

        var exception = Record.Exception(() =>
        {
            Assert.False(SearchSettings.Load(file).FolderPanel.Enabled);
        });
        Assert.Null(exception);
    }

    [Fact]
    public void CorruptFile_LoadsOff_NeverThrows()
    {
        string file = FilePath("corrupt.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "not json at all {{{");

        Assert.False(SearchSettings.Load(file).FolderPanel.Enabled);
    }

    [Fact]
    public void UnknownExtraKeys_Ignored_ToggleSurvives()
    {
        string file = FilePath("extra.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"matchMode\":\"or\",\"folderPanel\":{\"enabled\":true,\"futureKey\":1},\"futureKey\":true}");

        var settings = SearchSettings.Load(file);
        Assert.Equal(SearchMatchMode.Or, settings.MatchMode);
        Assert.True(settings.FolderPanel.Enabled);
    }

    [Fact]
    public void RoundTrip_PreservesHistory()
    {
        string file = FilePath("history.json");

        var saved = new SearchSettings();
        saved.FolderPanel.Enabled = true;
        saved.FolderPanel.History.Add(@"C:\B");
        saved.FolderPanel.History.Add(@"C:\A");
        saved.Save(file);

        var reloaded = SearchSettings.Load(file);
        Assert.True(reloaded.FolderPanel.Enabled);
        Assert.Equal(new[] { @"C:\B", @"C:\A" }, reloaded.FolderPanel.History);
    }

    [Fact]
    public void History_Reloads_ThroughTheHistoryRule()
    {
        // History entries load newest-first and survive the round trip in
        // order (the history owner re-applies cap/dedupe on load).
        string file = FilePath("history-rule.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"folderPanel\":{\"enabled\":true,\"history\":[\"C:\\\\B\",\"C:\\\\A\"]}}");

        var history = new FolderPanelHistory(SearchSettings.Load(file).FolderPanel.History);
        Assert.Equal(new[] { @"C:\B", @"C:\A" }, history.Entries);
    }

    [Fact]
    public void OffWithHistory_Saves_KeyPresent_EnabledFalse()
    {
        // History outlives the toggle: turning the panel off keeps the list.
        string file = FilePath("off-history.json");
        var saved = new SearchSettings();
        saved.FolderPanel.History.Add(@"C:\B");
        saved.Save(file);

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var node = doc.RootElement.GetProperty("folderPanel");
        Assert.False(node.GetProperty("enabled").GetBoolean());
        Assert.Equal(@"C:\B", node.GetProperty("history")[0].GetString());
        Assert.False(SearchSettings.Load(file).FolderPanel.Enabled);
        Assert.Equal(new[] { @"C:\B" }, SearchSettings.Load(file).FolderPanel.History);
    }

    [Fact]
    public void BadHistoryEntries_Ignored_NeverThrows()
    {
        string file = FilePath("bad-history.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"folderPanel\":{\"enabled\":true,\"history\":[\"C:\\\\B\",42,null,\"  \",\"C:\\\\A\"]}}");

        var history = SearchSettings.Load(file).FolderPanel.History;
        Assert.Equal(new[] { @"C:\B", @"C:\A" }, history);
    }

    [Fact]
    public void LegacyFile_WithoutFolderPanel_LoadsEmptyHistory()
    {
        string file = FilePath("legacy-hist.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"matchMode\":\"or\"}");

        var settings = SearchSettings.Load(file);
        Assert.False(settings.FolderPanel.Enabled);
        Assert.Empty(settings.FolderPanel.History);
    }

    [Fact]
    public void RoundTrip_PreservesFavourites_InOrder()
    {
        string file = FilePath("favourites.json");

        var saved = new SearchSettings();
        saved.FolderPanel.Enabled = true;
        saved.FolderPanel.Favourites.Add(@"C:\Fav\One");
        saved.FolderPanel.Favourites.Add(@"D:\Fav\Two");
        saved.Save(file);

        var reloaded = SearchSettings.Load(file);
        Assert.Equal(new[] { @"C:\Fav\One", @"D:\Fav\Two" }, reloaded.FolderPanel.Favourites);
    }

    [Fact]
    public void Favourites_Reload_ThroughTheStoreRule()
    {
        string file = FilePath("fav-rule.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"folderPanel\":{\"enabled\":true,\"favourites\":[\"C:\\\\B\",\"\",\"C:\\\\B\",null,\"C:\\\\A\"]}}");

        var favourites = new FolderPanelFavourites(SearchSettings.Load(file).FolderPanel.Favourites);
        Assert.Equal(new[] { @"C:\B", @"C:\A" }, favourites.Entries);
    }

    [Fact]
    public void LegacyFile_WithoutFavourites_LoadsEmpty()
    {
        string file = FilePath("legacy-fav.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"folderPanel\":{\"enabled\":true,\"history\":[\"C:\\\\B\"]}}");

        var settings = SearchSettings.Load(file);
        Assert.True(settings.FolderPanel.Enabled);
        Assert.Empty(settings.FolderPanel.Favourites);
    }

    [Fact]
    public void MergeSavedJson_FactoryDefault_ReturnsInputUnchanged()
    {
        const string json = "{\"matchMode\":\"and\"}";
        Assert.Same(json, FolderPanelSettings.MergeSavedJson(json, null));
        Assert.Same(json, FolderPanelSettings.MergeSavedJson(json, new FolderPanelSettings()));
        Assert.Equal(string.Empty, FolderPanelSettings.MergeSavedJson(string.Empty, new FolderPanelSettings { Enabled = true }));
        Assert.Equal("no-brace", FolderPanelSettings.MergeSavedJson("no-brace", new FolderPanelSettings { Enabled = true }));
    }

    [Fact]
    public void Read_NonObjectRoot_Defaults_NeverThrows()
    {
        using var doc = JsonDocument.Parse("[]");
        Assert.False(FolderPanelSettings.Read(doc.RootElement).Enabled);
    }

    [Theory]
    [InlineData(600, 600)]
    [InlineData(600.4, 600)]
    [InlineData(600.5, 600)]
    [InlineData(100, 240)]
    [InlineData(2000, 800)]
    public void NormalizePanelHeight_ClampsToWholeDips(double input, double expected)
    {
        Assert.Equal(expected, FolderPanelSettings.NormalizePanelHeight(input));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NormalizePanelHeight_NonFinite_IsDefault(double input)
    {
        Assert.Null(FolderPanelSettings.NormalizePanelHeight(input));
        Assert.Null(FolderPanelSettings.NormalizePanelHeight(null));
    }

    [Fact]
    public void RoundTrip_PreservesPanelHeight()
    {
        string file = FilePath("height.json");

        var saved = new SearchSettings();
        saved.FolderPanel.Enabled = true;
        saved.FolderPanel.PanelHeightDip = 600;
        saved.Save(file);

        var reloaded = SearchSettings.Load(file);
        Assert.Equal(600, reloaded.FolderPanel.PanelHeightDip);
    }

    [Fact]
    public void OutOfRangeHeight_SnapsOnLoad()
    {
        string file = FilePath("height-snap.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"folderPanel\":{\"enabled\":true,\"panelHeight\":2000}}");
        Assert.Equal(800, SearchSettings.Load(file).FolderPanel.PanelHeightDip);

        File.WriteAllText(file, "{\"folderPanel\":{\"enabled\":true,\"panelHeight\":100}}");
        Assert.Equal(240, SearchSettings.Load(file).FolderPanel.PanelHeightDip);
    }

    [Fact]
    public void HeightAlone_Saves_KeyPresent()
    {
        // A dragged height without any other choice still persists.
        string file = FilePath("height-only.json");
        var saved = new SearchSettings();
        saved.FolderPanel.PanelHeightDip = 600;
        Assert.False(FolderPanelSettings.IsFactoryDefault(saved.FolderPanel));
        saved.Save(file);

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal(600, doc.RootElement.GetProperty("folderPanel").GetProperty("panelHeight").GetDouble());
        Assert.Equal(600, SearchSettings.Load(file).FolderPanel.PanelHeightDip);
    }

    [Fact]
    public void LegacyFile_WithoutHeight_LoadsNull()
    {
        string file = FilePath("legacy-height.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, "{\"folderPanel\":{\"enabled\":true,\"history\":[\"C:\\\\B\"]}}");

        Assert.Null(SearchSettings.Load(file).FolderPanel.PanelHeightDip);
    }

    [Theory]
    [InlineData("{\"folderPanel\":{\"enabled\":true,\"panelHeight\":\"tall\"}}")]
    [InlineData("{\"folderPanel\":{\"enabled\":true,\"panelHeight\":null}}")]
    [InlineData("{\"folderPanel\":{\"enabled\":true,\"panelHeight\":[600]}}")]
    public void BadHeight_Ignored_NeverThrows(string json)
    {
        string file = FilePath("bad-height.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file, json);

        var exception = Record.Exception(() =>
        {
            Assert.Null(SearchSettings.Load(file).FolderPanel.PanelHeightDip);
        });
        Assert.Null(exception);
    }

    [Fact]
    public void RoundTrip_PreservesPerFavouriteDisplayFlags()
    {
        string file = FilePath("fav-display.json");

        var saved = new SearchSettings();
        saved.FolderPanel.Enabled = true;
        saved.FolderPanel.Favourites.Add(@"C:\Fav\One");
        saved.FolderPanel.Favourites.Add(@"D:\Fav\Two");
        saved.FolderPanel.FavouriteDisplay[@"D:\Fav\Two"] = new FavouriteDisplay
        {
            Panel = false,
            GlobalSearch = true,
        };
        saved.Save(file);

        var reloaded = SearchSettings.Load(file);
        Assert.False(reloaded.FolderPanel.FavouriteDisplay[@"D:\Fav\Two"].Panel);
        Assert.True(reloaded.FolderPanel.FavouriteDisplay[@"D:\Fav\Two"].GlobalSearch);
        Assert.DoesNotContain(@"C:\Fav\One", reloaded.FolderPanel.FavouriteDisplay.Keys);
    }

    [Fact]
    public void LegacyShowFavourites_IsReadForMigration_AndNotWrittenAgain()
    {
        string file = FilePath("legacy-show-fav.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"folderPanel\":{\"enabled\":true,\"showFavourites\":false,\"favourites\":[\"C:\\\\A\"]}}");

        var settings = SearchSettings.Load(file);
        Assert.False(settings.FolderPanel.LegacyShowFavourites);

        settings.Save(file);
        Assert.DoesNotContain("showFavourites", File.ReadAllText(file));
        Assert.Equal(new[] { @"C:\A" }, SearchSettings.Load(file).FolderPanel.Favourites);
    }

    [Fact]
    public void LegacyShowHistoryKey_IsIgnored_AndNeverWrittenAgain()
    {
        // Owner decision 2026-11-14: the panel always shows History. A saved
        // false from an older file must not hide it, and the key is dropped
        // on the next save.
        string file = FilePath("legacy-show-history.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"folderPanel\":{\"enabled\":true,\"history\":[\"C:\\\\A\"],\"showHistory\":false}}");

        var settings = SearchSettings.Load(file);
        Assert.True(settings.FolderPanel.Enabled);
        Assert.Equal(new[] { @"C:\A" }, settings.FolderPanel.History);

        settings.Save(file);
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        Assert.False(doc.RootElement
            .GetProperty("folderPanel")
            .TryGetProperty("showHistory", out _));
    }

    [Fact]
    public void CorruptFavouriteDisplay_IsIgnored_NeverThrows()
    {
        string file = FilePath("bad-fav-display.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(file,
            "{\"folderPanel\":{\"enabled\":true,\"favouriteDisplay\":{\"C:\\\\A\":{\"panel\":\"no\",\"globalSearch\":false},\"C:\\\\B\":42}}}");

        var exception = Record.Exception(() =>
        {
            var panel = SearchSettings.Load(file).FolderPanel;
            Assert.False(panel.FavouriteDisplay[@"C:\A"].GlobalSearch);
            Assert.True(panel.FavouriteDisplay[@"C:\A"].Panel);
            Assert.DoesNotContain(@"C:\B", panel.FavouriteDisplay.Keys);
        });
        Assert.Null(exception);
    }
}
