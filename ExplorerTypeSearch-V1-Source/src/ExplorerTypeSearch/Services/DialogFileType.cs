using System.Text;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Reads the Open, Save, or folder-pick dialog's accepted item kinds.
/// The file-type box is combo 1136 on Open; a current Windows Save dialog
/// does not assign that id, so the combo whose caption contains a pattern
/// such as "(*.xlsx)" is the type box. The file-name box is not. A folder
/// pick ("Select Folder", no file-name box) accepts folders only. The
/// caption is parsed by <see cref="DialogFileTypeFilter"/>. Never throws:
/// a miss is an empty caption, and an unreadable click is not the file-type box.
/// </summary>
public static class DialogFileType
{
    /// <summary>
    /// The item kinds this dialog accepts, read once per search: a folder
    /// pick accepts folders only; every other picker follows its file-type
    /// box caption. Never throws (an unreadable dialog shows every file).
    /// </summary>
    public static DialogFileTypeFilter ReadFilter(IntPtr dialogHwnd) =>
        DialogFileTypeFilter.ForPicker(FileDialogNavigator.ReadKind(dialogHwnd), ReadCaption(dialogHwnd));

    public static string ReadCaption(IntPtr dialogHwnd)
    {
        try
        {
            IntPtr combo = FindFileTypeCombo(dialogHwnd);
            if (combo == IntPtr.Zero)
                return string.Empty;
            string text = WindowText(combo);
            if (text.Length > 0)
                return text;
            string edit = string.Empty;
            NativeMethods.EnumChildWindows(combo, (hwnd, _) =>
            {
                try
                {
                    if (edit.Length == 0 && ClassOf(hwnd) == "Edit")
                        edit = WindowText(hwnd);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return edit;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static bool IsChoiceClick(IntPtr dialogHwnd, int x, int y)
    {
        try
        {
            if (dialogHwnd == IntPtr.Zero)
                return false;
            IntPtr combo = FindFileTypeCombo(dialogHwnd);
            if (combo == IntPtr.Zero)
                return false;
            IntPtr hit = NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = x, Y = y });
            return ClickTargets(hit, combo, ComboList(combo), NativeMethods.IsChild);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when this text is a file-type choice ("Excel workbook (*.xlsx)",
    /// "All files (*.*)"). A file name does not contain "(*".
    /// </summary>
    public static bool IsTypeCaption(string? text) =>
        !string.IsNullOrEmpty(text) && text.Contains("(*", StringComparison.Ordinal);

    /// <summary>
    /// True when <paramref name="hit"/> is the file-type combo, its drop-down
    /// list, or a child of either (the combo's edit). Other combos, including
    /// the file-name box, are false.
    /// </summary>
    public static bool ClickTargets(
        IntPtr hit, IntPtr combo, IntPtr list, Func<IntPtr, IntPtr, bool> isChild)
    {
        if (hit == IntPtr.Zero || combo == IntPtr.Zero)
            return false;
        if (hit == combo || (list != IntPtr.Zero && hit == list))
            return true;
        try
        {
            if (isChild(combo, hit))
                return true;
            return list != IntPtr.Zero && isChild(list, hit);
        }
        catch
        {
            return false;
        }
    }

    private static IntPtr FindFileTypeCombo(IntPtr dialogHwnd)
    {
        if (dialogHwnd == IntPtr.Zero)
            return IntPtr.Zero;
        IntPtr classic = IntPtr.Zero;
        IntPtr byCaption = IntPtr.Zero;
        NativeMethods.EnumChildWindows(dialogHwnd, (hwnd, _) =>
        {
            try
            {
                if (ClassOf(hwnd) is not ("ComboBox" or "ComboBoxEx32"))
                    return true;
                if (classic == IntPtr.Zero
                    && NativeMethods.GetDlgCtrlID(hwnd) == NativeMethods.DialogFileTypeComboId)
                    classic = hwnd;
                else if (byCaption == IntPtr.Zero && IsTypeCaption(WindowText(hwnd)))
                    byCaption = hwnd;
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return classic != IntPtr.Zero ? classic : byCaption;
    }

    private static IntPtr ComboList(IntPtr combo)
    {
        var info = new NativeMethods.COMBOBOXINFO
        {
            cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.COMBOBOXINFO>(),
        };
        return NativeMethods.GetComboBoxInfo(combo, ref info) ? info.hwndList : IntPtr.Zero;
    }

    private static string WindowText(IntPtr hwnd)
    {
        var text = new StringBuilder(1024);
        return NativeMethods.SendMessageText(
            hwnd, NativeMethods.WM_GETTEXT, (IntPtr)text.Capacity, text) > 0
            ? text.ToString()
            : string.Empty;
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var cls = new StringBuilder(64);
        return NativeMethods.GetClassName(hwnd, cls, cls.Capacity) > 0 ? cls.ToString() : string.Empty;
    }
}
