using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sizes a read-only text box to its text so a drawn caret can sit at
/// the end. A text box in a horizontal line otherwise takes the whole
/// line and the caret lands at the far edge.
/// </summary>
internal static class TextBoxFit
{
    public static void HugText(System.Windows.Controls.TextBox box)
    {
        string text = box.Text ?? string.Empty;
        if (text.Length == 0)
        {
            box.Width = 0;
            return;
        }
        double dpi = VisualTreeHelper.GetDpi(box).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(box.FontFamily, box.FontStyle, box.FontWeight, box.FontStretch),
            box.FontSize,
            System.Windows.Media.Brushes.Black,
            dpi);
        box.Width = formatted.WidthIncludingTrailingWhitespace
            + box.Padding.Left
            + box.Padding.Right
            + 2;
    }
}
