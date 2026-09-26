namespace ExplorerTypeSearch.Services;

/// <summary>
/// Extra swallow rule the shared keyboard table cannot see.
/// <see cref="KeyOwnershipPolicy"/> passes Esc because Explorer's own Esc
/// only clears type-ahead. An Open or Save window treats Esc as Cancel and
/// closes. While a file-list search is the foreground window, that Esc is
/// swallowed so only the search closes.
/// </summary>
public static class FilePickerKeyGate
{
    public const int VkEscape = 0x1B;

    /// <summary>
    /// True only for an unmodified Esc while a file-picker search is active
    /// and that dialog is the foreground window. A letter, a modified Esc,
    /// an Explorer search, a search that is not in front, and an idle hook
    /// are all false.
    /// </summary>
    /// <summary>
    /// The key is an unmodified Esc during a file-picker search. Does not
    /// look at the screen, so the hook can decide whether a window read is
    /// even needed.
    /// </summary>
    public static bool IsPickerEscape(bool sessionActive, SearchSessionKind kind, KeyPress press)
    {
        if (!sessionActive || kind != SearchSessionKind.FilePicker)
            return false;
        if (press.Ctrl || press.Alt || press.Win)
            return false;
        return press.VirtualKey == VkEscape;
    }

    public static bool SwallowEscape(
        bool sessionActive,
        SearchSessionKind kind,
        KeyPress press,
        bool dialogIsForeground)
        => IsPickerEscape(sessionActive, kind, press) && dialogIsForeground;
}
