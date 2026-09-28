using System.Windows;
using System.Windows.Interop;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole owner of top-border rubber-band resize for the app's NOACTIVATE popups
/// (search popup + folder panel). Both windows attach this instead of owning
/// their own grip logic, so every resize bug is fixed once here.
/// Behaviour (the three hard-won rules):
/// - While dragging only a screen-space ghost line tracks the pointer
///   (rubber-band feedback, visible both up and down — an in-window line
///   cannot render past its own edge, so growing showed nothing). Moving that
///   empty bar is pure DWM compositing: zero WPF layout, no chop.
/// - The host window never moves mid-drag, and the pointer is measured in the
///   host's own (therefore stable) frame. Measuring against a window that is
///   itself moving fed the delta back into the next tick — the shake.
/// - One real resize on release (bottom-anchored), reported once via
///   <see cref="Committed"/> so the host persists a single save, never
///   per-pixel. Pure math lives in <see cref="ComputeTarget"/> (unit-tested).
/// Never throws.
/// </summary>
public sealed class TopBorderResizer
{
    private readonly Window _host;
    private readonly FrameworkElement _grip;
    private readonly WindowPlacementPin _pin;
    private bool _resizing;
    private double _startY;
    private double _startH;
    private double _bottom;
    // Ghost line, lazy (null until the first drag) and hidden between drags —
    // never a second visible window otherwise.
    private Window? _ghost;

    /// <summary>Whether the host is currently shown. Drags never start hidden.</summary>
    public Func<bool>? IsVisible { get; set; }

    /// <summary>Drag floor in host DIPs (already scale-adjusted by the host).</summary>
    public Func<double>? GetMinHeightDip { get; set; }

    /// <summary>Drag ceiling in host DIPs (already scale-adjusted by the host).</summary>
    public Func<double>? GetMaxHeightDip { get; set; }

    /// <summary>Picker/monitor DPI scale for positioning the ghost bar.</summary>
    public Func<double>? GetMonitorScale { get; set; }

    /// <summary>
    /// Raised once on release with the final height in host DIPs (already
    /// clamped). The host applies it through its own path (direct Height/Top
    /// + pin, or its placement re-anchor), normalizes to base DIPs, and
    /// persists. Never raised on abandon.
    /// </summary>
    public event Action<double>? Committed;

    public TopBorderResizer(Window host, FrameworkElement grip, WindowPlacementPin pin)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _grip = grip ?? throw new ArgumentNullException(nameof(grip));
        _pin = pin ?? throw new ArgumentNullException(nameof(pin));
    }

    /// <summary>Wires the grip. Call once from the host constructor.</summary>
    public void Attach()
    {
        try
        {
            _grip.PreviewMouseLeftButtonDown += OnDown;
            _grip.PreviewMouseMove += OnMove;
            _grip.PreviewMouseLeftButtonUp += OnUp;
        }
        catch { }
    }

    /// <summary>
    /// Abandons a mid-drag with no resize and no commit (e.g. Alt+Tab with
    /// the button held). Call from the host Hide. Never throws.
    /// </summary>
    public void Abandon()
    {
        try
        {
            if (!_resizing)
                return;
            _resizing = false;
            try { _grip.ReleaseMouseCapture(); } catch { }
            HideGhost();
        }
        catch { }
    }

    /// <summary>
    /// Pure pointer-to-height math: growing upward shrinks the window-Y, so
    /// the delta adds. Non-finite pointers or ranges hold the start height;
    /// an inverted range holds it too. Single math owner for both popups.
    /// </summary>
    public static double ComputeTarget(
        double startHeightDip, double startYDip, double currentYDip,
        double minHeightDip, double maxHeightDip)
    {
        try
        {
            if (!double.IsFinite(startHeightDip) || !double.IsFinite(startYDip) || !double.IsFinite(currentYDip))
                return startHeightDip;
            if (!double.IsFinite(minHeightDip) || !double.IsFinite(maxHeightDip) || minHeightDip > maxHeightDip)
                return startHeightDip;
            double target = startHeightDip + (startYDip - currentYDip);
            if (!double.IsFinite(target))
                return startHeightDip;
            return Math.Clamp(target, minHeightDip, maxHeightDip);
        }
        catch
        {
            return startHeightDip;
        }
    }

    private void OnDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if (!IsOpen())
                return;
            _resizing = true;
            _startY = e.GetPosition(_host).Y;
            _startH = _host.Height;
            _bottom = _host.Top + _host.Height;
            _pin.Unpin();
            _grip.CaptureMouse();
            ShowGhost(_bottom - _startH);
            e.Handled = true;
        }
        catch { }
    }

    private void OnMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        try
        {
            if (!_resizing)
                return;
            double target = ComputeTarget(_startH, _startY, e.GetPosition(_host).Y, MinDip(), MaxDip());
            MoveGhost(_bottom - target);
        }
        catch { }
    }

    private void OnUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if (!_resizing)
                return;
            _resizing = false;
            try { _grip.ReleaseMouseCapture(); } catch { }
            HideGhost();
            if (!IsOpen())
                return;
            // Recomputed from the pointer on the never-moved window: a stable
            // frame, so no feedback loop. Single commit downstream.
            double final = ComputeTarget(_startH, _startY, e.GetPosition(_host).Y, MinDip(), MaxDip());
            try { Committed?.Invoke(final); } catch { }
            e.Handled = true;
        }
        catch { }
    }

    private bool IsOpen()
    {
        try { return IsVisible?.Invoke() == true; }
        catch { return false; }
    }

    private double MinDip()
    {
        try
        {
            double v = GetMinHeightDip?.Invoke() ?? double.NaN;
            return double.IsFinite(v) && v > 0 ? v : _startH;
        }
        catch { return _startH; }
    }

    private double MaxDip()
    {
        try
        {
            double v = GetMaxHeightDip?.Invoke() ?? double.NaN;
            return double.IsFinite(v) && v > 0 ? v : _startH;
        }
        catch { return _startH; }
    }

    /// <summary>
    /// The rubber-band line: a 3-DIP borderless NOACTIVATE window positioned
    /// with the shared physical-move primitive (never focus-taking, never
    /// click-stealing via WS_EX_TRANSPARENT). Never throws.
    /// </summary>
    private void ShowGhost(double topDip)
    {
        try
        {
            if (_ghost is null)
            {
                var bar = new Window
                {
                    WindowStyle = WindowStyle.None,
                    ResizeMode = ResizeMode.NoResize,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    Topmost = true,
                    Focusable = false,
                    IsTabStop = false,
                    Background = AppTheme.Brush("MatchHighlight"),
                    Width = _host.Width,
                    Height = 3,
                };
                bar.SourceInitialized += (_, _) =>
                {
                    try
                    {
                        IntPtr hwnd = new WindowInteropHelper(bar).Handle;
                        if (hwnd == IntPtr.Zero)
                            return;
                        int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                        exStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT;
                        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
                    }
                    catch { }
                };
                _ghost = bar;
            }
            _ghost.Width = _host.Width;
            try { _ghost.Show(); } catch { }
            MoveGhost(topDip);
        }
        catch { }
    }

    private void MoveGhost(double topDip)
    {
        try
        {
            if (_ghost is null)
                return;
            double monitorScale;
            try { monitorScale = GetMonitorScale?.Invoke() ?? 1.0; } catch { monitorScale = 1.0; }
            if (!double.IsFinite(monitorScale) || monitorScale <= 0)
                monitorScale = 1.0;
            WindowPlacementPin.MovePhysical(
                _ghost,
                (int)Math.Round(_host.Left * monitorScale),
                (int)Math.Round(topDip * monitorScale),
                Math.Max(1, (int)Math.Round(_host.Width * monitorScale)),
                Math.Max(1, (int)Math.Round(3 * monitorScale)));
        }
        catch { }
    }

    private void HideGhost()
    {
        try { _ghost?.Hide(); } catch { }
    }
}
