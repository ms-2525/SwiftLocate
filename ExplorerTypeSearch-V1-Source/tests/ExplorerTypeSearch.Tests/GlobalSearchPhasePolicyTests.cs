using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins docs/Global-Search-Phased-Loading-Logic.md §7's tested rules with
/// literal answers: the 150 ms quiet wait, Stage 2 skipped when Stage 1
/// fills the visible limit, and three skeleton rows while either stage is
/// pending. Clock-free: the policy owns values, the controller owns timing.
/// </summary>
public sealed class GlobalSearchPhasePolicyTests
{
    [Fact]
    public void QuietWait_IsOneHundredAndFiftyMilliseconds()
    {
        // The owner's value. A code constant, not a settings control: one
        // number changes here when they ask.
        Assert.Equal(150, GlobalSearchPhasePolicy.QuietWaitMs);
    }

    [Fact]
    public void Skeleton_IsThreeGreyPlaceholderRows()
    {
        Assert.Equal(3, GlobalSearchPhasePolicy.SkeletonRowCount);
    }

    [Fact]
    public void SlowEngineWait_IsThreeSeconds()
    {
        // The owner's value (18/11/2026): a silent engine is asked again, and
        // the footer names it, after this long. Normal answers are 100-900 ms.
        Assert.Equal(3000, GlobalSearchPhasePolicy.SlowEngineMs);
    }

    [Fact]
    public void EngineAttempts_IsThreeSends()
    {
        // The owner's value (18/11/2026): try the search three times, then say
        // the engine is not answering.
        Assert.Equal(3, GlobalSearchPhasePolicy.EngineAttempts);
    }

    [Theory]
    // name rows / visible limit / Stage 2 still runs?
    [InlineData(84, 85, true)]   // one slot left for the path tail
    [InlineData(0, 85, true)]    // no name match at all: the skeleton waits for Stage 2
    [InlineData(85, 85, false)]  // Stage 1 fills the visible limit
    [InlineData(86, 85, false)]  // more than fills it
    [InlineData(84, 100, true)]
    [InlineData(100, 100, false)]
    [InlineData(0, 1, true)]
    [InlineData(1, 1, false)]
    [InlineData(5, 0, false)]    // a zero limit still means one visible row
    [InlineData(0, 0, true)]
    [InlineData(-3, 85, true)]   // never a negative count
    public void RunsPathStage_IsSkippedExactlyWhenStageOneFillsTheList(
        int nameRows, int visibleLimit, bool expected)
    {
        Assert.Equal(expected, GlobalSearchPhasePolicy.RunsPathStage(nameRows, visibleLimit));
    }

    [Theory]
    [InlineData(84, 85, GlobalSearchLoadStage.Paths)]
    [InlineData(0, 85, GlobalSearchLoadStage.Paths)]
    [InlineData(85, 85, GlobalSearchLoadStage.None)]
    [InlineData(90, 85, GlobalSearchLoadStage.None)]
    public void StageAfterNameStage_PaintsThePathSkeletonOnlyWhilePathRowsAreComing(
        int nameRows, int visibleLimit, GlobalSearchLoadStage expected)
    {
        Assert.Equal(expected, GlobalSearchPhasePolicy.StageAfterNameStage(nameRows, visibleLimit));
    }

    [Theory]
    [InlineData(GlobalSearchLoadStage.None, 0)]
    [InlineData(GlobalSearchLoadStage.Names, 3)]
    [InlineData(GlobalSearchLoadStage.Paths, 3)]
    public void SkeletonRows_MarkBothLoadingStages_AndNothingElse(
        GlobalSearchLoadStage stage, int expected)
    {
        Assert.Equal(expected, GlobalSearchPhasePolicy.SkeletonRows(stage));
    }
}
