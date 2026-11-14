using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// An Open or Save window is parked 5 DIP past the folder panel the first
/// time that window is shown. A later park of the same open window leaves it
/// alone — except a window found back at exactly its pre-park rect (an app
/// undoing the move), which is parked again however late, and except an
/// opening settle tick, which also puts back a layout to any other spot
/// unless the user was dragging. A drag anywhere else always wins after
/// that. A second window is parked on its own first show. Turning the panel
/// off puts each moved window back.
/// </summary>
public sealed class DialogBesidePanelTests
{
    private const int PanelRight = 448;
    private const int Gap = 5;

    [Fact]
    public void FirstPlace_ParksTheVisibleLeftFiveDipPastThePanel_AndKeepsTheInset()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 8);
        var park = new DialogBesidePanel(windows);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap - 8, windows.Window(dialog).Left);
        Assert.Equal(80, windows.Window(dialog).Top);
        Assert.Equal(480, windows.Width(dialog));
        Assert.Equal(320, windows.Height(dialog));
    }

    [Fact]
    public void SecondPlace_AfterADrag_LeavesTheWindowThere()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 8);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(dialog, 1200, 160);

        park.Place(dialog, PanelRight + 40, 0, 0, 1920, 1080, 1);

        Assert.Equal(1200, windows.Window(dialog).Left);
        Assert.Equal(160, windows.Window(dialog).Top);
        Assert.Equal(1, windows.MoveCount(dialog));
    }

    [Fact]
    public void SecondWindow_IsParked_AndTheFirstStaysDragged()
    {
        var windows = new FakeWindows();
        IntPtr first = windows.Open(100, 80, 480, 320, inset: 0);
        IntPtr second = windows.Open(300, 200, 500, 300, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(first, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(first, 1200, 160);

        park.Place(second, PanelRight, 0, 0, 1920, 1080, 1);
        park.Place(first, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(1200, windows.Window(first).Left);
        Assert.Equal(PanelRight + Gap, windows.Window(second).Left);
        Assert.Equal(200, windows.Window(second).Top);
    }

    [Fact]
    public void Restore_PutsEveryMovedWindowBack_NotWhereItWasDragged()
    {
        var windows = new FakeWindows();
        IntPtr first = windows.Open(100, 80, 480, 320, inset: 0);
        IntPtr second = windows.Open(300, 200, 500, 300, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(first, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(first, 1200, 160);
        park.Place(second, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(second, 1000, 240);

        park.Restore();

        Assert.Equal(100, windows.Window(first).Left);
        Assert.Equal(80, windows.Window(first).Top);
        Assert.Equal(300, windows.Window(second).Left);
        Assert.Equal(200, windows.Window(second).Top);
    }

    [Fact]
    public void AfterRestore_TheNextPlaceParksAgain()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(dialog, 1200, 160);
        park.Restore();

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
    }

    [Fact]
    public void ClosedWindow_IsForgotten_SoTheNextOpenIsParkedFromWhereItOpened()
    {
        var windows = new FakeWindows();
        IntPtr closed = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(closed, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Close(closed);
        IntPtr opened = windows.Open(300, 200, 480, 320, inset: 0);

        park.Place(opened, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(opened).Left);
        park.Restore();
        Assert.Equal(300, windows.Window(opened).Left);
        Assert.Equal(200, windows.Window(opened).Top);
    }

    [Fact]
    public void MarkLeftFromAnEarlierRun_StillParksOnThisRun()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        windows.TryMarkParked(dialog);
        var park = new DialogBesidePanel(windows);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
    }

    [Fact]
    public void ReusedHandle_ParksAgain_AndRestoreUsesTheNewOpenPosition()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(dialog, 1200, 160);
        windows.ClearParkMark(dialog);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(dialog, 700, 90);
        park.Restore();

        Assert.Equal(1200, windows.Window(dialog).Left);
        Assert.Equal(160, windows.Window(dialog).Top);
    }

    [Fact]
    public void FailedMove_IsTriedAgainNextTime()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        windows.FailNextMove = true;
        var park = new DialogBesidePanel(windows);

        Assert.False(park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1));
        Assert.Equal(100, windows.Window(dialog).Left);

        Assert.True(park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1));

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
    }

    [Fact]
    public void UnmovableDialog_ReportsFalse_SoTheCallerCanKeepItsPanelHidden()
    {
        // Live 2026-11-04: an elevated mmc picker denies SetWindowPos
        // (UIPI) — 11x moved=False — while a same-box copilotapp picker
        // parks first try. A failed first park must read False so the
        // topmost panel stays hidden instead of covering the dialog.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 35, 960, 720, inset: 0);
        windows.FailAllMoves = true;
        var park = new DialogBesidePanel(windows);

        Assert.False(park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1));
        Assert.Equal(0, windows.Window(dialog).Left);
    }

    [Fact]
    public void DialogPlacedDetail_FormatsAnchorTargetAndMoveResult()
    {
        // Pure formatter pin: asserting through the process-global static
        // sink flakes by construction (parallel suites steal and drain it),
        // so the exact line the owner reads in log.md is pinned here and
        // the one-line Enqueue call in Place follows the 50+ siblings.
        // cur= is the pre-move spot: cur= far from target= with moved=True
        // is the signature of an app moving the window back after the move.
        string detail = AppLogger.DialogPlacedDetail(
            new IntPtr(0x1234), 605,
            812, 546, 812, 546,
            0, 0,
            613, 0, 667, 546,
            moved: true);

        Assert.Equal("hwnd=0x1234;anchor=605;win=812x546;vis=812x546;cur=0,0;target=613,0,667x546;moved=True", detail);
    }

    [Fact]
    public void MissingWindow_DoesNotThrow()
    {
        var windows = new FakeWindows();
        var park = new DialogBesidePanel(windows);

        park.Place(IntPtr.Zero, PanelRight, 0, 0, 1920, 1080, 1);
        park.Place(new IntPtr(99), PanelRight, 0, 0, 1920, 1080, 1);
        park.Restore();
    }

    [Fact]
    public void VirtualizedDialog_FallsBackToWindowRect_ParksAtAnchorWithSaneSize()
    {
        // Live shape: a hosted/virtualized picker reports GetWindowRect
        // 812x546 while DWM reports ~1.5x (1209x810). The sanity gate falls
        // back to the window rect (insets 0), so the dialog parks at the
        // anchor with a room-clamped width — never the garbage 279px move
        // the raw negative insets produced.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 0, 812, 546, inset: 0);
        var park = new DialogBesidePanel(windows);

        park.Place(dialog, 605, 0, 0, 1280, 752, 1.5);

        Assert.Equal(613, windows.Window(dialog).Left);
        Assert.Equal(667, windows.Width(dialog));
        Assert.Equal(546, windows.Height(dialog));
    }

    [Fact]
    public void AppJumpBackToThePreParkRect_IsReparkedAtGap_HoweverLate()
    {
        // Live shapes: UpNote raced the park right away (2026-09-28) and
        // the ChatGPT picker came back to its pre-park rect 12 s after the
        // park (2026-10-11) — past the old 2 s settle limit, which is why
        // no time bound remains (owner decision 2026-10-11). Only a jump
        // straight back is re-parked — a drag anywhere else still wins
        // (pinned above).
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);

        windows.Drag(dialog, 100, 80);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
        Assert.Equal(2, windows.MoveCount(dialog));
    }

    [Fact]
    public void BackAtTheOriginalSpotWithADifferentSize_LeavesTheWindowAlone()
    {
        // The re-park shape is exact: same spot AND same size within the
        // match tolerance. A resized window is never claimed to be the
        // app's undo — a real user resize must win.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        windows.Drag(dialog, 100, 80);
        windows.Resize(dialog, 460, 320);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(100, windows.Window(dialog).Left);
        Assert.Equal(1, windows.MoveCount(dialog));
    }

    [Fact]
    public void SettleTick_WhileDragging_LeavesTheWindowThere()
    {
        // A settle re-assert must never fight the user's hand: with the
        // button held the window stays even at the pre-park rect, and the
        // next tick after release re-parks.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(dialog, 100, 80);
        windows.UserDragging = true;

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(100, windows.Window(dialog).Left);
        Assert.Equal(1, windows.MoveCount(dialog));

        windows.UserDragging = false;
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
        Assert.Equal(2, windows.MoveCount(dialog));
    }

    [Fact]
    public void OpeningTick_AppLaidTheDialogOverThePanel_PutsItBackBeside()
    {
        // Live ZCode Select Folder 2026-11-10: the first park reported
        // moved=True (window was at 0,0), then the app laid the dialog out
        // at a third spot that covered the panel. That is not a drag and
        // not a jump home, so only an opening tick puts it back. A later
        // look still leaves a real drag where the user put it.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 0, 947, 840, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);

        windows.Drag(dialog, 486, 120);

        Assert.True(park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1, reclaimOffTarget: true));

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
        Assert.Equal(2, windows.MoveCount(dialog));

        windows.Drag(dialog, 800, 200);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(800, windows.Window(dialog).Left);
        Assert.Equal(2, windows.MoveCount(dialog));
    }

    [Fact]
    public void OpeningTick_WhileTheUserDrags_LeavesThatSpotAfterRelease()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        windows.Drag(dialog, 700, 200);
        windows.UserDragging = true;

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1, reclaimOffTarget: true);

        Assert.Equal(700, windows.Window(dialog).Left);
        Assert.Equal(1, windows.MoveCount(dialog));

        windows.UserDragging = false;
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1, reclaimOffTarget: true);

        Assert.Equal(700, windows.Window(dialog).Left);
        Assert.Equal(1, windows.MoveCount(dialog));
    }

    [Fact]
    public void KeepInFront_RaisesTheDialog_AndReleaseDropsIt()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 0, 400, 300, inset: 0);
        var park = new DialogBesidePanel(windows);

        park.KeepInFront(dialog);
        park.KeepInFront(dialog);
        Assert.Equal(2, windows.Raised);

        park.ReleaseFront();
        Assert.Equal(1, windows.Released);

        park.ReleaseFront();
        Assert.Equal(1, windows.Released);
    }

    [Fact]
    public void KeepInFront_KeepsTheDialogBelowTheSearchList()
    {
        // Owner report 2026-11-15: the search list was painted behind the
        // Open/Save window. The file window is raised above the panel, so
        // it must be told which window it belongs UNDER — the live list.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 0, 400, 300, inset: 0);
        IntPtr list = windows.Open(2000, 2000, 640, 450, inset: 0);
        var park = new DialogBesidePanel(windows, () => list);

        park.KeepInFront(dialog);

        Assert.Single(windows.RaisedWith);
        Assert.Equal(dialog, windows.RaisedWith[0].Dialog);
        Assert.Equal(list, windows.RaisedWith[0].Below);
    }

    [Fact]
    public void KeepInFront_WithoutAList_RaisesToTheTopBand()
    {
        // No picker session on screen: nothing to sit under, so the file
        // window still clears the panel the way it always did.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 0, 400, 300, inset: 0);
        var park = new DialogBesidePanel(windows, () => IntPtr.Zero);

        park.KeepInFront(dialog);

        Assert.Single(windows.RaisedWith);
        Assert.Equal(IntPtr.Zero, windows.RaisedWith[0].Below);
    }

    [Fact]
    public void KeepInFront_ADeadListHandle_IsTreatedAsNoList()
    {
        // The list closes between the park and a settle tick: a handle that
        // is gone must never become a SetWindowPos insert-after target.
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(0, 0, 400, 300, inset: 0);
        IntPtr list = windows.Open(2000, 2000, 640, 450, inset: 0);
        var park = new DialogBesidePanel(windows, () => list);

        windows.Close(list);
        park.KeepInFront(dialog);

        Assert.Single(windows.RaisedWith);
        Assert.Equal(IntPtr.Zero, windows.RaisedWith[0].Below);
    }

    [Fact]
    public void MoveThatDoesNotLand_ReturnsFalse_AndLeavesTheWindow()
    {
        // SetWindowPos can return true while the dialog stays put. The
        // read-back is the result, so the panel stays hidden instead of
        // covering the file window.
        var windows = new FakeWindows { IgnoreMoves = true };
        IntPtr dialog = windows.Open(0, 0, 947, 840, inset: 0);
        var park = new DialogBesidePanel(windows);

        Assert.False(park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1));

        Assert.Equal(0, windows.Window(dialog).Left);
        Assert.Equal(0, windows.Window(dialog).Top);
    }

    [Fact]
    public void SettleTick_AlreadyAtGap_IsSilentNoOp()
    {
        var windows = new FakeWindows();
        IntPtr dialog = windows.Open(100, 80, 480, 320, inset: 0);
        var park = new DialogBesidePanel(windows);
        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
        Assert.Equal(1, windows.MoveCount(dialog));
    }

    private sealed class FakeWindows : DialogBesidePanel.IDialogWindow
    {
        private readonly Dictionary<IntPtr, Box> _boxes = new();
        private int _next = 1;

        public bool FailNextMove { get; set; }

        public bool FailAllMoves { get; set; }

        /// <summary>
        /// SetWindowPos reports success and the rect does not change.
        /// </summary>
        public bool IgnoreMoves { get; set; }

        public bool UserDragging { get; set; }

        public bool IsUserDragging() => UserDragging;

        public int Raised { get; private set; }

        public int Released { get; private set; }

        /// <summary>Every (dialog, below) pair the park handed to the window.</summary>
        public List<(IntPtr Dialog, IntPtr Below)> RaisedWith { get; } = new();

        public void KeepInFront(IntPtr dialog, IntPtr below)
        {
            Raised++;
            RaisedWith.Add((dialog, below));
        }

        public void ReleaseFront(IntPtr dialog) => Released++;

        public IntPtr Open(int left, int top, int width, int height, int inset)
        {
            var hwnd = new IntPtr(_next++);
            _boxes[hwnd] = new Box
            {
                Left = left,
                Top = top,
                Width = width,
                Height = height,
                Inset = inset,
            };
            return hwnd;
        }

        public void Drag(IntPtr dialog, int left, int top)
        {
            Box box = _boxes[dialog];
            box.Left = left;
            box.Top = top;
        }

        public void Resize(IntPtr dialog, int width, int height)
        {
            Box box = _boxes[dialog];
            box.Width = width;
            box.Height = height;
        }

        public void Close(IntPtr dialog) => _boxes.Remove(dialog);

        public NativeMethods.RECT Window(IntPtr dialog)
        {
            Box box = _boxes[dialog];
            return new NativeMethods.RECT
            {
                Left = box.Left,
                Top = box.Top,
                Right = box.Left + box.Width,
                Bottom = box.Top + box.Height,
            };
        }

        public int Width(IntPtr dialog) => _boxes[dialog].Width;

        public int Height(IntPtr dialog) => _boxes[dialog].Height;

        public int MoveCount(IntPtr dialog) => _boxes[dialog].Moves;

        public bool IsAlive(IntPtr dialog) => _boxes.ContainsKey(dialog);

        public bool TryRead(IntPtr dialog, out NativeMethods.RECT window, out NativeMethods.RECT visible)
        {
            window = default;
            visible = default;
            if (!_boxes.TryGetValue(dialog, out Box? box))
                return false;
            window = Rect(box.Left, box.Top, box.Width, box.Height);
            visible = Rect(box.Left + box.Inset, box.Top + box.Inset, box.Width - (2 * box.Inset), box.Height - (2 * box.Inset));
            return true;
        }

        public bool TryMove(IntPtr dialog, int x, int y, int width, int height)
        {
            if (FailAllMoves)
                return false;
            if (IgnoreMoves)
                return true;
            if (FailNextMove)
            {
                FailNextMove = false;
                return false;
            }

            if (!_boxes.TryGetValue(dialog, out Box? box))
                return false;
            box.Left = x;
            box.Top = y;
            box.Width = width;
            box.Height = height;
            box.Moves++;
            return true;
        }

        public bool HasParkMark(IntPtr dialog) =>
            _boxes.TryGetValue(dialog, out Box? box) && box.Marked;

        public bool TryMarkParked(IntPtr dialog)
        {
            if (!_boxes.TryGetValue(dialog, out Box? box))
                return false;
            box.Marked = true;
            return true;
        }

        public void ClearParkMark(IntPtr dialog)
        {
            if (_boxes.TryGetValue(dialog, out Box? box))
                box.Marked = false;
        }

        private static NativeMethods.RECT Rect(int left, int top, int width, int height) => new()
        {
            Left = left,
            Top = top,
            Right = left + width,
            Bottom = top + height,
        };

        private sealed class Box
        {
            public int Left;
            public int Top;
            public int Width;
            public int Height;
            public int Inset;
            public int Moves;
            public bool Marked;
        }
    }
}

/// <summary>
/// The DWM sanity gate: a plausible frame (inside the window plus the
/// invisible border) is kept; a virtualized/hosted frame far outside the
/// window rect falls back to the window rect so the placer never computes
/// negative insets and garbage moves. No app names — pure rect geometry.
/// </summary>
public sealed class DialogFrameSanityTests
{
    private static NativeMethods.RECT Rect(int left, int top, int right, int bottom) => new()
    {
        Left = left,
        Top = top,
        Right = right,
        Bottom = bottom,
    };

    [Fact]
    public void NormalFrame_InsideWindow_KeepsTheFrame()
    {
        var window = Rect(0, 0, 812, 546);
        var frame = Rect(8, 8, 804, 538);

        var resolved = DialogBesidePanel.DialogFrameSanity.CoerceVisibleFrame(window, frame);

        Assert.Equal(frame, resolved);
    }

    [Fact]
    public void VirtualizedFrame_FarOutside_FallsBackToWindow()
    {
        // Live UpNote shape: GetWindowRect 0,0,812,546 while DWM reports
        // 9,0,1209,810 (~1.5x). Trusting it gave insets of -397 and a
        // 279px-wide move.
        var window = Rect(0, 0, 812, 546);
        var frame = Rect(9, 0, 1209, 810);

        var resolved = DialogBesidePanel.DialogFrameSanity.CoerceVisibleFrame(window, frame);

        Assert.Equal(window, resolved);
    }

    [Fact]
    public void EmptyFrame_FallsBackToWindow()
    {
        var window = Rect(0, 0, 812, 546);

        var resolved = DialogBesidePanel.DialogFrameSanity.CoerceVisibleFrame(window, default);

        Assert.Equal(window, resolved);
    }

    [Fact]
    public void SmallOutset_WithinTolerance_KeepsTheFrame()
    {
        var window = Rect(100, 100, 900, 600);
        var frame = Rect(80, 80, 920, 620);

        var resolved = DialogBesidePanel.DialogFrameSanity.CoerceVisibleFrame(window, frame);

        Assert.Equal(frame, resolved);
    }

    [Fact]
    public void LargeOutset_BeyondTolerance_FallsBackToWindow()
    {
        var window = Rect(100, 100, 900, 600);
        var frame = Rect(60, 60, 940, 640);

        var resolved = DialogBesidePanel.DialogFrameSanity.CoerceVisibleFrame(window, frame);

        Assert.Equal(window, resolved);
    }
}

/// <summary>
/// The real window path: a drag survives a second park, and turning the
/// panel off puts every window back. Screen scaling is not asserted here;
/// the stand-in tests own the 5 DIP figure.
/// </summary>
public sealed class DialogBesidePanelRealWindowTests : IDisposable
{
    private readonly List<IntPtr> _windows = new();

    public void Dispose()
    {
        foreach (IntPtr hwnd in _windows)
        {
            if (NativeMethods.IsWindow(hwnd))
                DestroyWindow(hwnd);
        }
    }

    [Fact]
    public void SecondPlace_AfterADrag_LeavesTheRealWindowThere()
    {
        IntPtr dialog = OpenAt(100, 80, 480, 320);
        var park = new DialogBesidePanel();
        park.Place(dialog, 448, 0, 0, 1920, 1080, 1);
        NativeMethods.RECT dragged = DragTo(dialog, 1200, 160);

        park.Place(dialog, 448, 0, 0, 1920, 1080, 1);

        AssertSameWindow(dragged, dialog);
    }

    [Fact]
    public void TwoRealWindows_SecondMoves_FirstDragStays_RestorePutsBothBack()
    {
        IntPtr first = OpenAt(100, 80, 480, 320);
        IntPtr second = OpenAt(300, 200, 480, 320);
        Assert.True(NativeMethods.GetWindowRect(first, out NativeMethods.RECT firstOpened));
        Assert.True(NativeMethods.GetWindowRect(second, out NativeMethods.RECT secondOpened));
        var park = new DialogBesidePanel();
        park.Place(first, 448, 0, 0, 1920, 1080, 1);
        NativeMethods.RECT dragged = DragTo(first, 1200, 160);

        park.Place(second, 448, 0, 0, 1920, 1080, 1);
        park.Place(first, 500, 0, 0, 1920, 1080, 1);

        AssertSameWindow(dragged, first);
        Assert.True(NativeMethods.GetWindowRect(second, out NativeMethods.RECT secondNow));
        Assert.NotEqual(secondOpened.Left, secondNow.Left);

        park.Restore();

        AssertSameWindow(firstOpened, first);
        AssertSameWindow(secondOpened, second);
    }

    [Fact]
    public void ClearedMark_ParksTheRealWindowAgain()
    {
        IntPtr dialog = OpenAt(100, 80, 480, 320);
        var park = new DialogBesidePanel();
        park.Place(dialog, 448, 0, 0, 1920, 1080, 1);
        NativeMethods.RECT dragged = DragTo(dialog, 1200, 160);
        NativeMethods.RemoveProp(dialog, DialogBesidePanel.ParkMarkName);

        park.Place(dialog, 448, 0, 0, 1920, 1080, 1);

        Assert.True(NativeMethods.GetWindowRect(dialog, out NativeMethods.RECT moved));
        Assert.NotEqual(dragged.Left, moved.Left);
        DragTo(dialog, 700, 90);
        park.Restore();
        AssertSameWindow(dragged, dialog);
    }

    private IntPtr OpenAt(int x, int y, int width, int height)
    {
        IntPtr hwnd = CreateWindowExW(
            0x08000000 | 0x00000080,
            "Static",
            "SwiftLocate.DialogBeside.Test",
            unchecked((int)0x80000000),
            x, y, width, height,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, hwnd);
        _windows.Add(hwnd);
        return hwnd;
    }

    private static NativeMethods.RECT DragTo(IntPtr hwnd, int x, int y)
    {
        Assert.True(NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT current));
        int width = current.Right - current.Left;
        int height = current.Bottom - current.Top;
        Assert.True(NativeMethods.SetWindowPos(
            hwnd, IntPtr.Zero, x, y, width, height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE));
        Assert.True(NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT dragged));
        return dragged;
    }

    private static void AssertSameWindow(NativeMethods.RECT expected, IntPtr hwnd)
    {
        Assert.True(NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT actual));
        Assert.Equal(expected.Left, actual.Left);
        Assert.Equal(expected.Top, actual.Top);
        Assert.Equal(expected.Right, actual.Right);
        Assert.Equal(expected.Bottom, actual.Bottom);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateWindowExW")]
    private static extern IntPtr CreateWindowExW(
        int dwExStyle, string lpClassName, string lpWindowName, int dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);
}
