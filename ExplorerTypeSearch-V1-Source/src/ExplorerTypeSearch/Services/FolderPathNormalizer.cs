namespace ExplorerTypeSearch.Services;

/// <summary>
/// The one folder-path normalisation rule, shared by every list that stores a
/// folder path (favourites, exclusions, aliases). A pasted Copy-as-path value,
/// a forward-slash spelling, and a trailing separator must all compare equal,
/// so the rule may exist exactly once.
/// <para/>
/// Trims, normalises separators, strips one or more wrapping <c>"</c> pairs,
/// and drops trailing separators except a drive root (<c>C:\</c>).
/// Never throws.
/// </summary>
public static class FolderPathNormalizer
{
    /// <summary>
    /// The comparable form of a folder path. Empty when the input is blank.
    /// Never throws.
    /// </summary>
    public static string Normalize(string? raw)
    {
        try
        {
            string path = (raw ?? string.Empty).Trim().Replace('/', '\\');
            while (path.Length >= 2 && path[0] == '"' && path[path.Length - 1] == '"')
                path = path.Substring(1, path.Length - 2).Trim();
            if (path.Length > 3)
                path = path.TrimEnd('\\');
            return path;
        }
        catch
        {
            return string.Empty;
        }
    }
}
