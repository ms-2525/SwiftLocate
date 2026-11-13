using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Favourites store rules: existing folders only, slash normalisation,
/// duplicates ignored, append-at-end, reorder, remove, ordered load.
/// Existence is injected; pure otherwise.
/// </summary>
public sealed class FolderPanelFavouritesTests
{
    private static readonly Func<string, bool> Exists =
        path => path.Equals(@"C:\Real\One", StringComparison.OrdinalIgnoreCase)
            || path.Equals(@"C:\Real\Two", StringComparison.OrdinalIgnoreCase)
            || path.Equals(@"C:\", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Empty_StartsEmpty()
    {
        var favourites = new FolderPanelFavourites();
        Assert.Empty(favourites.Entries);
        Assert.Empty(favourites.ToSaved());
    }

    [Fact]
    public void TryAdd_ExistingFolder_Appends()
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Added, favourites.TryAdd(@"C:\Real\One", Exists));
        Assert.Equal(FolderPanelFavourites.AddResult.Added, favourites.TryAdd(@"C:\Real\Two", Exists));

        Assert.Equal(new[] { @"C:\Real\One", @"C:\Real\Two" }, favourites.Entries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\Nope\Does-Not-Exist")]
    [InlineData("relative\\path")]
    public void TryAdd_WrongOrEmptyPath_IsInvalid(string? raw)
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Invalid, favourites.TryAdd(raw, Exists));
        Assert.Empty(favourites.Entries);
    }

    [Fact]
    public void TryAdd_ForwardSlashes_Normalised()
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Added,
            favourites.TryAdd("C:/Real/One", Exists));
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
    }

    [Fact]
    public void TryAdd_Trims_And_StripsTrailingSeparator()
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Added,
            favourites.TryAdd(@"  C:\Real\One\  ", Exists));
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
    }

    [Fact]
    public void TryAdd_DriveRoot_KeepsSeparator()
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Added, favourites.TryAdd(@"C:\", Exists));
        Assert.Equal(new[] { @"C:\" }, favourites.Entries);
    }

    [Theory]
    [InlineData(@"C:\Real\One")]
    [InlineData("\"C:\\Real\\One\"")]
    [InlineData("  \"C:\\Real\\One\"  ")]
    [InlineData("\"C:/Real/One\"")]
    [InlineData("\"C:\\Real\\One\\\"")]
    [InlineData("\"  C:\\Real\\One\\  \"")]
    [InlineData("\"\"C:\\Real\\One\"\"")]
    [InlineData("\"C:\\Real\\One\"\r\n")]
    public void TryAdd_QuotedOrBarePath_StoresTheFolder(string raw)
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Added, favourites.TryAdd(raw, Exists));
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
    }

    [Fact]
    public void TryAdd_QuotedDriveRoot_KeepsSeparator()
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Added, favourites.TryAdd("\"C:\\\"", Exists));
        Assert.Equal(new[] { @"C:\" }, favourites.Entries);
    }

    [Fact]
    public void TryAdd_QuotedDuplicate_Ignored()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);

        Assert.Equal(FolderPanelFavourites.AddResult.Duplicate,
            favourites.TryAdd("\"c:\\real\\one\"", Exists));
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    [InlineData("\"C:\\Real\\One")]
    [InlineData("C:\\Real\\One\"")]
    [InlineData("'C:\\Real\\One'")]
    [InlineData("\"C:\\Nope\"")]
    public void TryAdd_UnbalancedOrSingleQuotes_StayInvalid(string raw)
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Invalid, favourites.TryAdd(raw, Exists));
        Assert.Empty(favourites.Entries);
    }

    [Fact]
    public void LoadAndRemove_QuotedPath_MatchesTheStoredFolder()
    {
        var favourites = new FolderPanelFavourites(new[] { "\"C:\\Real\\One\"" });

        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
        Assert.True(favourites.Remove("\"C:\\Real\\One\""));
        Assert.Empty(favourites.Entries);
    }

    [Fact]
    public void TryAdd_Duplicate_Ignored_CaseInsensitive()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);

        Assert.Equal(FolderPanelFavourites.AddResult.Duplicate,
            favourites.TryAdd(@"c:\real\ONE", Exists));
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
    }

    [Fact]
    public void TryAdd_ThrowingExists_IsInvalid()
    {
        var favourites = new FolderPanelFavourites();

        Assert.Equal(FolderPanelFavourites.AddResult.Invalid,
            favourites.TryAdd(@"C:\Real\One", _ => throw new InvalidOperationException("disk down")));
        Assert.Empty(favourites.Entries);
    }

    [Fact]
    public void MoveUpDown_Reorder_DisabledAtEnds()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);
        favourites.TryAdd(@"C:\Real\Two", Exists);

        Assert.False(favourites.MoveUp(@"C:\Real\One"));
        Assert.False(favourites.MoveDown(@"C:\Real\Two"));
        Assert.False(favourites.MoveUp(@"C:\Missing"));
        Assert.False(favourites.MoveDown(null));

        Assert.True(favourites.MoveDown(@"C:\Real\One"));
        Assert.Equal(new[] { @"C:\Real\Two", @"C:\Real\One" }, favourites.Entries);

        Assert.True(favourites.MoveUp(@"C:\Real\One"));
        Assert.Equal(new[] { @"C:\Real\One", @"C:\Real\Two" }, favourites.Entries);
    }

    [Fact]
    public void Remove_Deletes_MissingIsNoOp()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);

        Assert.False(favourites.Remove(@"C:\Missing"));
        Assert.True(favourites.Remove(@"c:\real\one"));
        Assert.Empty(favourites.Entries);
    }

    [Fact]
    public void Load_SavedEntries_Cleaned_InOrder()
    {
        var favourites = new FolderPanelFavourites(new[]
        {
            @"C:\Real\One", "", "  ", null, @"C:\Real\One", @"C:\Real\Two",
        });

        Assert.Equal(new[] { @"C:\Real\One", @"C:\Real\Two" }, favourites.Entries);
    }

    [Fact]
    public void Entries_AreASnapshot()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);
        favourites.Entries.ToList().Add(@"C:\HACK");

        Assert.Equal(new[] { @"C:\Real\One" }, favourites.Entries);
    }

    [Fact]
    public void NewEntry_StartsInBothSurfaces()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);

        var entry = Assert.Single(favourites.DisplayEntries);
        Assert.Equal(@"C:\Real\One", entry.Path);
        Assert.True(entry.ShowInPanel);
        Assert.True(entry.ShowInGlobalSearch);
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.PanelEntries);
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.GlobalSearchEntries);
    }

    [Fact]
    public void TogglePanel_ChangesOnlyThePanelSide()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);

        Assert.True(favourites.TogglePanel(@"C:\Real\One"));
        Assert.False(favourites.DisplayEntries[0].ShowInPanel);
        Assert.True(favourites.DisplayEntries[0].ShowInGlobalSearch);
        Assert.Empty(favourites.PanelEntries);
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.GlobalSearchEntries);

        Assert.True(favourites.TogglePanel(@"C:\Real\One"));
        Assert.True(favourites.DisplayEntries[0].ShowInPanel);
    }

    [Fact]
    public void ToggleGlobalSearch_ChangesOnlyTheSearchSide()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);

        Assert.True(favourites.ToggleGlobalSearch(@"C:\Real\One"));
        Assert.True(favourites.DisplayEntries[0].ShowInPanel);
        Assert.False(favourites.DisplayEntries[0].ShowInGlobalSearch);
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.PanelEntries);
        Assert.Empty(favourites.GlobalSearchEntries);
    }

    [Fact]
    public void Toggle_MissingPath_IsNoOp()
    {
        var favourites = new FolderPanelFavourites();
        Assert.False(favourites.TogglePanel(@"C:\Missing"));
        Assert.False(favourites.ToggleGlobalSearch(@"C:\Missing"));
    }

    [Fact]
    public void ToSavedDisplay_KeepsOnlyNonDefaults()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);
        favourites.TryAdd(@"C:\Real\Two", Exists);
        favourites.ToggleGlobalSearch(@"C:\Real\Two");

        var saved = favourites.ToSavedDisplay();
        Assert.Single(saved);
        Assert.True(saved[@"C:\Real\Two"].Panel);
        Assert.False(saved[@"C:\Real\Two"].GlobalSearch);
        Assert.DoesNotContain(@"C:\Real\One", saved.Keys);
    }

    [Fact]
    public void Remove_DropsTheSavedFlags()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);
        favourites.TogglePanel(@"C:\Real\One");
        Assert.Single(favourites.ToSavedDisplay());

        favourites.Remove(@"C:\Real\One");

        Assert.Empty(favourites.ToSavedDisplay());
    }

    [Fact]
    public void Load_SavedDisplay_AppliesFlagsPerPath_CaseInsensitive()
    {
        var display = new Dictionary<string, FavouriteDisplay>(StringComparer.OrdinalIgnoreCase)
        {
            [@"C:\Real\One"] = new FavouriteDisplay { Panel = false, GlobalSearch = true },
        };
        var favourites = new FolderPanelFavourites(
            new[] { @"C:\Real\One", @"C:\Real\Two" }, display);

        Assert.Equal(new[] { @"C:\Real\Two" }, favourites.PanelEntries);
        Assert.Equal(new[] { @"C:\Real\One", @"C:\Real\Two" }, favourites.GlobalSearchEntries);
    }

    [Fact]
    public void Load_LegacySwitch_AppliesOnlyWhenNoSavedFlags()
    {
        var favourites = new FolderPanelFavourites(
            new[] { @"C:\Real\One" },
            savedDisplay: null,
            legacyShowInPanel: false,
            legacyShowInGlobalSearch: true);

        Assert.Empty(favourites.PanelEntries);
        Assert.Equal(new[] { @"C:\Real\One" }, favourites.GlobalSearchEntries);
    }

    [Fact]
    public void DisplayEntries_AreASnapshot()
    {
        var favourites = new FolderPanelFavourites();
        favourites.TryAdd(@"C:\Real\One", Exists);
        favourites.DisplayEntries.ToList().Clear();

        Assert.Single(favourites.DisplayEntries);
    }
}
