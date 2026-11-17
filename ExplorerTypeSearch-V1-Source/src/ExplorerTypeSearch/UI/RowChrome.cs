using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
namespace ExplorerTypeSearch.UI;

/// <summary>
/// The one owner of a result row's chrome: the soft selected wash, the 2px
/// left bar, and the 120 ms hover fade. Every code-built list calls
/// <see cref="Wire"/> once per row and <see cref="Apply"/> when its selected
/// state changes; the popup expresses the same look with an XAML trigger.
/// <para>
/// The row owns one unfrozen <see cref="SolidColorBrush"/> so hover can
/// animate its colour. When the host is not composed (headless tests) the
/// final colour is assigned synchronously â€” <see cref="Motion.Animate"/> is
/// the single gate.
/// </para>
/// </summary>
public static class RowChrome
{
    /// <summary>Hover fade length; one of the three Motion durations.</summary>
    public const double HoverFadeMs = 120;

    /// <summary>Name of the 2px bar inside a row.</summary>
    public const string BarName = "RowChromeBar";

    private static readonly DependencyProperty BrushProperty =
        DependencyProperty.RegisterAttached(
            "Brush", typeof(SolidColorBrush), typeof(RowChrome), new PropertyMetadata(null));

    /// <summary>
    /// Installs the row's own brush and its hover handlers. Safe to call
    /// twice; the second call reuses the existing brush.
    /// </summary>
    public static void Wire(Border row)
    {
        if (row is null)
            return;
        SolidColorBrush? brush = GetBrush(row);
        if (brush is null)
        {
            brush = new SolidColorBrush(Colors.Transparent);
            SetBrush(row, brush);
            row.Background = brush;
        }

        if (Equals(row.GetValue(WiredProperty), true))
            return;
        row.SetValue(WiredProperty, true);

        row.MouseEnter += (_, _) =>
        {
            if (IsSelected(row))
                return;
            FadeTo(row, brush, AppTheme.Brush("HoverBackground"));
        };
        row.MouseLeave += (_, _) =>
        {
            FadeTo(row, brush, IsSelected(row)
                ? AppTheme.Brush("SelectedBackground")
                : Brushes.Transparent);
        };
        row.MouseLeftButtonDown += (_, _) =>
        {
            if (IsSelected(row))
                return;
            SetColour(brush, AppTheme.Brush("PressedBackground"));
        };
        row.MouseLeftButtonUp += (_, _) =>
        {
            if (IsSelected(row))
                return;
            FadeTo(row, brush, row.IsMouseOver
                ? AppTheme.Brush("HoverBackground")
                : Brushes.Transparent);
        };
    }

    private static readonly DependencyProperty WiredProperty =
        DependencyProperty.RegisterAttached(
            "Wired", typeof(bool), typeof(RowChrome), new PropertyMetadata(false));

    private static readonly DependencyProperty SelectedProperty =
        DependencyProperty.RegisterAttached(
            "Selected", typeof(bool), typeof(RowChrome), new PropertyMetadata(false));

    /// <summary>
    /// Paints the row's state: the soft wash plus a 2px bar when selected,
    /// transparent with no bar when not. The bar is added once and then
    /// shown/hidden, so its geometry never changes.
    /// </summary>
    public static void Apply(Border row, bool selected)
    {
        if (row is null)
            return;

        row.SetValue(SelectedProperty, selected);
        SolidColorBrush? brush = GetBrush(row);
        if (brush is null)
        {
            brush = new SolidColorBrush(Colors.Transparent);
            SetBrush(row, brush);
            row.Background = brush;
        }
        SetColour(brush, selected
            ? AppTheme.Brush("SelectedBackground")
            : Brushes.Transparent);

        Border bar = EnsureBar(row);
        bar.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The bar a row already carries, if any.</summary>
    public static Border? BarOf(Border row) =>
        row?.Child is Grid grid
            ? grid.Children.OfType<Border>().FirstOrDefault(b => b.Name == BarName)
            : null;

    private static Border EnsureBar(Border row)
    {
        Border? existing = BarOf(row);
        if (existing is not null)
            return existing;

        var bar = new Border
        {
            Name = BarName,
            Width = AppTheme.Double("RowBarWidth", 2),
            Height = AppTheme.Double("RowBarHeight", 20),
            CornerRadius = AppTheme.CornerRadius("RowBarCornerRadius", new CornerRadius(2)),
            Background = AppTheme.Brush("SelectedBarBrush"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        if (row.Child is Grid grid)
        {
            // Keep the row flush: the bar sits at the inside edge, outside
            // the row's own content padding, and is a sibling of the content
            // so no caller's child shape changes.
            bar.Margin = new Thickness(-row.Padding.Left, 0, 0, 0);
            grid.Children.Add(bar);
            return bar;
        }

        // A plain child gets one wrapper so the bar can be a sibling.
        UIElement? content = row.Child;
        var wrap = new Grid();
        if (content is not null)
            wrap.Children.Add(content);
        bar.Margin = new Thickness(-row.Padding.Left, 0, 0, 0);
        wrap.Children.Add(bar);
        row.Child = wrap;
        return bar;
    }

    private static void FadeTo(Border row, SolidColorBrush brush, System.Windows.Media.Brush target)
    {
        Color to = target is SolidColorBrush solid ? solid.Color : Colors.Transparent;
        if (!Motion.Animate())
        {
            SetColour(brush, target);
            return;
        }
        brush.BeginAnimation(
            SolidColorBrush.ColorProperty,
            new ColorAnimation(to, new Duration(TimeSpan.FromMilliseconds(HoverFadeMs)))
            {
                EasingFunction = Motion.Ease(),
            });
    }

    private static void SetColour(SolidColorBrush brush, System.Windows.Media.Brush target)
    {
        brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        brush.Color = target is SolidColorBrush solid ? solid.Color : Colors.Transparent;
    }

    private static SolidColorBrush? GetBrush(Border row) =>
        row.GetValue(BrushProperty) as SolidColorBrush;

    private static bool IsSelected(Border row) =>
        Equals(row.GetValue(SelectedProperty), true);

    private static void SetBrush(Border row, SolidColorBrush brush) =>
        row.SetValue(BrushProperty, brush);
}
