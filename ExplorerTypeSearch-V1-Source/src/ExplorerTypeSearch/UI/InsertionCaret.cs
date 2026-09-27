using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Interop;
using MediaBrush = System.Windows.Media.Brush;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Blinking text caret drawn by SwiftLocate. The search popup and the
/// folder panel never take keyboard focus, so a TextBox caret never
/// appears. The bar is placed at the end of the typed text (typing is
/// still append-only). A blink time of 0 or "never" from Windows leaves
/// the bar steady. The caret paints only while <see cref="IsActive"/> is
/// true: the field that currently owns the keyboard is the sole active
/// field, every other field stays caret-free.
/// </summary>
public sealed class InsertionCaret : FrameworkElement
{
    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(
            nameof(Fill),
            typeof(MediaBrush),
            typeof(InsertionCaret),
            new FrameworkPropertyMetadata(
                System.Windows.Media.Brushes.White,
                FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsActiveProperty =
        DependencyProperty.Register(
            nameof(IsActive),
            typeof(bool),
            typeof(InsertionCaret),
            new FrameworkPropertyMetadata(
                true,
                FrameworkPropertyMetadataOptions.AffectsRender,
                OnIsActiveChanged));

    private DispatcherTimer? _blink;
    private bool _shown = true;

    public InsertionCaret()
    {
        Width = 1;
        IsHitTestVisible = false;
        Focusable = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public MediaBrush Fill
    {
        get => (MediaBrush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    /// <summary>
    /// True while this caret's field owns the keyboard. False stops the
    /// blink and paints nothing, so an inactive field never shows a caret.
    /// Defaults true so existing trees paint as before until owners gate it.
    /// </summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>
    /// Blink period for a Windows caret time. Null means the caret stays
    /// lit (blink turned off).
    /// </summary>
    public static TimeSpan? BlinkInterval(uint blinkMilliseconds)
    {
        if (blinkMilliseconds == 0 || blinkMilliseconds == uint.MaxValue)
            return null;
        return TimeSpan.FromMilliseconds(blinkMilliseconds);
    }

    /// <summary>
    /// Scrolls ancestor viewers so this bar is on screen. Call after the
    /// text it follows changes. No-op while inactive. Never throws.
    /// </summary>
    public void Reveal()
    {
        try
        {
            if (!IsActive)
                return;
            UpdateLayout();
            BringIntoView();
        }
        catch
        {
            // A caret that cannot scroll still paints where it was laid out.
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!IsActive)
        {
            _shown = false;
            InvalidateVisual();
            return;
        }
        StartBlink();
    }

    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        try
        {
            var caret = (InsertionCaret)d;
            if ((bool)e.NewValue)
            {
                caret._shown = true;
                if (caret.IsLoaded)
                    caret.StartBlink();
            }
            else
            {
                caret.StopBlink();
                caret._shown = false;
            }
            caret.InvalidateVisual();
        }
        catch { }
    }

    private void StartBlink()
    {
        if (_blink is not null)
            return;
        TimeSpan? interval;
        try { interval = BlinkInterval(NativeMethods.GetCaretBlinkTime()); }
        catch { interval = null; }
        if (interval is null)
        {
            _shown = true;
            InvalidateVisual();
            return;
        }
        _blink = new DispatcherTimer { Interval = interval.Value };
        _blink.Tick += (_, _) =>
        {
            if (!IsActive)
                return;
            _shown = !_shown;
            InvalidateVisual();
        };
        _blink.Start();
    }

    private void StopBlink()
    {
        try { _blink?.Stop(); } catch { }
        _blink = null;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        StopBlink();
        _shown = true;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (!IsActive || !_shown || ActualWidth <= 0 || ActualHeight <= 0)
            return;
        drawingContext.DrawRectangle(Fill, null, new Rect(0, 0, ActualWidth, ActualHeight));
    }
}
