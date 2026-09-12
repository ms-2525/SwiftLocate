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
}
