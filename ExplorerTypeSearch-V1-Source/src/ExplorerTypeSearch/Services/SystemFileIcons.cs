using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Real Explorer icons for the results list (owner requirement 2026-09-10:
/// "show the icon as in the explorer" instead of a hand-kept extension
/// table, which would rot the moment an app registers a new type).
/// Thin wrapper over <c>SHGetFileInfo</c> — the same source Explorer
/// itself reads — so rows show the registered type icon, and real files
/// with their OWN icon (custom exe glyphs, shortcut arrows, …) show
/// exactly that. One concept = one owner: all icon policy lives here;
/// the view only binds <c>SearchResultViewModel.Icon</c>.
/// Results are frozen <see cref="ImageSource"/>s shared from two small
/// caches (by extension + bounded by path), so extraction — a shell call —
/// happens at most once per type per session, never per keystroke.
/// A failed lookup degrades to a blank icon (null), never to a broken
/// search: same fail-soft precedent as the popup positioning code.
/// </summary>
public static class SystemFileIcons
{
    private const uint SHGFI_ICON = 0x100;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;

    // Formats whose icon lives IN the file (not in the registry): these
    // must be resolved by real path while the file exists, like Explorer.
    private static readonly HashSet<string> PerFileIconExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".lnk", ".url", ".ico", ".scr", ".cpl", ".msc" };

    private const int MaxPathCacheEntries = 500;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi,
        uint cbSizeFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly Dictionary<string, ImageSource> ExtensionCache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, ImageSource> PathCache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Gate = new();
    private static ImageSource? _folderIcon;

    // One STA worker owns the shell calls. SHGetFileInfo can block for seconds
    // on a cloud placeholder or a disconnected share; running it on the UI
    // thread froze typing (owner report 2026-11-17: keys queued 848 ms). The
    // caches above are lock-guarded and the returned sources are frozen, so the
    // worker and the UI can share them safely.
    private static readonly BlockingCollection<Action> IconWork = new();
    private static readonly Thread IconWorker = StartIconWorker();

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    private static Thread StartIconWorker()
    {
        var thread = new Thread(() =>
        {
            try { CoInitializeEx(IntPtr.Zero, 0x2); } catch { } // COINIT_APARTMENTTHREADED
            foreach (Action job in IconWork.GetConsumingEnumerable())
            {
                try { job(); } catch { }
            }
        })
        {
            IsBackground = true,
            Name = "SwiftLocate.Icons",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    /// <summary>
    /// Resolves one icon on the icon worker and hands the frozen source back on
    /// that worker. The caller marshals to its own thread. Used by result lists
    /// so a slow shell lookup can never block typing. Never throws.
    /// </summary>
    public static void Request(
        string? fileName, string? fullPath, bool isFolder, Action<ImageSource?> completed)
    {
        if (completed is null)
            return;
        try
        {
            IconWork.Add(() =>
            {
                ImageSource? source = null;
                long startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                try { source = Lookup(fileName, fullPath, isFolder); } catch { }
                long elapsedMs = (long)System.Diagnostics.Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                AppLogger.GlobalSearchIconLookup(elapsedMs, isFolder);
                try { completed(source); } catch { }
            });
        }
        catch
        {
            // A shut-down queue must not break a paint: leave the placeholder.
        }
    }

    /// <summary>
    /// Icon for one result row. Never throws: null means "render blank".
    /// Callers must tolerate null (the XAML <c>Image</c> renders nothing).
    /// </summary>
    public static ImageSource? Lookup(string? fileName, string? fullPath, bool isFolder)
    {
        // Icons must never break search: degrade, don't throw.
        // Locking rule: the gate guards the DICTIONARIES only and is never
        // held across shell (SHGetFileInfo) or disk (File.Exists) I/O. Those
        // calls run on the UI thread per rendered row — holding one global
        // lock across them serialized every visible row behind the slowest
        // icon and stalled first paint. Cache probes/inserts hop in and out.
        try
        {
            if (isFolder)
            {
                lock (Gate)
                {
                    if (_folderIcon is not null)
                        return _folderIcon;
                }
                // A fake path + directory attribute yields the generic
                // folder icon (a REAL root path would return the drive
                // icon instead).
                var folderIcon = Extract(
                    @"C:\__nonexistent_folder__", FILE_ATTRIBUTE_DIRECTORY,
                    useFileAttributes: true);
                if (folderIcon is null)
                    return null;
                lock (Gate)
                {
                    _folderIcon ??= folderIcon;
                    return _folderIcon;
                }
            }

            var ext = Path.GetExtension(fileName ?? string.Empty);
            if (ext.Length == 0)
                ext = ".noext";
            var path = fullPath ?? string.Empty;

            // A real file with its own icon wins (custom exe glyph,
            // shortcut arrow, …) — exactly what Explorer shows. The
            // path cache is bounded: searches churn folders forever.
            if (path.Length > 0 && PerFileIconExtensions.Contains(ext))
            {
                ImageSource? byPath = LookupPerFileIcon(path);
                if (byPath is not null)
                    return byPath;
                // Fell through: the file is gone, or the shell refused it —
                // the registered type icon below is the right answer.
            }

            // Registered type icon: needs no disk access, so it also
            // covers nested/virtual results that don't exist locally.
            lock (Gate)
            {
                if (ExtensionCache.TryGetValue(ext, out var typeHit))
                    return typeHit;
            }
            var byType = Extract("file" + ext, FILE_ATTRIBUTE_NORMAL, useFileAttributes: true);
            if (byType is null)
                return null;
            lock (Gate)
            {
                if (ExtensionCache.TryGetValue(ext, out var racedType))
                    return racedType;
                ExtensionCache[ext] = byType;
                return byType;
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The icon that lives INSIDE one real file (exe glyph, shortcut arrow,
    /// …). Returns null when the file is gone or the shell refuses it, so the
    /// caller can fall back to the registered type icon. Never throws.
    /// <para>
    /// Order matters: the cache is probed BEFORE the existence check, because a
    /// cache hit is proof the file existed when its icon was extracted. Asking
    /// the disk again would put a syscall (tens of microseconds warm, much
    /// worse on a disconnected share) on every repaint of a row whose icon is
    /// already known. A stale cached icon is harmless — that path is what the
    /// row is showing — and a vanished file still falls back to its type icon
    /// the first time it is looked up.
    /// </para>
    /// </summary>
    /// <summary>
    /// The icon <see cref="Lookup"/> would return, but only when it is already
    /// cached: no shell call, no disk check, so the UI thread may ask while it
    /// builds a row and paint the icon with the text. Null means "ask the
    /// worker" (<see cref="Request"/>). A per-file type (.exe, .lnk, …) answers
    /// only from its own path's entry, never the type icon, because the real
    /// file may carry its own glyph. Never throws.
    /// </summary>
    public static ImageSource? TryGetCached(string? fileName, string? fullPath, bool isFolder)
    {
        try
        {
            lock (Gate)
            {
                if (isFolder)
                    return _folderIcon;
                string ext = Path.GetExtension(fileName ?? string.Empty);
                if (ext.Length == 0)
                    ext = ".noext";
                if (PerFileIconExtensions.Contains(ext))
                    return PathCache.TryGetValue(fullPath ?? string.Empty, out var byPath) ? byPath : null;
                return ExtensionCache.TryGetValue(ext, out var byType) ? byType : null;
            }
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? LookupPerFileIcon(string path)
    {
        lock (Gate)
        {
            if (PathCache.TryGetValue(path, out var hit) && hit is not null)
                return hit;
        }

        if (!File.Exists(path))
            return null;

        var extracted = Extract(path, FILE_ATTRIBUTE_NORMAL, useFileAttributes: false);
        if (extracted is null)
            return null;

        lock (Gate)
        {
            // A racing lookup may have inserted first: keep the first winner
            // so every row shares one frozen source.
            if (PathCache.TryGetValue(path, out var raced) && raced is not null)
                return raced;
            EvictOneIfFull(PathCache);
            PathCache[path] = extracted;
        }
        return extracted;
    }

    /// <summary>
    /// Makes room in a bounded cache by dropping ONE arbitrary entry, not the
    /// whole dictionary. The old whole-cache flush threw away every known icon
    /// the moment the cap was reached, so a long scroll re-extracted hundreds
    /// of shell icons in the middle of a keystroke. One eviction keeps the
    /// cache warm and costs a single re-extraction for the entry that lost.
    /// Caller holds <see cref="Gate"/>.
    /// </summary>
    private static void EvictOneIfFull(Dictionary<string, ImageSource> cache)
    {
        if (cache.Count < MaxPathCacheEntries)
            return;
        foreach (string victim in cache.Keys)
        {
            cache.Remove(victim);
            return;
        }
    }

    /// <summary>
    /// One-time idle warmup: pre-extracts the generic folder icon plus the
    /// registered type icons for the most common extensions, so the FIRST
    /// render does not pay a dozen cold SHGetFileInfo calls on the UI thread
    /// (each a shell round trip) while the user waits for first paint.
    /// Disk-free (USEFILEATTRIBUTES probes only — no per-file icons, which
    /// need real paths and stay lazy). Never throws. Invoked from the
    /// controller's ApplicationIdle warmup on the dispatcher (STA).
    /// </summary>
    public static void Warmup()
    {
        try { Lookup(null, null, true); } catch { }
        string[] common = [
            ".txt", ".pdf", ".docx", ".xlsx", ".pptx",
            ".png", ".jpg", ".jpeg", ".zip", ".mp4", ".mp3", ".csv"
        ];
        foreach (var ext in common)
        {
            try { Lookup("warmup" + ext, null, false); } catch { }
        }
    }

    private static ImageSource? Extract(string probePath, uint fileAttributes, bool useFileAttributes)
    {
        var info = new SHFILEINFO();
        uint flags = SHGFI_ICON | (useFileAttributes ? SHGFI_USEFILEATTRIBUTES : 0);
        var ok = SHGetFileInfo(
            probePath, fileAttributes, ref info,
            (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (ok == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            return null;
        try
        {
            // Large (32px) icon downscaled to row size stays crisp on
            // scaled monitors; freezing makes it shareable across threads.
            var source = Imaging.CreateBitmapSourceFromHIcon(
                info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            // The bitmap is a COPY: the native handle must always be freed
            // or every distinct icon leaks one GDI handle per session.
            DestroyIcon(info.hIcon);
        }
    }
}
