using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the shared top-border resize math: one owner for the search popup
/// (Explorer + Open/Save sessions) and the folder panel, so a drag bug is
/// fixed once here. The pointer is measured in the host's own stable frame
/// (the window never moves mid-drag): dragging up grows, down shrinks, and
/// garbage clamps instead of throwing. The WPF ghost/capture path is
/// fail-soft by construction and covered by the live walkthrough, not here.
/// </summary>
public sealed class TopBorderResizerTests
{
    [Fact]
    public void DragUp_Grows()
    {
        Assert.Equal(500, TopBorderResizer.ComputeTarget(450, 100, 50, 240, 800));
    }

    [Fact]
    public void DragDown_Shrinks()
    {
        Assert.Equal(400, TopBorderResizer.ComputeTarget(450, 100, 150, 240, 800));
    }

    [Fact]
    public void NoMove_HoldsHeight()
    {
        Assert.Equal(450, TopBorderResizer.ComputeTarget(450, 100, 100, 240, 800));
    }

    [Theory]
    [InlineData(-500, 800)] // far above: grows into the max
    [InlineData(1000, 240)] // far below: shrinks into the min
    [InlineData(-1000, 800)]
    [InlineData(900, 240)]
    public void OutOfRange_Clamps(double currentY, double expected)
    {
        Assert.Equal(expected, TopBorderResizer.ComputeTarget(450, 100, currentY, 240, 800));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFinitePointer_HoldsStart(double currentY)
    {
        Assert.Equal(450, TopBorderResizer.ComputeTarget(450, 100, currentY, 240, 800));
    }

    [Fact]
    public void InvertedRange_HoldsStart_NeverThrows()
    {
        var exception = Record.Exception(() =>
        {
            Assert.Equal(450, TopBorderResizer.ComputeTarget(450, 100, 50, 800, 240));
            Assert.Equal(450, TopBorderResizer.ComputeTarget(450, 100, 50, double.NaN, 800));
        });
        Assert.Null(exception);
    }

    [Fact]
    public void NonFiniteStart_HoldsStart()
    {
        Assert.Equal(
            double.NaN,
            TopBorderResizer.ComputeTarget(double.NaN, 100, 50, 240, 800));
    }
}
