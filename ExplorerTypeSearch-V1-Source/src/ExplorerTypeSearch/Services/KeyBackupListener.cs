using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Backup keyboard listener. Windows can remove the main low-level hook
/// and leave its handle looking live. Raw input is a separate channel on
/// the same private thread: a letter the main hook missed still arrives
/// here, so the search list can open. It cannot swallow the letter, so
/// File Explorer may also see it until the main hook is put back.
/// Created and used only on <see cref="ListenerThread"/>.
/// </summary>
public sealed class KeyBackupListener : IDisposable
{
    private const int WmInput = 0x00FF;
    private const int WmTimer = 0x0113;
    private const int RidInput = 0x10000003;
    private const uint RimTypeKeyboard = 1;
    private const uint RidevInputSink = 0x00000100;
    private const uint RidevRemove = 0x00000001;
    private const ushort UsagePageGeneric = 0x01;
    private const ushort UsageKeyboard = 0x06;
    private const int RiKeyBreak = 1;
    private const nint HwndMessage = -3;
    private const int TimerId = 1;
    private const uint TimerMs = 1000;

    private static readonly string ClassName = "SwiftLocate.KeyBackup";
    private static readonly Native.WndProc ClassProc = Dispatch;
    private static readonly object LiveLock = new();
    private static readonly Dictionary<IntPtr, KeyBackupListener> Live = new();
    private static bool _classRegistered;

    private IntPtr _hwnd;
    private Action<int>? _onKey;
    private Action? _onTick;
    private bool _enabled;

    public bool IsEnabled => _enabled;

    public void Create(Action<int> onKey, Action onTick)
    {
        _onKey = onKey ?? throw new ArgumentNullException(nameof(onKey));
        _onTick = onTick ?? throw new ArgumentNullException(nameof(onTick));
        if (_hwnd != IntPtr.Zero)
            return;

        IntPtr instance = Native.GetModuleHandle(null);
        if (!_classRegistered)
        {
            var cls = new Native.WndClass
            {
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(ClassProc),
                hInstance = instance,
                lpszClassName = ClassName,
            };
            ushort atom = Native.RegisterClass(ref cls);
            if (atom == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != Native.ErrorClassAlreadyExists)
                    throw new System.ComponentModel.Win32Exception(error);
            }
            _classRegistered = true;
        }

        _hwnd = Native.CreateWindowEx(
            0, ClassName, string.Empty, 0,
            0, 0, 0, 0, HwndMessage, IntPtr.Zero, instance, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        lock (LiveLock)
            Live[_hwnd] = this;
        if (Native.SetTimer(_hwnd, TimerId, TimerMs, IntPtr.Zero) == IntPtr.Zero)
        {
            int error = Marshal.GetLastWin32Error();
            lock (LiveLock)
                Live.Remove(_hwnd);
            Native.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
            throw new System.ComponentModel.Win32Exception(error);
        }
    }

    public void Enable()
    {
        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException("Backup listener window is not created.");
        Register(sink: true);
        _enabled = true;
    }

    public void Disable()
    {
        if (_hwnd == IntPtr.Zero || !_enabled)
        {
            _enabled = false;
            return;
        }
        try { Register(sink: false); }
        catch (Exception ex)
        {
            try { AppLogger.Unexpected("key-backup", AppLogger.ErrorCategory(ex)); }
            catch { }
        }
        _enabled = false;
    }

    public void Dispose()
    {
        Disable();
        if (_hwnd != IntPtr.Zero)
        {
            lock (LiveLock)
                Live.Remove(_hwnd);
            try { Native.KillTimer(_hwnd, TimerId); }
            catch (Exception ex) { Log(ex); }
            try { Native.DestroyWindow(_hwnd); }
            catch (Exception ex) { Log(ex); }
            _hwnd = IntPtr.Zero;
        }
        _onKey = null;
        _onTick = null;
    }

    private static void Log(Exception ex)
    {
        try { AppLogger.Unexpected("key-backup", AppLogger.ErrorCategory(ex)); }
        catch { }
    }

    private static IntPtr Dispatch(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        KeyBackupListener? self;
        lock (LiveLock)
            Live.TryGetValue(hwnd, out self);
        if (self is null)
            return Native.DefWindowProc(hwnd, msg, wParam, lParam);
        return self.WndProc(hwnd, msg, wParam, lParam);
    }

    private void Register(bool sink)
    {
        var device = new Native.RawInputDevice
        {
            UsagePage = UsagePageGeneric,
            Usage = UsageKeyboard,
            Flags = sink ? RidevInputSink : RidevRemove,
            Target = sink ? _hwnd : IntPtr.Zero,
        };
        if (!Native.RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Native.RawInputDevice>()))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == WmInput)
                ReadKey(lParam);
            else if (msg == WmTimer && wParam == (IntPtr)TimerId)
                _onTick?.Invoke();
        }
        catch (Exception ex)
        {
            // A bad backup notice must not take the listener thread down.
            try { AppLogger.Unexpected("key-backup", AppLogger.ErrorCategory(ex)); }
            catch { }
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private void ReadKey(IntPtr handle)
    {
        uint size = 0;
        Native.GetRawInputData(handle, RidInput, IntPtr.Zero, ref size, (uint)Marshal.SizeOf<Native.RawInputHeader>());
        if (size == 0 || size > 1024)
            return;
        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            uint got = size;
            if (Native.GetRawInputData(handle, RidInput, buffer, ref got, (uint)Marshal.SizeOf<Native.RawInputHeader>()) == uint.MaxValue)
                return;
            uint type = (uint)Marshal.ReadInt32(buffer);
            if (type != RimTypeKeyboard)
                return;
            int offset = Marshal.SizeOf<Native.RawInputHeader>();
            int flags = Marshal.ReadInt16(buffer, offset + 2);
            int virtualKey = Marshal.ReadInt16(buffer, offset + 6);
            if ((flags & RiKeyBreak) != 0 || virtualKey <= 0)
                return;
            _onKey?.Invoke(virtualKey);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static class Native
    {
        public const int ErrorClassAlreadyExists = 1410;

        public delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WndClass
        {
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string? lpszMenuName;
            public string lpszClassName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RawInputDevice
        {
            public ushort UsagePage;
            public ushort Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RawInputHeader
        {
            public uint Type;
            public uint Size;
            public IntPtr Device;
            public IntPtr WParam;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern ushort RegisterClass(ref WndClass lpWndClass);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowEx(
            int exStyle, string className, string windowName, int style,
            int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        public static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetTimer(IntPtr hwnd, nint id, uint milliseconds, IntPtr proc);

        [DllImport("user32.dll")]
        public static extern bool KillTimer(IntPtr hwnd, nint id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices(
            ref RawInputDevice devices, uint count, uint size);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputData(
            IntPtr raw, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandle(string? module);
    }
}
