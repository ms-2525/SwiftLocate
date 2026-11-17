using System.Windows;
using System.Windows.Media;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole code-side owner for the shared theme tokens declared in
/// <c>App.xaml</c> (font family, sizes, weights, styles, decorations,
/// brushes, corners). XAML reads the same tokens via
/// <c>{StaticResource}</c>; code-behind MUST read them through this class
/// so one rename in <c>App.xaml</c> flows everywhere with a fail-soft
/// fallback (never throws, never zero).
/// <para>
/// Why a cache: <see cref="System.Windows.Application.TryFindResource"/> is a
/// dictionary probe on a hit, but a <b>miss</b> walks the system resources.
/// Code-side reads happen per property, per row, per keystroke (17 in one
/// Global Search row), so the probe is on the paint path. Every successful
/// answer is remembered for the lifetime of the current
/// <see cref="Application"/>; a token is therefore resolved once instead of
/// thousands of times.
/// </para>
/// <para>
/// Correctness rules this class must keep:
/// <list type="bullet">
/// <item>Only a HIT is cached. A miss still returns the caller's fallback and
/// is re-resolved next time, so a lookup made before <c>App.xaml</c> has
/// loaded can never permanently poison the cache with a fallback.</item>
/// <item>The cache is keyed to the current <see cref="Application"/>
/// instance, so a new host (the xUnit resource-only Application) starts from
/// a clean slate.</item>
/// <item>Lookups are thread-safe; WPF's own
/// <c>Application.TryFindResource</c> documents the same guarantee.</item>
/// </list>
/// </para>
/// </summary>
public static class AppTheme
{
    private static readonly object Gate = new();
    // Keyed by token name AND requested type: the same name can never be
    // served to two different token types.
    private static readonly Dictionary<(string Key, Type Type), object> Cache = new();
    private static System.Windows.Application? _owner;

    private static T Find<T>(string key, T fallback)
    {
        System.Windows.Application? app = System.Windows.Application.Current;
        if (app is null)
            return fallback;

        var slot = (key, typeof(T));
        lock (Gate)
        {
            // A different Application instance means a different resource
            // dictionary: drop everything rather than serve stale tokens.
            if (!ReferenceEquals(_owner, app))
            {
                Cache.Clear();
                _owner = app;
            }
            if (Cache.TryGetValue(slot, out object? hit) && hit is T typed)
                return typed;
        }

        T value;
        try
        {
            if (app.TryFindResource(key) is not T found)
                return fallback;
            value = found;
        }
        catch
        {
            return fallback;
        }

        // Cache hits only (see the miss rule above). A racing caller may have
        // inserted first; keep whichever landed, they are the same instance.
        lock (Gate)
        {
            if (ReferenceEquals(_owner, app))
                Cache.TryAdd(slot, value);
        }
        return value;
    }

    /// <summary>Bundled Inter with a system fallback: the reading voice.</summary>
    public static System.Windows.Media.FontFamily SansFontFamily() =>
        Find("AppUiFontFamily",
            new System.Windows.Media.FontFamily("Segoe UI"));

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

    /// <summary>Sub-paths and folder paths (Normal: paths are upright now).</summary>
    public static System.Windows.FontStyle EmphasisFontStyle() =>
        Find("EmphasisFontStyle", FontStyles.Normal);

    /// <summary>Body text (Normal).</summary>
    public static System.Windows.FontStyle BodyFontStyle() =>
        Find("BodyFontStyle", FontStyles.Normal);

    /// <summary>Underline decoration for future links (empty = none).</summary>
    public static TextDecorationCollection? UnderlineDecoration() => Find<TextDecorationCollection?>("UnderlineDecoration", null);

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

    /// <summary>Theme corner radius with a numeric fail-soft fallback, the same
    /// shape as <see cref="FontSize"/>; the token stays the source of truth.</summary>
    public static System.Windows.CornerRadius CornerRadius(string key, double fallback) =>
        Find(key, new System.Windows.CornerRadius(fallback));

    /// <summary>Theme thickness (margins, paddings).</summary>
    public static System.Windows.Thickness Thickness(string key, System.Windows.Thickness fallback) =>
        Find(key, fallback);
}
