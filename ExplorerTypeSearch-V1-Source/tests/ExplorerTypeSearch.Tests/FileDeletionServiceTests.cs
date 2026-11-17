using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// <see cref="FileDeletionService"/> non-destructive paths: missing/blank
/// targets never reach the Shell (no dialogs, no UI) and the boundary never
/// throws. Live Shell deletes (recycle confirm UI, permanent delete) are
/// deliberately NOT covered here — <c>SHFileOperationW</c> shows native
/// Explorer confirmation dialogs that would block an automated runner — and
/// belong to the owner manual E2E (scratch file via the popup).
/// </summary>
public sealed class FileDeletionServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Delete_BlankPath_Cancelled_NeverThrows(string? path)
    {
        var svc = new FileDeletionService();

        var outcome = svc.Delete(IntPtr.Zero, path!, permanent: false);

        Assert.Equal(FileDeletionOutcome.Cancelled, outcome);
    }

    [Fact]
    public void FlagsFor_PinsNativeConfirmAndTheTooLargeWarning()
    {
        // FOF_NOCONFIRMMKDIR | FOF_WANTNUKEWARNING | FOF_ALLOWUNDO
        Assert.Equal(0x4240, FileDeletionService.FlagsFor(permanent: false));
        // A permanent delete keeps the warning but asks for no undo.
        Assert.Equal(0x4200, FileDeletionService.FlagsFor(permanent: true));
    }

    [Fact]
    public void Delete_MissingPath_Cancelled_NeverThrows()
    {
        var svc = new FileDeletionService();
        string missing = Path.Combine(
            Path.GetTempPath(), Guid.NewGuid().ToString("N"), "nope.txt");

        var outcome = svc.Delete(IntPtr.Zero, missing, permanent: true);

        Assert.Equal(FileDeletionOutcome.Cancelled, outcome);
    }

    [Fact]
    public void Delete_InvalidPathChars_ReturnsFailed_NeverThrows()
    {
        var svc = new FileDeletionService();
        char bad = Path.GetInvalidPathChars().First(c => c != '\0');
        string path = @"C:\ets-bad" + bad + "name.txt";

        FileDeletionOutcome outcome = FileDeletionOutcome.Deleted;
        var exception = Record.Exception(() =>
            outcome = svc.Delete(IntPtr.Zero, path, permanent: false));

        Assert.Null(exception);
        Assert.NotEqual(FileDeletionOutcome.Deleted, outcome);
        Assert.True(
            outcome is FileDeletionOutcome.Cancelled or FileDeletionOutcome.Failed,
            $"outcome={outcome}");
    }
}

/// <summary>
/// <see cref="ExplorerSelectionService.TryRefocusFileList"/> fail-closed
/// guards: bogus windows never touch focus and never throw. Identification
/// and steer decisions live in <see cref="FileListFocusPolicyTests"/>; the
/// positive path (real Explorer frame after a Shell confirm) belongs to
/// the owner manual E2E (P1-01b) — CI has no session window to focus.
/// </summary>
public sealed class FileListRefocusTests
{
    [Fact]
    public void Refocus_ZeroHwnd_False_NeverThrows()
    {
        Assert.False(ExplorerSelectionService.TryRefocusFileList(IntPtr.Zero));
    }

    [Fact]
    public void Refocus_ForeignHwnd_False_NeverThrows()
    {
        // No test-runner window is the foreground Explorer session, so the
        // foreground-root guard must refuse — without touching focus.
        Assert.False(ExplorerSelectionService.TryRefocusFileList(new IntPtr(0xDE1)));
        Assert.False(ExplorerSelectionService.TryRefocusFileList(new IntPtr(0x12345678)));
    }
}
