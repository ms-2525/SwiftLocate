using System.Threading;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The live foreground root for the hook/panel swallow tests. Windows can
/// briefly report no foreground window when another test in the parallel
/// suite destroys its window and the system has not re-elected one yet;
/// that failed the rebuild gate on a machine state, not a regression
/// (2026-11-17 — same four tests passed alone). Poll for up to two seconds
/// so the tests still prove the swallow whenever a desktop foreground
/// exists at all.
/// </summary>
internal static class TestForeground
{
    public static IntPtr Root(int timeoutMs = 2000)
    {
        long deadline = Environment.TickCount64 + timeoutMs;
        do
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground != IntPtr.Zero)
                return NativeMethods.GetRootWindow(foreground);
            Thread.Sleep(10);
        }
        while (Environment.TickCount64 < deadline);
        return IntPtr.Zero;
    }
}
