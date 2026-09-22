using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// View-layer wiring: renders one row's highlight parts as <see cref="Run"/>s
/// inside a single <see cref="TextBlock"/>. The split DECISION lives in
/// <see cref="MatchHighlighter"/> (unit-tested); this only maps parts to
/// Runs so the row template stays declarative and whole-name
/// ellipsis/trimming keeps working (an ItemsControl of words would trim
/// each word separately). Attached-property binding defaults to OneWay —
/// there is no TwoWay-on-read-only trap here (see the 2026-09-10 Run.Text
/// crash this design replaces).
/// Brushes resolve from the shared <c>App.xaml</c> tokens
/// (<c>PrimaryText</c>/<c>MatchHighlight</c>); system brushes are the
/// unreachable-without-app fallback (same precedent as query selection).
/// </summary>
public static class HighlightPartsBehavior
{
    public static readonly DependencyProperty GapBrushProperty =
        DependencyProperty.RegisterAttached(
            "GapBrush",
            typeof(System.Windows.Media.Brush),
            typeof(HighlightPartsBehavior),
            new PropertyMetadata(null, OnPartsChanged));

    public static void SetGapBrush(DependencyObject element, System.Windows.Media.Brush? brush) =>
        element.SetValue(GapBrushProperty, brush);

    public static System.Windows.Media.Brush? GetGapBrush(DependencyObject element) =>
        (System.Windows.Media.Brush?)element.GetValue(GapBrushProperty);

    public static readonly DependencyProperty PartsProperty =
        DependencyProperty.RegisterAttached(
            "Parts",
            typeof(IReadOnlyList<MatchHighlighter.NamePart>),
            typeof(HighlightPartsBehavior),
            new PropertyMetadata(null, OnPartsChanged));

    public static void SetParts(
        DependencyObject element, IReadOnlyList<MatchHighlighter.NamePart>? parts) =>
        element.SetValue(PartsProperty, parts);

    public static IReadOnlyList<MatchHighlighter.NamePart>? GetParts(DependencyObject element) =>
        (IReadOnlyList<MatchHighlighter.NamePart>?)element.GetValue(PartsProperty);

    private static void OnPartsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text)
            return;
        text.Inlines.Clear();
        if (GetParts(text) is not IReadOnlyList<MatchHighlighter.NamePart> parts)
            return;
        var normal = GetGapBrush(text)
            ?? text.TryFindResource("PrimaryText") as System.Windows.Media.Brush
            ?? System.Windows.SystemColors.ControlTextBrush;
        var match = text.TryFindResource("MatchHighlight") as System.Windows.Media.Brush
            ?? System.Windows.SystemColors.HighlightBrush;
        foreach (var part in parts)
        {
            if (part.Text.Length == 0)
                continue;
            text.Inlines.Add(new Run(part.Text) { Foreground = part.IsMatch ? match : normal });
        }
    }
}
