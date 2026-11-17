using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// The one builder for a lettered key cap: "Enter" or "Esc" becomes a filled
/// letter outline at <c>KeyCapLabelSize</c>, so the hint strip stays crisp
/// where a 9px TextBlock glyph blurs and sits off-centre. The cap's width is
/// derived from the word's aspect, so the border hugs the outline.
/// Both hint strips (the popup and Global Search) call this.
/// </summary>
public static class KeyCapLabel
{
    public static void Fill(Path path, string text)
    {
        if (path is null)
            return;

        double em = AppTheme.FontSize("KeyCapLabelEmSize", 12);
        double height = AppTheme.FontSize("KeyCapLabelSize", 9);
        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(
                AppTheme.MonoFontFamily(),
                AppTheme.BodyFontStyle(),
                AppTheme.TitleFontWeight(),
                FontStretches.Normal),
            em,
            System.Windows.Media.Brushes.Black,
            pixelsPerDip: 1.0);
        var geometry = formatted.BuildGeometry(new System.Windows.Point(0, 0));
        geometry.Freeze();
        path.Data = geometry;

        var bounds = geometry.Bounds;
        if (bounds.Height > 0)
            path.Width = height * (bounds.Width / bounds.Height);
    }
}
