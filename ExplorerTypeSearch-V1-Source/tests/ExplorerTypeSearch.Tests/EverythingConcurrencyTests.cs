using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

[CollectionDefinition("EverythingLive")]
public sealed class EverythingLiveCollection;

/// <summary>
/// Proves the Everything SDK serialization boundary: many concurrent scoped
/// searches must each return results from their OWN folder. Without the gate,
/// the SDK's process-global query state races and folders cross-contaminate.
/// Requires a running Everything instance with a live index; skips otherwise
/// (environment failure, reported distinctly from application failure).
/// Serialized with other live-SDK tests via the EverythingLive collection:
/// the SDK is process-global state, so live classes never run in parallel.
/// </summary>
[Collection("EverythingLive")]
public sealed class EverythingConcurrencyTests : IDisposable
{
    private readonly string _root = LiveIndexRoot.Create("ets-conc");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
        LiveIndexRoot.TryRemoveSharedRoot();
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task ConcurrentScopedSearchesStayInTheirOwnFolder()
    {
        // Fast environment gate (TEST-PLAN §9): when Everything IPC is down,
        // fail immediately with the ENVIRONMENT signal instead of burning
        // the 60s index poll below. (xUnit v2 core has no Assert.Skip, so the
        // gate keeps today's red ENVIRONMENT failure — just fast.) When IPC
        // is up the full poll + assertions still run unchanged.
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");
        var dirA = Path.Combine(_root, "A");
        var dirB = Path.Combine(_root, "B");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);

        const int perFolder = 15;
        for (int i = 0; i < perFolder; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(dirA, $"etsconcA{i:00}.txt"), "a");
            await File.WriteAllTextAsync(Path.Combine(dirB, $"etsconcB{i:00}.txt"), "b");
        }

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        // State-based wait for the live index; skip (don't fail) when the
        // environment cannot index in time.
        bool indexed = await WaitForIndexAsync(service, dirA, "etsconcA00", cts.Token);
        // Environment gate, kept distinct from application assertions: a failure
        // here means Everything did not index, not that the gate is broken.
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the concurrency fixture within 60s.");

        // 30 concurrent searches across two folders through one service instance.
        var tasks = new List<Task<(string Folder, string File, IReadOnlyList<SearchResult> Results)>>();
        for (int i = 0; i < perFolder; i++)
        {
            int n = i;
            // Engine-only (QueryCandidatesAsync): SearchAsync answers a plain
            // word from the folder walk BEFORE the static gate, so it would
            // never contend for the SDK's global query state.
            tasks.Add(Task.Run(async () =>
                (dirA, $"etsconcA{n:00}",
                 await service.QueryCandidatesAsync(
                     EverythingQueryBuilder.Build(dirA, $"etsconcA{n:00}"), 10, false, cts.Token))));
            tasks.Add(Task.Run(async () =>
                (dirB, $"etsconcB{n:00}",
                 await service.QueryCandidatesAsync(
                     EverythingQueryBuilder.Build(dirB, $"etsconcB{n:00}"), 10, false, cts.Token))));
        }

        var outcomes = await Task.WhenAll(tasks);

        Assert.Equal(perFolder * 2, outcomes.Length);
        foreach (var (folder, file, results) in outcomes)
        {
            Assert.NotEmpty(results);
            // Every result must belong to the query's own folder: no cross-talk.
            Assert.All(results, r =>
                Assert.StartsWith(folder + Path.DirectorySeparatorChar, r.FullPath,
                    StringComparison.OrdinalIgnoreCase));
            Assert.Contains(results, r =>
                r.FullPath.EndsWith(file + ".txt", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static async Task<bool> WaitForIndexAsync(
        EverythingSearchService service, string folder, string sentinel, CancellationToken token)
    {
        // Engine-only: the folder walk would report "indexed" before Everything did.
        string prepared = EverythingQueryBuilder.Build(folder, sentinel);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var results = await service.QueryCandidatesAsync(prepared, 5, false, token);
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
