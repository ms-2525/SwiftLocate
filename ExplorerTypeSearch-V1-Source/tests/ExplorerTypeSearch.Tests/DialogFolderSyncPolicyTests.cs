using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Folder-follow decision contract (see <see cref="DialogFolderSyncPolicy"/>):
/// a dialog follows Explorer only on return — known folder, visited after the
/// dialog appeared, not already synced there. Pure truth table: no OS, no
/// dialogs needed. OS delivery (foreground events, UIA navigation) is proven
/// by the owner walkthrough, not here.
/// </summary>
public sealed class DialogFolderSyncPolicyTests
{
    [Fact]
    public void NoFolder_NeverSyncs()
    {
        Assert.False(DialogFolderSyncPolicy.ShouldSync(
            hasExplorerFolder: false,
            explorerVisitedAfterDialogSeen: true,
            alreadySyncedToFolder: false));
    }

    [Fact]
    public void FreshDialog_NotAReturn_NeverSyncs()
    {
        // Dialog opened after the last Explorer visit: it already starts
        // where the app put it — steering it would fight app placement
        // (e.g. Word opening at the document's folder).
        Assert.False(DialogFolderSyncPolicy.ShouldSync(
            hasExplorerFolder: true,
            explorerVisitedAfterDialogSeen: false,
            alreadySyncedToFolder: false));
    }

    [Fact]
    public void AlreadySynced_NeverRepeats()
    {
        Assert.False(DialogFolderSyncPolicy.ShouldSync(
            hasExplorerFolder: true,
            explorerVisitedAfterDialogSeen: true,
            alreadySyncedToFolder: true));
    }

    [Fact]
    public void ReturnToDialog_Syncs()
    {
        Assert.True(DialogFolderSyncPolicy.ShouldSync(
            hasExplorerFolder: true,
            explorerVisitedAfterDialogSeen: true,
            alreadySyncedToFolder: false));
    }
}
