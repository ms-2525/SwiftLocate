using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single owner of Shell-COM session-window lookup ("which Explorer window
/// owns this HWND"). The former navigate-existing, selection-mirror and
/// folder-resolve call sites each carried an identical
/// ProgID → Windows() → HWND-match → release enumeration; that triplicated
/// fork is consolidated here. Callers supply only what to do with the
/// matched window; activation, enumeration, matching and COM release live
/// here exactly once (the old folder-resolve copy even leaked its
/// shell/windows references — this release path covers all callers).
/// STA-only like all Shell COM; never call from a hook thread.
/// </summary>
public static class ShellWindowLocator
{
    private const string ShellProgId = "Shell.Application";

    /// <summary>
    /// Invokes <paramref name="onMatch"/> with the Shell window whose HWND
    /// equals <paramref name="hwnd"/>. Returns <paramref name="noMatch"/>
    /// when there is no match or anything fails (fail-closed, never throws).
    /// <paramref name="continueOnWindowError"/> preserves the old
    /// folder-resolve contract (a throwing window is skipped and enumeration
    /// continues); navigate/mirror abort on the first window error instead.
    /// The matched window is released after the callback returns — the
    /// callback must not hold it.
    /// </summary>
    public static T UseSessionWindow<T>(
        IntPtr hwnd, Func<dynamic, T> onMatch, T noMatch,
        bool continueOnWindowError = false)
    {
        if (hwnd == IntPtr.Zero || onMatch is null)
            return noMatch;

        try
        {
            var shellType = Type.GetTypeFromProgID(ShellProgId);
            if (shellType is null) return noMatch;

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic windows = shell.Windows();
                try
                {
                    for (int i = 0; i < windows.Count; i++)
                    {
                        dynamic window = windows.Item(i);
                        try
                        {
                            long shellHwnd = Convert.ToInt64(window.HWND);
                            if ((IntPtr)shellHwnd != hwnd)
                                continue;

                            return onMatch(window);
                        }
                        catch
                        {
                            // Window-level failure: skip it (resolve) or
                            // fail the operation (navigate/mirror).
                            if (continueOnWindowError)
                                continue;
                            return noMatch;
                        }
                        finally
                        {
                            try { Marshal.FinalReleaseComObject(window); } catch { }
                        }
                    }
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(windows); } catch { }
                }
            }
            finally
            {
                try { Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }
        catch { }

        return noMatch;
    }

    /// <summary>
    /// One-time idle warmup: spins up the Shell.Application COM server and
    /// enumerates once so the FIRST keystroke's folder resolution does not
    /// pay COM-server startup (hundreds of ms, log-proven on the first
    /// session's critical path). Read-only, releases everything, never
    /// throws. STA-only like all callers; invoked from the controller's
    /// ApplicationIdle warmup, never from a hook thread.
    /// </summary>
    public static void Warmup()
    {
        try
        {
            var shellType = Type.GetTypeFromProgID(ShellProgId);
            if (shellType is null) return;

            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic windows = shell.Windows();
                try
                {
                    _ = Convert.ToInt32(windows.Count);
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(windows); } catch { }
                }
            }
            finally
            {
                try { Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }
        catch { }
    }
}
