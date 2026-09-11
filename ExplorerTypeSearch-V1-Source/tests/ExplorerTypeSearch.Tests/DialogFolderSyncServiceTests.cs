using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Folder-follow state contract (see <see cref="DialogFolderSyncService"/>):
/// Explorer visits version the state, dialog sightings pin it, and sync is a
/// one-shot per folder per dialog. Ordering is sequence-based (no clock), so
/// these tests are deterministic. Uses the real temp directory for existence
/// probes — no disk writes, no dialogs.
/// </summary>
public sealed class DialogFolderSyncServiceTests
{
    private static readonly IntPtr Dialog = new(0xD1A6);
    private static readonly IntPtr OtherDialog = new(0x0BAD);

    private static string ExistingFolder() =>
        Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static string MissingFolder() =>
        Path.Combine(Path.GetTempPath(), "ets-dialog-sync-missing-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void UnknownDialog_NeverSyncs()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteExplorerFolder(ExistingFolder());

        Assert.False(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(string.Empty, target);
    }

    [Fact]
    public void ExplorerFirst_DialogAfter_NotAReturn_NoSync()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteExplorerFolder(ExistingFolder());
        sync.NoteDialogSeen(Dialog);

        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.NotReturn, sync.SyncBlockReason(Dialog));
    }

    [Fact]
    public void DialogOpen_ExplorerVisited_Return_SyncsOnce()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());

        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(ExistingFolder(), target);

        sync.MarkSynced(Dialog, target);
        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.AlreadySynced, sync.SyncBlockReason(Dialog));
    }

    [Fact]
    public void NewExplorerFolder_ReArmsSync()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());
        sync.MarkSynced(Dialog, ExistingFolder());

        string other = Path.Combine(ExistingFolder(), "System32");
        if (!Directory.Exists(other))
            other = Environment.GetFolderPath(Environment.SpecialFolder.System);
        sync.NoteExplorerFolder(other);

        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(other, target);
    }

    [Fact]
    public void SameFolderRevisit_DoesNotReArm()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());
        sync.MarkSynced(Dialog, ExistingFolder());

        // Re-clicking the same Explorer folder is not a new visit.
        sync.NoteExplorerFolder(ExistingFolder());

        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
    }

    [Fact]
    public void MissingOrEmptyFolder_NeverRecorded()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(MissingFolder());
        sync.NoteExplorerFolder(string.Empty);
        sync.NoteExplorerFolder(null);

        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.NoFolder, sync.SyncBlockReason(Dialog));
    }

    [Fact]
    public void Dialogs_TrackedIndependently()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteDialogSeen(OtherDialog);
        sync.NoteExplorerFolder(ExistingFolder());

        sync.MarkSynced(Dialog, ExistingFolder());

        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.True(sync.ShouldSyncDialog(OtherDialog, out _));
    }

    [Fact]
    public void NoteExplorerFolder_ReportsWhetherVisitWasRecorded()
    {
        var sync = new DialogFolderSyncService();

        Assert.True(sync.NoteExplorerFolder(ExistingFolder()));
        // Same-folder re-visit is not a new visit.
        Assert.False(sync.NoteExplorerFolder(ExistingFolder()));
        Assert.False(sync.NoteExplorerFolder(MissingFolder()));
        Assert.False(sync.NoteExplorerFolder(string.Empty));
        Assert.False(sync.NoteExplorerFolder(null));
    }

    [Fact]
    public void ZeroHwnd_AlwaysIgnored_NeverThrows()
    {
        var sync = new DialogFolderSyncService();

        var exception = Record.Exception(() =>
        {
            sync.NoteDialogSeen(IntPtr.Zero);
            sync.NoteExplorerFolder(ExistingFolder());
            sync.ShouldSyncDialog(IntPtr.Zero, out _);
            sync.MarkSynced(IntPtr.Zero, ExistingFolder());
            sync.SyncBlockReason(IntPtr.Zero);
        });
        Assert.Null(exception);
        Assert.False(sync.ShouldSyncDialog(IntPtr.Zero, out _));
    }
}
