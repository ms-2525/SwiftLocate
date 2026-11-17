using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The motion system is the one place time lives. These tests pin the literal
/// durations, prove the reduced-motion short-circuit lands the final state,
/// prove the intro plays once, and prove the stagger cap.
/// </summary>
public sealed class MotionTests : IDisposable
{
    public MotionTests() => Motion.AnimationOverride = null;

    public void Dispose() => Motion.AnimationOverride = null;

    // ---- the numbers ----

    [Fact]
    public void ThreeDurationsAndOneCurve_ArePinned()
    {
        Assert.Equal(160, Motion.QuickMs);
        Assert.Equal(280, Motion.BaseMs);
        Assert.Equal(520, Motion.SlowMs);
        Assert.Equal(10, Motion.IntroRisePx);
        Assert.Equal(12, Motion.StaggerMax);
        Assert.Equal(800, Motion.PulseHalfMs);
        Assert.Equal(80, Motion.PulseStaggerMs);

        var ease = Assert.IsType<QuarticEase>(Motion.Ease());
        Assert.Equal(EasingMode.EaseOut, ease.EasingMode);
    }

    // ---- reduced motion ----

    [Fact]
    public void Intro_LandsTheFinalStateSynchronously_WhenAnimationIsOff() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var window = new Window { Content = new System.Windows.Controls.Grid() };
        window.Opacity = 0.2;

        Motion.Intro(window);

        Assert.Equal(1.0, window.Opacity);
        var rise = Assert.IsType<TranslateTransform>(
            ((FrameworkElement)window.Content).RenderTransform);
        Assert.Equal(0.0, rise.Y);
        Assert.False(window.HasAnimatedProperties);
    });

    [Fact]
    public void Stagger_LeavesEveryRowVisible_WhenAnimationIsOff() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var rows = Enumerable.Range(0, 20).Select(_ => (UIElement)new System.Windows.Controls.Border()).ToList();

        Motion.Stagger(rows);

        Assert.All(rows, row =>
        {
            Assert.Equal(1.0, row.Opacity);
            Assert.False(row.HasAnimatedProperties);
        });
    });

    [Fact]
    public void Pop_LandsAtFullScale_WhenAnimationIsOff() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var element = new System.Windows.Controls.Border { Opacity = 0.3 };

        Motion.Pop(element);

        Assert.Equal(1.0, element.Opacity);
        var scale = Assert.IsType<ScaleTransform>(element.RenderTransform);
        Assert.Equal(1.0, scale.ScaleX);
        Assert.Equal(1.0, scale.ScaleY);
        Assert.False(element.HasAnimatedProperties);
    });

    [Fact]
    public void Pulse_StartsNothing_WhenAnimationIsOff() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var bones = new List<UIElement> { new System.Windows.Controls.Border(), new System.Windows.Controls.Border() };

        Motion.Pulse(bones);

        Assert.All(bones, bone => Assert.False(bone.HasAnimatedProperties));
    });

    // ---- composed behaviour ----

    [Fact]
    public void Intro_PlaysOncePerWindow() => Sta.Run(() =>
    {
        Motion.AnimationOverride = false;
        var window = new Window { Content = new System.Windows.Controls.Grid() };

        Motion.Intro(window);
        window.Opacity = 0.42;
        Motion.Intro(window);

        // A second call is a no-op, so a manually changed opacity survives.
        Assert.Equal(0.42, window.Opacity);
    });

    [Fact]
    public void Stagger_AnimatesOnlyTheFirstTwelveRows() => Sta.Run(() =>
    {
        Motion.AnimationOverride = true;
        var rows = Enumerable.Range(0, 16).Select(_ => (UIElement)new System.Windows.Controls.Border()).ToList();

        Motion.Stagger(rows);

        for (int i = 0; i < Motion.StaggerMax; i++)
            Assert.True(rows[i].HasAnimatedProperties, $"row {i} should animate");
        for (int i = Motion.StaggerMax; i < rows.Count; i++)
            Assert.False(rows[i].HasAnimatedProperties, $"row {i} must land immediately");
    });

    [Fact]
    public void Intro_AnimatesOpacityAndTheRise_WhenComposed() => Sta.Run(() =>
    {
        Motion.AnimationOverride = true;
        var window = new Window { Content = new System.Windows.Controls.Grid() };

        Motion.Intro(window);

        var rise = Assert.IsType<TranslateTransform>(
            ((FrameworkElement)window.Content).RenderTransform);
        Assert.True(rise.HasAnimatedProperties, "the rise should animate");
        Assert.True(window.HasAnimatedProperties, "the window fade should animate");
        // The authored start value is the pinned IntroRisePx constant above.
        Assert.Equal(10, Motion.IntroRisePx);
    });
}
