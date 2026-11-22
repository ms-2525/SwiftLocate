using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins Global Search settings contract (owner requirements 2026-11-11/12):
/// separate component with one master switch, one shared pin/History list,
/// the Global Search History section switch, and per-favourite display flags that migrate
/// the old section-level favourites switch once. Expectations are literal JSON
/// fragments from docs/Favourites-Logic.md.
/// </summary>
public sealed class GlobalSearchSettingsTests
{
    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    // ---- defaults ----

    [Fact]
    public void MissingNode_IsOn_WithCtrlTwice_AndRecentShown()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(Parse("""{"matchMode":"and"}"""));
        Assert.True(settings.Enabled);
        Assert.Equal("double-ctrl", settings.Shortcut);
        Assert.True(settings.ShowHistory);
        Assert.True(settings.LegacyShowFavourites);
        Assert.Equal("Ctrl Ctrl", settings.Gesture().ToDisplay());
    }

    [Fact]
    public void NonObjectRoot_ReadsDefaults()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(Parse("[]"));
        Assert.True(settings.Enabled);
        Assert.Equal("double-ctrl", settings.Shortcut);
    }

    // ---- reading ----

    [Fact]
    public void EnabledFalse_IsRead()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"enabled":false}}"""));
        Assert.False(settings.Enabled);
        Assert.Equal("double-ctrl", settings.Shortcut);
    }

    [Fact]
    public void ShortcutAndHistorySwitch_AreReadBack()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"enabled":true,"shortcut":"ctrl+alt+space","showHistory":false}}"""));
        Assert.True(settings.Enabled);
        Assert.Equal("ctrl+alt+space", settings.Shortcut);
        Assert.False(settings.ShowHistory);
    }

    [Fact]
    public void OldShowFavourites_IsReadOnceAsUpgradeInput()
    {
        // The key is no longer written, but an upgraded file's old choice
        // must still reach the per-entry migration.
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"showFavourites":false}}"""));
        Assert.False(settings.LegacyShowFavourites);
    }

    [Fact]
    public void CorruptShortcut_ReadsAsCtrlTwice()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"shortcut":"banana++"}}"""));
        Assert.Equal("double-ctrl", settings.Shortcut);
        Assert.Equal("Ctrl Ctrl", settings.Gesture().ToDisplay());
    }

    [Fact]
    public void WrongValueTypes_FallBackPerField()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"enabled":"yes","shortcut":42,"showFavourites":"no","showHistory":true}}"""));
        Assert.True(settings.Enabled);
        Assert.Equal("double-ctrl", settings.Shortcut);
        Assert.True(settings.LegacyShowFavourites);
        Assert.True(settings.ShowHistory);
    }

    // ---- writing ----

    [Fact]
    public void FactoryDefaults_DoNotTouchTheFile()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        var settings = new GlobalSearchSettings();
        Assert.Equal(original, GlobalSearchSettings.MergeSavedJson(original, settings));
    }

    [Fact]
    public void NonDefaults_AppendTheNestedObject()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        var settings = new GlobalSearchSettings
        {
            Enabled = false,
            Shortcut = "double-shift",
            ShowHistory = true,
        };
        string merged = GlobalSearchSettings.MergeSavedJson(original, settings);
        Assert.Contains("\"globalSearch\":", merged);
        Assert.Contains("\"enabled\":false", merged);
        Assert.Contains("\"shortcut\":\"double-shift\"", merged);
        Assert.Contains("\"showHistory\":true", merged);
        Assert.DoesNotContain("showFavourites", merged);
        using var doc = JsonDocument.Parse(merged);
        Assert.Equal("and", doc.RootElement.GetProperty("matchMode").GetString());
    }

    [Fact]
    public void RoundTrip_PreservesEveryChoice()
    {
        const string original = """{"matchMode":"or"}""";
        var saved = new GlobalSearchSettings
        {
            Enabled = true,
            Shortcut = "win+shift+f",
            ShowHistory = false,
        };
        string merged = GlobalSearchSettings.MergeSavedJson(original, saved);
        GlobalSearchSettings loaded = GlobalSearchSettings.Read(Parse(merged));
        Assert.True(loaded.Enabled);
        Assert.Equal("win+shift+f", loaded.Shortcut);
        Assert.False(loaded.ShowHistory);
    }

    // ---- hidden items and the whole-disk order (owner requirement 2026-11-22) ----

    [Fact]
    public void ShowHidden_IsOff_AndOrderIsBestMatch_ByDefault()
    {
        var settings = new GlobalSearchSettings();
        Assert.False(settings.ShowHidden);
        Assert.Equal(GlobalSearchOrder.Relevance, settings.Order);
    }

    [Fact]
    public void ShowHiddenAndOrder_AreReadBack()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"showHidden":true,"order":"shortestPath"}}"""));
        Assert.True(settings.ShowHidden);
        Assert.Equal(GlobalSearchOrder.ShortestPath, settings.Order);
    }

    [Fact]
    public void UnknownOrder_ReadsAsBestMatch()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"order":"banana"}}"""));
        Assert.Equal(GlobalSearchOrder.Relevance, settings.Order);
    }

    [Fact]
    public void FactoryDefaults_LeaveBothNewKeysOut()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        var settings = new GlobalSearchSettings();
        string merged = GlobalSearchSettings.MergeSavedJson(original, settings);
        Assert.Equal(original, merged);
        Assert.DoesNotContain("showHidden", merged);
        Assert.DoesNotContain("order", merged);
    }

    [Fact]
    public void NonDefaultHiddenAndOrder_AreSaved_AndRoundTrip()
    {
        const string original = """{"matchMode":"and"}""";
        var saved = new GlobalSearchSettings
        {
            ShowHidden = true,
            Order = GlobalSearchOrder.ShortestPath,
        };
        string merged = GlobalSearchSettings.MergeSavedJson(original, saved);
        Assert.Contains("\"showHidden\":true", merged);
        Assert.Contains("\"order\":\"shortestPath\"", merged);

        GlobalSearchSettings loaded = GlobalSearchSettings.Read(Parse(merged));
        Assert.True(loaded.ShowHidden);
        Assert.Equal(GlobalSearchOrder.ShortestPath, loaded.Order);
    }

    // ---- the separate whole-disk result limit ----

    [Fact]
    public void MaxResults_DefaultsTo20_AndIsIndependentOfThePopupLimit()
    {
        var settings = new GlobalSearchSettings();
        Assert.Equal(GlobalSearchSettings.DefaultMaxResults, settings.MaxResults);
        Assert.Equal(20, settings.MaxResults);

        // The popup's own limit is a different object and a different range.
        var root = new SearchSettings { MaxResults = 40 };
        Assert.Equal(40, root.MaxResults);
        Assert.Equal(20, settings.MaxResults);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 5)]
    [InlineData(60, 60)]
    [InlineData(100, 100)]
    [InlineData(500, 100)]
    [InlineData(-3, 5)]
    public void MaxResults_ClampsIntoTheGlobalSearchRange(int stored, int expected)
    {
        var settings = new GlobalSearchSettings { MaxResults = stored };
        Assert.Equal(expected, settings.MaxResults);
        Assert.Equal(expected, GlobalSearchSettings.ClampMaxResults(stored));
    }

    [Fact]
    public void MaxResults_ReadsFromTheNestedKey_AndClampsAHandEdit()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"maxResults":500}}"""));
        Assert.Equal(GlobalSearchSettings.MaxMaxResults, settings.MaxResults);
    }

    [Fact]
    public void MaxResults_MissingKey_KeepsTheDefault()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"enabled":true}}"""));
        Assert.Equal(GlobalSearchSettings.DefaultMaxResults, settings.MaxResults);
    }

    [Fact]
    public void MaxResults_NonNumeric_FallsBackToTheDefault()
    {
        GlobalSearchSettings settings = GlobalSearchSettings.Read(
            Parse("""{"globalSearch":{"maxResults":"lots"}}"""));
        Assert.Equal(GlobalSearchSettings.DefaultMaxResults, settings.MaxResults);
    }

    [Fact]
    public void MaxResults_RoundTrips_WhenTheOwnerMovesIt()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        var saved = new GlobalSearchSettings { MaxResults = 100, ShowHistory = true };
        string merged = GlobalSearchSettings.MergeSavedJson(original, saved);

        Assert.Contains("\"maxResults\":100", merged);
        // The popup's own top-level maxResults must not be disturbed.
        Assert.Contains("\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1", merged);
        Assert.Equal(100, GlobalSearchSettings.Read(Parse(merged)).MaxResults);
    }

    [Fact]
    public void MaxResults_AtTheDefault_WritesNoKey()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        var saved = new GlobalSearchSettings { Enabled = false, MaxResults = 20 };
        string merged = GlobalSearchSettings.MergeSavedJson(original, saved);

        // Only the nested object may gain keys; the popup's flat maxResults
        // and the fact that the owner never moved this control both hold.
        string nested = merged[merged.IndexOf("\"globalSearch\":", StringComparison.Ordinal)..];
        Assert.DoesNotContain("maxResults", nested);
        Assert.Contains("\"matchMode\":\"and\",\"maxResults\":20,\"popupScale\":1", merged);
    }

    // ---- the shared folders panel object keeps its own settings ----

    [Fact]
    public void FolderPanel_Defaults_BothFlags()
    {
        FolderPanelSettings panel = FolderPanelSettings.Read(
            Parse("""{"folderPanel":{"enabled":true}}"""));
        Assert.True(panel.Enabled);
        Assert.Empty(panel.FavouriteDisplay);
        Assert.True(panel.LegacyShowFavourites);
    }

    [Fact]
    public void FavouriteDisplay_RoundTrips_OnlyNonDefaults()
    {
        var saved = new FolderPanelSettings
        {
            Enabled = true,
            Favourites = { @"D:\Work\Clients", @"D:\Work\GST Returns" },
            History = { @"D:\Work\Audit FY25-26" },
            FavouriteDisplay =
            {
                [@"D:\Work\GST Returns"] = new FavouriteDisplay
                {
                    Panel = true,
                    GlobalSearch = false,
                },
            },
        };
        string merged = FolderPanelSettings.MergeSavedJson("""{"matchMode":"and"}""", saved);
        FolderPanelSettings loaded = FolderPanelSettings.Read(Parse(merged));
        Assert.Equal(@"D:\Work\Clients", loaded.Favourites[0]);
        Assert.Equal(@"D:\Work\Audit FY25-26", loaded.History[0]);
        Assert.True(loaded.FavouriteDisplay[@"D:\Work\GST Returns"].Panel);
        Assert.False(loaded.FavouriteDisplay[@"D:\Work\GST Returns"].GlobalSearch);
        Assert.DoesNotContain("showFavourites", merged);
    }

    [Fact]
    public void FactoryPanelDefaults_StillOmitTheKey()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        Assert.Equal(original,
            FolderPanelSettings.MergeSavedJson(original, new FolderPanelSettings()));
    }

    // ---- migration of the old section-level favourites switch ----

    [Fact]
    public void OldFavouritesSwitch_IsAppliedOnceToExistingEntries()
    {
        FolderPanelSettings panel = FolderPanelSettings.Read(Parse(
            """{"folderPanel":{"enabled":true,"showFavourites":false,"favourites":["D:\\A","D:\\B"]}}"""));

        var favourites = new FolderPanelFavourites(
            panel.Favourites,
            panel.FavouriteDisplay,
            panel.LegacyShowFavourites,
            legacyShowInGlobalSearch: true);

        Assert.Equal(new[] { @"D:\A", @"D:\B" }, favourites.Entries);
        Assert.Empty(favourites.PanelEntries);
        Assert.Equal(new[] { @"D:\A", @"D:\B" }, favourites.GlobalSearchEntries);

        // A newly added entry still starts in both places.
        favourites.TryAdd(@"D:\C", _ => true);
        Assert.Equal(new[] { @"D:\C" }, favourites.PanelEntries);
        Assert.Contains(@"D:\C", favourites.GlobalSearchEntries);
    }

    [Fact]
    public void SavedEntryFlags_WinOverTheLegacySwitch()
    {
        var saved = new FolderPanelSettings
        {
            Favourites = { @"D:\A" },
            LegacyShowFavourites = false,
            FavouriteDisplay =
            {
                [@"D:\A"] = new FavouriteDisplay { Panel = true, GlobalSearch = true },
            },
        };
        var favourites = new FolderPanelFavourites(
            saved.Favourites, saved.FavouriteDisplay, saved.LegacyShowFavourites, false);
        Assert.Equal(new[] { @"D:\A" }, favourites.PanelEntries);
        Assert.Equal(new[] { @"D:\A" }, favourites.GlobalSearchEntries);
    }

    // ---- whole-file integration ----

    [Fact]
    public void SearchSettings_SaveAndLoad_RoundTripsTheGlobalSearch()
    {
        string path = Path.Combine(Path.GetTempPath(), "Global Search-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var settings = new SearchSettings
            {
                GlobalSearch = new GlobalSearchSettings
                {
                    Enabled = false,
                    Shortcut = "double-alt",
                    ShowHistory = true,
                },
                FolderPanel =
                {
                    Enabled = true,
                },
            };
            settings.Save(path);
            SearchSettings loaded = SearchSettings.Load(path);
            Assert.False(loaded.GlobalSearch.Enabled);
            Assert.Equal("double-alt", loaded.GlobalSearch.Shortcut);
            Assert.True(loaded.GlobalSearch.ShowHistory);
            Assert.True(loaded.FolderPanel.Enabled);
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            Assert.False(doc.RootElement
                .GetProperty("folderPanel")
                .TryGetProperty("showHistory", out _));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void SearchSettings_MissingFile_LeavesTheGlobalSearchOn()
    {
        SearchSettings loaded = SearchSettings.Load(
            Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid().ToString("N") + ".json"));
        Assert.True(loaded.GlobalSearch.Enabled);
        Assert.Equal("double-ctrl", loaded.GlobalSearch.Shortcut);
    }

    [Fact]
    public void SearchSettings_OldFileWithoutGlobalSearchKey_IsUnchanged()
    {
        string path = Path.Combine(Path.GetTempPath(), "Global Search-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """{"matchMode":"or","maxResults":30,"popupScale":0.9}""");
            SearchSettings loaded = SearchSettings.Load(path);
            Assert.Equal(SearchMatchMode.Or, loaded.MatchMode);
            Assert.Equal(30, loaded.MaxResults);
            Assert.True(loaded.GlobalSearch.Enabled);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }
}
