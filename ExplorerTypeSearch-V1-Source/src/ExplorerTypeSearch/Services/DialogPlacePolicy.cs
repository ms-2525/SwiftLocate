namespace ExplorerTypeSearch.Services;

/// <summary>
/// What a file-picker Enter does with one result. The navigator executes
/// it. Refuse means change nothing.
/// </summary>
public enum DialogPlaceKind
{
    Refuse,
    /// <summary>
    /// Open or Save + file: write the file name, then press that window's
    /// button once.
    /// </summary>
    CommitFile,
    /// <summary>Open or Save + folder: step the window into that folder.</summary>
    NavigateFolder,
}

/// <summary>
/// Pure rule for placing a search choice into an Open, Save, or folder-pick
/// window. No window messages. The navigator gathers the facts and performs
/// the write. Unknown and confirmation windows refuse.
/// </summary>
public static class DialogPlacePolicy
{
    public static DialogPlaceKind Decide(
        FileDialogKind kind,
        bool isFolder,
        bool windowAlive,
        bool foreground,
        bool targetExists)
    {
        if (!windowAlive || !foreground || !targetExists)
            return DialogPlaceKind.Refuse;
        // A folder pick steps into the folder and refuses a file: that
        // window has no file-name box, so a file choice cannot be taken.
        if (kind == FileDialogKind.FolderPicker)
            return isFolder ? DialogPlaceKind.NavigateFolder : DialogPlaceKind.Refuse;
        if (kind == FileDialogKind.Open || kind == FileDialogKind.Save)
            return isFolder ? DialogPlaceKind.NavigateFolder : DialogPlaceKind.CommitFile;
        return DialogPlaceKind.Refuse;
    }

    /// <summary>
    /// A file name with no directory. Empty, "." and ".." refuse.
    /// </summary>
    public static bool IsBareFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
            return false;
        return name.IndexOfAny(['\\', '/', ':']) < 0;
    }
}
