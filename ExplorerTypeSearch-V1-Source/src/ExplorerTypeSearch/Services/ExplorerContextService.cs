using System.IO;
using System.Text;
using System.Windows.Automation;
using ExplorerTypeSearch.Interop;
namespace ExplorerTypeSearch.Services;

public sealed class ExplorerContextService
{
    private const int MaxAncestors = 12;

    /// <summary>
    /// Same-HWND focus-class reuse window (hang guard 2026-09-12: rapid
    /// cross-monitor typing blocked the dispatcher in per-keystroke UIA +
    /// Shell COM until Windows ghosted the popup as "not responding" — the
    /// log stopped mid-session with no crash line because nothing crashed).
    /// HWND + title are still verified fresh on EVERY keystroke (cheap Win32,
    /// hang-safe), so window switches and tab navigations never go stale —
    /// only a focus move that keeps HWND + title can lag by at most this
    /// bound. Fail direction is always "stale → slow verified path".
    /// </summary>
    public const int FocusClassCacheTtlMs = 250;

    private readonly object _focusCacheGate = new();
    private IntPtr _focusCacheHwnd;
    private string _focusCacheClass = string.Empty;
    private long _focusCacheTick;

    // Foreground-primed FileList context (200ms-budget fast start). The
    // first keystroke's slow path costs 150-650ms log-proven (UIA ancestor
    // walk + Shell COM folder resolve + binding capture), which alone blows
    // the keypress→pixels budget while ShowFor + first frame cost ~20ms.
    // The foreground watcher pays that classification OFF the keystroke
    // (nobody measures a foreground move), and the first keystroke reuses
    // it when the live window still matches on all three cheap Win32/UIA
    // reads below. Any doubt falls through to the slow verified path.
    // Residual edge (documented, mirrors FocusClassCacheTtlMs): a same-HWND
    // navigation to a DIFFERENT folder with an IDENTICAL title and focus
    // class reuses the stale folder — title changes on every normal
    // navigation, so only same-named-folder swaps slip through, and the
    // results visibly belong to the old folder (fail-evident, Esc-able).
    private readonly object _primeGate = new();
    private IntPtr _primeHwnd;
    private string _primeTitle = string.Empty;
    private string _primeFolder = string.Empty;
    private string _primeFocusClass = string.Empty;

    /// <summary>
    /// Classifies the active keyboard context. Never throws: any failure
    /// resolves to <see cref="ExplorerContextKind.Unknown"/> (fail closed).
    /// Shell COM folder resolution runs only for FileList candidates.
    /// </summary>
    public ExplorerContextKind ClassifyActiveContext(out IntPtr hwnd, out string folder)
    {
        hwnd = IntPtr.Zero;
        folder = string.Empty;

        try
        {
            var snapshot = CaptureSnapshot();
            hwnd = snapshot.ForegroundRootHandle;
            var kind = ExplorerContextClassifier.Classify(snapshot.Snapshot);
            if (kind != ExplorerContextKind.FileList)
            {
                LogClassification(kind, hwnd);
                return kind;
            }

            folder = ResolveFolder(hwnd);
            var resolved = Directory.Exists(folder) ? ExplorerContextKind.FileList : ExplorerContextKind.Unknown;
            LogClassification(resolved, hwnd);
            return resolved;
        }
        catch
        {
            hwnd = IntPtr.Zero;
            folder = string.Empty;
            LogClassification(ExplorerContextKind.Unknown, IntPtr.Zero);
            return ExplorerContextKind.Unknown;
        }
    }

    /// <summary>
    /// Primes the fast-start cache from a foreground move (controller calls
    /// this OFF the keystroke path, where 100s of ms cost nobody anything).
    /// Skips when this window is already primed (Alt+Tab flapping back pays
    /// nothing twice). Runs FULL classification and stores ONLY FileList
    /// results — priming from a bare folder resolve would cache address-bar
    /// / search-box focus as FileList and false-start sessions there.
    /// Reads title + focus class live for <paramref name="hwnd"/>. Never throws.
    /// </summary>
    public void PrimeFromForeground(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return;
            lock (_primeGate)
            {
                if (_primeHwnd == hwnd)
                    return;
            }
            if (ClassifyActiveContext(out IntPtr classified, out string folder) != ExplorerContextKind.FileList)
                return;
            if (classified != hwnd || string.IsNullOrEmpty(folder))
                return;
            PrimeFileListContext(hwnd, folder);
            if (AppLogger.IsEnabled(AppLogLevel.Debug))
                AppLogger.ContextPrimed(hwnd);
        }
        catch { }
    }

    /// <summary>
    /// Stores a foreground-verified FileList snapshot. Title + focus class
    /// are read live here (never passed in) so a caller can never prime a
    /// context it did not just verify. Empty inputs never prime. Never throws.
    /// </summary>
    public void PrimeFileListContext(IntPtr hwnd, string folder)
    {
        try
        {
            if (hwnd == IntPtr.Zero || string.IsNullOrEmpty(folder))
                return;
            string title = WindowTitleOf(hwnd);
            string focus = FocusClassOf(hwnd);
            if (title.Length == 0 || focus.Length == 0)
                return;
            lock (_primeGate)
            {
                _primeHwnd = hwnd;
                _primeTitle = title;
                _primeFolder = folder;
                _primeFocusClass = focus;
            }
        }
        catch { }
    }

    /// <summary>
    /// Pure prime-match decision (unit-tested): the live HWND + title +
    /// focus class must all equal the primed snapshot, and the primed folder
    /// must be non-empty. Empty/zero primes never match (fail closed).
    /// </summary>
    public static bool TryMatchPrimed(
        IntPtr primedHwnd, string primedTitle, string primedFolder, string primedFocus,
        IntPtr hwnd, string title, string focusClass, out string folder)
    {
        folder = string.Empty;
        try
        {
            if (primedHwnd == IntPtr.Zero || primedHwnd != hwnd)
                return false;
            if (string.IsNullOrEmpty(primedTitle) || !string.Equals(primedTitle, title, StringComparison.Ordinal))
                return false;
            if (string.IsNullOrEmpty(primedFocus) || !string.Equals(primedFocus, focusClass, StringComparison.Ordinal))
                return false;
            if (string.IsNullOrEmpty(primedFolder))
                return false;
            folder = primedFolder;
            return true;
        }
        catch
        {
            folder = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// Fast-start probe for the first keystroke: three cheap reads (GA_ROOT
    /// HWND + title + single-UId focus class, tens of ms worst case) against
    /// the foreground-primed snapshot. Hit returns the primed folder plus a
    /// session binding built from the SAME reads (no duplicate UIA cost).
    /// Miss (or any failure) returns false → caller takes the slow verified
    /// path. Never throws.
    /// </summary>
    public bool TryGetPrimedFileList(out IntPtr hwnd, out string folder, out SessionWindowBinding binding)
    {
        hwnd = IntPtr.Zero;
        folder = string.Empty;
        binding = default;
        try
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero)
                return false;
            IntPtr root = NativeMethods.GetRootWindow(fg);
            if (root == IntPtr.Zero)
                root = fg;
            string title = WindowTitleOf(root);
            string focus = FocusClassOf(root);
            IntPtr primedHwnd;
            string primedTitle, primedFolder, primedFocus;
            lock (_primeGate)
            {
                // Snapshot under the gate so folder always belongs to the
                // same prime generation as the hwnd/title/focus it matched.
                primedHwnd = _primeHwnd;
                primedTitle = _primeTitle;
                primedFolder = _primeFolder;
                primedFocus = _primeFocusClass;
            }
            if (!TryMatchPrimed(primedHwnd, primedTitle, primedFolder, primedFocus, root, title, focus, out folder))
                return false;
            hwnd = root;
            binding = new SessionWindowBinding(root, title, focus);
            return true;
        }
        catch
        {
            hwnd = IntPtr.Zero;
            folder = string.Empty;
            binding = default;
            return false;
        }
    }

    /// <summary>
    /// Per-keystroke classification. Debug-gated at the call site: zero cost
    /// in production (TDD: no per-key logs by default). Kind + HWND only —
    /// never folder paths or focused-element names (may be filenames).
    /// </summary>
    private static void LogClassification(ExplorerContextKind kind, IntPtr hwnd)
    {
        if (AppLogger.IsEnabled(AppLogLevel.Debug))
            AppLogger.ContextClassified(kind.ToString(), hwnd);
    }

    private static (ExplorerFocusSnapshot Snapshot, IntPtr ForegroundRootHandle) CaptureSnapshot()
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return (new ExplorerFocusSnapshot(string.Empty, string.Empty, null, Array.Empty<FocusNode>()), IntPtr.Zero);

        string fgClass = ClassOf(fg);
        IntPtr root = NativeMethods.GetRootWindow(fg);
        if (root == IntPtr.Zero)
            root = fg;
        string rootClass = ClassOf(root);

        FocusNode? focused = null;
        var ancestors = new List<FocusNode>();
        try
        {
            var element = AutomationElement.FocusedElement;
            if (element is not null)
            {
                focused = ReadNode(element);
                var walker = TreeWalker.RawViewWalker;
                var current = walker.GetParent(element);
                while (current is not null && ancestors.Count < MaxAncestors)
                {
                    // Ancestors are matched on ClassName + AutomationId ONLY
                    // (see ExplorerContextClassifier: ControlType/Name are
                    // read for the focused node alone). Skipping those two
                    // cross-process COM reads per ancestor cuts ~24 round
                    // trips off every full classification — the first
                    // keystroke's critical path to first paint.
                    ancestors.Add(ReadAncestorNode(current));
                    current = walker.GetParent(current);
                }
            }
        }
        catch
        {
            // UIA resolution failed: fail closed. A partial chain is kept —
            // matching only looks for positive evidence, so truncation can
            // only downgrade toward Unknown, never upgrade to FileList.
        }

        return (new ExplorerFocusSnapshot(rootClass, fgClass, focused, ancestors, RealFocusIsFileList(fg)), root);
    }

    /// <summary>
    /// True when the HWND that really owns keyboard focus for the foreground
    /// window's thread is the shell file list. This is the non-stale half of
    /// the focus picture: UIA names the focused ELEMENT, but on Win11 a
    /// XAML-island text control can keep that name after real focus left it,
    /// which classified keystrokes as AddressBar while Explorer's file list was
    /// consuming them (live 2026-11-14).
    /// <para/>
    /// Evidence, live-probed 2026-11-14: the items view, the rename field, and
    /// group headers all focus a <c>DirectUIHWND</c> whose parent is
    /// <c>SHELLDLL_DefView</c>; the address bar and search box focus
    /// <c>InputSiteWindowClass</c> instead. Both halves are required because
    /// <c>DirectUIHWND</c> alone is also the frame's generic host — the parent
    /// check is what proves this is the shell VIEW. Two Win32 reads, no COM.
    /// False on any failure (the classifier then keeps its UIA verdict — fail
    /// closed). Never throws.
    /// </summary>
    private static bool RealFocusIsFileList(IntPtr foreground)
    {
        try
        {
            if (foreground == IntPtr.Zero)
                return false;
            uint thread = NativeMethods.GetWindowThreadProcessId(foreground, out _);
            if (thread == 0)
                return false;
            var info = new NativeMethods.GUITHREADINFO();
            info.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.GUITHREADINFO));
            if (!NativeMethods.GetGUIThreadInfo(thread, ref info) || info.hwndFocus == IntPtr.Zero)
                return false;
            return ClassOf(info.hwndFocus).Equals("DirectUIHWND", StringComparison.OrdinalIgnoreCase)
                && ClassOf(NativeMethods.GetParent(info.hwndFocus)).Equals("SHELLDLL_DefView", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static FocusNode ReadNode(AutomationElement element)
    {
        // Per-property cross-process COM reads: one dead property must not
        // poison the other three — empty means "no evidence" (downgrades).
        string type = string.Empty, cls = string.Empty, aid = string.Empty, name = string.Empty;
        try { type = element.Current.ControlType.ProgrammaticName ?? string.Empty; } catch { }
        try { cls = element.Current.ClassName ?? string.Empty; } catch { }
        try { aid = element.Current.AutomationId ?? string.Empty; } catch { }
        try { name = element.Current.Name ?? string.Empty; } catch { }
        return new FocusNode(type, cls, aid, name);
    }

    /// <summary>
    /// GA_ROOT resolution for ONE handle: the single service-level entry for
    /// "which top-level window does this handle belong to" (the foreground
    /// handle is often a child such as DirectUIHWND — comparing it raw
    /// against a session HWND would false-dismiss). The rule itself lives in
    /// <see cref="Interop.NativeMethods.GetRootWindow"/>; this wrapper keeps
    /// the foreground watcher's call site stable. Never throws: failure
    /// yields Zero, which the dismissal policy treats as "attention left".
    /// </summary>
    public static IntPtr GetForegroundRoot(IntPtr hwnd) =>
        NativeMethods.GetRootWindow(hwnd);

    /// <summary>
    /// Top-level (GA_ROOT-resolved) window class for <paramref name="hwnd"/>
    /// (dialog folder-follow needs the class without a full UIA snapshot).
    /// Empty when unreadable. Never throws.
    /// </summary>
    public static string RootClassOf(IntPtr hwnd) => ClassOf(hwnd);

    /// <summary>
    /// Cheap Win32-only gate for the per-keystroke fast path: true when the
    /// current foreground root IS the session window. Lets the controller
    /// skip the UIA focus-class read (and the full capture) entirely on a
    /// window switch — the slow verified path takes it from there. Zero on
    /// either side never matches (fail closed). Never throws.
    /// </summary>
    public static bool IsSameWindow(IntPtr sessionHwnd, IntPtr foregroundRoot) =>
        sessionHwnd != IntPtr.Zero && foregroundRoot == sessionHwnd;

    /// <summary>
    /// Pure reuse decision behind the focus-class TTL (see <see
    /// cref="FocusClassCacheTtlMs"/>): same HWND and fresher than the TTL.
    /// Empty caches never reuse (a failed capture must force a fresh UIA
    /// read, and must not poison the window). Never throws.
    /// </summary>
    public static bool ShouldReuseFocusClass(
        IntPtr cachedHwnd, long cachedTick, IntPtr currentHwnd, long nowTick)
    {
        if (cachedHwnd == IntPtr.Zero || cachedHwnd != currentHwnd)
            return false;
        return unchecked((ulong)(nowTick - cachedTick)) < (ulong)FocusClassCacheTtlMs;
    }

    /// <summary>
    /// Captures the cheap session-continuity triple for the CURRENT
    /// foreground window: GA_ROOT HWND + window title + focused element's
    /// UIA class name. No ancestor walk, no Shell COM, no disk — tens of ms
    /// worst case vs. hundreds for full classification. Never throws: any
    /// failure yields an empty triple that matches nothing (fail closed).
    /// Runs on the dispatcher, never on the hook thread.
    /// </summary>
    public SessionWindowBinding CaptureWindowBinding()
    {
        try
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero)
                return default;
            IntPtr root = NativeMethods.GetRootWindow(fg);
            if (root == IntPtr.Zero)
                root = fg;
            return new SessionWindowBinding(root, WindowTitleOf(root), FocusClassOf(root));
        }
        catch
        {
            return default;
        }
    }

    private static string WindowTitleOf(IntPtr hwnd)
    {
        try
        {
            var sb = new StringBuilder(512);
            return NativeMethods.GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private string FocusClassOf(IntPtr root)
    {
        long now = Environment.TickCount64;
        lock (_focusCacheGate)
        {
            if (_focusCacheClass.Length != 0
                && ShouldReuseFocusClass(_focusCacheHwnd, _focusCacheTick, root, now))
                return _focusCacheClass;
        }
        string fresh = ReadFocusedClass();
        if (fresh.Length != 0)
        {
            lock (_focusCacheGate)
            {
                _focusCacheHwnd = root;
                _focusCacheClass = fresh;
                _focusCacheTick = now;
            }
        }
        return fresh;
    }

    private static string ReadFocusedClass()
    {
        try
        {
            // Single property read — deliberately NOT the ancestor walk.
            // Unreadable focus reads as empty (fail closed: no false session).
            return AutomationElement.FocusedElement?.Current.ClassName ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static FocusNode ReadAncestorNode(AutomationElement element)
    {
        // Lightweight ancestor read: ClassName + AutomationId only. The
        // classifier never consults an ancestor's ControlType or Name, so
        // those COM reads are pure latency (see CaptureSnapshot call site).
        // Same per-property rule as ReadNode: unreadable reads as empty.
        string cls = string.Empty, aid = string.Empty;
        try { cls = element.Current.ClassName ?? string.Empty; } catch { }
        try { aid = element.Current.AutomationId ?? string.Empty; } catch { }
        return new FocusNode(string.Empty, cls, aid, string.Empty);
    }

    private static string ClassOf(IntPtr hwnd)
    {
        try
        {
            var cls = new StringBuilder(256);
            // Zero/empty means "unknown window" downstream (fail closed).
            return NativeMethods.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    // FileList classification resolves through the shared folder probe
    // below (existence-gated there; ClassifyActiveContext re-checks).
    private static string ResolveFolder(IntPtr hwnd) => TryResolveFolder(hwnd);

    /// <summary>
    /// Resolves the filesystem folder shown by the Explorer window
    /// <paramref name="hwnd"/> (any frame class — the Shell window match is by
    /// HWND, never by class name; Win11 tabs sharing that HWND resolve to the
    /// visible tab). Empty when the window is not an Explorer
    /// file window (Home, taskbar, desktop, foreign app) or anything fails.
    /// Dialog folder-follow uses this on the foreground EVENT window itself:
    /// classifying the current foreground instead races Win11's Alt+Tab
    /// flapping (ForegroundStaging/XAML islands move focus before the
    /// dispatched handler runs) and silently drops real visits. Focus state
    /// is deliberately irrelevant here — the window's shown folder is the
    /// window's shown folder wherever its focus sits. Never throws.
    /// </summary>
    public static string TryResolveFolder(IntPtr hwnd)
    {
        try
        {
            string folder = ShellWindowLocator.UseSessionWindow(hwnd, window =>
            {
                // Matched row first: once TitleMatchesTab picks the visible
                // tab, LocationURL is already that tab's folder (Mode A).
                // QueryActiveShellView is a fallback on THIS window only
                // (empty LocationURL / virtual folder) — never a way to
                // discover a tab that has no Shell.Windows row (Mode B).
                string locationUrl = Convert.ToString(window.LocationURL) ?? string.Empty;
                string fromUrl = FileUrlToPath(locationUrl);
                if (fromUrl.Length != 0)
                    return fromUrl;
                return ShellWindowLocator.TryFolderFromActiveView(window);
            }, string.Empty, continueOnWindowError: true);
            return Directory.Exists(folder) ? folder : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Shell <c>LocationURL</c> to filesystem path (<c>file:///C:/…</c> →
    /// local path; anything else passes through for the caller's existence
    /// gate). Single owner of this conversion — the folder panel's Explorer
    /// enumeration reuses it instead of a second copy. Never throws.
    /// </summary>
    internal static string FileUrlToPath(string url)
    {
        if (url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(url);
            return uri.LocalPath;
        }

        return url;
    }
}
