using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// A current Windows Save dialog does not use combo 1136. The search must
/// still read the type the owner is saving as. Open keeps its own box.
/// </summary>
public sealed class SaveFileTypeBoxTests
{
    [Fact]
    public void Save_ReadsTheExtensionBeingSaved_OpenStillReadsItsOwnBox()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                string save = Read(save: true, "Excel workbook (*.xlsx)|*.xlsx|All files (*.*)|*.*", "SwiftLocateSaveXlsx");
                string all = Read(save: true, "All files (*.*)|*.*|Excel workbook (*.xlsx)|*.xlsx", "SwiftLocateSaveAll");
                string open = Read(save: false, "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*", "SwiftLocateOpenPdf");

                var xlsx = DialogFileTypeFilter.Parse(save);
                Assert.Contains("(*.xlsx)", save, StringComparison.Ordinal);
                Assert.Equal("<ext:xlsx|folder:>", xlsx.QueryGroup);
                Assert.True(xlsx.Allows("Budget.xlsx", false));
                Assert.False(xlsx.Allows("Budget.txt", false));
                Assert.True(xlsx.Allows("Papers", true));

                Assert.Contains("(*.*)", all, StringComparison.Ordinal);
                Assert.False(DialogFileTypeFilter.Parse(all).Restricts);

                var pdf = DialogFileTypeFilter.Parse(open);
                Assert.Contains("(*.pdf)", open, StringComparison.Ordinal);
                Assert.Equal("<ext:pdf|folder:>", pdf.QueryGroup);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The Save dialog did not close.");
        if (error is not null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }

    private static string Read(bool save, string filter, string title)
    {
        System.Windows.Forms.FileDialog dialog = save
            ? new System.Windows.Forms.SaveFileDialog { OverwritePrompt = false }
            : new System.Windows.Forms.OpenFileDialog();
        dialog.Filter = filter;
        dialog.FilterIndex = 1;
        dialog.FileName = "Budget";
        dialog.Title = title;

        string caption = string.Empty;
        string dump = string.Empty;
        bool found = false;
        var timer = new System.Windows.Forms.Timer { Interval = 50 };
        int ticks = 0;
        timer.Tick += (_, _) =>
        {
            ticks++;
            IntPtr hwnd = Find(title);
            if (hwnd != IntPtr.Zero)
            {
                string read = DialogFileType.ReadCaption(hwnd);
                if (DialogFileType.IsTypeCaption(read))
                {
                    timer.Stop();
                    caption = read;
                    found = true;
                    PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                dump = read + " | " + Describe(hwnd);
            }
            if (ticks > 100)
            {
                timer.Stop();
                if (hwnd != IntPtr.Zero)
                    PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
            }
        };
        timer.Start();
        try
        {
            dialog.ShowDialog();
        }
        finally
        {
            timer.Stop();
            timer.Dispose();
            IntPtr leftover = Find(title);
            if (leftover != IntPtr.Zero)
                PostMessage(leftover, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
        Assert.True(found, "The " + title + " dialog had no type caption. Saw: " + dump);
        return caption;
    }

    private static string Describe(IntPtr dialog)
    {
        var lines = new StringBuilder();
        NativeMethods.EnumChildWindows(dialog, (hwnd, _) =>
        {
            string cls = ClassOf(hwnd);
            if (cls is not ("ComboBox" or "ComboBoxEx32" or "Edit"))
                return true;
            int id = NativeMethods.GetDlgCtrlID(hwnd);
            lines.Append("id=").Append(id).Append(' ').Append(cls).Append(" [").Append(TextOf(hwnd)).Append("] ");
            return true;
        }, IntPtr.Zero);
        return lines.ToString();
    }

    private static IntPtr Find(string title)
    {
        uint pid = (uint)Environment.ProcessId;
        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out uint owner);
            if (owner != pid || ClassOf(hwnd) != "#32770")
                return true;
            if (!string.Equals(TextOf(hwnd), title, StringComparison.Ordinal))
                return true;
            found = hwnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var text = new StringBuilder(64);
        return GetClassName(hwnd, text, text.Capacity) > 0 ? text.ToString() : string.Empty;
    }

    private static string TextOf(IntPtr hwnd)
    {
        var text = new StringBuilder(256);
        return NativeMethods.SendMessageText(hwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text) > 0
            ? text.ToString()
            : string.Empty;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
}
