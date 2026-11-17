using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;

using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Colors = System.Windows.Media.Colors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
namespace ExplorerTypeSearch.UI;

/// <summary>
/// The panel depth layer: a soft shadow, the 1px inner top sheen, and the
/// inset that keeps both inside the existing window bounds. This is the only
/// file that may build a <see cref="DropShadowEffect"/>.
/// <para>
/// The shadow is a STATIC sibling: it has no children, never changes and
/// never re-renders on a keystroke. Windows are not resized for it: the root
/// panel takes <see cref="Inset"/> of margin and the blur falls in the same
/// space.
/// </para>
/// </summary>
public static class PanelDepth
{
    /// <summary>Largest inset that fits the tightest window (448 wide).</summary>
    public static double Inset => AppTheme.Double("PanelShadowInset", 8);

    /// <summary>
    /// Inserts the shadow behind <paramref name="root"/> and the sheen above
    /// it. Idempotent: a second call is a no-op.
    /// </summary>
    public static void Attach(Grid host, Border root)
    {
        if (host is null || root is null)
            return;

        double inset = Inset;
        var radius = AppTheme.CornerRadius("PanelCornerRadius", new CornerRadius(12));

        Border? existing = FindLayer<Border>(host, ShadowName);
        if (existing is null)
        {
            var shadow = CreateShadowLayer(radius);
            shadow.Name = ShadowName;
            shadow.Margin = new Thickness(inset);
            Grid.SetRowSpan(shadow, Math.Max(1, host.RowDefinitions.Count));
            Grid.SetColumnSpan(shadow, Math.Max(1, host.ColumnDefinitions.Count));
            host.Children.Insert(0, shadow);
        }

        Border? sheen = FindLayer<Border>(host, SheenName);
        if (sheen is null)
        {
            sheen = new Border
            {
                Name = SheenName,
                Height = 1,
                Background = AppTheme.Brush("InnerSheenBrush"),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
                Margin = new Thickness(inset + 1, inset + 1, inset + 1, 0),
            };
            Grid.SetRowSpan(sheen, Math.Max(1, host.RowDefinitions.Count));
            Grid.SetColumnSpan(sheen, Math.Max(1, host.ColumnDefinitions.Count));
            host.Children.Add(sheen);
        }

        // The panel moves in by the same token; its size stays driven by the
        // window, so placement math and MinHeight/MaxHeight are untouched.
        root.Margin = new Thickness(inset);
    }

    /// <summary>
    /// The one shadow shape: black, same corner radius as the panel, blurred
    /// outward. Childless by contract â€” a child would make WPF re-render the
    /// bitmap whenever that child changes.
    /// </summary>
    public static Border CreateShadowLayer(CornerRadius radius)
    {
        var shadow = new Border
        {
            Background = Brushes.Black,
            CornerRadius = radius,
            IsHitTestVisible = false,
            Child = null,
            SnapsToDevicePixels = true,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = AppTheme.Double("PanelShadowBlur", 24),
                ShadowDepth = 0,
                Direction = 270,
                Opacity = AppTheme.Double("PanelShadowOpacity", 0.55),
            },
        };
        return shadow;
    }

    /// <summary>The shadow layer a host already carries, if any.</summary>
    public static Border? ShadowOf(Grid host) => FindLayer<Border>(host, ShadowName);

    /// <summary>The sheen layer a host already carries, if any.</summary>
    public static Border? SheenOf(Grid host) => FindLayer<Border>(host, SheenName);

    public const string ShadowName = "PanelDepthShadow";

    public const string SheenName = "PanelDepthSheen";

    private static T? FindLayer<T>(Grid host, string name) where T : FrameworkElement
    {
        foreach (UIElement child in host.Children)
        {
            if (child is T typed && typed.Name == name)
                return typed;
        }
        return null;
    }
}
