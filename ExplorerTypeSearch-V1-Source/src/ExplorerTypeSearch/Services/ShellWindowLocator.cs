using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ExplorerTypeSearch.Interop;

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
    /// equals <paramref name="hwnd"/>. Win11 Explorer tabs share one frame
    /// HWND and enumerate as one Shell window each — the first match is the
    /// first tab, not the visible one. When several match, the visible tab
    /// is the one whose <c>LocationName</c> matches the frame title (including
    /// Win11's <c>"Name and N more tab(s) - File Explorer"</c>). A title that
    /// shows the full path matches that row's own <c>LocationURL</c> path
    /// with the same suffix rules. The folder path still comes from that
    /// tab's <c>LocationURL</c> (TDD §8.3: never infer the path from the
    /// title). No title match (Mode B: extra
    /// tabs missing from <c>Shell.Windows</c>, or a single-tab path title)
    /// falls back to the first HWND match — same as before, never a guess.
    /// Returns <paramref name="noMatch"/> when there is no match or anything
    /// fails (fail-closed, never throws).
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
                    string title = ReadWindowTitle(hwnd);
                    int fallbackIndex = -1;
                    int chosenIndex = -1;
                    int count = windows.Count;
                    for (int i = 0; i < count; i++)
                    {
                        dynamic window = windows.Item(i);
                        try
                        {
                            long shellHwnd = Convert.ToInt64(window.HWND);
                            if ((IntPtr)shellHwnd != hwnd)
                                continue;

                            if (fallbackIndex < 0)
                                fallbackIndex = i;

                            string locationName = string.Empty;
                            string locationUrl = string.Empty;
                            try
                            {
                                locationName = Convert.ToString(window.LocationName) ?? string.Empty;
                            }
                            catch { }
                            try
                            {
                                locationUrl = Convert.ToString(window.LocationURL) ?? string.Empty;
                            }
                            catch { }

                            // The path still comes from this row. The title
                            // only chooses which row is the one on screen.
                            // "Display the full path in the title bar" puts
                            // that path in the title instead of LocationName.
                            string folderPath = ExplorerContextService.FileUrlToPath(locationUrl);
                            if (chosenIndex < 0
                                && TitleMatchesVisibleTab(title, locationName, folderPath))
                                chosenIndex = i;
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

                    int use = chosenIndex >= 0 ? chosenIndex : fallbackIndex;
                    if (use < 0)
                        return noMatch;

                    dynamic chosen = windows.Item(use);
                    try
                    {
                        return onMatch(chosen);
                    }
                    catch
                    {
                        return noMatch;
                    }
                    finally
                    {
                        try { Marshal.FinalReleaseComObject(chosen); } catch { }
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
    /// Finds the Explorer window that an "open folder" request may reuse: a
    /// visible, normal (CabinetWClass), single-tab folder window currently
    /// showing exactly <paramref name="folder"/>. The choice is the pure
    /// <see cref="FolderWindowFocus.Choose"/> rule; this method only reads the
    /// live facts (Shell rows, frame class, tab children, title, window state).
    /// False with <see cref="IntPtr.Zero"/> means "nothing is provably showing
    /// it" — the caller opens a new window, today's behaviour. A Windows 11
    /// frame whose tabs cannot be proven (two Shell rows, two tab children, or
    /// an "and N more tabs" title) is never returned. STA-only like all Shell
    /// COM; fail-closed, never throws.
    /// </summary>
    public static bool TryFindFolderWindow(string? folder, out IntPtr hwnd)
    {
        hwnd = IntPtr.Zero;
        if (string.IsNullOrWhiteSpace(folder))
            return false;
        try
        {
            var shellType = Type.GetTypeFromProgID(ShellProgId);
            if (shellType is null)
                return false;

            var rows = new List<(IntPtr Hwnd, string Path)>();
            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic windows = shell.Windows();
                try
                {
                    int count = windows.Count;
                    for (int i = 0; i < count; i++)
                    {
                        dynamic window = windows.Item(i);
                        try
                        {
                            IntPtr rowHwnd = (IntPtr)Convert.ToInt64(window.HWND);
                            string path = ExplorerContextService.FileUrlToPath(
                                Convert.ToString(window.LocationURL) ?? string.Empty);
                            rows.Add((rowHwnd, path));
                        }
                        catch
                        {
                            // One unreadable row adds nothing and must never
                            // fail the whole lookup.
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

            if (rows.Count == 0)
                return false;

            // How many Shell rows share one frame: two means Windows 11 tabs
            // that COM cannot tell apart, so that frame is never reused.
            var rowCounts = new Dictionary<IntPtr, int>();
            foreach ((IntPtr rowHwnd, _) in rows)
                rowCounts[rowHwnd] = rowCounts.TryGetValue(rowHwnd, out int seen) ? seen + 1 : 1;

            var candidates = new List<FolderWindowFocus.Candidate>(rows.Count);
            foreach ((IntPtr rowHwnd, string path) in rows)
            {
                candidates.Add(new FolderWindowFocus.Candidate(
                    rowHwnd,
                    path ?? string.Empty,
                    string.Equals(ClassNameOf(rowHwnd), ExplorerFrameClass, StringComparison.Ordinal),
                    TabChildCount(rowHwnd),
                    rowCounts[rowHwnd],
                    TitleHasMoreTabs(ReadWindowTitle(rowHwnd)),
                    NativeMethods.IsWindowVisible(rowHwnd),
                    NativeMethods.IsIconic(rowHwnd)));
            }

            hwnd = FolderWindowFocus.Choose(folder, candidates, NativeMethods.GetForegroundWindow());
            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                return true;
            hwnd = IntPtr.Zero;
            return false;
        }
        catch
        {
            hwnd = IntPtr.Zero;
            return false;
        }
    }

    /// <summary>
    /// Puts keyboard focus into the session window's active shell view
    /// (<c>IShellView.UIActivate(SVUIA_ACTIVATE_FOCUS)</c>) and returns that
    /// view's HWND (<c>IOleWindow.GetWindow</c> — <c>SHELLDLL_DefView</c>).
    /// Same QueryService → QueryActiveShellView chain as
    /// <see cref="TryFolderFromActiveView"/>, so Win11 tabs activate the
    /// visible tab's list, not the first DefView under the frame.
    /// False when there is no match or anything fails (fail-closed, never
    /// throws). STA-only like all Shell COM.
    /// </summary>
    public static bool TryActivateActiveView(IntPtr hwnd, out IntPtr viewHwnd)
    {
        viewHwnd = IntPtr.Zero;
        var result = UseSessionWindow<(bool Ok, IntPtr View)>(hwnd, window =>
        {
            bool ok = ActivateView(window, out IntPtr view);
            return (ok, view);
        }, (false, IntPtr.Zero));
        viewHwnd = result.View;
        return result.Ok;
    }

    private static bool ActivateView(object window, out IntPtr viewHwnd)
    {
        viewHwnd = IntPtr.Zero;
        try
        {
            var provider = (IComServiceProvider)window;
            Guid sid = SidTopLevelBrowser;
            Guid iidBrowser = IidShellBrowser;
            if (provider.QueryService(ref sid, ref iidBrowser, out IntPtr browser) != 0
                || browser == IntPtr.Zero)
                return false;
            try
            {
                if (VTableQueryActiveShellView(browser, out IntPtr view) != 0
                    || view == IntPtr.Zero)
                    return false;
                try
                {
                    return UIActivateFocus(view, out viewHwnd);
                }
                finally
                {
                    Marshal.Release(view);
                }
            }
            finally
            {
                Marshal.Release(browser);
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Folder behind a dialog's <c>SHELLDLL_DefView</c>, using the same
    /// <c>QueryActiveShellView</c> → <c>IFolderView</c> →
    /// <c>IPersistFolder2.GetCurFolder</c> chain as
    /// <see cref="TryFolderFromActiveView"/>. The browser pointer comes
    /// from <c>WM_GETISHELLBROWSER</c> and is not Release'd (the view owns
    /// it). That pointer is only valid in the dialog's process: Notepad's
    /// Open window returns 0, so this method returns empty and the caller
    /// uses the address band. Empty on any failure. Never throws.
    /// </summary>
    public static string TryFolderFromDefView(IntPtr defView)
    {
        if (defView == IntPtr.Zero)
            return string.Empty;
        try
        {
            if (NativeMethods.GetWindowThreadProcessId(defView, out uint windowPid) == 0
                || windowPid != (uint)Environment.ProcessId)
                return string.Empty;

            IntPtr sent = NativeMethods.SendMessageTimeout(
                defView, WmGetIShellBrowser, IntPtr.Zero, IntPtr.Zero,
                NativeMethods.SMTO_ABORTIFHUNG, NativeMethods.MessageTimeoutMs, out IntPtr browser);
            if (sent == IntPtr.Zero || browser == IntPtr.Zero)
                return string.Empty;

            if (VTableQueryActiveShellView(browser, out IntPtr view) != 0 || view == IntPtr.Zero)
                return string.Empty;
            try
            {
                return PathFromShellView(view);
            }
            finally
            {
                Marshal.Release(view);
            }
        }
        catch
        {
            return string.Empty;
        }
    }

    // WM_USER + 7. DefView returns its IShellBrowser* in-process only.
    private const uint WmGetIShellBrowser = 0x0407;

    /// <summary>
    /// Folder of <paramref name="window"/> via
    /// <c>QueryService(SID_STopLevelBrowser)</c> →
    /// <c>IShellBrowser.QueryActiveShellView</c> →
    /// <c>IFolderView.GetFolder(IPersistFolder2)</c> → <c>GetCurFolder</c>.
    /// Used only as a fallback on the <em>already-matched</em> Shell window
    /// when <c>LocationURL</c> is empty (virtual folders). This is that
    /// window's own view — not a frame-wide "visible tab" probe, and never
    /// a substitute for picking the right <c>Shell.Windows</c> row.
    /// Empty when the view is not a filesystem folder or anything fails.
    /// Never throws.
    /// </summary>
    public static string TryFolderFromActiveView(object? window)
    {
        if (window is null)
            return string.Empty;
        try
        {
            var provider = (IComServiceProvider)(object)window;
            Guid sid = SidTopLevelBrowser;
            Guid iidBrowser = IidShellBrowser;
            if (provider.QueryService(ref sid, ref iidBrowser, out IntPtr browser) != 0
                || browser == IntPtr.Zero)
                return string.Empty;
            try
            {
                if (VTableQueryActiveShellView(browser, out IntPtr view) != 0
                    || view == IntPtr.Zero)
                    return string.Empty;
                try
                {
                    return PathFromShellView(view);
                }
                finally
                {
                    Marshal.Release(view);
                }
            }
            finally
            {
                Marshal.Release(browser);
            }
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// True when <paramref name="windowTitle"/> is the Explorer frame title
    /// for the tab named <paramref name="locationName"/> (exact,
    /// <c>"Name - File Explorer"</c> with ASCII/en/em dash, or Win11
    /// <c>"Name and N more tab(s) - File Explorer"</c>). Used only to
    /// pick among tabs that already share an HWND — never to invent a
    /// folder path. Comparison is exact on the tab name (not substring):
    /// <c>Doc</c> must not win <c>Documents</c>. Empty inputs never match.
    /// Never throws.
    /// </summary>
    /// <summary>
    /// Visible tab among rows that share one frame. Matches
    /// <paramref name="locationName"/> or, when Explorer shows the full
    /// path in the title, <paramref name="folderPath"/>. The path is the
    /// row's own folder, never text cut out of the title.
    /// </summary>
    public static bool TitleMatchesVisibleTab(string? windowTitle, string? locationName, string? folderPath)
    {
        if (TitleMatchesTab(windowTitle, locationName))
            return true;
        string path = StripTrailingSeparators(folderPath);
        return path.Length != 0 && TitleMatchesTab(windowTitle, path);
    }

    private static string StripTrailingSeparators(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
            return string.Empty;
        return folderPath.Trim().TrimEnd('\\', '/');
    }

    public static bool TitleMatchesTab(string? windowTitle, string? locationName)
    {
        if (string.IsNullOrEmpty(windowTitle) || string.IsNullOrEmpty(locationName))
            return false;
        if (string.Equals(windowTitle, locationName, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!windowTitle.StartsWith(locationName, StringComparison.OrdinalIgnoreCase))
            return false;
        int n = locationName.Length;
        if (windowTitle.Length < n + 3 || windowTitle[n] != ' ')
            return false;
        char dash = windowTitle[n + 1];
        if (dash == '-' || dash == '\u2013' || dash == '\u2014')
        {
            // The rest must be the Explorer ending itself. "Q3" must not win
            // the title "Q3 - final - File Explorer".
            var rest = windowTitle.AsSpan(n + 2).Trim();
            if (rest.Equals("File Explorer", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        // Win11 multi-tab: remainder is "and N more tab(s)[- File Explorer]".
        // StartsWith + this clause is an exact name match (LocationName
        // length is pinned); "Doc" cannot win "Documents and 1 more tab".
        return MoreTabsClause.IsMatch(windowTitle.AsSpan(n + 1));
    }

    // The "and N more tabs" clause, shared by the visible-tab pick and the
    // open-folder veto so the two readings can never drift. An optional
    // " - File Explorer" keeps a title that stops at "more tab" working;
    // "tabs?" covers the plural.
    private const string MoreTabsCore =
        @"and\s+\d+\s+more\s+tabs?(?:\s*[-\u2013\u2014]\s*File Explorer)?\s*$";

    // Remainder after "{LocationName} ".
    private static readonly Regex MoreTabsClause = new(
        "^" + MoreTabsCore,
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // The same clause anywhere in the frame title: the open-folder veto.
    private static readonly Regex MoreTabsTitle = new(
        @"\s" + MoreTabsCore,
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// True when the frame title carries Explorer's "and N more tab(s)"
    /// clause, so the frame holds more than one tab whether or not every tab
    /// has its own Shell row. Used only as a veto — never to pick a tab
    /// (TDD §8.3). Never throws.
    /// </summary>
    public static bool TitleHasMoreTabs(string? windowTitle) =>
        !string.IsNullOrEmpty(windowTitle) && MoreTabsTitle.IsMatch(windowTitle);

    private static string ReadWindowTitle(IntPtr hwnd)
    {
        try
        {
            var sb = new StringBuilder(512);
            return NativeMethods.GetWindowText(hwnd, sb, sb.Capacity) > 0
                ? sb.ToString()
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>Explorer's normal folder frame. Anything else (an IE frame,
    /// a dialog host) is never a reuse target.</summary>
    private const string ExplorerFrameClass = "CabinetWClass";

    /// <summary>One child window per Windows 11 tab inside an Explorer frame.</summary>
    private const string ShellTabClass = "ShellTabWindowClass";

    /// <summary>Window class name, or empty on any failure. Never throws.</summary>
    private static string ClassNameOf(IntPtr hwnd)
    {
        try
        {
            var buffer = new StringBuilder(64);
            return NativeMethods.GetClassName(hwnd, buffer, buffer.Capacity) > 0
                ? buffer.ToString()
                : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// How many Windows 11 tab children the frame has. One (or zero on a
    /// build without tab windows) is a single-tab frame; two or more can never
    /// prove which tab is visible. Never throws.
    /// </summary>
    private static int TabChildCount(IntPtr frame)
    {
        int count = 0;
        try
        {
            NativeMethods.EnumChildWindows(frame, (child, _) =>
            {
                try
                {
                    if (string.Equals(ClassNameOf(child), ShellTabClass, StringComparison.Ordinal))
                        count++;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return count;
    }

    // IShellBrowser vtable (IUnknown-based): slot 15 is QueryActiveShellView.
    // IOleWindow (IShellView's parent): slot 3 is GetWindow.
    // IShellView: slot 7 is UIActivate (SVUIA_ACTIVATE_FOCUS = 2).
    // IFolderView: slot 5 is GetFolder. IPersistFolder2: slot 5 is
    // GetCurFolder (slot 4 there is Initialize — never call it).
    private const int QueryActiveShellViewSlot = 15;
    private const int OleWindowGetWindowSlot = 3;
    private const int ShellViewUIActivateSlot = 7;
    private const uint SvuiaActivateFocus = 2;
    private const int FolderViewGetFolderSlot = 5;
    private const int PersistFolder2GetCurFolderSlot = 5;
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidShellBrowser = new("000214E2-0000-0000-C000-000000000046");
    private static readonly Guid IidFolderView = new("CDE725B0-CCC9-4519-917E-325D72FAB4CE");
    private static readonly Guid IidPersistFolder2 = new("1AC3D9F0-175C-11D1-95BE-00609797EA4F");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryActiveShellViewFn(IntPtr self, out IntPtr ppshv);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetWindowFn(IntPtr self, out IntPtr phwnd);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UIActivateFn(IntPtr self, uint uState);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetFolderFn(IntPtr self, ref Guid riid, out IntPtr ppv);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetPidlFn(IntPtr self, out IntPtr pidl);

    private static int VTableQueryActiveShellView(IntPtr browser, out IntPtr view)
    {
        view = IntPtr.Zero;
        IntPtr vtable = Marshal.ReadIntPtr(browser);
        IntPtr fn = Marshal.ReadIntPtr(vtable, QueryActiveShellViewSlot * IntPtr.Size);
        var call = Marshal.GetDelegateForFunctionPointer<QueryActiveShellViewFn>(fn);
        return call(browser, out view);
    }

    private static bool UIActivateFocus(IntPtr view, out IntPtr viewHwnd)
    {
        viewHwnd = IntPtr.Zero;
        IntPtr vtable = Marshal.ReadIntPtr(view);
        IntPtr getWnd = Marshal.ReadIntPtr(vtable, OleWindowGetWindowSlot * IntPtr.Size);
        var getWindow = Marshal.GetDelegateForFunctionPointer<GetWindowFn>(getWnd);
        _ = getWindow(view, out viewHwnd);
        IntPtr act = Marshal.ReadIntPtr(vtable, ShellViewUIActivateSlot * IntPtr.Size);
        var uiActivate = Marshal.GetDelegateForFunctionPointer<UIActivateFn>(act);
        return uiActivate(view, SvuiaActivateFocus) >= 0;
    }

    private static string PathFromShellView(IntPtr view)
    {
        // IPersistIDList / IPersistFolder2 QI on IShellView is E_NOINTERFACE
        // on current Win11; the working chain is IFolderView.GetFolder.
        Guid iidFv = IidFolderView;
        if (Marshal.QueryInterface(view, in iidFv, out IntPtr folderView) != 0
            || folderView == IntPtr.Zero)
            return string.Empty;
        IntPtr persist = IntPtr.Zero;
        IntPtr pidl = IntPtr.Zero;
        try
        {
            IntPtr vtable = Marshal.ReadIntPtr(folderView);
            IntPtr fn = Marshal.ReadIntPtr(vtable, FolderViewGetFolderSlot * IntPtr.Size);
            var getFolder = Marshal.GetDelegateForFunctionPointer<GetFolderFn>(fn);
            Guid iidPersist = IidPersistFolder2;
            if (getFolder(folderView, ref iidPersist, out persist) != 0
                || persist == IntPtr.Zero)
                return string.Empty;
            IntPtr persistVtable = Marshal.ReadIntPtr(persist);
            IntPtr getCur = Marshal.ReadIntPtr(
                persistVtable, PersistFolder2GetCurFolderSlot * IntPtr.Size);
            var call = Marshal.GetDelegateForFunctionPointer<GetPidlFn>(getCur);
            if (call(persist, out pidl) != 0 || pidl == IntPtr.Zero)
                return string.Empty;
            var sb = new StringBuilder(32768);
            return SHGetPathFromIDListW(pidl, sb) ? sb.ToString() : string.Empty;
        }
        finally
        {
            if (pidl != IntPtr.Zero)
                Marshal.FreeCoTaskMem(pidl);
            if (persist != IntPtr.Zero)
                Marshal.Release(persist);
            Marshal.Release(folderView);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHGetPathFromIDListW(IntPtr pidl, StringBuilder pszPath);

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IComServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid guidService, ref Guid riid, out IntPtr ppvObject);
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
