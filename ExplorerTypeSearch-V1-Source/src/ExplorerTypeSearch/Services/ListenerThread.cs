using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The thread the keyboard listener is installed on. A low-level hook's
/// callback runs on the thread that installed it, and Windows removes the
/// hook when that callback is late. Keeping this thread off the screen
/// thread means a busy window cannot drop the listener. Work posted here
/// runs between keys. Never throws out of the loop.
/// </summary>
public sealed class ListenerThread : IDisposable
{
    private const int WmWork = 0x8001;

    private readonly ConcurrentQueue<Action> _work = new();
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private uint _threadId;
    private volatile bool _disposed;
    private Exception? _startError;

    public ListenerThread()
    {
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "SwiftLocate.Listener",
        };
        _thread.SetApartmentState(ApartmentState.STA);
    }

    public void Start()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(ListenerThread));
        if ((_thread.ThreadState & ThreadState.Unstarted) != 0)
            _thread.Start();
        if (!_ready.Wait(TimeSpan.FromSeconds(3)))
            throw new TimeoutException("The keyboard listener thread did not start.");
        if (_startError is not null)
            ExceptionDispatchInfo.Capture(_startError).Throw();
    }

    public void Post(Action work)
    {
        if (work is null)
            throw new ArgumentNullException(nameof(work));
        if (_disposed)
            return;
        _work.Enqueue(work);
        if (_threadId != 0)
            Native.PostThreadMessage(_threadId, WmWork, IntPtr.Zero, IntPtr.Zero);
    }

    public void Invoke(Action work)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(ListenerThread));
        Exception? error = null;
        using var done = new ManualResetEventSlim(false);
        Post(() =>
        {
            try { work(); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        if (!done.Wait(TimeSpan.FromSeconds(3)))
            throw new TimeoutException("The keyboard listener did not answer.");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        bool started = (_thread.ThreadState & ThreadState.Unstarted) == 0;
        if (started && _threadId == 0)
            _ready.Wait(TimeSpan.FromSeconds(1));
        if (_threadId != 0)
            Native.PostThreadMessage(_threadId, Native.WmQuit, IntPtr.Zero, IntPtr.Zero);
        if (started && _thread.IsAlive)
            _thread.Join(TimeSpan.FromSeconds(3));
        _ready.Dispose();
    }

    private void Run()
    {
        try
        {
            // Peek creates this thread's message queue. PostThreadMessage
            // fails until that queue exists, so it must happen before Start
            // returns and any caller posts work.
            Native.PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            _threadId = Native.GetCurrentThreadId();
        }
        catch (Exception ex)
        {
            _startError = ex;
            _ready.Set();
            return;
        }

        _ready.Set();
        int result;
        while ((result = Native.GetMessage(out Native.Msg msg, IntPtr.Zero, 0, 0)) != 0)
        {
            if (result < 0)
                continue;
            if (msg.message == WmWork)
                Drain();
            else
            {
                Native.TranslateMessage(ref msg);
                Native.DispatchMessage(ref msg);
            }
        }
        Drain();
    }

    private void Drain()
    {
        while (_work.TryDequeue(out Action? work))
        {
            try { work(); }
            catch (Exception ex)
            {
                try { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
                catch { }
            }
        }
    }

    private static class Native
    {
        public const int WmQuit = 0x0012;

        [StructLayout(LayoutKind.Sequential)]
        public struct Msg
        {
            public IntPtr hwnd;
            public int message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int x;
            public int y;
        }

        [DllImport("user32.dll")]
        public static extern bool PeekMessage(out Msg lpMsg, IntPtr hWnd, uint min, uint max, uint remove);

        [DllImport("user32.dll")]
        public static extern int GetMessage(out Msg lpMsg, IntPtr hWnd, uint min, uint max);

        [DllImport("user32.dll")]
        public static extern bool TranslateMessage(ref Msg lpMsg);

        [DllImport("user32.dll")]
        public static extern IntPtr DispatchMessage(ref Msg lpMsg);

        [DllImport("user32.dll")]
        public static extern bool PostThreadMessage(uint idThread, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();
    }
}
