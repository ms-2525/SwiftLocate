using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The folder a native Open or Save window is showing. Tries the shell
/// chain already used for Explorer (<see cref="ShellWindowLocator.TryFolderFromDefView"/>).
/// That chain is empty for Notepad, because Windows does not return the
/// browser pointer to another program. The address band is the fallback
/// the spec allows: a real path is kept, a known-folder name such as
/// "Downloads" is kept only when it maps to one existing folder, and
/// anything else is empty. A failed read does not start a search.
/// Never throws. Never logs the path.
/// </summary>
public static class FilePickerFolder
{
    private static readonly Regex RootedPath = new(
        @"(?:[A-Za-z]:\\|\\\\)[^\r\n]*",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Guid[] KnownFolderIds =
    {
        new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"), // Desktop
        new("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), // Documents
        new("374DE290-123F-4565-9164-39C4925E467B"), // Downloads
        new("33E28130-4E1E-4676-835A-98395C3BC3BB"), // Pictures
        new("4BD8D571-6D19-48D3-BE97-422220080E43"), // Music
        new("18989B1D-99B5-455B-841C-AB7C74E4DDFC"), // Videos
    };

    private static readonly object IndexGate = new();
    private static IReadOnlyDictionary<string, string>? _known;

    /// <summary>
    /// Display names of this PC's well-known folders (Downloads, Documents,
    /// and the other standard user folders). A name that would point at two
    /// paths is omitted. Never throws.
    /// </summary>
    public static IReadOnlyDictionary<string, string> KnownFolderNames() => KnownFolders();

    /// <summary>
    /// Normalized existing folder, or empty. Shell and address must agree
    /// when both resolve. Never throws.
    /// </summary>
    public static string TryRead(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return string.Empty;

            string shell = string.Empty;
            IntPtr defView = FindChildClass(dialogHwnd, "SHELLDLL_DefView");
            if (defView != IntPtr.Zero)
                shell = NormalizeExisting(ShellWindowLocator.TryFolderFromDefView(defView));

            string address = ReadAddressFolder(dialogHwnd);
            return Choose(shell, address);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The breadcrumb is the folder on screen. The address edit keeps the
    /// last path typed into it, including a path this program wrote to step
    /// into a folder, so after the user goes up the two texts name different
    /// folders. The breadcrumb wins. The edit is used only when the
    /// breadcrumb names no folder.
    /// </summary>
    public static string ChooseShownAddress(string? breadcrumb, string? edit)
    {
        string bar = breadcrumb ?? string.Empty;
        if (bar.Length != 0)
            return bar;
        return edit ?? string.Empty;
    }

    /// <summary>
    /// Both empty stays empty. One side wins. Two different folders is
    /// doubt, so the result is empty. This is the shell view versus the
    /// address line, not the breadcrumb versus its edit.
    /// </summary>
    public static string Choose(string? shellFolder, string? addressFolder)
    {
        string shell = shellFolder ?? string.Empty;
        string address = addressFolder ?? string.Empty;
        if (shell.Length != 0 && address.Length != 0
            && !string.Equals(shell, address, StringComparison.OrdinalIgnoreCase))
            return string.Empty;
        return shell.Length != 0 ? shell : address;
    }

    /// <summary>
    /// Pull a folder out of address-band text. A rooted path
    /// ("Address: C:\Work") is used when <paramref name="directoryExists"/>
    /// says it is there. Otherwise the label after the colon
    /// ("Address: Downloads") must match exactly one entry in
    /// <paramref name="knownDisplayNames"/>. Null and blank are empty.
    /// </summary>
    public static string ParseAddressText(
        string? text,
        IReadOnlyDictionary<string, string>? knownDisplayNames,
        Func<string, bool>? directoryExists)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;
            Func<string, bool> exists = directoryExists ?? Directory.Exists;
            string raw = text.Trim();

            Match path = RootedPath.Match(raw);
            if (path.Success)
            {
                string normalized = NormalizeIfExists(path.Value.Trim(), exists);
                if (normalized.Length != 0)
                    return normalized;
            }

            string label = LabelAfterColon(raw);
            if (label.Length == 0 || knownDisplayNames is null)
                return string.Empty;
            if (!knownDisplayNames.TryGetValue(label, out string? mapped) || string.IsNullOrEmpty(mapped))
                return string.Empty;
            return NormalizeIfExists(mapped, exists);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Full path, trailing slash removed except a drive root. Empty when
    /// the path is missing or is not a directory. Never throws.
    /// </summary>
    public static string NormalizeExisting(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;
            return NormalizeIfExists(path, Directory.Exists);
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Display name and folder name of the well-known user folders, each
    /// pointing at one path. A name that would point at two paths is left
    /// out. Never throws.
    /// </summary>
    public static IReadOnlyDictionary<string, string> IndexDisplayNames(
        IEnumerable<(string Display, string Path)>? rows)
    {
        var hits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (rows is null)
            return hits;
        foreach ((string display, string path) in rows)
        {
            AddName(hits, ambiguous, display, path);
            string leaf = string.Empty;
            try
            {
                leaf = Path.GetFileName(path.TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            }
            catch
            {
                leaf = string.Empty;
            }
            if (!string.Equals(leaf, display, StringComparison.OrdinalIgnoreCase))
                AddName(hits, ambiguous, leaf, path);
        }
        foreach (string name in ambiguous)
            hits.Remove(name);
        return hits;
    }

    private static string ReadAddressFolder(IntPtr dialogHwnd)
    {
        IReadOnlyDictionary<string, string> known = KnownFolders();
        string fromEdit = ParseAddressText(
            ReadChildText(dialogHwnd, NativeMethods.DialogAddressEditId, "Edit"), known, null);
        string fromToolbar = ParseAddressText(
            ReadChildText(dialogHwnd, NativeMethods.DialogAddressBandId, "ToolbarWindow32"), known, null);
        return ChooseShownAddress(fromToolbar, fromEdit);
    }

    private static IReadOnlyDictionary<string, string> KnownFolders()
    {
        IReadOnlyDictionary<string, string>? cached = _known;
        if (cached is not null)
            return cached;
        lock (IndexGate)
        {
            if (_known is not null)
                return _known;
            var rows = new List<(string Display, string Path)>();
            foreach (Guid id in KnownFolderIds)
            {
                string path = KnownFolderPath(id);
                string normalized = NormalizeExisting(path);
                if (normalized.Length == 0)
                    continue;
                rows.Add((DisplayName(normalized), normalized));
            }
            _known = IndexDisplayNames(rows);
            return _known;
        }
    }

    private static void AddName(
        Dictionary<string, string> hits, HashSet<string> ambiguous, string? name, string path)
    {
        string key = StripMarks(name ?? string.Empty).Trim();
        if (key.Length == 0 || path.Length == 0)
            return;
        if (ambiguous.Contains(key))
            return;
        if (hits.TryGetValue(key, out string? existing)
            && !string.Equals(existing, path, StringComparison.OrdinalIgnoreCase))
        {
            hits.Remove(key);
            ambiguous.Add(key);
            return;
        }
        hits[key] = path;
    }

    private static string LabelAfterColon(string text)
    {
        int colon = text.IndexOf(':');
        string label = colon >= 0 && colon + 1 < text.Length
            ? text[(colon + 1)..]
            : text;
        return StripMarks(label).Trim();
    }

    private static string StripMarks(string text) =>
        text.Replace("\u200e", string.Empty, StringComparison.Ordinal)
            .Replace("\u200f", string.Empty, StringComparison.Ordinal);

    private static string NormalizeIfExists(string path, Func<string, bool> exists)
    {
        string trimmed = StripMarks(path).Trim().Trim('"');
        if (trimmed.Length == 0)
            return string.Empty;
        string full = Path.GetFullPath(trimmed);
        if (full.Length > 3)
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return exists(full) ? full : string.Empty;
    }

    private static IntPtr FindChildClass(IntPtr dialogHwnd, string className)
    {
        IntPtr found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
        {
            try
            {
                if (found == IntPtr.Zero && ClassOf(hwnd) == className)
                    found = hwnd;
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string ReadChildText(IntPtr dialogHwnd, int id, string className)
    {
        IntPtr found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
        {
            try
            {
                if (found == IntPtr.Zero
                    && NativeMethods.GetDlgCtrlID(hwnd) == id
                    && ClassOf(hwnd) == className)
                    found = hwnd;
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        if (found == IntPtr.Zero)
            return string.Empty;
        var text = new StringBuilder(4096);
        return NativeMethods.SendMessageText(
            found, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text) > 0
            ? text.ToString()
            : string.Empty;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var cls = new StringBuilder(256);
        return NativeMethods.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
    }

    private static string KnownFolderPath(Guid id)
    {
        IntPtr ptr = IntPtr.Zero;
        try
        {
            Guid copy = id;
            if (SHGetKnownFolderPath(ref copy, 0, IntPtr.Zero, out ptr) != 0 || ptr == IntPtr.Zero)
                return string.Empty;
            return Marshal.PtrToStringUni(ptr) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            if (ptr != IntPtr.Zero)
                Marshal.FreeCoTaskMem(ptr);
        }
    }

    private static string DisplayName(string path)
    {
        try
        {
            var info = new ShFileInfo();
            IntPtr ok = SHGetFileInfo(
                path, 0, ref info, (uint)Marshal.SizeOf<ShFileInfo>(), ShgfiDisplayName);
            return ok == IntPtr.Zero ? string.Empty : info.DisplayName ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private const uint ShgfiDisplayName = 0x00000200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(
        ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path, uint attributes, ref ShFileInfo info, uint infoSize, uint flags);
}
