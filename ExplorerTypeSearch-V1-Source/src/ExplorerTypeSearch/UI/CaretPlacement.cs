using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Puts the drawn caret and the selection mark on top of a line of text.
/// The windows never take focus, so the caret is positioned from the
/// characters before it rather than by a focused text box.
/// </summary>
internal static class CaretPlacement
{
    public static void Place(
        FrameworkElement caret,
        FrameworkElement selection,
        string? text,
        int caretIndex,
        int selectionStart,
        int selectionLength,
        System.Windows.Media.FontFamily family,
        System.Windows.FontStyle style,
        FontWeight weight,
        FontStretch stretch,
        double fontSize)
    {
        string value = text ?? string.Empty;
        caretIndex = Math.Clamp(caretIndex, 0, value.Length);
        selectionStart = Math.Clamp(selectionStart, 0, value.Length);
        selectionLength = Math.Clamp(selectionLength, 0, value.Length - selectionStart);
        double dpi = 1;
        try { dpi = VisualTreeHelper.GetDpi(caret).PixelsPerDip; } catch { dpi = 1; }
        double at = Measure(value[..caretIndex], family, style, weight, stretch, fontSize, dpi);
        caret.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        caret.Margin = new Thickness(at, 0, 0, 0);
        if (selectionLength <= 0)
        {
            selection.Visibility = Visibility.Collapsed;
            return;
        }
        double start = Measure(value[..selectionStart], family, style, weight, stretch, fontSize, dpi);
        double span = Measure(value.Substring(selectionStart, selectionLength), family, style, weight, stretch, fontSize, dpi);
        selection.Visibility = Visibility.Visible;
        selection.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        selection.Margin = new Thickness(start, 0, 0, 0);
        selection.Width = Math.Max(1, span);
    }

    public static void Place(FrameworkElement caret, FrameworkElement selection, TextBlock text, int caretIndex, int selectionStart, int selectionLength) =>
        Place(caret, selection, text.Text, caretIndex, selectionStart, selectionLength,
            text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch, text.FontSize);

    public static void Place(FrameworkElement caret, FrameworkElement selection, System.Windows.Controls.TextBox text, int caretIndex, int selectionStart, int selectionLength) =>
        Place(caret, selection, text.Text, caretIndex, selectionStart, selectionLength,
            text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch, text.FontSize);

    private static double Measure(
        string text, System.Windows.Media.FontFamily family, System.Windows.FontStyle style, FontWeight weight, FontStretch stretch, double fontSize, double dpi)
    {
        if (text.Length == 0)
            return 0;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            System.Windows.FlowDirection.LeftToRight,
            new Typeface(family, style, weight, stretch),
            fontSize,
            System.Windows.Media.Brushes.Black,
            dpi);
        return formatted.WidthIncludingTrailingWhitespace;
    }
}
