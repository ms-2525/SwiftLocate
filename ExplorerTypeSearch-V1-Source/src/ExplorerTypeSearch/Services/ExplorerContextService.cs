using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
namespace ExplorerTypeSearch.Services;

public sealed class ExplorerContextService
{
    private const uint GA_ROOT = 2;
    private const int MaxAncestors = 12;

    /// <summary>
    /// True only when the active context is confidently the Explorer FILE LIST.
    /// Every other state (address bar, search box, rename, dialog, nav pane,
    /// other app, unknown) returns false: fail closed, pass the key through.
    /// Runs on the dispatcher, never on the hook thread.
    /// </summary>
    public bool TryGetActiveExplorer(out IntPtr hwnd, out string folder)
    {
        var kind = ClassifyActiveContext(out hwnd, out folder);
        return kind == ExplorerContextKind.FileList;
    }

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
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero)
            return (new ExplorerFocusSnapshot(string.Empty, string.Empty, null, Array.Empty<FocusNode>()), IntPtr.Zero);

        string fgClass = ClassOf(fg);
        IntPtr root = Native.GetAncestor(fg, GA_ROOT);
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
                    ancestors.Add(ReadNode(current));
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

        return (new ExplorerFocusSnapshot(rootClass, fgClass, focused, ancestors), root);
    }

    private static FocusNode ReadNode(AutomationElement element)
    {
        string type = string.Empty, cls = string.Empty, aid = string.Empty, name = string.Empty;
        try { type = element.Current.ControlType.ProgrammaticName ?? string.Empty; } catch { }
        try { cls = element.Current.ClassName ?? string.Empty; } catch { }
        try { aid = element.Current.AutomationId ?? string.Empty; } catch { }
        try { name = element.Current.Name ?? string.Empty; } catch { }
        return new FocusNode(type, cls, aid, name);
    }

    /// <summary>
    /// GA_ROOT resolution for ONE handle: the single owner of "which top-level
    /// window does this handle belong to" (the foreground handle is often a
    /// child such as DirectUIHWND — comparing it raw against a session HWND
    /// would false-dismiss). Used by the foreground watcher; the snapshot
    /// path above reuses the same rule inline. Never throws: failure yields
    /// Zero, which the dismissal policy treats as "attention left".
    /// </summary>
    public static IntPtr GetForegroundRoot(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return IntPtr.Zero;
            IntPtr root = Native.GetAncestor(hwnd, GA_ROOT);
            return root == IntPtr.Zero ? hwnd : root;
        }
        catch
        {
            return IntPtr.Zero;
        }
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
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero)
                return default;
            IntPtr root = Native.GetAncestor(fg, GA_ROOT);
            if (root == IntPtr.Zero)
                root = fg;
            return new SessionWindowBinding(root, WindowTitleOf(root), FocusedClassOf());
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
            return Native.GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string FocusedClassOf()
    {
        try
        {
            // Single property read — deliberately NOT the ancestor walk.
            return AutomationElement.FocusedElement?.Current.ClassName ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string ClassOf(IntPtr hwnd)
    {
        try
        {
            var cls = new StringBuilder(256);
            return Native.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string ResolveFolder(IntPtr hwnd)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return string.Empty;

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic windows = shell.Windows();

            for (int i = 0; i < windows.Count; i++)
            {
                dynamic window = windows.Item(i);
                try
                {
                    long shellHwnd = Convert.ToInt64(window.HWND);
                    if ((IntPtr)shellHwnd != hwnd)
                        continue;

                    string locationUrl = Convert.ToString(window.LocationURL) ?? string.Empty;
                    return FileUrlToPath(locationUrl);
                }
                catch { }
                finally
                {
                    try { Marshal.FinalReleaseComObject(window); } catch { }
                }
            }
        }
        catch { }

        return string.Empty;
    }

    private static string FileUrlToPath(string url)
    {
        if (url.StartsWith("file:///", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(url);
            return uri.LocalPath;
        }

        return url;
    }

    private static class Native
    {
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    }
}
