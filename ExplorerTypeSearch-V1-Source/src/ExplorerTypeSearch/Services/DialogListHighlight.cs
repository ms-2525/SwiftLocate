using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Which file an Open or Save list should show for the highlighted search
/// row. Pure: no window messages. The navigator performs the select.
/// </summary>
public static class DialogListHighlight
{
    /// <summary>
    /// The last path segment, or null when it is not a single file or
    /// folder name. A trailing slash still yields the folder name.
    /// </summary>
    public static string? BareName(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return null;
        string trimmed = fullPath.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string name = Path.GetFileName(trimmed);
        return DialogPlacePolicy.IsBareFileName(name) ? name : null;
    }

    /// <summary>
    /// True when a list item's accessible name is this file, or this file
    /// plus the dialog's own type suffix ("name, Type: …"). A longer file
    /// name that merely begins with this one does not match.
    /// </summary>
    public static bool ItemNameMatches(string? itemName, string? bareName)
    {
        if (string.IsNullOrWhiteSpace(itemName) || string.IsNullOrWhiteSpace(bareName))
            return false;
        if (string.Equals(itemName, bareName, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!itemName.StartsWith(bareName, StringComparison.OrdinalIgnoreCase)
            || itemName.Length == bareName.Length)
            return false;
        return itemName[bareName.Length] is ',' or ' ' or '\t' or '\r' or '\n';
    }
}
