using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
namespace ExplorerTypeSearch.UI;

/// <summary>
/// The one builder for a loading row: a 24px icon square, a 10px name bone
/// and an 8px path bone at the real row's geometry. Both surfaces (the
/// Explorer popup and Global Search) call it, so the eye sees the same shape
/// before and after results land. Never a result row: no bool Tag, no hit
/// testing, no icon slot, and no border or card background.
/// </summary>
public static class SkeletonRow
{
    /// <summary>Icon square, name bone, path bone.</summary>
    public const int BoneCount = 3;

    /// <summary>
    /// Builds one skeleton. <paramref name="minHeight"/> is the real list's
    /// row height (32 in the popup, 44 in Global Search) so the placeholder
    /// occupies exactly the space a result will.
    /// </summary>
    public static Border Build(double minHeight)
    {
        var bones = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(
                0, 0,
                AppTheme.Thickness("ResultIconMargin", new Thickness(0, 0, 12, 0)).Right,
                0),
        };

        var name = new Border
        {
            Width = AppTheme.Double("SkeletonNameWidth", 260),
            Height = AppTheme.Double("SkeletonNameHeight", 10),
            CornerRadius = AppTheme.CornerRadius("ChipCornerRadius", new CornerRadius(4)),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = AppTheme.Brush("SelectedBackground"),
            Margin = new Thickness(0, 0, 0, AppTheme.Double("SkeletonBoneGap", 6)),
        };
        var path = new Border
        {
            Width = AppTheme.Double("SkeletonPathWidth", 180),
            Height = AppTheme.Double("SkeletonPathHeight", 8),
            CornerRadius = AppTheme.CornerRadius("ChipCornerRadius", new CornerRadius(4)),
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = AppTheme.Brush("QueryBarBorder"),
        };
        bones.Children.Add(name);
        bones.Children.Add(path);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = new GridLength(AppTheme.Double("ResultIconSize", 24)),
        });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = new Border
        {
            Width = AppTheme.Double("SkeletonIconSize", 24),
            Height = AppTheme.Double("SkeletonIconSize", 24),
            CornerRadius = AppTheme.CornerRadius("SkeletonIconCornerRadius", new CornerRadius(5)),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Background = AppTheme.Brush("HoverBackground"),
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(bones, 1);
        grid.Children.Add(icon);
        grid.Children.Add(bones);

        var row = new Border
        {
            MinHeight = minHeight,
            Padding = AppTheme.Thickness("RowContentMargin", new Thickness(10, 5, 10, 5)),
            CornerRadius = AppTheme.CornerRadius("RowCornerRadius", new CornerRadius(9)),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            IsHitTestVisible = false,
            Child = grid,
        };
        row.SetValue(
            System.Windows.Automation.AutomationProperties.AutomationIdProperty,
            "ExplorerTypeSearch.GlobalSearchSkeleton");
        return row;
    }
}
