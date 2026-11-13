using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The Favourites page's two switch labels and tooltips are rendered by BOTH
/// surfaces (the folder panel's page and Global Search's page) over one shared
/// list. They live in one owner, so these literals are the contract both
/// windows bind to: a drifted tooltip would tell the owner something untrue
/// about the other surface.
/// </summary>
public sealed class FavouriteChipTextTests
{
    [Fact]
    public void Labels_AreTheFrozenWords()
    {
        Assert.Equal("PANEL", FavouriteChipText.PanelLabel);
        Assert.Equal("SEARCH", FavouriteChipText.SearchLabel);
    }

    [Fact]
    public void PanelTooltip_NamesTheOpenSavePanel_AndTheAction()
    {
        Assert.Equal(
            "Shown in the Open/Save folder panel — click to hide",
            FavouriteChipText.PanelTooltip(shown: true));
        Assert.Equal(
            "Hidden in the Open/Save folder panel — click to show",
            FavouriteChipText.PanelTooltip(shown: false));
    }

    [Fact]
    public void SearchTooltip_NamesGlobalSearch_AndTheAction()
    {
        Assert.Equal(
            "Shown in Global Search — click to hide",
            FavouriteChipText.SearchTooltip(shown: true));
        Assert.Equal(
            "Hidden in Global Search — click to show",
            FavouriteChipText.SearchTooltip(shown: false));
    }
}
