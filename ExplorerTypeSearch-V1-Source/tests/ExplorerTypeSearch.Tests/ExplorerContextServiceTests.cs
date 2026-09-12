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
    public void TryResolveFolder_BogusHwnd_ReturnsEmpty_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(string.Empty, ExplorerContextService.TryResolveFolder(new IntPtr(0x7FFF0001))));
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
