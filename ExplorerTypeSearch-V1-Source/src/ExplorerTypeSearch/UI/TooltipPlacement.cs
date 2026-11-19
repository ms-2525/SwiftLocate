using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using ToolTip = System.Windows.Controls.ToolTip;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole tooltip placement owner, registered once for the whole app so every
/// string tooltip follows (XAML or code — ToolTipService funnels both through
/// <see cref="ToolTip"/>).
///
/// WPF's own placement is not usable here:
/// <list type="bullet">
/// <item>With Windows' left-handed "menu drop" setting on
/// (<c>SystemParameters.MenuDropAlignment</c>, true on the owner's machine)
/// WPF anchors the popup's RIGHT edge to the pointer, so the tooltip opened
/// up-and-to-the-LEFT of the cursor and covered the row it described.</item>
/// <item><c>PlacementMode.Mouse</c> measures an unscaled pointer box
/// (dotnet/wpf#6596), so below the pointer it only left 17 PHYSICAL pixels —
/// at 150% the same height as the arrow itself, so the pointer covered the
/// first word.</item>
/// </list>
/// So the tooltip is moved afterwards, in physical pixels through the shared
/// <see cref="NativeMethods.SetWindowPos"/> owner, to below-right of the
/// hotspot (Fluent/Material guidance: a few DIPs from the pointer, never over
/// it) and clamped to the monitor work area. Never throws.
/// </summary>
internal static class TooltipPlacement
{
    /// <summary>Call once on the UI thread, beside <see cref="TextCrispness.Register"/>.</summary>
    public static void Register()
    {
        EventManager.RegisterClassHandler(
            typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnOpened));
    }

    private static void OnOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ToolTip tip)
            return;
        // WPF has already shown the popup at its own spot. Painting starts in
        // the next render pass, so hiding it here (same dispatcher turn) means
        // no frame is ever seen in the wrong place.
        tip.Opacity = 0;
        // Opened fires before the popup's first layout pass, so its window
        // size is not final yet; Loaded priority runs after that pass.
        tip.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            try
            {
                Place(tip);
            }
            finally
            {
                // Never leave a tooltip invisible, even if the move failed.
                tip.Opacity = 1;
            }
        }));
    }

    /// <summary>
    /// Moves an open tooltip below-right of the pointer, inside its monitor's
    /// work area. The size is read back from the real popup window (WPF has
    /// already measured it), so no DIP conversion can drift.
    /// </summary>
    internal static void Place(ToolTip tip)
    {
        try
        {
            if (!tip.IsOpen)
                return;
            if (PresentationSource.FromVisual(tip) is not HwndSource source || source.Handle == IntPtr.Zero)
                return;
            if (!NativeMethods.GetWindowRect(source.Handle, out NativeMethods.RECT box))
                return;
            double width = box.Right - box.Left;
            double height = box.Bottom - box.Top;
            if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
                return;
            if (!NativeMethods.GetCursorPos(out NativeMethods.POINT pointer))
                return;

            ReadWorkArea(source.Handle, out double left, out double top, out double right, out double bottom);
            (double x, double y) = PopupPlacement.ComputeNearPointer(
                pointer.X, pointer.Y, width, height,
                left, top, right, bottom,
                ScaleOf(source.Handle));

            NativeMethods.SetWindowPos(
                source.Handle, IntPtr.Zero,
                (int)Math.Round(x), (int)Math.Round(y), 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }
        catch
        {
            // A tooltip left at WPF's own spot is still readable.
        }
    }

    /// <summary>
    /// Physical pixels per DIP for the tooltip's monitor. A failed read is
    /// 100%, so the gaps never vanish.
    /// </summary>
    private static double ScaleOf(IntPtr hwnd)
    {
        try
        {
            uint dpi = NativeMethods.GetDpiForWindow(hwnd);
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }
        catch
        {
            return 1.0;
        }
    }

    /// <summary>
    /// The monitor the tooltip already opened on (WPF placed it by the
    /// pointer, so "nearest" is that monitor). Non-finite sides when the read
    /// fails, which makes <see cref="PopupPlacement.ComputeNearPointer"/> skip
    /// the clamping instead of guessing.
    /// </summary>
    private static void ReadWorkArea(
        IntPtr hwnd, out double left, out double top, out double right, out double bottom)
    {
        left = top = right = bottom = double.NaN;
        try
        {
            IntPtr monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                return;
            var info = new NativeMethods.MONITORINFO
            {
                cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>(),
            };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info))
                return;
            left = info.rcWork.Left;
            top = info.rcWork.Top;
            right = info.rcWork.Right;
            bottom = info.rcWork.Bottom;
        }
        catch
        {
            // Leave NaN.
        }
    }
}
