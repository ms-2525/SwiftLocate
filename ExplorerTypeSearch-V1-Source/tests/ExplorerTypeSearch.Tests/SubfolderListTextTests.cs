using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

public sealed class SubfolderListTextTests
{
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(10, 4, true)]
    [InlineData(3, 0, false)]
    [InlineData(0, 2, false)]
    [InlineData(0, 0, false)]
    public void BothGroups_OnlyWhenEachSideHasARow(int direct, int deeper, bool both)
    {
        Assert.Equal(both, SubfolderListText.ShowBothGroups(direct, deeper));
    }

    [Fact]
    public void Divider_ReadsShownOfCap()
    {
        Assert.Equal("Subfolders · 4 of 10", SubfolderListText.Divider(4, 10));
    }

    [Fact]
    public void BothGroupsStatus_HasNoSpacesAroundTheSigns()
    {
        Assert.Equal("Showing 3+2=5", SubfolderListText.BothGroupsStatus(3, 2));
    }

    [Fact]
    public void DeeperCap_UsesTheSameSplitAsSearch()
    {
        Assert.Equal(20, SubfolderListText.DeeperCap(20, 0.5, 10));
        Assert.Equal(25, SubfolderListText.DeeperCap(25, 0.5, 13));
    }
}
