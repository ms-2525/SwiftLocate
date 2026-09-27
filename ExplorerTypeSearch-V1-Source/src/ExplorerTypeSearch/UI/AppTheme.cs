using System.Windows;
using System.Windows.Media;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole code-side owner for the shared theme tokens declared in
/// <c>App.xaml</c> (font family, sizes, weights, styles, decorations,
/// brushes, corners). XAML reads the same tokens via
/// <c>{StaticResource}</c>; code-behind MUST read them through this class
/// so one rename in <c>App.xaml</c> flows everywhere with a fail-soft
/// fallback (never throws, never zero). All tokens live at app scope, so
/// app-level lookup matches the previous element-scoped
/// <c>TryFindResource</c> results with one code path (DRY).
/// </summary>
public static class AppTheme
{
    private static T Find<T>(string key, T fallback)
    {
        try
        {
            if (System.Windows.Application.Current?.TryFindResource(key) is T value)
                return value;
        }
        catch { }
        return fallback;
    }

    /// <summary>Bundled JetBrains Mono with system-mono fallbacks.</summary>
    public static System.Windows.Media.FontFamily MonoFontFamily() =>
        Find("AppMonoFontFamily",
            new System.Windows.Media.FontFamily("Cascadia Mono, Consolas, Segoe UI"));

    /// <summary>File names, menu titles, section headers (SemiBold).</summary>
    public static System.Windows.FontWeight TitleFontWeight() =>
        Find("TitleFontWeight", FontWeights.SemiBold);

    /// <summary>Extension pills, value pills (SemiBold).</summary>
    public static System.Windows.FontWeight PillFontWeight() =>
        Find("PillFontWeight", FontWeights.SemiBold);

    /// <summary>Status-bar counts (Bold).</summary>
    public static System.Windows.FontWeight CountFontWeight() =>
        Find("StatusCountFontWeight", FontWeights.Bold);

    /// <summary>Sub-paths, folder paths, emphasis (Italic).</summary>
    public static System.Windows.FontStyle EmphasisFontStyle() =>
        Find("EmphasisFontStyle", FontStyles.Italic);

    /// <summary>Body text (Normal).</summary>
    public static System.Windows.FontStyle BodyFontStyle() =>
        Find("BodyFontStyle", FontStyles.Normal);

    /// <summary>Underline decoration for future links (empty = none).</summary>
    public static TextDecorationCollection? UnderlineDecoration()
    {
        try
        {
            if (System.Windows.Application.Current?.TryFindResource("UnderlineDecoration")
                is TextDecorationCollection decorations)
                return decorations;
        }
        catch { }
        return null;
    }

    public static double FontSize(string key, double fallback)
    {
        double value = Find(key, fallback);
        return value > 0 ? value : fallback;
    }

    /// <summary>Geometry doubles (widths, heights); same fallback rule as fonts.</summary>
    public static double Double(string key, double fallback) => FontSize(key, fallback);

    /// <summary>Theme brush; falls back to gray when the token is missing.</summary>
    public static System.Windows.Media.Brush Brush(string key) =>
        Find(key, System.Windows.Media.Brushes.Gray);

    /// <summary>Theme brush with an explicit fallback.</summary>
    public static System.Windows.Media.Brush Brush(string key, System.Windows.Media.Brush fallback) =>
        Find(key, fallback);

    /// <summary>Theme corner radius.</summary>
    public static System.Windows.CornerRadius CornerRadius(string key, System.Windows.CornerRadius fallback) =>
        Find(key, fallback);

    /// <summary>Theme thickness (margins, paddings).</summary>
    public static System.Windows.Thickness Thickness(string key, System.Windows.Thickness fallback) =>
        Find(key, fallback);
}
