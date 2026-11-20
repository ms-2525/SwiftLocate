using System.Text;

namespace TrayMirror;

/// <summary>
/// Diagnostic dump of the taskbar window tree and rectangles on this machine.
/// Run with <c>--probe</c>; it is how the crop rule is based on measured
/// boundaries instead of guesses.
/// </summary>
internal static class Probe
{
    public static void Run()
    {
        var sb = new StringBuilder();
        int monitors = Native.GetSystemMetricsSafe();
        sb.AppendLine($"monitors: {monitors}");
        Native.EnumWindows((hwnd, _) =>
        {
            string cls = Native.ClassName(hwnd);
            if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
            {
                sb.AppendLine($"=== {cls} ===");
                Dump(sb, hwnd, 0);
                Console.Write(sb.ToString());
                sb.Clear();
                UiaProbe.Dump(hwnd);
            }
            return true;
        }, IntPtr.Zero);
        Console.Write(sb.ToString());
    }

    private static void Dump(StringBuilder sb, IntPtr hwnd, int depth)
    {
        Native.GetWindowRect(hwnd, out Native.RECT r);
        sb.Append(' ', depth * 2)
          .Append(Native.ClassName(hwnd))
          .Append(" [").Append(r.Left).Append(',').Append(r.Top).Append(' ')
          .Append(r.Right - r.Left).Append('x').Append(r.Bottom - r.Top).Append(']')
          .Append(Native.IsWindowVisible(hwnd) ? " vis" : " hidden")
          .AppendLine();
        Native.EnumChildWindows(hwnd, (child, _) => { Dump(sb, child, depth + 1); return true; }, IntPtr.Zero);
    }
}
