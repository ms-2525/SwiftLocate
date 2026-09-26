using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Search Enter writes a path into the address edit. Going up updates the
/// breadcrumb and leaves that edit behind. The next search must follow the
/// breadcrumb.
/// </summary>
[Collection("LiveDialogSerial")]
public sealed class FilePickerNavigateAgainTests
{
    [Fact]
    [Trait("Category", "Live")]
    public void AfterSearchStepsIn_GoingUp_ReadsTheFolderOnScreen()
    {
        string root = Path.Combine(Path.GetTempPath(), "ets-up-" + Guid.NewGuid().ToString("N")[..8]);
        string parent = Path.Combine(root, "Parent");
        string child = Path.Combine(parent, "ChildFolder");
        Directory.CreateDirectory(child);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { Run(parent, child); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The dialog did not close.");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        try { Directory.Delete(root, true); } catch { }
    }

    private static void Run(string parent, string child)
    {
        using var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Title = "SwiftLocateUp",
            InitialDirectory = parent,
            FileName = "Budget",
            Filter = "Text (*.txt)|*.txt",
            OverwritePrompt = false,
        };
        string seen = "";
        var ready = new ManualResetEvent(false);
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        int phase = 0;
        var nav = new FileDialogNavigator();
        var started = Environment.TickCount64;
        timer.Tick += (_, _) =>
        {
            IntPtr hwnd = Find("SwiftLocateUp");
            if (hwnd == IntPtr.Zero)
                return;
            if (phase == 0)
            {
                phase = 1;
                SetForegroundWindow(hwnd);
                ThreadPool.QueueUserWorkItem(_ => nav.TryPlace(hwnd, child, true));
                return;
            }
            string folder = FilePickerFolder.TryRead(hwnd);
            if (phase == 1 && string.Equals(folder, child, StringComparison.OrdinalIgnoreCase))
            {
                phase = 2;
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                keybd_event(0x26, 0, 0, UIntPtr.Zero);
                keybd_event(0x26, 0, 2, UIntPtr.Zero);
                keybd_event(0x12, 0, 2, UIntPtr.Zero);
                return;
            }
            bool timedOut = Environment.TickCount64 - started > 20000;
            if (phase == 2 && (string.Equals(folder, parent, StringComparison.OrdinalIgnoreCase) || timedOut))
            {
                nav.FocusItemsView(hwnd);
                var facts = FilePickerProbe.Observe(hwnd);
                seen = "folder=" + folder
                    + " eligible=" + FilePickerEligibility.IsEligible(facts)
                    + " cls=" + facts.FocusClass
                    + " parent=" + facts.FocusParentClass;
                phase = 3;
                timer.Stop();
                ready.Set();
                PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
            }
        };
        timer.Start();
        try { dialog.ShowDialog(); }
        finally
        {
            timer.Stop();
            timer.Dispose();
            IntPtr leftover = Find("SwiftLocateUp");
            if (leftover != IntPtr.Zero)
                PostMessage(leftover, 0x0010, IntPtr.Zero, IntPtr.Zero);
            ready.Set();
        }
        Assert.Contains("folder=" + parent, seen, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("eligible=True", seen, StringComparison.Ordinal);
    }

    private static IntPtr Find(string title)
    {
        uint pid = (uint)Environment.ProcessId;
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint owner);
            if (owner == pid && ClassOf(hwnd) == "#32770" && TextOf(hwnd) == title)
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var text = new StringBuilder(64);
        return GetClassName(hwnd, text, text.Capacity) > 0 ? text.ToString() : "";
    }

    private static string TextOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return "";
        var text = new StringBuilder(256);
        SendMessage(hwnd, 0x000D, (IntPtr)text.Capacity, text);
        return text.ToString();
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, StringBuilder text);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
