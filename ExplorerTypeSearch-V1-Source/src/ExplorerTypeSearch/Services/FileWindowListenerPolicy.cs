namespace ExplorerTypeSearch.Services;

/// <summary>
/// Whether the keyboard listener should be on for the window in front.
/// File Explorer, an Open/Save/Select Folder window (every plain dialog —
/// a message box never starts a search), and our own menu. Off for every
/// other program. Pure.
/// </summary>
public static class FileWindowListenerPolicy
{
    public static bool ShouldListen(string? rootClass, bool ownProcess)
    {
        if (ownProcess)
            return true;
        if (string.IsNullOrEmpty(rootClass))
            return false;
        return ExplorerContextClassifier.IsExplorerRootClass(rootClass)
            || ExplorerContextClassifier.IsDialogRootClass(rootClass);
    }
}
