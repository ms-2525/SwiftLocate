using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Live Everything search-service paths that need the real engine:
/// fail-fast on empty queries and over-long (>1023 char) result paths.
/// External-system carve-out: voidtools indexing internals are not tested —
/// only OUR handling (throw contract, truncation-safe row reads). Requires a
/// running Everything x64 with a live index; fails ENVIRONMENT-fast
/// otherwise (same convention as the other Live classes).
/// </summary>
[Collection("EverythingLive")]
public sealed class EverythingSearchServiceLiveTests : IDisposable
{
    private readonly string _root = LiveIndexRoot.Create("ets-deep");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
        LiveIndexRoot.TryRemoveSharedRoot();
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task DeepPath_ResultSurvivesUntruncated()
    {
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");

        // One directory deeper than the 1023-char native buffer: forces the
        // regrow-and-reread path so very deep results stay exact.
        string deep = _root;
        try
        {
            for (int i = 0; i < 25; i++)
                deep = Path.Combine(deep, "ets-deep-folder-" + i.ToString("00").PadRight(34, 'x'));
            Directory.CreateDirectory(deep);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is PathTooLongException)
        {
            Assert.Fail("ENVIRONMENT: OS refused the >1023-char fixture path: " + ex.GetType().Name);
            return;
        }

        const string file = "ets-deep-target.txt";
        await File.WriteAllTextAsync(Path.Combine(deep, file), "deep");
        Assert.True(deep.Length + 1 + file.Length > 1023, "Fixture must exceed the native buffer.");

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        bool indexed = await WaitForIndexAsync(service, deep, "ets-deep-target", cts.Token);
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the deep fixture within 60s.");

        // The service answers a plain word from the folder itself
        // (DirectFolderListing.AnswersWholeQuery), so the native row reader is
        // exercised through a prepared query on purpose: the >1023-char
        // regrow-and-reread path lives in QueryNative, not in the walk.
        var prepared = await service.QueryCandidatesAsync(
            EverythingQueryBuilder.Build(deep, "ets-deep-target"), 10, matchPath: false, cts.Token);
        var native = Assert.Single(prepared, r => r.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Path.Combine(deep, file), native.FullPath);

        var results = await service.SearchAsync(deep, "ets-deep-target", 10, cts.Token);
        var hit = Assert.Single(results, r => r.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(Path.Combine(deep, file), hit.FullPath);
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task FileTypeGroup_KeepsMatchingFilesAndFolders()
    {
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");

        string folder = Path.Combine(_root, "ets-type");
        Directory.CreateDirectory(Path.Combine(folder, "alpha-folder"));
        await File.WriteAllTextAsync(Path.Combine(folder, "alpha.pdf"), "p");
        await File.WriteAllTextAsync(Path.Combine(folder, "alpha.txt"), "t");

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        bool indexed = false;
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var seen = await service.SearchAsync(folder, "alpha", 20, cts.Token);
            if (seen.Any(row => row.Name.Equals("alpha.txt", StringComparison.OrdinalIgnoreCase)))
            {
                indexed = true;
                break;
            }
            await Task.Delay(500, cts.Token);
        }
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the file-type fixture within 60s.");

        var filtered = await service.SearchInFolderAsync(
            folder, "alpha", 20, "<ext:pdf|folder:>", cts.Token);
        Assert.Contains(filtered, row => row.Name.Equals("alpha.pdf", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(filtered, row => row.IsFolder && row.Name.Equals("alpha-folder", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(filtered, row => row.Name.Equals("alpha.txt", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A file that is already in the open folder must come back on the
    /// first search. Everything's index can lag behind the folder the
    /// person is looking at; waiting for the index would hide that.
    /// </summary>
    [Fact]
    [Trait("Category", "Live")]
    public async Task FreshFile_IsFoundOnTheFirstSearch()
    {
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");

        string folder = Path.Combine(_root, "ets visible");
        Directory.CreateDirectory(folder);
        const string name = "ets-visible-book.xlsx";
        await File.WriteAllTextAsync(Path.Combine(folder, name), "x");

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var results = await service.SearchAsync(folder, "ets-visible-book", 10, cts.Token);
        Assert.Contains(results, row => row.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<bool> WaitForIndexAsync(
        EverythingSearchService service, string folder, string sentinel, CancellationToken token)
    {
        // The wait must prove the INDEX has the fixture, so it goes through a
        // prepared query (the native row reader) — a plain word is answered by
        // the folder walk (DirectFolderListing.AnswersWholeQuery) and would
        // report "indexed" before Everything caught up.
        string prepared = EverythingQueryBuilder.Build(folder, sentinel);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var results = await service.QueryCandidatesAsync(
                    prepared, 5, matchPath: false, token);
                if (results.Any(r => r.FullPath.EndsWith(sentinel + ".txt",
                    StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            catch { }
            await Task.Delay(1000, token);
        }
        return false;
    }
}
