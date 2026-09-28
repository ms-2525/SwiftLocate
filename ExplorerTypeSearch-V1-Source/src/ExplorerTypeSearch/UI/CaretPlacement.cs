using System.Windows;
using System.Windows.Controls;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole owner of drawn-caret X in every entry line. All entry lines are
/// standard read-only text boxes (the windows never take focus, so Windows
/// draws no caret of its own), and the X is read from the layout engine
/// itself (<see cref="System.Windows.Controls.TextBox.GetRectFromCharacterIndex"/>). A parallel
/// <c>FormattedText</c> estimate lived here before and was deleted: it used
/// Ideal formatting while the windows render Display, so the caret drifted
/// up to ~8px past the text on long lines. Never throws.
/// </summary>
internal static class CaretPlacement
{
    public static void Place(
        FrameworkElement caret,
        FrameworkElement selection,
        System.Windows.Controls.TextBox text,
        int caretIndex,
        int selectionStart,
        int selectionLength)
    {
        try
        {
            string value = text.Text ?? string.Empty;
            caretIndex = Math.Clamp(caretIndex, 0, value.Length);
            selectionStart = Math.Clamp(selectionStart, 0, value.Length);
            selectionLength = Math.Clamp(selectionLength, 0, value.Length - selectionStart);
            try { text.UpdateLayout(); } catch { }
            caret.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            caret.Margin = new Thickness(CaretX(text, value, caretIndex), 0, 0, 0);
            if (selectionLength <= 0)
            {
                selection.Visibility = Visibility.Collapsed;
                return;
            }
            double start = CaretX(text, value, selectionStart);
            double end = CaretX(text, value, selectionStart + selectionLength);
            selection.Visibility = Visibility.Visible;
            selection.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            selection.Margin = new Thickness(start, 0, 0, 0);
            selection.Width = Math.Max(1, end - start);
        }
        catch { }
    }

    /// <summary>
    /// Exact X of a character boundary in box coordinates. Falls back to a
    /// proportional split of the rendered width only when layout has no
    /// answer (not expected: callers lay out first).
    /// </summary>
    private static double CaretX(System.Windows.Controls.TextBox text, string value, int index)
    {
        try
        {
            Rect rect = text.GetRectFromCharacterIndex(index);
            if (rect.Width >= 0 && rect.Height > 0)
                return rect.X;
        }
        catch { }
        if (value.Length == 0)
            return 0;
        double full = text.ActualWidth;
        if (!(full > 0))
            return 0;
        return full * index / value.Length;
    }
}
