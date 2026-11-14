using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Moves the Open or Save window so its visible left edge is 5 DIP past
/// the folder panel the first time that window is shown, and puts every
/// window it moved back when the panel is switched off. A user drag of the
/// same still-open window always wins and is never touched. Two app moves
/// are put back: a jump straight back to the pre-park rect, however late
/// (UpNote 2026-09-28, ChatGPT 2026-10-11; owner decision 2026-10-11 — no
/// time limit), and, only during the opening settle, a layout to any other
/// spot that is not a drag
/// (ZCode Select Folder 2026-11-10: parked beside the panel, then laid out
/// on top of it). A later look that finds the window anywhere else is a
/// silent no-op. Never throws.
/// </summary>
public interface IDialogBesidePanel
{
    /// <summary>
    /// Parks <paramref name="dialog"/> beside the panel.
    /// <paramref name="reclaimOffTarget"/> is true only on the opening
    /// settle ticks: an off-target window is put back unless the user has
    /// held the mouse button (that drag stays for the rest of the opening).
    /// </summary>
    bool Place(
        IntPtr dialog,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        bool reclaimOffTarget = false);

    void Restore();

    /// <summary>
    /// Puts the file window above the topmost folder panel so the panel
    /// cannot cover it, and below the search list so the list cannot be
    /// covered by it. Paired with <see cref="ReleaseFront"/> when the
    /// panel hides. Never throws.
    /// </summary>
    void KeepInFront(IntPtr dialog);

    /// <summary>
    /// Drops every window <see cref="KeepInFront"/> raised, and places each
    /// one behind whatever is in front now so leaving the file window does
    /// not leave it floating over the next app. Never throws.
    /// </summary>
    void ReleaseFront();
}

/// <summary>
/// Production <see cref="IDialogBesidePanel"/>. The first show of a file
/// window is parked with <see cref="NativeMethods.SetWindowPos"/>, then
/// read back: a move that does not land (the window procedure put it
/// somewhere else, or UIPI denied it) is a failure so the panel stays
/// hidden instead of covering the dialog. The rect from before that move
/// is kept so <see cref="Restore"/> can put it back and so an app-undo
/// (back at that rect) can be told apart from a user drag (anywhere else).
/// An app-undo is parked again by any later look; elapsed time is never a
/// reason to give up (owner decision 2026-10-11). During the opening
/// settle the caller also asks to reclaim any other off-target spot, unless
/// the mouse button was held — that latches and the drag wins. The same
/// open window is recognised by a window property that dies when the window
/// closes, so a reused handle is a new first show. A missing window is a no-op.
/// </summary>
public sealed class DialogBesidePanel : IDialogBesidePanel
{
    /// <summary>Property that marks a window this process has already parked.</summary>
    internal const string ParkMarkName = "SwiftLocate.DialogBeside";

    /// <summary>
    /// Pixel tolerance for recognising "back where it opened" (and "at the
    /// gap"). Exact save/restore is pixel-identical; this absorbs rounding
    /// without catching real drags.
    /// </summary>
    internal const int SettleMatchPx = 2;

    private static readonly IntPtr ParkMarkValue = new(1);
    private readonly IDialogWindow _windows;
    private readonly Func<IntPtr>? _keepBelow;
    private readonly Dictionary<IntPtr, ParkedDialog> _parked = new();
    private readonly HashSet<IntPtr> _inFront = new();

    /// <summary>
    /// What a parked window opened at and where it was put — so
    /// <see cref="Restore"/> can put it back and a settle re-park can tell
    /// an app-undo (back at <see cref="Original"/>) from a drag.
    /// </summary>
    private readonly record struct ParkedDialog(
        NativeMethods.RECT Original,
        int TargetLeft,
        int TargetTop,
        int TargetWidth,
        int TargetHeight,
        bool HandClaimed);

    public DialogBesidePanel()
        : this(NativeDialogWindow.Instance)
    {
    }

    /// <summary>
    /// Production shape: the dialog is kept below whatever
    /// <paramref name="keepBelow"/> reports (the search list while it is on
    /// screen; zero when it is not).
    /// </summary>
    internal DialogBesidePanel(Func<IntPtr> keepBelow)
        : this(NativeDialogWindow.Instance, keepBelow)
    {
    }

    internal DialogBesidePanel(IDialogWindow windows, Func<IntPtr>? keepBelow = null)
    {
        _windows = windows;
        _keepBelow = keepBelow;
    }

    public bool Place(
        IntPtr dialog,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        bool reclaimOffTarget = false)
    {
        try
        {
            ForgetClosed();
            if (dialog == IntPtr.Zero || !_windows.IsAlive(dialog))
                return true;
            if (!_windows.TryRead(dialog, out var window, out var visible))
                return true;
            if (window.Right <= window.Left || window.Bottom <= window.Top)
                return true;
            if (visible.Right <= visible.Left || visible.Bottom <= visible.Top)
                visible = window;

            // Both are required. The property dies with the window, so a
            // reused handle is parked again. The dictionary dies with this
            // process, so a window left open across a restart is parked
            // again even if the old property is still there.
            if (_parked.TryGetValue(dialog, out ParkedDialog parked) && _windows.HasParkMark(dialog))
            {
                return ReassertIfUndone(
                    dialog, window, visible, parked,
                    panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                    reclaimOffTarget);
            }

            return ParkAtGap(
                dialog, window, visible, original: window,
                panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                logAlways: true, handClaimed: false);
        }
        catch { return true; }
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
            ReleaseFront();
        }
    }

    public void KeepInFront(IntPtr dialog)
    {
        try
        {
            if (dialog == IntPtr.Zero || !_windows.IsAlive(dialog))
                return;
            _windows.KeepInFront(dialog, KeepBelow());
            _inFront.Add(dialog);
        }
        catch { }
    }

    /// <summary>
    /// The window the file window must stay BEHIND: the search list when it
    /// is on screen, else zero (nothing to sit under). Read per raise, so a
    /// list shown after the park still wins. Never throws.
    /// </summary>
    private IntPtr KeepBelow()
    {
        try
        {
            IntPtr below = _keepBelow is null ? IntPtr.Zero : _keepBelow();
            if (below == IntPtr.Zero || !_windows.IsAlive(below))
                return IntPtr.Zero;
            return below;
        }
        catch { return IntPtr.Zero; }
    }

    public void ReleaseFront()
    {
        try
        {
            foreach (IntPtr dialog in _inFront)
            {
                try
                {
                    if (_windows.IsAlive(dialog))
                        _windows.ReleaseFront(dialog);
                }
                catch { }
            }
        }
        catch { }
        finally
        {
            _inFront.Clear();
        }
    }

    /// <summary>
    /// One park attempt at the gap. Logs every first show (the placement
    /// proof) and every settle re-park; a settle tick that finds the window
    /// already there stays silent so the log is not spammed.
    /// </summary>
    private bool ParkAtGap(
        IntPtr dialog,
        NativeMethods.RECT window,
        NativeMethods.RECT visible,
        NativeMethods.RECT original,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        bool logAlways,
        bool handClaimed)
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
                return true;
            bool moved = alreadyThere || _windows.TryMove(dialog, x, y, width, height);
            // SetWindowPos can report success while the window procedure
            // drops the rect (or UIPI no-ops it). Trust the rect we read
            // back, not the bool, or the topmost panel covers the dialog.
            if (moved && !alreadyThere && !Landed(dialog, x, y, width, height))
                moved = false;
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
                _parked[dialog] = new ParkedDialog(original, x, y, width, height, handClaimed);
            return moved;
        }
        catch { return true; }
    }

    /// <summary>
    /// True when the window rect is the one just requested. A failed read
    /// is not landed — the caller hides the panel rather than covering a
    /// dialog it could not place.
    /// </summary>
    private bool Landed(IntPtr dialog, int x, int y, int width, int height)
    {
        try
        {
            if (!_windows.TryRead(dialog, out NativeMethods.RECT window, out _))
                return false;
            return Near(window.Left, x) && Near(window.Top, y)
                && Near(window.Right - window.Left, width)
                && Near(window.Bottom - window.Top, height);
        }
        catch { return false; }
    }

    /// <summary>
    /// Settle re-park for an already-parked window. A jump straight back to
    /// the pre-park rect is parked again on any look, however late
    /// (ChatGPT picker 2026-10-11, back at its rect 12 s after the park).
    /// During the opening settle (<paramref name="reclaimOffTarget"/>), a
    /// move to any other spot is the app's own layout (ZCode Select Folder
    /// 2026-11-10 sat on top of the panel) and is parked again too — unless
    /// the mouse button is down, which latches for the rest of the opening
    /// so the drag wins after release. A later look leaves any other spot
    /// alone. At the gap: silent no-op.
    /// </summary>
    private bool ReassertIfUndone(
        IntPtr dialog,
        NativeMethods.RECT window,
        NativeMethods.RECT visible,
        ParkedDialog parked,
        double panelRightPx,
        double workLeftPx,
        double workTopPx,
        double workRightPx,
        double workBottomPx,
        double monitorScale,
        bool reclaimOffTarget)
    {
        try
        {
            if (_windows.IsUserDragging())
            {
                if (!parked.HandClaimed)
                    _parked[dialog] = parked with { HandClaimed = true };
                return true;
            }
            if (Near(window.Left, parked.TargetLeft) && Near(window.Top, parked.TargetTop)
                && Near(window.Right - window.Left, parked.TargetWidth)
                && Near(window.Bottom - window.Top, parked.TargetHeight))
                return true;
            bool backHome = Near(window.Left, parked.Original.Left)
                && Near(window.Top, parked.Original.Top)
                && Near(window.Right - window.Left, parked.Original.Right - parked.Original.Left)
                && Near(window.Bottom - window.Top, parked.Original.Bottom - parked.Original.Top);
            // Opening only: the app laid the dialog out somewhere that is
            // neither the gap nor where it opened. A latched drag is not that.
            bool appLayout = reclaimOffTarget && !parked.HandClaimed && !backHome;
            if (!backHome && !appLayout)
                return true;
            return ParkAtGap(
                dialog, window, visible, parked.Original,
                panelRightPx, workLeftPx, workTopPx, workRightPx, workBottomPx, monitorScale,
                logAlways: false, handClaimed: parked.HandClaimed);
        }
        catch { return true; }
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

        /// <summary>
        /// Raises the file window above the topmost panel and keeps it below
        /// <paramref name="below"/> (the search list) so the list it belongs
        /// beside is never covered. Never throws.
        /// </summary>
        void KeepInFront(IntPtr dialog, IntPtr below);

        /// <summary>
        /// Drops the file window out of the topmost band and places it
        /// behind the window currently in front. Never throws.
        /// </summary>
        void ReleaseFront(IntPtr dialog);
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

        /// <summary>
        /// Owners that were not topmost before <see cref="KeepInFront"/>
        /// and must be dropped again. Raising an owned file window also
        /// raises its owner; leaving that owner topmost would pin the whole
        /// program above every other app after the panel hides.
        /// </summary>
        private readonly Dictionary<IntPtr, IntPtr> _ownersToDrop = new();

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

        public void KeepInFront(IntPtr dialog, IntPtr below)
        {
            try
            {
                if (!_ownersToDrop.ContainsKey(dialog))
                {
                    IntPtr owner = NativeMethods.GetOwner(dialog);
                    if (owner != IntPtr.Zero && !IsTopmost(owner))
                        _ownersToDrop[dialog] = owner;
                }
                // Insert AFTER `below` when the list is on screen: the file
                // window then sits under the list and over the panel. A
                // bare HWND_TOPMOST would land it ABOVE the list instead,
                // which is the owner's 2026-11-15 report. `below` is raised
                // first so the order is panel < list < file window whatever
                // depth the panel or the list last had.
                const uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
                if (below != IntPtr.Zero)
                    NativeMethods.SetWindowPos(below, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, flags);
                IntPtr after = below != IntPtr.Zero ? below : NativeMethods.HWND_TOPMOST;
                NativeMethods.SetWindowPos(dialog, after, 0, 0, 0, 0, flags);
            }
            catch { }
        }

        public void ReleaseFront(IntPtr dialog)
        {
            _ownersToDrop.Remove(dialog, out IntPtr owner);
            try
            {
                const uint flags = NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE;
                NativeMethods.SetWindowPos(dialog, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0, flags);
                if (owner != IntPtr.Zero && NativeMethods.IsWindow(owner))
                    NativeMethods.SetWindowPos(owner, NativeMethods.HWND_NOTOPMOST, 0, 0, 0, 0, flags);
                IntPtr foreground = NativeMethods.GetForegroundWindow();
                if (foreground != IntPtr.Zero && foreground != dialog && NativeMethods.IsWindow(foreground))
                    NativeMethods.SetWindowPos(dialog, foreground, 0, 0, 0, 0, flags);
            }
            catch { }
        }

        private static bool IsTopmost(IntPtr hwnd)
        {
            try
            {
                return (NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE)
                    & NativeMethods.WS_EX_TOPMOST) != 0;
            }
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
