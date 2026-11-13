using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole owner of the native Windows Properties dialog for a file or folder
/// (Ctrl+Enter in the action menu / Alt+Enter). One Shell call, no window
/// hosting, no throw: <c>SHObjectProperties</c> returns false when the Shell
/// cannot show the page.
/// </summary>
public static class ShellProperties
{
    /// <summary>SHOP_FILEPATH — the name is a full file-system path.</summary>
    private const uint ShopFilePath = 2;

    /// <summary>Shows the Properties dialog. Never throws.</summary>
    public static bool Show(string? path)
    {
        try
        {
            string full = (path ?? string.Empty).Trim();
            if (full.Length == 0)
                return false;
            return SHObjectProperties(IntPtr.Zero, ShopFilePath, full, null);
        }
        catch
        {
            return false;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHObjectProperties(
        IntPtr hwnd, uint shopObjectType, string pszObjectName, string? pszPropertyPage);
}
