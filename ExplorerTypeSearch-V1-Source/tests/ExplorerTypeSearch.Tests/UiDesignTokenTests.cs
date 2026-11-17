using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the visual language at token level (redesign ticket 02): the exact
/// values the owner approved, the four radius steps, the six type sizes, the
/// six badge pairs, and the two typefaces with their jobs. A value that moves
/// must move here as well, so the change is a decision rather than a drift.
/// </summary>
public sealed class UiDesignTokenTests
{
    private static void RunOnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "STA thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    private static string ColorOf(string key) => Run(() =>
    {
        System.Windows.Application app = Application.Current
            ?? throw new InvalidOperationException("The test Application is missing.");
        var brush = Assert.IsType<SolidColorBrush>(app.TryFindResource(key));
        return brush.Color.ToString();
    });

    private static string Value<T>(string key) => Run(() =>
    {
        System.Windows.Application app = Application.Current
            ?? throw new InvalidOperationException("The test Application is missing.");
        object? value = app.TryFindResource(key);
        return Assert.IsType<T>(value)!.ToString() ?? string.Empty;
    });
    private static T Run<T>(Func<T> action)
    {
        T result = default!;
        RunOnSta(() => result = action());
        return result;
    }

    // ---- the surface ladder and the text ramp ----

    [Theory]
    [InlineData("PopupBackground", "#FF1E1E20")]
    [InlineData("PopupBorder", "#1FFFFFFF")]
    [InlineData("QueryBarBackground", "#FF27272A")]
    [InlineData("KeyCapBackground", "#12FFFFFF")]
    [InlineData("KeyCapBorder", "#1AFFFFFF")]
    [InlineData("KeyCapText", "#FFA8A8AE")]
    [InlineData("PrimaryText", "#FFF5F5F5")]
    [InlineData("SecondaryText", "#FFC7C7CC")]
    [InlineData("MutedText", "#FF98989D")]
    [InlineData("HintText", "#FF77777E")]
    [InlineData("SelectedBackground", "#10FFFFFF")]
    [InlineData("SelectedBarBrush", "#80F5F5F7")]
    [InlineData("HoverBackground", "#0DFFFFFF")]
    [InlineData("PressedBackground", "#16FFFFFF")]
    [InlineData("DividerBrush", "#14FFFFFF")]
    [InlineData("InnerSheenBrush", "#0DFFFFFF")]
    [InlineData("ScrollThumb", "#33FFFFFF")]
    [InlineData("ScrollThumbHover", "#4DFFFFFF")]
    [InlineData("ScrollThumbPressed", "#66FFFFFF")]
    [InlineData("SubPathForeground", "#FF8A8A91")]
    public void ChromeTokens_HoldTheApprovedValues(string key, string expected) =>
        Assert.Equal(expected, ColorOf(key));

    [Fact]
    public void PopupBackground_IsAFlatSurface_NotAGradient() => RunOnSta(() =>
    {
        Assert.IsType<SolidColorBrush>(Application.Current!.TryFindResource("PopupBackground"));
    });

    /// <summary>The owner's five list colours do not move in this pass.</summary>
    [Theory]
    [InlineData("FolderFavouriteForeground", "#FFF579B4")]
    [InlineData("FolderHistoryForeground", "#FF9AA0A6")]
    [InlineData("FolderRecentForeground", "#FFFBBF24")]
    [InlineData("FolderListForeground", "#FFC084FC")]
    [InlineData("FolderAliasForeground", "#FF5EE58B")]
    [InlineData("FolderOpenForeground", "#FFF6D35A")]
    [InlineData("EngineStatusRunning", "#FF5EE58B")]
    [InlineData("EngineStatusStopped", "#FFFF7777")]
    [InlineData("BrandPillBackground", "#2972B4FF")]
    public void CuratedAndStatusColours_AreUnchanged(string key, string expected) =>
        Assert.Equal(expected, ColorOf(key));

    // ---- type ----

    [Fact]
    public void QueryIsNineteen() =>
        Assert.Equal("19", Value<double>("QueryFontSize"));

    [Theory]
    [InlineData("MetaFontSize", 10)]
    [InlineData("StatusFontSize", 11)]
    [InlineData("PathFontSize", 12)]
    [InlineData("BodyFontSize", 13)]
    [InlineData("ResultNameFontSize", 14)]
    [InlineData("QueryFontSize", 19)]
    public void TheSixTypeSizes_AreTheAgreedSteps(string key, double expected) =>
        Assert.Equal(expected, Run(() => AppTheme.FontSize(key, -1)));

    [Fact]
    public void ResultPaths_AreUpright() =>
        Assert.Equal(FontStyles.Normal, Run(AppTheme.EmphasisFontStyle));

    [Fact]
    public void TheBundledFontResolves() => RunOnSta(() =>
    {
        FontFamily family = AppTheme.MonoFontFamily();

        Assert.Contains("#JetBrains Mono", family.Source, StringComparison.Ordinal);
        // One family only: the redesign's reading font is gone, not just unused.
        Assert.Null(Application.Current!.TryFindResource("AppUiFontFamily"));
    });

    [Fact]
    public void TheImplicitWindowAndTextStyles_UseTheBundledFont() => RunOnSta(() =>
    {
        var window = Assert.IsType<Style>(Application.Current!.TryFindResource(typeof(Window)));
        var text = Assert.IsType<Style>(Application.Current!.TryFindResource(typeof(TextBlock)));
        var mono = AppTheme.MonoFontFamily();

        Assert.Equal(mono.Source, window.Setters.OfType<Setter>()
            .Single(s => s.Property == Window.FontFamilyProperty).Value.ToString());
        Assert.Equal(mono.Source, text.Setters.OfType<Setter>()
            .Single(s => s.Property == TextBlock.FontFamilyProperty).Value.ToString());
    });

    /// <summary>
    /// A header band flush against the panel edge must round its own top
    /// corners: WPF does not clip a Border's children to its CornerRadius, so
    /// a square band paints over the panel's top two corners (the owner saw
    /// rounded bottoms and square tops on Global Search).
    /// </summary>
    [Fact]
    public void PanelTopRadius_MatchesThePanelStep()
    {
        Assert.Equal(new CornerRadius(12, 12, 0, 0),
            Run(() => AppTheme.CornerRadius("PanelTopCornerRadius", new CornerRadius(-1))));
    }

    [Theory]
    [InlineData("GlobalSearchWindow.xaml")]
    [InlineData("SnippetWindow.xaml")]
    public void FlushHeaderBands_RoundTheirTopCorners(string file)
    {
        string root = RepositoryConventionsTests.FindRepoRoot();
        string xaml = File.ReadAllText(
            Path.Combine(root, "src", "ExplorerTypeSearch", "UI", file));

        Assert.Contains(
            "CornerRadius=\"{StaticResource PanelTopCornerRadius}\"",
            xaml,
            StringComparison.Ordinal);
    }

    // ---- radii ----

    [Theory]
    [InlineData("ChipCornerRadius", 4)]
    [InlineData("ControlCornerRadius", 6)]
    [InlineData("RowCornerRadius", 9)]
    [InlineData("PanelCornerRadius", 12)]
    [InlineData("PopupCornerRadius", 12)]
    [InlineData("QueryBarCornerRadius", 9)]
    [InlineData("SmallCornerRadius", 9)]
    [InlineData("KeyCapCornerRadius", 4)]
    public void Radii_AreOneOfTheFourAgreedSteps(string key, double expected) =>
        Assert.Equal(new CornerRadius(expected), Run(() => AppTheme.CornerRadius(key, new CornerRadius(-1))));

    [Fact]
    public void TheOldSevenAndEleven_AreGone()
    {
        string root = RepositoryConventionsTests.FindRepoRoot();
        string tokens = File.ReadAllText(
            Path.Combine(root, "src", "ExplorerTypeSearch", "UI", "Design", "Tokens.xaml"));
        Assert.DoesNotContain(">7</CornerRadius>", tokens, StringComparison.Ordinal);
        Assert.DoesNotContain(">11</CornerRadius>", tokens, StringComparison.Ordinal);
    }

    // ---- badges ----

    [Fact]
    public void SixBadgePairsRemain_AndTheLongTailIsGone()
    {
        string[] kept =
        {
            "Excel", "Word", "PowerPoint", "Pdf", "Folder", "Other",
        };
        string[] removed =
        {
            "Text", "Code", "Image", "Audio", "Video", "Archive",
            "Executable", "Shortcut", "Database", "System", "Font",
        };

        RunOnSta(() =>
        {
            foreach (string kind in kept)
            {
                Assert.NotNull(Application.Current!.TryFindResource($"Pill{kind}Background"));
                Assert.NotNull(Application.Current!.TryFindResource($"Pill{kind}Foreground"));
            }
            foreach (string kind in removed)
            {
                Assert.Null(Application.Current!.TryFindResource($"Pill{kind}Background"));
                Assert.Null(Application.Current!.TryFindResource($"Pill{kind}Foreground"));
            }
        });
    }

    // ---- key caps ----

    [Theory]
    [InlineData("KeyCapHeight", 18)]
    [InlineData("KeyCapMinWidth", 18)]
    public void KeyCaps_AreEighteenTall(string key, double expected) =>
        Assert.Equal(expected, Run(() => AppTheme.Double(key, -1)));

    [Fact]
    public void KeyCaps_PadFiveAndKeepTheirGlyphAtNine() => RunOnSta(() =>
    {
        Assert.Equal(new Thickness(5, 0, 5, 0), AppTheme.Thickness("KeyCapPadding", new Thickness(-1)));
        Assert.Equal(9, AppTheme.Double("KeyCapLabelSize", -1));
    });
}
