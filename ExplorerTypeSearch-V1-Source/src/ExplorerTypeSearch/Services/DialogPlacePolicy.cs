namespace ExplorerTypeSearch.Services;

/// <summary>
/// What a file-picker Enter does with one result. The navigator executes
/// it. Refuse means change nothing.
/// </summary>
public enum DialogPlaceKind
{
    Refuse,
    /// <summary>Open + file: highlight that file in the list.</summary>
    SelectFile,
    /// <summary>Save + file: write only the file name into the file-name box.</summary>
    WriteFileName,
    /// <summary>Open or Save + folder: step the window into that folder.</summary>
    NavigateFolder,
}

/// <summary>
/// Pure rule for placing a search choice into an Open or Save window.
/// No window messages. The navigator gathers the facts and performs the
/// write. Unknown and confirmation windows refuse.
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
        if (kind == FileDialogKind.Open)
            return isFolder ? DialogPlaceKind.NavigateFolder : DialogPlaceKind.SelectFile;
        if (kind == FileDialogKind.Save)
            return isFolder ? DialogPlaceKind.NavigateFolder : DialogPlaceKind.WriteFileName;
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
