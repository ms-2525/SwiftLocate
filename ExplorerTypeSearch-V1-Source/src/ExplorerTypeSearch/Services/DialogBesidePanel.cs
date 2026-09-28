using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Moves the Open or Save window so its visible left edge is 5 DIP past
/// the folder panel the first time that window is shown, and puts every
/// window it moved back when the panel is switched off. A user drag of the
/// same still-open window always wins and is never touched. The one
/// exception is an app-initiated jump straight back to the pre-park rect
/// within a short settle window (the app's own centering/restore racing the
/// foreground notice — live-proven on UpNote 2026-09-28, where SetWindowPos
/// reported success yet the dialog sat at its original spot): that is
/// parked again. The caller passes the panel's physical right edge and is
/// expected to call <see cref="Place"/> again on a short settle schedule;
/// every such call after the window is done is a silent no-op. Never throws.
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
/// back and so an app-undo (back at that rect) can be told apart from a
/// user drag (anywhere else). The same open window is recognised by a
/// window property that dies when the window closes, so a reused handle is
/// a new first show. A missing window is a no-op.
/// </summary>
public sealed class DialogBesidePanel : IDialogBesidePanel
{
    /// <summary>Property that marks a window this process has already parked.</summary>
    internal const string ParkMarkName = "SwiftLocate.DialogBeside";

    /// <summary>
    /// How long after the first park a jump back to the pre-park rect is
    /// re-parked. Bounded so a late move — always the user's by then — is
    /// never fought. Mutable for tests (same-assembly seam); production
    /// never writes it.
    /// </summary>
    internal static int SettleWindowMs = 2000;

    /// <summary>
    /// Pixel tolerance for recognising "back where it opened" (and "at the
    /// gap"). Exact save/restore is pixel-identical; this absorbs rounding
    /// without catching real drags.
    /// </summary>
    internal const int SettleMatchPx = 2;

    private static readonly IntPtr ParkMarkValue = new(1);
    private readonly IDialogWindow _windows;
    private readonly Dictionary<IntPtr, ParkedDialog> _parked = new();

    /// <summary>
    /// What a parked window opened at, where it was put, and when — so
    /// <see cref="Restore"/> can put it back and a settle re-park can tell
    /// an app-undo (back at <see cref="Original"/>) from a drag.
    /// </summary>
    private readonly record struct ParkedDialog(
        NativeMethods.RECT Original,
        int TargetLeft,
        int TargetTop,
        int TargetWidth,
        int TargetHeight,
        long ParkedAtMs);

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
            if (_parked.TryGetValue(dialog, out ParkedDialog parked) && _windows.HasParkMark(dialog))
            {
                ReassertIfUndone(
                    dialog, window, visible, parked,
                    panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale);
                return;
            }

            ParkAtGap(
                dialog, window, visible, original: window, parkedAtMs: Environment.TickCount64,
                panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                logAlways: true);
        }
        catch { }
    }

    public void Restore()
    {
        try
        {
            foreach (KeyValuePair<IntPtr, ParkedDialog> pair in _parked.ToArray())
            {
                try
                {
                    IntPtr dialog = pair.Key;
                    if (!_windows.IsAlive(dialog) || !_windows.HasParkMark(dialog))
                        continue;
                    NativeMethods.RECT original = pair.Value.Original;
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

    /// <summary>
    /// One park attempt at the gap. Logs every first show (the placement
    /// proof) and every settle re-park; a settle tick that finds the window
    /// already there stays silent so the log is not spammed.
    /// </summary>
    private void ParkAtGap(
        IntPtr dialog,
        NativeMethods.RECT window,
        NativeMethods.RECT visible,
        NativeMethods.RECT original,
        long parkedAtMs,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        bool logAlways)
    {
        try
        {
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
            bool alreadyThere = Near(x, window.Left) && Near(y, window.Top)
                && Near(width, window.Right - window.Left)
                && Near(height, window.Bottom - window.Top);
            if (alreadyThere && !logAlways)
                return;
            bool moved = alreadyThere || _windows.TryMove(dialog, x, y, width, height);
            try
            {
                AppLogger.DialogPlaced(
                    dialog, (int)Math.Round(panelRightPx),
                    window.Right - window.Left, window.Bottom - window.Top,
                    visible.Right - visible.Left, visible.Bottom - visible.Top,
                    window.Left, window.Top,
                    (int)Math.Round(target.Left), (int)Math.Round(target.Top),
                    (int)Math.Round(target.Width), (int)Math.Round(target.Height),
                    moved);
            }
            catch { }
            if (moved && _windows.TryMarkParked(dialog))
                _parked[dialog] = new ParkedDialog(original, x, y, width, height, parkedAtMs);
        }
        catch { }
    }

    /// <summary>
    /// Settle re-park for an already-parked window: re-parks only a jump
    /// straight back to the pre-park rect inside <see cref="SettleWindowMs"/>
    /// (the app undoing the move) while the user is not dragging. At the
    /// gap, dragged elsewhere, or past the window: silent no-op.
    /// </summary>
    private void ReassertIfUndone(
        IntPtr dialog,
        NativeMethods.RECT window,
        NativeMethods.RECT visible,
        ParkedDialog parked,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale)
    {
        try
        {
            if (Environment.TickCount64 - parked.ParkedAtMs > SettleWindowMs)
                return;
            if (_windows.IsUserDragging())
                return;
            if (Near(window.Left, parked.TargetLeft) && Near(window.Top, parked.TargetTop)
                && Near(window.Right - window.Left, parked.TargetWidth)
                && Near(window.Bottom - window.Top, parked.TargetHeight))
                return;
            if (!Near(window.Left, parked.Original.Left) || !Near(window.Top, parked.Original.Top)
                || !Near(window.Right - window.Left, parked.Original.Right - parked.Original.Left)
                || !Near(window.Bottom - window.Top, parked.Original.Bottom - parked.Original.Top))
                return;
            ParkAtGap(
                dialog, window, visible, parked.Original, parked.ParkedAtMs,
                panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                logAlways: false);
        }
        catch { }
    }

    private static bool Near(int actual, int expected) =>
        Math.Abs(actual - expected) <= SettleMatchPx;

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
    /// The window reads, the park mark, and whether the user is mid-drag.
    /// Tests supply a stand-in; the running program uses
    /// <see cref="NativeDialogWindow"/>.
    /// </summary>
    internal interface IDialogWindow
    {
        bool IsAlive(IntPtr dialog);

        bool TryRead(IntPtr dialog, out NativeMethods.RECT window, out NativeMethods.RECT visible);

        bool TryMove(IntPtr dialog, int x, int y, int width, int height);

        bool HasParkMark(IntPtr dialog);

        bool TryMarkParked(IntPtr dialog);

        void ClearParkMark(IntPtr dialog);

        /// <summary>
        /// True while the left mouse button is held (a title drag in
        /// progress), so a settle tick never fights the user's hand.
        /// </summary>
        bool IsUserDragging();
    }

    /// <summary>
    /// DWM sanity gate for <see cref="NativeDialogWindow.TryRead"/>. The
    /// extended frame must sit inside the window rect plus a small outset
    /// (the invisible resize border). A frame far outside — e.g. a
    /// DPI-virtualized or hosted picker reporting physical pixels while
    /// <c>GetWindowRect</c> reports logical ones (1.5x larger, hundreds of
    /// pixels out) — would yield negative insets and a garbage move, so it
    /// falls back to the window rect. Pure over rects; no OS calls.
    /// </summary>
    internal static class DialogFrameSanity
    {
        /// <summary>
        /// Largest plausible DWM outset past any window edge, in physical
        /// pixels. Win11 invisible borders are ~8px; 32 leaves headroom for
        /// shadows/themes while a virtualization-scale mismatch (hundreds of
        /// pixels) still trips the fallback.
        /// </summary>
        internal const int MaxFrameOutsetPx = 32;

        internal static NativeMethods.RECT CoerceVisibleFrame(
            NativeMethods.RECT window, NativeMethods.RECT frame)
        {
            if (frame.Right <= frame.Left || frame.Bottom <= frame.Top)
                return window;
            if (window.Right <= window.Left || window.Bottom <= window.Top)
                return window;
            if (frame.Left < window.Left - MaxFrameOutsetPx
                || frame.Top < window.Top - MaxFrameOutsetPx
                || frame.Right > window.Right + MaxFrameOutsetPx
                || frame.Bottom > window.Bottom + MaxFrameOutsetPx)
                return window;
            return frame;
        }
    }

    private sealed class NativeDialogWindow : IDialogWindow
    {
        internal static readonly NativeDialogWindow Instance = new();

        private const int VirtualKeyLeftButton = 0x01;

        public bool IsAlive(IntPtr dialog) => NativeMethods.IsWindow(dialog);

        public bool TryRead(IntPtr dialog, out NativeMethods.RECT window, out NativeMethods.RECT visible)
        {
            window = default;
            visible = default;
            if (!NativeMethods.GetWindowRect(dialog, out window))
                return false;
            visible = window;
            if (TryVisibleFrame(dialog, out NativeMethods.RECT frame))
                visible = DialogFrameSanity.CoerceVisibleFrame(window, frame);
            return true;
        }

        public bool TryMove(IntPtr dialog, int x, int y, int width, int height) =>
            NativeMethods.SetWindowPos(
                dialog, IntPtr.Zero, x, y, width, height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        public bool HasParkMark(IntPtr dialog) =>
            NativeMethods.GetProp(dialog, ParkMarkName) == ParkMarkValue;

        public bool IsUserDragging()
        {
            try { return (NativeMethods.GetKeyState(VirtualKeyLeftButton) & 0x8000) != 0; }
            catch { return false; }
        }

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
