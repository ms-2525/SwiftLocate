using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Whether a native Open or Save window may start a search. Pure over
/// facts the probe already gathered: picker kind, address-band presence,
/// Win32 focus, and whether a real folder was read. No OS calls.
/// Fail closed. The controller calls this from the slow path
/// (`AppController.TryReadFilePicker`). A dialog that fails it does not
/// start a search.
/// </summary>
public readonly record struct FilePickerFacts(
    FileDialogKind Kind,
    bool AddressBandPresent,
    bool FocusReadable,
    int FocusControlId,
    string? FocusClass,
    string? FocusParentClass,
    bool FolderExists);

/// <summary>
/// Closed rejection tokens for <see cref="FilePickerEligibility.Explain"/>.
/// One word per gate, so a "typed in the file list but nothing opened"
/// report is attributable from the Debug log without guessing.
/// </summary>
public static class FilePickerSkipReasons
{
    /// <summary>Not an Open/Save/folder-pick (properties, question box, custom).</summary>
    public const string Kind = "kind";
    /// <summary>The common-item address band is not built (console, foreign box).</summary>
    public const string Band = "band";
    /// <summary>Win32 focus could not be read for the dialog thread.</summary>
    public const string FocusUnreadable = "focus-unreadable";
    /// <summary>No real folder resolved for the dialog's shown location.</summary>
    public const string Folder = "folder";
    /// <summary>Focus is not the shell items view (file-name box, address, buttons).</summary>
    public const string Focus = "focus";
}

/// <summary>Sole owner of "may this dialog start a search".</summary>
public static class FilePickerEligibility
{
    /// <summary>
    /// True only for an Open, Save, or address-banded Unknown picker whose
    /// keyboard focus is the shell items view and whose folder was read.
    /// The file-name box, address bar, file-type box, buttons, a title
    /// containing '?', Properties, and any unreadable focus are false.
    /// </summary>
    public static bool IsEligible(in FilePickerFacts facts) => Explain(facts) is null;

    /// <summary>
    /// The first gate that refuses <paramref name="facts"/>, or null when
    /// the dialog may start a search. Same branches as
    /// <see cref="IsEligible"/> — one owner, so the reason can never
    /// disagree with the verdict. Never throws.
    /// </summary>
    public static string? Explain(in FilePickerFacts facts)
    {
        if (facts.Kind == FileDialogKind.NotPicker)
            return FilePickerSkipReasons.Kind;
        if (!facts.AddressBandPresent)
            return FilePickerSkipReasons.Band;
        if (!facts.FocusReadable)
            return FilePickerSkipReasons.FocusUnreadable;
        if (!facts.FolderExists)
            return FilePickerSkipReasons.Folder;
        if (!IsFileListFocus(facts.FocusControlId, facts.FocusClass, facts.FocusParentClass))
            return FilePickerSkipReasons.Focus;
        return null;
    }

    /// <summary>
    /// The address fingerprint is a CONTINUITY hint, never an eligibility
    /// gate. An unreadable band ("none"/blank) becomes empty: the session
    /// still starts, and the fast path refuses it
    /// (<c>PickerFastPathStillValid</c>), so the slow path re-resolves the
    /// folder on every keystroke — the spec's accepted phase-1 alternative
    /// (File-Dialog-Search-Spec §4.3). Never throws.
    /// </summary>
    public static string ContinuityFingerprint(string? raw) =>
        string.IsNullOrEmpty(raw) || string.Equals(raw, "none", StringComparison.Ordinal)
            ? string.Empty
            : raw;

    /// <summary>
    /// Open, Save, and folder-pick are pickers. Unknown is a picker only
    /// when the address band is present (the same gate that rejects a
    /// console window). NotPicker, including every title that contains '?',
    /// is never a picker.
    /// </summary>
    public static bool KindAllows(FileDialogKind kind, bool addressBandPresent)
    {
        if (!addressBandPresent)
            return false;
        return kind is FileDialogKind.Open or FileDialogKind.Save
            or FileDialogKind.FolderPicker or FileDialogKind.Unknown;
    }

    /// <summary>
    /// A dialog window that is not a picker yet, but might be once Windows
    /// finishes building it. Some apps (every Open/Save, not a program list)
    /// become foreground before the address band exists. A title with '?' is
    /// already a confirmation box and will not grow into a picker. A band
    /// that is already present is decided by <see cref="KindAllows"/>, not
    /// by waiting. Never throws.
    /// </summary>
    public static bool MayStillBecomePicker(FileDialogKind kind, bool addressBandPresent, bool isDialogClass)
    {
        if (!isDialogClass || addressBandPresent)
            return false;
        return kind != FileDialogKind.NotPicker;
    }

    /// <summary>
    /// The items view is the DirectUIHWND or SysListView32 whose parent is
    /// SHELLDLL_DefView — the same rule as
    /// <see cref="FileListFocusPolicy.IsItemsView"/>. Edits, combos,
    /// buttons, and toolbars are refused even if a caller mis-labels the
    /// parent. Control ids 1148 and 41477 are the file-name box and the
    /// address band.
    /// </summary>
    public static bool IsFileListFocus(int controlId, string? className, string? parentClass)
    {
        if (string.IsNullOrEmpty(className) || IsDeniedControl(controlId, className))
            return false;
        return FileListFocusPolicy.IsItemsView(parentClass ?? string.Empty, className);
    }

    private static bool IsDeniedControl(int controlId, string className)
    {
        if (className is "Button" or "ToolbarWindow32" or "ComboBox" or "ComboBoxEx32" or "Edit")
            return true;
        return controlId == NativeMethods.DialogFileNameControlId
            || controlId == NativeMethods.DialogAddressEditId;
    }
}
