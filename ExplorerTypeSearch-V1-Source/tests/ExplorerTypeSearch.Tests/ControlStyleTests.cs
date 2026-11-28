using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The shared control kit: five button variants with one geometry, one
/// tooltip material, a borderless key chip, and an empty state with no card.
/// </summary>
public sealed class ControlStyleTests
{
    private static Style Style(string key) => Sta.Run(() =>
        Assert.IsType<Style>(Application.Current!.TryFindResource(key)));

    private static Style StyleFor(Type target) => Sta.Run(() =>
        Assert.IsType<Style>(Application.Current!.TryFindResource(target)));

    private static object? SetterValue(Style style, DependencyProperty property)
    {
        // Follow BasedOn so a derived variant keeps the base geometry.
        for (Style? current = style; current is not null; current = current.BasedOn)
        {
            foreach (Setter setter in current.Setters.OfType<Setter>())
            {
                if (setter.Property == property)
                    return setter.Value;
            }
        }
        return null;
    }

    [Theory]
    [InlineData("AppPrimaryButton")]
    [InlineData("AppSecondaryButton")]
    [InlineData("AppGhostButton")]
    [InlineData("AppIconButton")]
    [InlineData("AppDangerButton")]
    public void EveryButtonVariant_Exists(string key)
    {
        Assert.Equal(typeof(Button), Style(key).TargetType);
    }

    [Theory]
    [InlineData("AppPrimaryButton", 30.0, 12.0)]
    [InlineData("AppSecondaryButton", 30.0, 12.0)]
    [InlineData("AppGhostButton", 30.0, 12.0)]
    [InlineData("AppDangerButton", 30.0, 12.0)]
    public void LabelledButtons_ShareOneGeometry(string key, double height, double paddingLeft)
    {
        Style style = Style(key);
        Assert.Equal(height, SetterValue(style, FrameworkElement.HeightProperty));
        Assert.Equal(new Thickness(paddingLeft, 0, paddingLeft, 0),
            SetterValue(style, Control.PaddingProperty));
        Assert.Equal(13.0, SetterValue(style, Control.FontSizeProperty));
    }

    [Fact]
    public void IconButton_IsTwentySixSquareWithNoPadding()
    {
        Style style = Style("AppIconButton");
        Assert.Equal(26.0, SetterValue(style, FrameworkElement.WidthProperty));
        Assert.Equal(26.0, SetterValue(style, FrameworkElement.HeightProperty));
        Assert.Equal(new Thickness(0), SetterValue(style, Control.PaddingProperty));
    }

    [Fact]
    public void ExactlyOneVariant_IsTheBrightConfirmingAction() => Sta.Run(() =>
    {
        Color primary = ((SolidColorBrush)AppTheme.Brush("ButtonPrimaryBackground")).Color;
        Color secondary = ((SolidColorBrush)AppTheme.Brush("ButtonSecondaryBackground")).Color;
        Color ghostHover = ((SolidColorBrush)AppTheme.Brush("ButtonSecondaryBackground")).Color;
        Color danger = ((SolidColorBrush)AppTheme.Brush("ButtonDangerForeground")).Color;

        // The confirming action is the only light fill.
        Assert.True(primary.R > 0xE0 && primary.G > 0xE0 && primary.B > 0xE0,
            "primary must be the bright fill");
        Assert.True(secondary.A < 0x20, "secondary is a quiet white wash");
        Assert.Equal(secondary, ghostHover);
        // Danger is red-dominant, and its wash exists only on hover.
        Assert.True(danger.R > danger.G && danger.R > danger.B);
        Color dangerHover = ((SolidColorBrush)AppTheme.Brush("ButtonDangerHover")).Color;
        Assert.True(dangerHover.A < 0x20, "the danger wash must be faint");
    });

    [Fact]
    public void Tooltip_IsTheRaisedSurfaceWithAHairline() => Sta.Run(() =>
    {
        Style style = StyleFor(typeof(ToolTip));
        Assert.Equal(typeof(ToolTip), style.TargetType);
        Assert.Equal(
            ((SolidColorBrush)AppTheme.Brush("QueryBarBackground")).Color,
            ((SolidColorBrush)SetterValue(style, Control.BackgroundProperty)!).Color);
        Assert.Equal(
            ((SolidColorBrush)AppTheme.Brush("PopupBorder")).Color,
            ((SolidColorBrush)SetterValue(style, Control.BorderBrushProperty)!).Color);
        Assert.Equal(11.0, SetterValue(style, Control.FontSizeProperty));
        Assert.Equal(new Thickness(8, 6, 8, 6), SetterValue(style, Control.PaddingProperty));
        Assert.Equal(false, SetterValue(style, ToolTip.HasDropShadowProperty));
    });

    [Fact]
    public void KeyChip_IsBorderlessWithABottomEdge() => Sta.Run(() =>
    {
        Style style = Style("KeyCapBorderStyle");
        Assert.Equal(new Thickness(0, 0, 0, 1), SetterValue(style, Border.BorderThicknessProperty));
        Assert.Equal(18.0, SetterValue(style, FrameworkElement.HeightProperty));
        Assert.Equal(new Thickness(5, 0, 5, 0), SetterValue(style, Border.PaddingProperty));
        Assert.Equal(new CornerRadius(4), SetterValue(style, Border.CornerRadiusProperty));
    });

    [Fact]
    public void EmptyState_HasNoBorderedCard() => Sta.Run(() =>
    {
        Style box = Style("AppEmptyState");
        Assert.Equal(Colors.Transparent,
            ((SolidColorBrush)SetterValue(box, Border.BackgroundProperty)!).Color);
        Assert.Equal(new Thickness(0), SetterValue(box, Border.BorderThicknessProperty));
    });

    [Fact]
    public void FocusRing_IsTwoPixelsAtSeventyPercentOffsetTwo() => Sta.Run(() =>
    {
        Assert.Equal(2.0, AppTheme.Double("FocusRingThickness", -1));
        Assert.Equal(0.7, AppTheme.Double("FocusRingOpacity", -1), 3);
        Assert.Equal(2.0, AppTheme.Double("FocusRingOffset", -1));
        // The ring is drawn 4px outside the fill: 2px offset + 2px thickness.
        Assert.Equal(new CornerRadius(9), AppTheme.CornerRadius("RowCornerRadius", new CornerRadius(-1)));
    });

    [Theory]
    [InlineData("HintLabelStyle")]
    [InlineData("AppSectionLabel")]
    [InlineData("AppEmptyStateText")]
    public void KeyedTextStyles_KeepTheAppTypeface(string key)
    {
        // A keyed style replaces the implicit TextBlock style; without BasedOn
        // the text fell back to the system sans (subclassed windows never get
        // the implicit Window font).
        Style style = Style(key);
        Assert.Same(StyleFor(typeof(TextBlock)), style.BasedOn);
        Assert.NotNull(SetterValue(style, TextBlock.FontFamilyProperty));
    }

    [Fact]
    public void EveryMenu_IsTheRoundedRaisedSurface() => Sta.Run(() =>
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "Open" });
        menu.ApplyTemplate();
        var frame = Assert.IsType<Border>(VisualTreeHelper.GetChild(menu, 0));
        Assert.Equal(AppTheme.CornerRadius("PanelCornerRadius", new CornerRadius(-1)), frame.CornerRadius);
        Assert.Same(AppTheme.Brush("QueryBarBackground"), frame.Background);
    });

    [Fact]
    public void PanelSheet_CarriesThePanelRadius()
    {
        Style style = Style("AppPanelSheet");
        Assert.Equal(new CornerRadius(12), SetterValue(style, Border.CornerRadiusProperty));
    }
}
