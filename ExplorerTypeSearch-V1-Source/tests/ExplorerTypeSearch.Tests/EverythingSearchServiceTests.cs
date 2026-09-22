using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Your-side <see cref="EverythingSearchService"/> fail-fast paths that do
/// not need a live IPC index: empty/illegal input throws before QueryW, and
/// an already-cancelled token never enters the native query. External-system
/// carve-out: voidtools indexer internals are not tested here.
/// </summary>
public sealed class EverythingSearchServiceTests
{
    [Fact]
    public async Task EmptyQuery_ThrowsArgumentException_WithoutRequiringIpc()
    {
        var service = new EverythingSearchService();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SearchAsync(@"C:\Temp", "   ", 10, CancellationToken.None));
    }

    [Fact]
    public async Task EmptyFolder_ThrowsArgumentException()
    {
        var service = new EverythingSearchService();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SearchAsync("  ", "invoice", 10, CancellationToken.None));
    }

    [Fact]
    public async Task FolderContainingQuote_ThrowsArgumentException()
    {
        var service = new EverythingSearchService();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.SearchAsync("C:\\Te\"st", "invoice", 10, CancellationToken.None));
    }

    [Fact]
    public async Task AlreadyCancelledToken_ThrowsOperationCanceled()
    {
        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.SearchAsync(@"C:\Temp", "invoice", 10, cts.Token));
    }
}
