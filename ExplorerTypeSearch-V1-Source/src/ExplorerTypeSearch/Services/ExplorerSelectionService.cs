using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

public static class ExplorerSelectionService
{
    /// <summary>
    /// Navigates the EXISTING Explorer session window to a folder (TDD §13:
    /// prefer the existing window, avoid duplicates, preserve context).
    /// Returns false when the window is gone or COM navigation fails —
    /// callers fall back to <see cref="OpenPath"/>. Must run on an STA thread
    /// (the WPF dispatcher qualifies); never call from the hook thread.
    /// </summary>
    public static bool TryNavigateExistingWindow(IntPtr explorerHwnd, string folderPath)
    {
        if (explorerHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return false;

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return false;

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
                            if ((IntPtr)shellHwnd != explorerHwnd)
                                continue;

                            window.Navigate(folderPath);
                            return true;
                        }
                        catch { return false; }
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

        return false;
    }

    /// <summary>
    /// Mirrors one result into Explorer's NATIVE selection in the SAME
    /// window (no new window, no activation): the popup and Explorer share
    /// one selection, Listary-style. Best-effort: returns false (never
    /// throws) when the window is gone, the item vanished, or COM fails —
    /// the popup stays authoritative either way. Must run on an STA thread
    /// (the WPF dispatcher qualifies); never call from the hook thread.
    /// Mechanism (verified live 2026-09-10): Shell FolderView
    /// <c>SelectItem(ParseName(name), SELECT|DESELECTOTHERS|ENSUREVISIBLE|
    /// FOCUSED)</c> — exclusive select + focus + scroll into view, no
    /// virtualization pitfalls (data-level, not UIA-level).
    /// </summary>
    public static bool TrySyncSelection(IntPtr explorerHwnd, string fullPath)
    {
        if (explorerHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(fullPath))
            return false;

        string name = Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(name))
            return false;
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
            return false;

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return false;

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
                            if ((IntPtr)shellHwnd != explorerHwnd)
                                continue;

                            dynamic view = window.Document;
                            dynamic? item = null;
                            try
                            {
                                item = view.Folder.ParseName(name);
                                if (item is null) return false;
                                // SVSI_SELECT(1)|DESELECTOTHERS(4)|ENSUREVISIBLE(8)|FOCUSED(16).
                                view.SelectItem(item, 29);
                                return true;
                            }
                            finally
                            {
                                try { Marshal.FinalReleaseComObject(view); } catch { }
                                try { if (item is not null) Marshal.FinalReleaseComObject(item); } catch { }
                            }
                        }
                        catch { return false; }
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

        return false;
    }

    public static void SelectInExplorer(IntPtr explorerHwnd, string fullPath)
    {
        // Reliable first implementation. It asks Explorer to select the target.
        // The production TDD requires a later refinement to preserve the exact
        // original Explorer window/tab where possible.
        string args = "/select,\"" + fullPath + "\"";
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = args,
            UseShellExecute = true
        });
    }

    public static void OpenPath(string fullPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = fullPath,
            UseShellExecute = true
        });
    }
}

/// <summary>
/// Selection-mirror boundary: best-effort native select of one result in
/// the session window. Production implementation is
/// <see cref="ShellSelectionSync"/> (Shell COM, STA-only); tests substitute
/// a recording fake to prove the orchestrator mirrors after every render
/// and every move — and never on stale/empty renders.
/// </summary>
public interface ISelectionSync
{
    /// <summary>Selects <paramref name="fullPath"/> in <paramref name="hwnd"/>. Never throws.</summary>
    bool TrySelect(IntPtr hwnd, string fullPath);
}

/// <summary>Production <see cref="ISelectionSync"/> over <see cref="ExplorerSelectionService"/>.</summary>
public sealed class ShellSelectionSync : ISelectionSync
{
    public bool TrySelect(IntPtr hwnd, string fullPath) =>
        ExplorerSelectionService.TrySyncSelection(hwnd, fullPath);
}
