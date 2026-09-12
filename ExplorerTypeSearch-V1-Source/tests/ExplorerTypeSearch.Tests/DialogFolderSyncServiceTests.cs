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

    private static string OtherExistingFolder()
    {
        string other = Path.Combine(ExistingFolder(), "System32");
        return Directory.Exists(other)
            ? other
            : Environment.GetFolderPath(Environment.SpecialFolder.System);
    }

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
    public void ManyDialogs_EvictionBounded_ServiceKeepsWorking()
    {
        // Past the 64-dialog cap the tracker evicts instead of growing
        // forever — and a fresh dialog still syncs normally afterwards.
        var sync = new DialogFolderSyncService();
        for (int i = 0; i < 70; i++)
            sync.NoteDialogSeen(new IntPtr(0xD000 + i));

        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());

        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(ExistingFolder(), target);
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

        string other = OtherExistingFolder();
        sync.NoteExplorerFolder(other);

        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(other, target);
    }

    [Fact]
    public void InWindowFolderChange_WithoutNewVisit_ReArmsSync()
    {
        // Owner log 2026-09-12: click Explorer, change folder inside that
        // already-focused window, click the picker immediately. No second
        // foreground visit fires, so last-folder stays on the old path and
        // ShouldSync skipped as already-synced. Live re-read (Refresh) of
        // the new path must re-arm. Same-path Refresh must not.
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());
        sync.MarkSynced(Dialog, ExistingFolder());

        Assert.False(sync.RefreshExplorerFolder(ExistingFolder()));
        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.AlreadySynced, sync.SyncBlockReason(Dialog));

        string other = OtherExistingFolder();
        Assert.True(sync.RefreshExplorerFolder(other));
        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(other, target);
    }

    [Fact]
    public void RefreshExplorerFolder_SamePath_DoesNotImpersonateAVisit()
    {
        // Opening a picker while Explorer is already showing a folder is
        // not a Quick Switch return. A live re-read of that same folder
        // must not bump the visit version.
        var sync = new DialogFolderSyncService();
        sync.NoteExplorerFolder(ExistingFolder());
        sync.NoteDialogSeen(Dialog);

        Assert.False(sync.RefreshExplorerFolder(ExistingFolder()));
        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.NotReturn, sync.SyncBlockReason(Dialog));
    }

    [Fact]
    public void RefreshExplorerFolder_MissingOrEmpty_Ignored()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());

        Assert.False(sync.RefreshExplorerFolder(MissingFolder()));
        Assert.False(sync.RefreshExplorerFolder(string.Empty));
        Assert.False(sync.RefreshExplorerFolder(null));
        Assert.Equal(ExistingFolder(), sync.LastExplorerFolder);
        Assert.True(sync.ShouldSyncDialog(Dialog, out _));
    }

    [Fact]
    public void ExplorerAlreadyOpen_DialogThenSameFolderClick_IsAReturn()
    {
        // The owner's real workflow: Explorer is already showing a folder,
        // a picker opens, they click that same Explorer window, then the
        // picker. Clicking Explorer is the "return" even when the folder
        // string did not change — skipping same-folder visits made Quick
        // Switch a no-op in Excel/Notepad/Notepad++.
        var sync = new DialogFolderSyncService();
        sync.NoteExplorerFolder(ExistingFolder());
        sync.NoteDialogSeen(Dialog);
        Assert.False(sync.ShouldSyncDialog(Dialog, out _));

        Assert.True(sync.NoteExplorerFolder(ExistingFolder()));
        Assert.True(sync.ShouldSyncDialog(Dialog, out string target));
        Assert.Equal(ExistingFolder(), target);
    }

    [Fact]
    public void SameFolderRevisit_DoesNotReArm()
    {
        var sync = new DialogFolderSyncService();
        sync.NoteDialogSeen(Dialog);
        sync.NoteExplorerFolder(ExistingFolder());
        sync.MarkSynced(Dialog, ExistingFolder());

        // After a successful sync, Alt+Tab ping-pong on the same folder
        // must not navigate again — already-synced is the loop guard
        // (the click still counts as a visit so a later NEW folder re-arms).
        sync.NoteExplorerFolder(ExistingFolder());

        Assert.False(sync.ShouldSyncDialog(Dialog, out _));
        Assert.Equal(DialogSyncReasons.AlreadySynced, sync.SyncBlockReason(Dialog));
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
        // Same-folder re-click is still a visit (the foreground click is
        // the Quick Switch return); already-synced is what blocks loops.
        Assert.True(sync.NoteExplorerFolder(ExistingFolder()));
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
