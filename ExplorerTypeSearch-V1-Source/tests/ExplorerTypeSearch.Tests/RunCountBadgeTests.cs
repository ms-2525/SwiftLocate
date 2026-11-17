using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the run-count badge display rule from docs/Run-Count-Badge-Logic.md §6:
/// 1 to 99 is the number, 100 or more is "99+", and a zero count or a missing
/// row never draws a circle. Literal answers only, no internal mocks.
/// </summary>
public sealed class RunCountBadgeTests
{
    [Theory]
    [InlineData(1, "1")]
    [InlineData(3, "3")]
    [InlineData(99, "99")]
    [InlineData(100, "99+")]
    [InlineData(250, "99+")]
    public void Text_IsTheNumberUpTo99_Then99Plus(int opens, string expected) =>
        Assert.Equal(expected, RunCountBadge.Text(opens));

    [Theory]
    [InlineData(1, true, true)]
    [InlineData(3, true, true)]
    [InlineData(99, true, true)]
    [InlineData(100, true, true)]
    [InlineData(0, true, false)]
    [InlineData(3, false, false)]
    [InlineData(0, false, false)]
    public void Shows_OnlyForALiveRowWithAtLeastOneRun(
        int opens, bool exists, bool expected) =>
        Assert.Equal(expected, RunCountBadge.Shows(opens, exists));
}
