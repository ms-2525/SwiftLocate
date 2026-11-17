using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Row chrome: the soft wash, the 2px bar on the selected row only, and a
/// hover fade that lands synchronously when animation is off.
/// </summary>
public sealed class RowChromeTests : IDisposable
{
    public RowChromeTests() => Motion.AnimationOverride = null;

    public void Dispose() => Motion.AnimationOverride = null;

    private static Border BuildRow() => new()
    {
        Padding = new Thickness(10, 5, 10, 5),
        Child = new Grid { Children = { new TextBlock { Text = "report.pdf" } } },
    };

    [Fact]
    public void SelectedRow_CarriesOneBarAtTheAgreedGeometry() => Sta.Run(() =>
    {
        var row = BuildRow();
        RowChrome.Wire(row);

        RowChrome.Apply(row, true);

        Border bar = Assert.IsType<Border>(RowChrome.BarOf(row));
        Assert.Equal(Visibility.Visible, bar.Visibility);
        Assert.Equal(2, bar.Width);
        Assert.Equal(20, bar.Height);
        Assert.Equal(new CornerRadius(2), bar.CornerRadius);
        Assert.Equal(VerticalAlignment.Center, bar.VerticalAlignment);
        Assert.Equal(HorizontalAlignment.Left, bar.HorizontalAlignment);
        Assert.Single(((Grid)row.Child).Children.OfType<Border>(),
            child => child.Name == RowChrome.BarName);
    });

    [Fact]
    public void UnselectedRow_HasNoVisibleBar() => Sta.Run(() =>
    {
        var row = BuildRow();
        RowChrome.Wire(row);
        RowChrome.Apply(row, true);

        RowChrome.Apply(row, false);

        Border bar = Assert.IsType<Border>(RowChrome.BarOf(row));
        Assert.Equal(Visibility.Collapsed, bar.Visibility);
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)row.Background).Color);
    });

    [Fact]
    public void SelectionWash_IsTheSelectedToken() => Sta.Run(() =>
    {
        var row = BuildRow();
        RowChrome.Wire(row);
        RowChrome.Apply(row, true);

        Color expected = ((SolidColorBrush)AppTheme.Brush("SelectedBackground")).Color;
        Assert.Equal(expected, ((SolidColorBrush)row.Background).Color);
    });

    [Fact]
    public void Hover_LandsSynchronously_WhenAnimationIsOff() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var row = BuildRow();
        RowChrome.Wire(row);
        RowChrome.Apply(row, false);

        row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = UIElement.MouseEnterEvent,
        });

        Color expected = ((SolidColorBrush)AppTheme.Brush("HoverBackground")).Color;
        Assert.Equal(expected, ((SolidColorBrush)row.Background).Color);

        row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = UIElement.MouseLeaveEvent,
        });
        Assert.Equal(Colors.Transparent, ((SolidColorBrush)row.Background).Color);
    });

    [Fact]
    public void Hover_DoesNotOverrideASelectedRow() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var row = BuildRow();
        RowChrome.Wire(row);
        RowChrome.Apply(row, true);

        row.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = UIElement.MouseEnterEvent,
        });

        Color expected = ((SolidColorBrush)AppTheme.Brush("SelectedBackground")).Color;
        Assert.Equal(expected, ((SolidColorBrush)row.Background).Color);
    });
}
