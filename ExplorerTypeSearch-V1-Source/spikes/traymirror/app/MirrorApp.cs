using System.Runtime.InteropServices;

namespace TrayMirror;

/// <summary>
/// The whole app: one borderless topmost window per secondary monitor, each
/// showing a live DWM thumbnail of the primary tray strip. The process draws
/// nothing and polls nothing; DWM composites, and Windows messages drive every
/// rebuild.
/// </summary>
internal static class MirrorApp
{
    private const string WindowClass = "TrayMirrorSpikeWindow";
    private const int SW_SHOWNOACTIVATE = 4;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    private sealed record Mirror(IntPtr Hwnd, IntPtr Thumbnail);

    private static readonly List<Mirror> Mirrors = new();
    private static Native.WndProc? _wndProc;
    private static IntPtr _taskbar;
    private static IntPtr _messageWindow;
    private static bool _iconAdded;
    private static uint _taskbarCreated;
    private static bool _demo;

    public static int Run(string[] args)
    {
        _demo = args.Contains("--demo");
        using var mutex = new Mutex(true, "TrayMirror.Spike.Instance", out bool first);
        if (!first)
        {
            Console.WriteLine("traymirror is already running.");
            return 0;
        }
        _ = Native.CoInitializeEx(IntPtr.Zero, 2);
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        if (!RegisterClass())
            return 3;
        _messageWindow = Native.CreateWindowEx(0, WindowClass, "traymirror-message", Native.WS_POPUP,
            0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
        if (_messageWindow == IntPtr.Zero)
            return 4;
        if (!Rebuild())
        {
            Console.WriteLine("No tray found (is Explorer running?).");
            return 2;
        }
        AddIcon();
        if (args.Contains("--check"))
        {
            IntPtr taskbar = Native.FindWindow("Shell_TrayWnd", null);
            Native.GetWindowRect(taskbar, out Native.RECT tb);
            _ = TrayBounds.TryRead(taskbar, out int left, out int right);
            Rect crop = Geometry.Crop(new Rect(tb.Left, tb.Top, tb.Right, tb.Bottom), left, right);
            Console.WriteLine($"check: crop {crop.Width}x{crop.Height} at {crop.Left},{crop.Top}; mirrors {Mirrors.Count}");
            RemoveIcon();
            foreach (Mirror mirror in Mirrors)
            {
                if (mirror.Thumbnail != IntPtr.Zero)
                    _ = Native.DwmUnregisterThumbnail(mirror.Thumbnail);
                _ = Native.DestroyWindow(mirror.Hwnd);
            }
            return Mirrors.Count > 0 ? 0 : 1;
        }
        Console.WriteLine(_demo
            ? $"demo mirror {Mirrors.Count} window(s); right-click its tray icon - or the strip - and choose Exit"
            : $"{Mirrors.Count} mirror window(s); right-click its tray icon - or the strip - and choose Exit");
        while (Native.GetMessage(out Native.MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            Native.TranslateMessage(ref msg);
            Native.DispatchMessage(ref msg);
        }
        RemoveIcon();
        return 0;
    }

    /// <summary>Its own tray icon: the only way to stop the mirror, since it has no window chrome.</summary>
    private static void AddIcon()
    {
        if (_iconAdded || _messageWindow == IntPtr.Zero)
            return;
        var data = new Native.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
            hWnd = _messageWindow,
            uID = 1,
            uFlags = Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP,
            uCallbackMessage = Native.WM_TRAY,
            hIcon = Native.LoadIcon(IntPtr.Zero, Native.IDI_APPLICATION),
            szTip = "traymirror - right-click, Exit",
        };
        _iconAdded = Native.Shell_NotifyIcon(Native.NIM_ADD, ref data);
        Console.WriteLine(_iconAdded
            ? "tray icon added (Windows may park it in the hidden-icons overflow)"
            : "tray icon could not be added; right-click the strip for Exit");
    }

    private static void RemoveIcon()
    {
        if (!_iconAdded)
            return;
        var data = new Native.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
            hWnd = _messageWindow,
            uID = 1,
        };
        _ = Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
        _iconAdded = false;
    }

    private static void ShowMenu(IntPtr owner)
    {
        _ = Native.SetForegroundWindow(owner);
        Native.GetCursorPos(out Native.POINT point);
        IntPtr menu = Native.CreatePopupMenu();
        _ = Native.AppendMenu(menu, Native.MF_STRING, (UIntPtr)1, "Exit");
        int choice = Native.TrackPopupMenu(menu, Native.TPM_RIGHTBUTTON | Native.TPM_RETURNCMD,
            point.X, point.Y, 0, owner, IntPtr.Zero);
        _ = Native.DestroyMenu(menu);
        _ = Native.PostMessage(owner, Native.WM_NULL, IntPtr.Zero, IntPtr.Zero);
        if (choice == 1)
            Native.PostQuitMessage(0);
    }

    private static bool Rebuild()
    {
        foreach (Mirror mirror in Mirrors)
        {
            if (mirror.Thumbnail != IntPtr.Zero)
                _ = Native.DwmUnregisterThumbnail(mirror.Thumbnail);
            if (mirror.Hwnd != IntPtr.Zero)
                _ = Native.DestroyWindow(mirror.Hwnd);
        }
        Mirrors.Clear();

        _taskbar = Native.FindWindow("Shell_TrayWnd", null);
        if (_taskbar == IntPtr.Zero)
            return false;
        Native.GetWindowRect(_taskbar, out Native.RECT tb);
        var taskbarRect = new Rect(tb.Left, tb.Top, tb.Right, tb.Bottom);
        if (!TrayBounds.TryRead(_taskbar, out int stripLeft, out int stripRight))
            return false;
        Rect crop = Geometry.Crop(taskbarRect, stripLeft, stripRight);
        if (crop.Width < 8 || crop.Height < 8)
            return false;

        IntPtr primary = Native.MonitorFromWindow(_taskbar, MONITOR_DEFAULTTONEAREST);
        var secondaries = new List<IntPtr>();
        _ = Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            if (monitor != primary)
                secondaries.Add(monitor);
            return true;
        }, IntPtr.Zero);

        if (_demo || secondaries.Count == 0)
        {
            Native.MONITORINFO info = MonitorInfo(primary);
            int x = (info.rcMonitor.Left + info.rcMonitor.Right - crop.Width) / 2;
            int y = (info.rcMonitor.Top + info.rcMonitor.Bottom - crop.Height) / 2;
            Add(new Rect(x, y, x + crop.Width, y + crop.Height), crop);
            return Mirrors.Count > 0;
        }

        foreach (IntPtr monitor in secondaries)
            PlaceOn(monitor, crop);
        return Mirrors.Count > 0;
    }

    private static void PlaceOn(IntPtr monitor, Rect crop)
    {
        Native.MONITORINFO info = MonitorInfo(monitor);
        IntPtr bar = IntPtr.Zero;
        foreach (IntPtr candidate in TrayBounds.Taskbars())
        {
            if (Native.MonitorFromWindow(candidate, MONITOR_DEFAULTTONEAREST) == monitor)
            {
                bar = candidate;
                break;
            }
        }
        Rect dest;
        if (bar != IntPtr.Zero)
        {
            Native.GetWindowRect(bar, out Native.RECT br);
            var barRect = new Rect(br.Left, br.Top, br.Right, br.Bottom);
            int clockLeft = TrayBounds.TryRead(bar, out _, out int secondaryClock) ? secondaryClock : barRect.Right;
            dest = Geometry.Destination(barRect, clockLeft, crop.Width);
        }
        else
        {
            // No secondary taskbar: float at the work area's bottom-right.
            Rect work = new(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right, info.rcWork.Bottom);
            dest = new Rect(work.Right - crop.Width, work.Bottom - crop.Height, work.Right, work.Bottom);
        }
        Add(dest, crop);
    }

    private static void Add(Rect dest, Rect crop)
    {
        IntPtr hwnd = Native.CreateWindowEx(
            Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST | Native.WS_EX_NOACTIVATE,
            WindowClass, "traymirror", Native.WS_POPUP,
            dest.Left, dest.Top, dest.Width, dest.Height,
            IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
        if (hwnd == IntPtr.Zero)
        {
            Console.WriteLine("CreateWindowEx failed.");
            return;
        }
        _ = Native.ShowWindow(hwnd, SW_SHOWNOACTIVATE);
        if (Native.DwmRegisterThumbnail(hwnd, _taskbar, out IntPtr thumbnail) != 0)
        {
            Console.WriteLine("DwmRegisterThumbnail failed.");
            _ = Native.DestroyWindow(hwnd);
            return;
        }
        var props = new Native.DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = Native.DWM_TNP_RECTSOURCE | Native.DWM_TNP_RECTDESTINATION |
                      Native.DWM_TNP_OPACITY | Native.DWM_TNP_VISIBLE,
            rcSource = new Native.RECT { Left = crop.Left, Top = crop.Top, Right = crop.Right, Bottom = crop.Bottom },
            rcDestination = new Native.RECT { Left = 0, Top = 0, Right = dest.Width, Bottom = dest.Height },
            opacity = 255,
            fVisible = true,
        };
        if (Native.DwmUpdateThumbnailProperties(thumbnail, ref props) != 0)
        {
            Console.WriteLine("DwmUpdateThumbnailProperties failed.");
            _ = Native.DwmUnregisterThumbnail(thumbnail);
            _ = Native.DestroyWindow(hwnd);
            return;
        }
        Mirrors.Add(new Mirror(hwnd, thumbnail));
    }

    private static Native.MONITORINFO MonitorInfo(IntPtr monitor)
    {
        var info = new Native.MONITORINFO { cbSize = Marshal.SizeOf<Native.MONITORINFO>() };
        _ = Native.GetMonitorInfo(monitor, ref info);
        return info;
    }

    private static bool RegisterClass()
    {
        _wndProc = WndProc;
        var wc = new Native.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = Native.GetModuleHandle(null),
            lpszClassName = WindowClass,
        };
        return Native.RegisterClassEx(ref wc) != 0 ||
               Marshal.GetLastWin32Error() == Native.ERROR_CLASS_ALREADY_EXISTS;
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam)
    {
        if ((_taskbarCreated != 0 && msg == (int)_taskbarCreated) || msg == Native.WM_DISPLAYCHANGE)
        {
            _iconAdded = false; // Explorer restarts forget the icon with it
            _ = Rebuild();
            AddIcon();
            return IntPtr.Zero;
        }
        if (msg == Native.WM_TRAY)
        {
            if ((int)lParam == Native.WM_RBUTTONUP || (int)lParam == Native.WM_CONTEXTMENU)
                ShowMenu(hwnd);
            return IntPtr.Zero;
        }
        if (msg == Native.WM_RBUTTONUP)
        {
            ShowMenu(hwnd);
            return IntPtr.Zero;
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }
}
