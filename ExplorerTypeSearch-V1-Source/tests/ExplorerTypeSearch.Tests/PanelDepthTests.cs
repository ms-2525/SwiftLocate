using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The depth layer: one static childless shadow behind the content, the sheen
/// above it, and the same inset for both. Window geometry is never touched.
/// </summary>
public sealed class PanelDepthTests
{
    private static (Grid Host, Border Root) BuildHost()
    {
        var root = new Border { Child = new Grid() };
        var host = new Grid();
        host.Children.Add(root);
        return (host, root);
    }

    [Fact]
    public void Shadow_IsAChildlessStaticSiblingBehindTheContent() => Sta.Run(() =>
    {
        (Grid host, Border root) = BuildHost();

        PanelDepth.Attach(host, root);

        Border shadow = Assert.IsType<Border>(PanelDepth.ShadowOf(host));
        Assert.Same(shadow, host.Children[0]);
        Assert.Same(root, host.Children[1]);
        Assert.Null(shadow.Child);
        Assert.False(shadow.IsHitTestVisible);

        var effect = Assert.IsType<DropShadowEffect>(shadow.Effect);
        Assert.Equal(24, effect.BlurRadius);
        Assert.Equal(0, effect.ShadowDepth);
        Assert.Equal(0.55, effect.Opacity, 3);
    });

    [Fact]
    public void Shadow_GeometryNeverChanges_AndMatchesThePanelInset() => Sta.Run(() =>
    {
        (Grid host, Border root) = BuildHost();

        PanelDepth.Attach(host, root);
        Border shadow = Assert.IsType<Border>(PanelDepth.ShadowOf(host));
        Thickness first = shadow.Margin;

        PanelDepth.Attach(host, root);

        Assert.Equal(first, shadow.Margin);
        Assert.Equal(new Thickness(PanelDepth.Inset), shadow.Margin);
        Assert.Equal(new Thickness(PanelDepth.Inset), root.Margin);
        Assert.Equal(1, host.Children.OfType<Border>()
            .Count(child => child.Name == PanelDepth.ShadowName));
    });

    [Fact]
    public void Sheen_IsOneHairlineAboveTheContent() => Sta.Run(() =>
    {
        (Grid host, Border root) = BuildHost();

        PanelDepth.Attach(host, root);

        Border sheen = Assert.IsType<Border>(PanelDepth.SheenOf(host));
        Assert.Equal(1, sheen.Height);
        Assert.Equal(Visibility.Visible, sheen.Visibility);
        Assert.False(sheen.IsHitTestVisible);
        Assert.Same(sheen, host.Children[^1]);
        Assert.Equal(
            ((SolidColorBrush)AppTheme.Brush("InnerSheenBrush")).Color,
            ((SolidColorBrush)sheen.Background).Color);
    });

    [Fact]
    public void WindowSize_IsNotChanged() => Sta.Run(() =>
    {
        var window = new Window { Width = 448, Height = 473 };
        (Grid host, Border root) = BuildHost();
        window.Content = host;

        PanelDepth.Attach(host, root);

        Assert.Equal(448, window.Width);
        Assert.Equal(473, window.Height);
    });
}
