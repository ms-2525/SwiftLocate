using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The loading row: three bones at the real row's geometry, no border, no
/// card, and the same height and radius as the result that replaces it.
/// </summary>
public sealed class SkeletonRowTests
{
    private static (Border Row, Border Icon, Border Name, Border Path) Parts(double minHeight)
    {
        Border row = SkeletonRow.Build(minHeight);
        var grid = Assert.IsType<Grid>(row.Child);
        Border icon = grid.Children.OfType<Border>().Single();
        var bones = Assert.IsType<StackPanel>(grid.Children.OfType<StackPanel>().Single());
        Border name = Assert.IsType<Border>(bones.Children[0]);
        Border path = Assert.IsType<Border>(bones.Children[1]);
        return (row, icon, name, path);
    }

    [Fact]
    public void Build_ProducesTheAgreedBones() => Sta.Run(() =>
    {
        (_, Border icon, Border name, Border path) = Parts(44);

        Assert.Equal(24, icon.Width);
        Assert.Equal(24, icon.Height);
        Assert.Equal(new CornerRadius(5), icon.CornerRadius);

        Assert.Equal(10, name.Height);
        Assert.Equal(8, path.Height);
        Assert.True(path.Width <= name.Width * 0.7,
            "the path bone must be visibly shorter than the name bone");
        Assert.Equal(SkeletonRow.BoneCount, 3);
    });

    [Fact]
    public void Build_MatchesTheRealRowGeometry() => Sta.Run(() =>
    {
        (Border row, _, _, _) = Parts(44);

        Assert.Equal(44, row.MinHeight);
        Assert.Equal(new CornerRadius(9), row.CornerRadius);
        Assert.Equal(new Thickness(0), row.BorderThickness);
        Assert.Equal(Brushes.Transparent, row.Background);
        Assert.False(row.IsHitTestVisible);
        Assert.Null(row.Tag);
    });

    [Fact]
    public void Build_IsNeverABorderedCard() => Sta.Run(() =>
    {
        (Border row, Border icon, Border name, Border path) = Parts(32);

        foreach (Border border in new[] { row, icon, name, path })
        {
            Assert.Equal(0, border.BorderThickness.Left);
            Assert.Equal(0, border.BorderThickness.Top);
            Assert.Equal(0, border.BorderThickness.Right);
            Assert.Equal(0, border.BorderThickness.Bottom);
            Assert.Null(border.BorderBrush);
        }
    });
}
