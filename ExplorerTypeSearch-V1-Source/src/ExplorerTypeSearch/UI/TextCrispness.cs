using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ContextMenu = System.Windows.Controls.ContextMenu;
using ToolTip = System.Windows.Controls.ToolTip;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Picks the text layout per monitor. The XAML default is
/// <see cref="TextFormattingMode.Display"/> (GDI-compatible metrics), the
/// sharpest choice at 100%. On a scaled monitor it snaps every glyph to a
/// pixel grid that is no longer needed, and text reads as stepped and uneven
/// (owner report 2026-11-18: 32" QHD at 175%). There
/// <see cref="TextFormattingMode.Ideal"/> is smooth. Re-evaluated whenever a
/// window or popup appears or changes monitor. Never throws.
/// </summary>
internal static class TextCrispness
{
    /// <summary>125% (120 DPI) and up: enough pixels that grid-snapping only distorts.</summary>
    internal const double IdealFromScale = 1.25;

    internal static TextFormattingMode ModeFor(double dpiScale) =>
        dpiScale >= IdealFromScale - 0.001 ? TextFormattingMode.Ideal : TextFormattingMode.Display;

    /// <summary>Call once on the UI thread before any window is created.</summary>
    public static void Register()
    {
        EventManager.RegisterClassHandler(
            typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(OnWindowLoaded));
        EventManager.RegisterClassHandler(
            typeof(Window), Window.DpiChangedEvent,
            new System.Windows.DpiChangedEventHandler((sender, e) => Apply(sender as DependencyObject, e.NewDpi.DpiScaleX)));
        // Tooltips and menus are their own popup windows on whatever monitor they open on.
        EventManager.RegisterClassHandler(
            typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnShown));
        EventManager.RegisterClassHandler(
            typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(OnShown));
    }

    private static void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        OnShown(sender, e);
        // The popups are hidden, moved to another monitor, then shown again
        // without a second Loaded, so each show re-checks too.
        if (sender is Window window)
            window.IsVisibleChanged += (_, _) => { if (window.IsVisible) OnShown(window, e); };
    }

    private static void OnShown(object sender, RoutedEventArgs e)
    {
        if (sender is Visual visual)
        {
            try { Apply(visual, VisualTreeHelper.GetDpi(visual).DpiScaleX); } catch { }
        }
    }

    private static void Apply(DependencyObject? target, double dpiScale)
    {
        if (target is null)
            return;
        try
        {
            TextFormattingMode mode = ModeFor(dpiScale);
            if (TextOptions.GetTextFormattingMode(target) != mode)
                TextOptions.SetTextFormattingMode(target, mode);
        }
        catch
        {
            // A missed switch only leaves the XAML default; text still renders.
        }
    }
}
