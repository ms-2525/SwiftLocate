using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Live proof that builder-escaped queries (spaces, brackets) still match on
/// real Everything 1.4.1. Requires a running Everything instance with a live
/// index; reports ENVIRONMENT distinctly (index timeout is not an app failure).
/// Serialized with other live-SDK tests via the EverythingLive collection.
/// </summary>
[Collection("EverythingLive")]
public sealed class EverythingQueryBuilderLiveTests : IDisposable
{
    private readonly string _root = LiveIndexRoot.Create("ets-qblive");

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
        LiveIndexRoot.TryRemoveSharedRoot();
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task EscapedQueries_MatchLive()
    {
        // Fast environment gate (TEST-PLAN §9): fail immediately with the
        // ENVIRONMENT signal when IPC is down instead of burning the 60s
        // index poll below. (xUnit v2 core has no Assert.Skip, so the gate
        // keeps today's red ENVIRONMENT failure — just fast.)
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "etsqb annual report.txt"), "a");
        await File.WriteAllTextAsync(Path.Combine(_root, "etsqb[file].txt"), "b");

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        bool indexed = await WaitForIndexAsync(service, cts.Token);
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the query-builder live fixture within 60s.");

        // Engine-only: SearchAsync answers a plain word from the folder walk, so
        // it would never exercise the builder's escaping against Everything.
        var spaced = await service.QueryCandidatesAsync(
            EverythingQueryBuilder.Build(_root, "etsqb annual report"), 10, matchPath: false, cts.Token);
        Assert.Contains(spaced, r => r.FullPath.EndsWith("etsqb annual report.txt", StringComparison.OrdinalIgnoreCase));
        Assert.All(spaced, r => Assert.StartsWith(_root + Path.DirectorySeparatorChar, r.FullPath, StringComparison.OrdinalIgnoreCase));

        var bracket = await service.QueryCandidatesAsync(
            EverythingQueryBuilder.Build(_root, "etsqb[file]"), 10, matchPath: false, cts.Token);
        Assert.Contains(bracket, r => r.FullPath.EndsWith("etsqb[file].txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task WildcardQueries_MatchLive_EverythingOwnsGlob()
    {
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");
        Directory.CreateDirectory(_root);
        await File.WriteAllTextAsync(Path.Combine(_root, "etsWcInv.txt"), "a");
        await File.WriteAllTextAsync(Path.Combine(_root, "etsWcInvoice.txt"), "b");
        await File.WriteAllTextAsync(Path.Combine(_root, "my-etsWcInv.txt"), "c");
        await File.WriteAllTextAsync(Path.Combine(_root, "etsWqA.txt"), "d");
        await File.WriteAllTextAsync(Path.Combine(_root, "etsWq.txt"), "e");
        await File.WriteAllTextAsync(Path.Combine(_root, "etsWqAB.txt"), "f");

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        bool indexed = await WaitForWildcardIndexAsync(service, cts.Token);
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the wildcard live fixture within 60s.");

        var star = await service.SearchAsync(_root, "etsWcInv*", 10, cts.Token);
        Assert.Contains(star, r => r.FullPath.EndsWith("etsWcInv.txt", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(star, r => r.FullPath.EndsWith("etsWcInvoice.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(star, r => r.FullPath.EndsWith("my-etsWcInv.txt", StringComparison.OrdinalIgnoreCase));

        var question = await service.SearchAsync(_root, "etsWq?.txt", 10, cts.Token);
        Assert.Contains(question, r => r.FullPath.EndsWith("etsWqA.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(question, r => r.FullPath.EndsWith("etsWq.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(question, r => r.FullPath.EndsWith("etsWqAB.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task ParentScope_ExcludesSubfolders_UsersReportedBug()
    {
        // Fast environment gate (TEST-PLAN §9): fail immediately with the
        // ENVIRONMENT signal when IPC is down instead of burning the 60s
        // index poll below. (xUnit v2 core has no Assert.Skip, so the gate
        // keeps today's red ENVIRONMENT failure — just fast.)
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything IPC is down — start Everything x64 and rerun live tests.");
        // Regression: the old bare "folder\" scope was recursive — a file in
        // a SUBFOLDER with the same token leaked into results. parent: must
        // return direct children only.
        string sub = Path.Combine(_root, "Sub");
        Directory.CreateDirectory(sub);
        await File.WriteAllTextAsync(Path.Combine(_root, "etsScopeTop.txt"), "a");
        await File.WriteAllTextAsync(Path.Combine(sub, "etsScopeSub.txt"), "b");

        var service = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        bool indexed = await WaitForScopeIndexAsync(service, cts.Token);
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the scope live fixture within 60s.");

        var results = await service.SearchAsync(_root, "etsScope", 10, cts.Token);
        Assert.Contains(results, r => r.FullPath.EndsWith("etsScopeTop.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(results, r => r.FullPath.EndsWith("etsScopeSub.txt", StringComparison.OrdinalIgnoreCase));

        // A plain word is answered from the folder itself now, so the ENGINE's
        // own parent: semantics are pinned through a prepared query: the guard
        // must still fail if the builder ever goes back to a recursive scope.
        var engine = await service.QueryCandidatesAsync(
            EverythingQueryBuilder.Build(_root, "etsScope"), 100, matchPath: false, cts.Token);
        Assert.Contains(engine, r => r.FullPath.EndsWith("etsScopeTop.txt", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(engine, r => r.FullPath.EndsWith("etsScopeSub.txt", StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> WaitForScopeIndexAsync(EverythingSearchService service, CancellationToken token)
    {
        // Engine-only on purpose: a plain word is answered by the folder walk,
        // so SearchAsync would report "indexed" before Everything caught up.
        string prepared = EverythingQueryBuilder.Build(_root, "etsScopeTop");
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var results = await service.QueryCandidatesAsync(
                    prepared, 5, matchPath: false, token);
                if (results.Any(r => r.FullPath.EndsWith("etsScopeTop.txt", StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            catch { }
            await Task.Delay(1000, token);
        }
        return false;
    }

    private async Task<bool> WaitForWildcardIndexAsync(EverythingSearchService service, CancellationToken token)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                // Wildcard on purpose: a plain word is also answered from
                // DirectFolderListing, so it would report "indexed" before
                // Everything caught up — exactly the shortcut the wildcard
                // assertions below cannot use. "*etsWc*" therefore waits for
                // the INDEX, which is what this helper promises.
                var results = await service.SearchAsync(_root, "*etsWc*", 10, token);
                bool hasInv = results.Any(r => r.FullPath.EndsWith("etsWcInv.txt", StringComparison.OrdinalIgnoreCase));
                bool hasInvoice = results.Any(r => r.FullPath.EndsWith("etsWcInvoice.txt", StringComparison.OrdinalIgnoreCase));
                bool hasEmbedded = results.Any(r => r.FullPath.EndsWith("my-etsWcInv.txt", StringComparison.OrdinalIgnoreCase));
                if (hasInv && hasInvoice && hasEmbedded)
                    return true;
            }
            catch { }
            await Task.Delay(1000, token);
        }
        return false;
    }

    private async Task<bool> WaitForIndexAsync(EverythingSearchService service, CancellationToken token)
    {
        // Engine-only on purpose: a plain word is answered by the folder walk
        // (DirectFolderListing.AnswersWholeQuery), so SearchAsync would report
        // "indexed" before Everything caught up.
        string prepared = EverythingQueryBuilder.Build(_root, "etsqb annual report");
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var results = await service.QueryCandidatesAsync(
                    prepared, 5, matchPath: false, token);
                if (results.Any(r => r.FullPath.EndsWith("etsqb annual report.txt", StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            catch { }
            await Task.Delay(1000, token);
        }
        return false;
    }
}
