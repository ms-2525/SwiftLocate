using System.Runtime.InteropServices;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// An Open or Save window is parked 5 DIP past the folder panel the first
/// time that window is shown. A later park of the same open window, including
/// after a drag, leaves it alone. A second window is parked on its own first
/// show. Turning the panel off puts each moved window back.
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

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);
        Assert.Equal(100, windows.Window(dialog).Left);

        park.Place(dialog, PanelRight, 0, 0, 1920, 1080, 1);

        Assert.Equal(PanelRight + Gap, windows.Window(dialog).Left);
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

    private sealed class FakeWindows : DialogBesidePanel.IDialogWindow
    {
        private readonly Dictionary<IntPtr, Box> _boxes = new();
        private int _next = 1;

        public bool FailNextMove { get; set; }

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
