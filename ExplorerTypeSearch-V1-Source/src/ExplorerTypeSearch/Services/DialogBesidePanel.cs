using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Moves the Open or Save window so its visible left edge is 5 DIP past
/// the folder panel the first time that window is shown, and puts every
/// window it moved back when the panel is switched off. A later call for
/// the same still-open window does not move it. The caller passes the
/// panel's physical right edge. Never throws.
/// </summary>
public interface IDialogBesidePanel
{
    void Place(
        IntPtr dialog,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale);

    void Restore();
}

/// <summary>
/// Production <see cref="IDialogBesidePanel"/>. The first show of a file
/// window is parked with <see cref="NativeMethods.SetWindowPos"/>. The
/// rect from before that move is kept so <see cref="Restore"/> can put it
/// back. The same open window is recognised by a window property that
/// dies when the window closes, so a reused handle is a new first show.
/// A missing window is a no-op.
/// </summary>
public sealed class DialogBesidePanel : IDialogBesidePanel
{
    /// <summary>Property that marks a window this process has already parked.</summary>
    internal const string ParkMarkName = "SwiftLocate.DialogBeside";

    private static readonly IntPtr ParkMarkValue = new(1);
    private readonly IDialogWindow _windows;
    private readonly Dictionary<IntPtr, NativeMethods.RECT> _parked = new();

    public DialogBesidePanel()
        : this(NativeDialogWindow.Instance)
    {
    }

    internal DialogBesidePanel(IDialogWindow windows)
    {
        _windows = windows;
    }

    public void Place(
        IntPtr dialog,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale)
    {
        try
        {
            ForgetClosed();
            if (dialog == IntPtr.Zero || !_windows.IsAlive(dialog))
                return;
            if (!_windows.TryRead(dialog, out var window, out var visible))
                return;
            if (window.Right <= window.Left || window.Bottom <= window.Top)
                return;
            if (visible.Right <= visible.Left || visible.Bottom <= visible.Top)
                visible = window;

            // Both are required. The property dies with the window, so a
            // reused handle is parked again. The dictionary dies with this
            // process, so a window left open across a restart is parked
            // again even if the old property is still there.
            if (_parked.ContainsKey(dialog) && _windows.HasParkMark(dialog))
                return;

            int insetLeft = visible.Left - window.Left;
            int insetTop = visible.Top - window.Top;
            int insetRight = window.Right - visible.Right;
            int insetBottom = window.Bottom - visible.Bottom;
            var target = PopupPlacement.AlignDialogBesidePanel(
                panelRightPx,
                visible.Left,
                visible.Top,
                visible.Right - visible.Left,
                visible.Bottom - visible.Top,
                workLeftPx, workTopPx, workRightPx, workBottomPx,
                monitorScale);

            int x = (int)Math.Round(target.Left) - insetLeft;
            int y = (int)Math.Round(target.Top) - insetTop;
            int width = Math.Max(1, (int)Math.Round(target.Width) + insetLeft + insetRight);
            int height = Math.Max(1, (int)Math.Round(target.Height) + insetTop + insetBottom);
            bool alreadyThere = x == window.Left && y == window.Top
                && width == window.Right - window.Left
                && height == window.Bottom - window.Top;
            bool moved = alreadyThere || _windows.TryMove(dialog, x, y, width, height);
            if (moved && _windows.TryMarkParked(dialog))
                _parked[dialog] = window;
        }
        catch { }
    }

    public void Restore()
    {
        try
        {
            foreach (KeyValuePair<IntPtr, NativeMethods.RECT> pair in _parked.ToArray())
            {
                try
                {
                    IntPtr dialog = pair.Key;
                    if (!_windows.IsAlive(dialog) || !_windows.HasParkMark(dialog))
                        continue;
                    NativeMethods.RECT original = pair.Value;
                    int width = original.Right - original.Left;
                    int height = original.Bottom - original.Top;
                    if (width <= 0 || height <= 0)
                        continue;
                    _windows.TryMove(dialog, original.Left, original.Top, width, height);
                    _windows.ClearParkMark(dialog);
                }
                catch { }
            }
        }
        catch { }
        finally
        {
            _parked.Clear();
        }
    }

    private void ForgetClosed()
    {
        if (_parked.Count == 0)
            return;
        var hwnds = new IntPtr[_parked.Count];
        _parked.Keys.CopyTo(hwnds, 0);
        foreach (IntPtr hwnd in hwnds)
        {
            if (!_windows.IsAlive(hwnd))
                _parked.Remove(hwnd);
        }
    }

    /// <summary>
    /// The window reads and the park mark. Tests supply a stand-in; the
    /// running program uses <see cref="NativeDialogWindow"/>.
    /// </summary>
    internal interface IDialogWindow
    {
        bool IsAlive(IntPtr dialog);

        bool TryRead(IntPtr dialog, out NativeMethods.RECT window, out NativeMethods.RECT visible);

        bool TryMove(IntPtr dialog, int x, int y, int width, int height);

        bool HasParkMark(IntPtr dialog);

        bool TryMarkParked(IntPtr dialog);

        void ClearParkMark(IntPtr dialog);
    }

    private sealed class NativeDialogWindow : IDialogWindow
    {
        internal static readonly NativeDialogWindow Instance = new();

        public bool IsAlive(IntPtr dialog) => NativeMethods.IsWindow(dialog);

        public bool TryRead(IntPtr dialog, out NativeMethods.RECT window, out NativeMethods.RECT visible)
        {
            window = default;
            visible = default;
            if (!NativeMethods.GetWindowRect(dialog, out window))
                return false;
            visible = window;
            if (TryVisibleFrame(dialog, out NativeMethods.RECT frame))
                visible = frame;
            return true;
        }

        public bool TryMove(IntPtr dialog, int x, int y, int width, int height) =>
            NativeMethods.SetWindowPos(
                dialog, IntPtr.Zero, x, y, width, height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        public bool HasParkMark(IntPtr dialog) =>
            NativeMethods.GetProp(dialog, ParkMarkName) == ParkMarkValue;

        public bool TryMarkParked(IntPtr dialog) =>
            NativeMethods.SetProp(dialog, ParkMarkName, ParkMarkValue);

        public void ClearParkMark(IntPtr dialog)
        {
            NativeMethods.RemoveProp(dialog, ParkMarkName);
        }

        private static bool TryVisibleFrame(IntPtr hwnd, out NativeMethods.RECT rect)
        {
            rect = default;
            try
            {
                int bytes = Marshal.SizeOf<NativeMethods.RECT>();
                return NativeMethods.DwmGetWindowAttribute(
                        hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out rect, bytes) == 0
                    && rect.Right > rect.Left && rect.Bottom > rect.Top;
            }
            catch
            {
                return false;
            }
        }
    }
}
