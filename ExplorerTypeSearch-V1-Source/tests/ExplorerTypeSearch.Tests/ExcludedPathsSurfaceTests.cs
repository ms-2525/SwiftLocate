using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Excluded folders must be honoured by the service that answers the Explorer
/// popup, not only by the store's own unit tests (audit 17/11/2026, C5/I3:
/// removing this call site left the whole suite green). The plain word is
/// answered by the folder read, so no Everything index is needed.
/// </summary>
public sealed class ExcludedPathsSurfaceTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "ets-excl-surface-" + Guid.NewGuid().ToString("N"));

    public ExcludedPathsSurfaceTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "xskip"));
        File.WriteAllText(Path.Combine(_root, "x1.txt"), "keep");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public async Task FolderReadAnswer_DropsTheExcludedFolder()
    {
        var service = new EverythingSearchService(
            new ExcludedPaths([Path.Combine(_root, "xskip")]));

        IReadOnlyList<SearchResult> rows =
            await service.SearchAsync(_root, "x", 20, CancellationToken.None);

        Assert.Equal([Path.Combine(_root, "x1.txt")], rows.Select(r => r.FullPath));
    }

    [Fact]
    public async Task WithoutExclusions_TheSameFolderIsListed()
    {
        // Control: proves the folder above is a real match, so the first test
        // can only pass because of the exclusion.
        var service = new EverythingSearchService();

        IReadOnlyList<SearchResult> rows =
            await service.SearchAsync(_root, "x", 20, CancellationToken.None);

        Assert.Contains(Path.Combine(_root, "xskip"), rows.Select(r => r.FullPath));
        Assert.Equal(2, rows.Count);
    }
}
