using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Pure decision behind docs/Open-Folder-Focus-Logic.md: when a folder is
/// opened from Global Search, bring forward the Explorer window already
/// showing exactly that folder, or answer "open a new one". No COM and no
/// Win32 here — the adapter supplies one <see cref="Candidate"/> per
/// <c>Shell.Windows</c> row and this type decides. Never throws.
/// </summary>
public static class FolderWindowFocus
{
    /// <summary>
    /// One Explorer window row as the adapter read it. A Windows 11 tab is its
    /// own row only when Explorer reports it, so <see cref="RowCount"/> and
    /// <see cref="TabCount"/> together are the "can we prove the visible tab?"
    /// gate. Minimised windows stay eligible (they are restored), invisible
    /// ones never are.
    /// </summary>
    public readonly record struct Candidate(
        IntPtr Hwnd,
        string Path,
        bool IsExplorerFrame,
        int TabCount,
        int RowCount,
        bool HasMoreTabsTitle,
        bool IsVisible,
        bool IsMinimised);

    /// <summary>
    /// True when both names mean the same folder the way Explorer does for
    /// this feature: absolute, case-insensitive, a trailing separator ignored,
    /// and a drive root kept as a root. A relative or unreadable name never
    /// matches. Never throws.
    /// </summary>
    public static bool SameFolder(string? left, string? right)
    {
        string a = Normalize(left);
        string b = Normalize(right);
        return a.Length != 0
            && b.Length != 0
            && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Absolute, separator-trimmed spelling of one folder name, or empty when
    /// the name is blank, relative, or unreadable. A drive root stays a root.
    /// Never throws.
    /// </summary>
    private static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        try
        {
            string trimmed = path.Trim();
            if (!Path.IsPathRooted(trimmed))
                return string.Empty;
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The window to bring forward, or <see cref="IntPtr.Zero"/> for "open a
    /// new window". A candidate must be a visible Explorer frame, the only
    /// Shell row for its handle, a single-tab window, and show exactly
    /// <paramref name="target"/>. Among those, the foreground window wins;
    /// otherwise the first one that is not minimised. Never throws.
    /// </summary>
    public static IntPtr Choose(
        string? target, IReadOnlyList<Candidate>? candidates, IntPtr foreground)
    {
        if (candidates is null || candidates.Count == 0)
            return IntPtr.Zero;
        if (Normalize(target).Length == 0)
            return IntPtr.Zero;

        IntPtr firstMatch = IntPtr.Zero;
        IntPtr firstRestingMatch = IntPtr.Zero;
        for (int i = 0; i < candidates.Count; i++)
        {
            Candidate candidate = candidates[i];
            if (candidate.Hwnd == IntPtr.Zero
                || !candidate.IsExplorerFrame
                || !candidate.IsVisible
                || candidate.RowCount != 1
                || candidate.TabCount > 1
                || candidate.HasMoreTabsTitle
                || !SameFolder(candidate.Path, target))
            {
                continue;
            }

            // The window already in front is the least disruptive choice, even
            // when another match is nearer the top of the list.
            if (candidate.Hwnd == foreground)
                return candidate.Hwnd;

            if (firstMatch == IntPtr.Zero)
                firstMatch = candidate.Hwnd;
            if (!candidate.IsMinimised && firstRestingMatch == IntPtr.Zero)
                firstRestingMatch = candidate.Hwnd;
        }

        return firstRestingMatch != IntPtr.Zero ? firstRestingMatch : firstMatch;
    }
}
