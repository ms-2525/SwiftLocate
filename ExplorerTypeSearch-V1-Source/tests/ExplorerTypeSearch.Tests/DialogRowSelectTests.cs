using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// An off-screen Open/Save row is brought into view once. The list is
/// not paged. Live Win11 probe 2026-09-28: a virtualized row reports
/// on-screen and has no selection until it is realized.
/// </summary>
public sealed class DialogRowSelectTests
{
    [Theory]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, true)]
    public void For_RealizesAVirtualRow_AndScrollsThatRowIntoViewOnce(
        bool virtualized, bool offscreen, bool realize, bool scrollIntoView)
    {
        DialogRowSelectPlan plan = DialogRowSelectPlan.For(virtualized, offscreen);

        Assert.Equal(realize, plan.Realize);
        Assert.Equal(scrollIntoView, plan.ScrollIntoView);
    }
}
