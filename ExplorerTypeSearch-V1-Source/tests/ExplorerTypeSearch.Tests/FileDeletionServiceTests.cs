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
    public void Delete_MissingPath_Cancelled_NeverThrows()
    {
        var svc = new FileDeletionService();
        string missing = Path.Combine(
            Path.GetTempPath(), Guid.NewGuid().ToString("N"), "nope.txt");

        var outcome = svc.Delete(IntPtr.Zero, missing, permanent: true);

        Assert.Equal(FileDeletionOutcome.Cancelled, outcome);
    }
}
