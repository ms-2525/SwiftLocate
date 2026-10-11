using System.Text;
using ExplorerTypeSearch.Interop;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Open vs Save vs folder-pick vs not-a-picker, from the dialog title and
/// IDOK caption. Pure over strings (OS token load is cached separately) so
/// the fail-closed gate is unit-testable without a live dialog. Mirrors
/// <see cref="DialogFolderSyncPolicy"/>: this class decides, the navigator
/// refuses to send Alt+D / Enter until the kind is a file picker.
/// <para/>
/// Titles with '?' are confirmation boxes ("Save changes?"), never pickers.
/// Unknown (custom title, still a common-item dialog) is a picker: the
/// navigator uses the same address-bar path, never IDOK.
/// <para/>
/// <see cref="FolderPicker"/> is the folder-pick dialog (the one that
/// cannot accept a file at all): IDOK says "Select Folder" (comdlg32
/// resource 439). The title is app-chosen ("Select Project Root"), so the
/// button is the tell — same rule as Open and Save.
/// </summary>
public enum FileDialogKind
{
    NotPicker,
    Open,
    Save,
    /// <summary>Folder pick: accepts folders only, no file-name box.</summary>
    FolderPicker,
    Unknown,
}

/// <summary>
/// Localized Open/Save/folder-pick title and button fragments. English
/// fallbacks are baked in; <see cref="FileDialogPickerKind.SystemTokens"/>
/// overlays the live comdlg32 / mmcndmgr strings when they resolve.
/// </summary>
public readonly record struct FileDialogKindTokens(
    string OpenTitle,
    string SaveAsTitle,
    string SaveTitle,
    string OpenButton,
    string SaveButton,
    string Import,
    string Export,
    string FolderButton);

/// <summary>Sole owner of Open / Save / folder-pick title+button classification.</summary>
public static class FileDialogPickerKind
{
    public static FileDialogKindTokens English { get; } = new(
        OpenTitle: "Open",
        SaveAsTitle: "Save As",
        SaveTitle: "Save",
        OpenButton: "Open",
        SaveButton: "Save",
        Import: "Import",
        Export: "Export",
        FolderButton: "Select Folder");

    /// <summary>
    /// English tokens overlaid with this machine's comdlg32 / mmcndmgr
    /// strings (ThioJoe resource IDs). Cached. Never throws.
    /// </summary>
    public static FileDialogKindTokens SystemTokens()
    {
        FileDialogKindTokens? cached = _system;
        if (cached.HasValue)
            return cached.Value;
        FileDialogKindTokens loaded = LoadSystemTokens();
        _system = loaded;
        return loaded;
    }

    /// <summary>
    /// Classify a picker from its window title and IDOK caption. Button
    /// text wins over title (Office dialogs often put the document name in
    /// the title; a folder pick has an app-chosen title). Never throws.
    /// </summary>
    public static FileDialogKind Classify(string? title, string? defaultButtonText) =>
        Classify(title, defaultButtonText, SystemTokens());

    /// <summary>
    /// Token-injectable classify (tests pass <see cref="English"/>). Never
    /// throws.
    /// </summary>
    public static FileDialogKind Classify(
        string? title, string? defaultButtonText, FileDialogKindTokens tokens)
    {
        try
        {
            string rawTitle = title ?? string.Empty;
            // Confirmation boxes ("Save changes?", "Replace the file?") are
            // #32770 too. A question mark is the cheap, language-agnostic
            // tell — file pickers do not use one.
            if (rawTitle.Contains('?', StringComparison.Ordinal))
                return FileDialogKind.NotPicker;

            string button = NormalizeCaption(defaultButtonText);
            string heading = NormalizeCaption(rawTitle);

            if (button.Length != 0)
            {
                // Folder pick first: its button is the only reliable tell
                // (every app titles the window differently).
                if (CaptionEquals(button, tokens.FolderButton))
                    return FileDialogKind.FolderPicker;
                if (CaptionEquals(button, tokens.SaveButton)
                    || CaptionContains(button, tokens.Export))
                    return FileDialogKind.Save;
                if (CaptionEquals(button, tokens.OpenButton)
                    || CaptionContains(button, tokens.Import))
                    return FileDialogKind.Open;
            }

            if (heading.Length != 0)
            {
                if (CaptionContains(heading, tokens.FolderButton))
                    return FileDialogKind.FolderPicker;
                if (CaptionContains(heading, tokens.SaveAsTitle)
                    || CaptionContains(heading, tokens.Export))
                    return FileDialogKind.Save;
                if (CaptionContains(heading, tokens.OpenTitle)
                    || CaptionContains(heading, tokens.Import))
                    return FileDialogKind.Open;
                if (CaptionContains(heading, tokens.SaveTitle))
                    return FileDialogKind.Save;
            }

            return FileDialogKind.Unknown;
        }
        catch
        {
            return FileDialogKind.Unknown;
        }
    }

    private static FileDialogKindTokens? _system;

    private static FileDialogKindTokens LoadSystemTokens()
    {
        FileDialogKindTokens en = English;
        return new FileDialogKindTokens(
            OpenTitle: LoadResource(@"@%SystemRoot%\system32\comdlg32.dll,-384", en.OpenTitle),
            SaveAsTitle: LoadResource(@"@%SystemRoot%\system32\comdlg32.dll,-385", en.SaveAsTitle),
            SaveTitle: en.SaveTitle,
            OpenButton: NormalizeCaption(
                LoadResource(@"@%SystemRoot%\system32\comdlg32.dll,-370", en.OpenButton)),
            SaveButton: NormalizeCaption(
                LoadResource(@"@%SystemRoot%\system32\comdlg32.dll,-369", en.SaveButton)),
            Import: LoadResource(@"@%SystemRoot%\system32\mmcndmgr.dll,-30178", en.Import),
            Export: LoadResource(@"@%SystemRoot%\system32\mmcndmgr.dll,-30180", en.Export),
            FolderButton: NormalizeCaption(
                LoadResource(@"@%SystemRoot%\system32\comdlg32.dll,-439", en.FolderButton)));
    }

    private static string LoadResource(string indirect, string fallback)
    {
        try
        {
            string src = Environment.ExpandEnvironmentVariables(indirect);
            var sb = new StringBuilder(256);
            if (NativeMethods.SHLoadIndirectString(src, sb, (uint)sb.Capacity, IntPtr.Zero) == 0)
            {
                string text = sb.ToString().Trim();
                if (text.Length != 0)
                    return text;
            }
        }
        catch { }
        return fallback;
    }

    private static string NormalizeCaption(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        return text.Replace("&", string.Empty, StringComparison.Ordinal).Trim();
    }

    private static bool CaptionEquals(string normalized, string token) =>
        normalized.Equals(NormalizeCaption(token), StringComparison.OrdinalIgnoreCase);

    private static bool CaptionContains(string normalized, string token)
    {
        string needle = NormalizeCaption(token);
        return needle.Length != 0
            && normalized.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }
}
