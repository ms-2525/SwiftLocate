using System.Runtime.InteropServices;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole packaged-context detector: true when this process runs from an MSIX
/// package (the Microsoft Store install shape), false for the self-contained
/// folder build. Packaged installs live in a read-only package folder and the
/// real user Startup folder is private to the package, so the log sink and
/// the Start-on-login switch branch on this. Never throws; an unreadable
/// answer counts as unpackaged (today's proven behaviour).
/// </summary>
internal static class PackageIdentity
{
    /// <summary><c>APPMODEL_ERROR_NO_PACKAGE</c> from GetCurrentPackageFullName.</summary>
    private const int AppModelErrorNoPackage = 15700;

    private const int ErrorInsufficientBuffer = 122;

    /// <summary>
    /// True when the process carries package identity. Probes with a null
    /// buffer: a packaged process reports the size it needs
    /// (ERROR_INSUFFICIENT_BUFFER), an unpackaged one reports
    /// APPMODEL_ERROR_NO_PACKAGE.
    /// </summary>
    public static bool IsPackaged()
    {
        try
        {
            int length = 0;
            int result = GetCurrentPackageFullName(ref length, null);
            return result is 0 or ErrorInsufficientBuffer;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(
        ref int packageFullNameLength, char[]? packageFullName);
}
