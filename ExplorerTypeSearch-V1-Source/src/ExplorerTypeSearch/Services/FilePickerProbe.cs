using System.Runtime.InteropServices;
using System.Text;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Win32 read of one native dialog: picker kind, address band, keyboard
/// focus, and folder. Focus comes from <c>GetGUIThreadInfo</c>, never UI
/// Automation. The folder read is <see cref="FilePickerFolder"/>. This
/// probe does not start a search and does not change the dialog.
/// Never throws.
/// </summary>
public static class FilePickerProbe
{
    /// <summary>
    /// True when Win32 focus inside <paramref name="dialogHwnd"/> is the
    /// file list. Unreadable focus is false. No UI Automation. Never throws.
    /// The hook uses this so a key typed in the file-name box is not swallowed.
    /// </summary>
    public static bool FocusIsItemsView(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return false;
            if (!TryReadFocus(dialogHwnd, out int id, out string cls, out string parent))
                return false;
            return FilePickerEligibility.IsFileListFocus(id, cls, parent);
        }
        catch
        {
            return false;
        }
    }

    public static FilePickerFacts Observe(IntPtr dialogHwnd)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero || !NativeMethods.IsWindow(dialogHwnd))
                return default;

            bool readable = TryReadFocus(dialogHwnd, out int id, out string cls, out string parent);
            string folder = FilePickerFolder.TryRead(dialogHwnd);
            return new FilePickerFacts(
                FileDialogNavigator.ReadKind(dialogHwnd),
                FileDialogNavigator.HasAddressBand(dialogHwnd),
                readable,
                id,
                cls,
                parent,
                folder.Length != 0);
        }
        catch
        {
            return default;
        }
    }

    /// <summary>
    /// The shell items-view window under <paramref name="dialogHwnd"/>, or
    /// zero. Same parent/class rule as <see cref="FileListFocusPolicy"/>.
    /// </summary>
    public static IntPtr FindItemsView(IntPtr dialogHwnd)
    {
        if (dialogHwnd == IntPtr.Zero)
            return IntPtr.Zero;
        IntPtr found = IntPtr.Zero;
        try
        {
            NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
            {
                try
                {
                    if (found != IntPtr.Zero)
                        return true;
                    string cls = ClassOf(hwnd);
                    string parent = ClassOf(NativeMethods.GetParent(hwnd));
                    if (FileListFocusPolicy.IsItemsView(parent, cls))
                        found = hwnd;
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }
        return found;
    }

    private static bool TryReadFocus(IntPtr dialogHwnd, out int id, out string cls, out string parent)
    {
        id = 0;
        cls = string.Empty;
        parent = string.Empty;
        uint tid = NativeMethods.GetWindowThreadProcessId(dialogHwnd, out _);
        if (tid == 0)
            return false;
        var info = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (!NativeMethods.GetGUIThreadInfo(tid, ref info) || info.hwndFocus == IntPtr.Zero)
            return false;
        IntPtr focus = info.hwndFocus;
        if (focus != dialogHwnd && !NativeMethods.IsChild(dialogHwnd, focus))
            return false;
        id = NativeMethods.GetDlgCtrlID(focus);
        cls = ClassOf(focus);
        parent = ClassOf(NativeMethods.GetParent(focus));
        return cls.Length != 0;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return string.Empty;
        var cls = new StringBuilder(256);
        return NativeMethods.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
    }
}
