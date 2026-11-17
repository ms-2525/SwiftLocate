using System.Globalization;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The one owner of the Global Search run-count badge display rule
/// (docs/Run-Count-Badge-Logic.md): whether a row carries the circle and what
/// the fixed circle says. The count itself belongs to
/// <see cref="GlobalSearchRecent"/>; this type only displays it. Never throws.
/// </summary>
public static class RunCountBadge
{
    /// <summary>
    /// Circle text: 1 to 99 is the number itself; 100 or more is "99+", so the
    /// circle never grows past three characters.
    /// </summary>
    public static string Text(int opens) =>
        opens >= 100 ? "99+" : opens.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// True only for a row that still exists and whose run count is at least
    /// one. A zero count and a missing row never draw a circle.
    /// </summary>
    public static bool Shows(int opens, bool exists) => exists && opens >= 1;
}
