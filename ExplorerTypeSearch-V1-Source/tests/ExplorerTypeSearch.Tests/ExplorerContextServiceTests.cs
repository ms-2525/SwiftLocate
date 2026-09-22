using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Folder probe used by dialog folder-follow (<see
/// cref="ExplorerContextService.TryResolveFolder"/>): resolves the shown
/// folder from the event window itself so Win11 Alt+Tab focus flapping cannot
/// silently drop visits. Only the fail-closed facts run headless here (zero /
/// bogus handles); positive resolution needs a live Explorer window and is
/// proven by the owner walkthrough + the dialog.explorer log lines.
/// </summary>
public sealed class ExplorerContextServiceTests
{
    [Fact]
    public void TryResolveFolder_ZeroHwnd_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, ExplorerContextService.TryResolveFolder(IntPtr.Zero));
    }

    [Fact]
    public void GetForegroundRoot_Zero_ReturnsZero()
    {
        Assert.Equal(IntPtr.Zero, ExplorerContextService.GetForegroundRoot(IntPtr.Zero));
    }

    [Fact]
    public void PrimeFromForeground_Zero_NeverThrows()
    {
        var svc = new ExplorerContextService();
        var exception = Record.Exception(() => svc.PrimeFromForeground(IntPtr.Zero));
        Assert.Null(exception);
    }

    [Fact]
    public void ClassifyActiveContext_NeverThrows_AndAssignsOutParams()
    {
        var svc = new ExplorerContextService();
        ExplorerContextKind kind = ExplorerContextKind.FileList;
        IntPtr hwnd = new(1);
        string folder = "sentinel";
        var exception = Record.Exception(() =>
            kind = svc.ClassifyActiveContext(out hwnd, out folder));
        Assert.Null(exception);
        Assert.True(Enum.IsDefined(kind));
        _ = hwnd;
        Assert.NotNull(folder);
    }

    [Fact]
    public void TryResolveFolder_BogusHwnd_ReturnsEmpty_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(string.Empty, ExplorerContextService.TryResolveFolder(new IntPtr(0x7FFF0001))));
        Assert.Null(exception);
    }

    // Foreground-primed fast start (200ms budget): the first keystroke reuses
    // the watcher's off-path classification only when live HWND + title +
    // focus class ALL match the primed snapshot. Anything else falls back to
    // the slow verified path — the matcher below is the whole gate.

    [Fact]
    public void TryMatchPrimed_FullMatch_ReturnsFolder()
    {
        var hwnd = new IntPtr(0xA);
        bool ok = ExplorerContextService.TryMatchPrimed(
            hwnd, "Docs", @"C:\Docs", "DirectUIHWND",
            hwnd, "Docs", "DirectUIHWND", out string folder);
        Assert.True(ok);
        Assert.Equal(@"C:\Docs", folder);
    }

    [Fact]
    public void TryMatchPrimed_HwndChanged_NoMatch_WindowSwitched()
    {
        bool ok = ExplorerContextService.TryMatchPrimed(
            new IntPtr(0xA), "Docs", @"C:\Docs", "DirectUIHWND",
            new IntPtr(0xB), "Docs", "DirectUIHWND", out string folder);
        Assert.False(ok);
        Assert.Equal(string.Empty, folder);
    }

    [Fact]
    public void TryMatchPrimed_TitleChanged_NoMatch_NavigatedAway()
    {
        var hwnd = new IntPtr(0xA);
        bool ok = ExplorerContextService.TryMatchPrimed(
            hwnd, "Docs", @"C:\Docs", "DirectUIHWND",
            hwnd, "Pics", "DirectUIHWND", out string folder);
        Assert.False(ok);
        Assert.Equal(string.Empty, folder);
    }

    [Fact]
    public void TryMatchPrimed_FocusChanged_NoMatch_LeftFileList()
    {
        var hwnd = new IntPtr(0xA);
        bool ok = ExplorerContextService.TryMatchPrimed(
            hwnd, "Docs", @"C:\Docs", "DirectUIHWND",
            hwnd, "Docs", "Edit", out string folder);
        Assert.False(ok);
        Assert.Equal(string.Empty, folder);
    }

    [Fact]
    public void TryMatchPrimed_EmptyPrime_NeverMatches_FailClosed()
    {
        Assert.False(ExplorerContextService.TryMatchPrimed(
            IntPtr.Zero, "Docs", @"C:\Docs", "DirectUIHWND",
            new IntPtr(0xA), "Docs", "DirectUIHWND", out _));
        Assert.False(ExplorerContextService.TryMatchPrimed(
            new IntPtr(0xA), string.Empty, @"C:\Docs", "DirectUIHWND",
            new IntPtr(0xA), "Docs", "DirectUIHWND", out _));
        Assert.False(ExplorerContextService.TryMatchPrimed(
            new IntPtr(0xA), "Docs", string.Empty, "DirectUIHWND",
            new IntPtr(0xA), "Docs", "DirectUIHWND", out _));
        Assert.False(ExplorerContextService.TryMatchPrimed(
            new IntPtr(0xA), "Docs", @"C:\Docs", string.Empty,
            new IntPtr(0xA), "Docs", "DirectUIHWND", out _));
    }

    [Fact]
    public void PrimeFileListContext_EmptyFolder_NeverPrimes_NeverThrows()
    {
        var svc = new ExplorerContextService();
        var exception = Record.Exception(() =>
        {
            svc.PrimeFileListContext(new IntPtr(0xA), string.Empty);
            svc.PrimeFileListContext(IntPtr.Zero, @"C:\Docs");
        });
        Assert.Null(exception);
    }

    // Hang guard (2026-09-12: rapid cross-monitor typing ghosted the popup as
    // "not responding" and Windows offered End Task — no crash line in log.md
    // because the UI thread was blocked, not crashed). The per-keystroke fast
    // path must verify the cheap Win32 HWND first and only then pay for the
    // UIA focus-class read — and bursts in one window must reuse that read.

    [Fact]
    public void IsSameWindow_Match_ReturnsTrue()
    {
        Assert.True(ExplorerContextService.IsSameWindow(new IntPtr(0xA), new IntPtr(0xA)));
    }

    [Fact]
    public void IsSameWindow_HwndChanged_ReturnsFalse_WindowSwitched()
    {
        Assert.False(ExplorerContextService.IsSameWindow(new IntPtr(0xA), new IntPtr(0xB)));
    }

    [Fact]
    public void IsSameWindow_ZeroSession_NeverMatches()
    {
        Assert.False(ExplorerContextService.IsSameWindow(IntPtr.Zero, IntPtr.Zero));
        Assert.False(ExplorerContextService.IsSameWindow(IntPtr.Zero, new IntPtr(0xA)));
    }

    [Fact]
    public void IsSameWindow_ZeroForeground_ReturnsFalse()
    {
        Assert.False(ExplorerContextService.IsSameWindow(new IntPtr(0xA), IntPtr.Zero));
    }

    [Fact]
    public void ShouldReuseFocusClass_SameHwndFresh_Reuses()
    {
        long now = 1_000_000;
        Assert.True(ExplorerContextService.ShouldReuseFocusClass(
            new IntPtr(0xA), now - 100, new IntPtr(0xA), now));
    }

    [Fact]
    public void ShouldReuseFocusClass_HwndChanged_NoReuse()
    {
        long now = 1_000_000;
        Assert.False(ExplorerContextService.ShouldReuseFocusClass(
            new IntPtr(0xA), now, new IntPtr(0xB), now));
    }

    [Fact]
    public void ShouldReuseFocusClass_ZeroCached_NoReuse()
    {
        long now = 1_000_000;
        Assert.False(ExplorerContextService.ShouldReuseFocusClass(
            IntPtr.Zero, now, IntPtr.Zero, now));
    }

    [Fact]
    public void ShouldReuseFocusClass_Expired_NoReuse()
    {
        long now = 1_000_000;
        Assert.False(ExplorerContextService.ShouldReuseFocusClass(
            new IntPtr(0xA), now - ExplorerContextService.FocusClassCacheTtlMs - 1,
            new IntPtr(0xA), now));
    }

    [Fact]
    public void ShouldReuseFocusClass_AtBoundary_NoReuse()
    {
        // Exactly TTL old is stale (< TTL reuses, == TTL does not).
        long now = 1_000_000;
        Assert.False(ExplorerContextService.ShouldReuseFocusClass(
            new IntPtr(0xA), now - ExplorerContextService.FocusClassCacheTtlMs,
            new IntPtr(0xA), now));
    }
}
