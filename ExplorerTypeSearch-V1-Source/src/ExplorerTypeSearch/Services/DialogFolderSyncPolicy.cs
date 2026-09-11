namespace ExplorerTypeSearch.Services;

/// <summary>
/// Pure folder-follow decisions for native file dialogs (Listary Quick Switch
/// parity): when a foreground Open/Save dialog should auto-navigate to the
/// last Explorer folder. Mirrors the <see cref="SessionDismissalPolicy"/> split —
/// this class decides, <c>AppController</c> executes,
/// <c>DialogFolderSyncService</c> owns the state. No OS calls, no logging,
/// no WPF: every rule is unit-testable.
/// <para/>
/// The single user-facing rule: a dialog follows Explorer only on return —
/// Explorer was visited AFTER the dialog first appeared, a real folder is
/// known, and this dialog has not already been synced to that folder.
/// Anything else (stale dialog, same folder, unknown folder) stays put.
/// </summary>
public static class DialogFolderSyncPolicy
{
    /// <summary>
    /// True when the foreground dialog should navigate to
    /// <paramref name="explorerFolder"/>. All inputs are pre-validated facts —
    /// no paths are inspected here beyond emptiness (existence checks live in
    /// the service, navigation safety in the navigator).
    /// </summary>
    /// <param name="hasExplorerFolder">A real Explorer folder is known.</param>
    /// <param name="explorerVisitedAfterDialogSeen">
    /// Explorer was visited after this dialog first appeared (the "return"
    /// in "follows on return"). A dialog opened after the last Explorer visit
    /// already starts in the right place — navigating it would be a no-op at
    /// best, a focus fight at worst.</param>
    /// <param name="alreadySyncedToFolder">
    /// This dialog was already synced to this exact folder (prevents a
    /// navigate loop and repeated UIA walks on every foreground flicker).
    /// </param>
    public static bool ShouldSync(
        bool hasExplorerFolder,
        bool explorerVisitedAfterDialogSeen,
        bool alreadySyncedToFolder) =>
        hasExplorerFolder
        && explorerVisitedAfterDialogSeen
        && !alreadySyncedToFolder;
}
