using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Harness smoke: the test host can load production contracts. Replaces a
/// vacuous <c>Assert.True(true)</c> that would pass even if the app
/// assembly failed to load.
/// </summary>
public sealed class SmokeTests
{
    [Fact]
    public void TestInfrastructure_LoadsProductionContracts()
    {
        Assert.Equal(50, SearchResultRanker.VisibleCap);
        Assert.Equal(SearchResultRanker.VisibleCap, SearchSettings.MaxMaxResults);
        Assert.Equal(8, EverythingQueryBuilder.MaxWords);
        Assert.Equal(256, EverythingQueryBuilder.MaxQueryTextLength);
        Assert.Equal(5, SearchSettings.MinMaxResults);
        Assert.Equal(20, SearchSettings.DefaultMaxResults);
    }
}
