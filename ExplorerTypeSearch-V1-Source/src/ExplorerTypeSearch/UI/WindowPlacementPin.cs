using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole owner of the physical-rect contract for the app's NOACTIVATE popup
/// windows (search popup + folder panel). <see cref="MovePhysical"/> is the
/// mixed-DPI move (dotnet/wpf#4127): the first SetWindowPos lands the window
/// on the target monitor so WPF adopts that monitor's DPI, the second applies
/// the final rect. While pinned (<see cref="Pin"/>), WM_WINDOWPOSCHANGING
/// writes the rect back, so a later WPF Left/Top/Height pass — which rescales
/// the stale logical position by the monitor DPI — cannot shove a fitted
/// window outside its work area. Never throws.
/// </summary>
public sealed class WindowPlacementPin
{
    private bool _pinned;
    private int _left;
    private int _top;
    private int _width;
    private int _height;

    /// <summary>
    /// Installs the WM_WINDOWPOSCHANGING hook. Call from
    /// <c>OnSourceInitialized</c> (the HWND exists then).
    /// </summary>
    public void Attach(Window window)
    {
        try
        {
            if (PresentationSource.FromVisual(window) is HwndSource source)
                source.AddHook(OnWindowPosChanging);
        }
        catch { }
    }

    /// <summary>
    /// Holds the window at this physical rect until <see cref="Unpin"/>.
    /// Coordinates are rounded; a side is at least one pixel.
    /// </summary>
    public void Pin(double left, double top, double width, double height)
    {
        _left = (int)Math.Round(left);
        _top = (int)Math.Round(top);
        _width = Math.Max(1, (int)Math.Round(width));
        _height = Math.Max(1, (int)Math.Round(height));
        _pinned = true;
    }

    /// <summary>Releases the hold; later WPF moves apply normally.</summary>
    public void Unpin() => _pinned = false;

    /// <summary>
    /// Moves the window to a physical screen rect. Uses
    /// <c>SWP_NOACTIVATE | SWP_NOZORDER</c> so the NOACTIVATE/topmost
    /// contract is preserved. Never throws.
    /// </summary>
    public static void MovePhysical(Window window, int left, int top, int width, int height)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).EnsureHandle();
            if (hwnd == IntPtr.Zero)
                return;
            const uint flags = NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, left + 1, top, width, height, flags);
            NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, left, top, width, height, flags);
        }
        catch { }
    }

    /// <summary>
    /// Puts a NOACTIVATE topmost window at the top of the topmost band
    /// without moving, resizing, or activating it. The window is already
    /// topmost (<c>Topmost="True"</c>); this only re-orders it, so a
    /// NOZORDER move or another topmost window raised later cannot leave it
    /// covered. Used by the search list and the folder panel, which share
    /// the band with Global Search and the Open/Save window beside them.
    /// Never throws.
    /// </summary>
    public static void RaiseToTopBand(Window window)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            NativeMethods.SetWindowPos(
                hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }
        catch { }
    }

    private IntPtr OnWindowPosChanging(
        IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != NativeMethods.WM_WINDOWPOSCHANGING || !_pinned || lParam == IntPtr.Zero)
            return IntPtr.Zero;
        try
        {
            var pos = Marshal.PtrToStructure<NativeMethods.WINDOWPOS>(lParam);
            pos.x = _left;
            pos.y = _top;
            pos.cx = _width;
            pos.cy = _height;
            pos.flags &= ~(NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOMOVE);
            Marshal.StructureToPtr(pos, lParam, false);
        }
        catch { }
        return IntPtr.Zero;
    }
}
