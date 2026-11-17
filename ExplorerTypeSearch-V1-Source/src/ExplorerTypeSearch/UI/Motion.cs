using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

using Point = System.Windows.Point;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// The one place time lives. Three durations, one decelerating curve, one
/// reduced-motion check, and the four helpers every surface calls. No other
/// file may declare a duration or an easing curve.
/// <para>
/// Every helper writes the FINAL state to the element and animates FROM the
/// start state, so a host without a render clock (headless tests, the warm
/// off-screen window) observes the finished layout synchronously. A window
/// that is not composed never animates.
/// </para>
/// <para>
/// Motion never delays data or hit-testing: rows are in the tree and
/// clickable at their final geometry from the first frame; only opacity and
/// transform play.
/// </para>
/// </summary>
public static class Motion
{
    /// <summary>Small state changes: window intro, menus, hover.</summary>
    public const double QuickMs = 160;

    /// <summary>List settling and panel transitions.</summary>
    public const double BaseMs = 280;

    /// <summary>Long, ambient moves (breathing skeletons).</summary>
    public const double SlowMs = 520;

    /// <summary>Rows past this index settle immediately (no long tail).</summary>
    public const int StaggerMax = 12;

    /// <summary>How far a window rises as it opens.</summary>
    public const double IntroRisePx = 10;

    /// <summary>One half of a skeleton breath.</summary>
    public const double PulseHalfMs = 800;

    /// <summary>Delay between adjacent breathing bone rows.</summary>
    public const double PulseStaggerMs = 80;

    private const double StaggerStepMs = 24;
    private const double PopFromScale = 0.96;

    private static readonly DependencyProperty IntroShownProperty =
        DependencyProperty.RegisterAttached(
            "IntroShown", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    /// <summary>
    /// Test seam: when set, overrides the Windows animation setting so a
    /// headless test can prove both branches. Thread-static, so a test that
    /// forces one branch can never affect a test running in parallel on
    /// another thread. Production leaves it null and follows the system
    /// setting.
    /// </summary>
    [ThreadStatic]
    private static bool? _animationOverride;

    internal static bool? AnimationOverride
    {
        get => _animationOverride;
        set => _animationOverride = value;
    }

    /// <summary>
    /// False when the user turned animation effects off (Windows Settings ->
    /// Accessibility -> Visual effects). Every helper then lands its final
    /// state synchronously.
    /// </summary>
    public static bool Animate()
    {
        if (AnimationOverride is bool forced)
            return forced;
        try
        {
            return SystemParameters.ClientAreaAnimation;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>The one curve: a quartic ease-out (the WPF closest to
    /// cubic-bezier(.22, 1, .36, 1)).</summary>
    public static IEasingFunction Ease() =>
        new QuarticEase { EasingMode = EasingMode.EaseOut };

    /// <summary>
    /// Fade and rise a window the first time it is shown. Later calls are
    /// no-ops, so a re-show inside one session never re-plays the entrance.
    /// </summary>
    public static void Intro(Window window)
    {
        if (window is null)
            return;
        if (Equals(window.GetValue(IntroShownProperty), true))
            return;
        window.SetValue(IntroShownProperty, true);

        window.Opacity = 1;
        var content = window.Content as FrameworkElement;
        TranslateTransform? rise = null;
        if (content is not null)
        {
            rise = content.RenderTransform as TranslateTransform;
            if (rise is null || rise.IsFrozen)
            {
                rise = new TranslateTransform(0, 0);
                content.RenderTransform = rise;
            }
            rise.Y = 0;
        }

        if (!Animate())
            return;

        if (rise is not null)
        {
            rise.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(IntroRisePx, 0, Ms(QuickMs))
                {
                    EasingFunction = Ease(),
                });
        }
        window.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, Ms(QuickMs)) { EasingFunction = Ease() });
    }

    /// <summary>
    /// Settle a freshly painted list. Only the first <paramref name="max"/>
    /// rows animate; every later row is final immediately, so a long list
    /// never crawls in.
    /// </summary>
    public static void Stagger(IReadOnlyList<UIElement>? rows, int max = StaggerMax)
    {
        if (rows is null)
            return;
        bool animate = Animate();
        for (int i = 0; i < rows.Count; i++)
        {
            UIElement? row = rows[i];
            if (row is null)
                continue;
            row.Opacity = 1;
            if (!animate || i >= max || max <= 0)
                continue;
            row.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, Ms(QuickMs))
                {
                    BeginTime = TimeSpan.FromMilliseconds(StaggerStepMs * i),
                    EasingFunction = Ease(),
                });
        }
    }

    /// <summary>Pop a menu into place: 0.96 -> 1 scale plus a fade.</summary>
    public static void Pop(FrameworkElement element)
    {
        if (element is null)
            return;
        element.RenderTransformOrigin = new Point(0, 0);
        element.Opacity = 1;
        var scale = element.RenderTransform as ScaleTransform;
        if (scale is null || scale.IsFrozen)
        {
            scale = new ScaleTransform(1, 1);
            element.RenderTransform = scale;
        }
        scale.ScaleX = 1;
        scale.ScaleY = 1;

        if (!Animate())
            return;

        var timing = Ms(QuickMs);
        scale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(PopFromScale, 1, timing) { EasingFunction = Ease() });
        scale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(PopFromScale, 1, timing) { EasingFunction = Ease() });
        element.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, timing) { EasingFunction = Ease() });
    }

    /// <summary>
    /// Breathe loading bones: 800 ms each way, forever, with an 80 ms stagger
    /// per bone row so the group reads as alive rather than blinking.
    /// </summary>
    public static void Pulse(IReadOnlyList<UIElement>? elements)
    {
        if (elements is null || !Animate())
            return;
        for (int i = 0; i < elements.Count; i++)
        {
            UIElement? element = elements[i];
            if (element is null)
                continue;
            element.Opacity = 1;
            element.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(0.45, 1, Ms(PulseHalfMs))
                {
                    AutoReverse = true,
                    RepeatBehavior = RepeatBehavior.Forever,
                    BeginTime = TimeSpan.FromMilliseconds(PulseStaggerMs * i),
                    EasingFunction = Ease(),
                });
        }
    }

    private static Duration Ms(double milliseconds) =>
        new(TimeSpan.FromMilliseconds(milliseconds));
}
