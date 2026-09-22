using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;
using Xunit.Abstractions;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Live Everything proof and the 50 ms on-versus-off gate.
/// Everything's own index is out of scope; this checks our query and our timing.
/// </summary>
[Collection("EverythingLive")]
public sealed class SubfolderLiveProofTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "swiftlocate-subfolder-proof-" + Guid.NewGuid().ToString("N"));
    private readonly string _report;

    public SubfolderLiveProofTests(ITestOutputHelper output)
    {
        _output = output;
        _report = Path.Combine(Path.GetTempPath(), "swiftlocate-subfolder-timing.txt");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    [Trait("Category", "Live")]
    public async Task LiveFixture_OffHidesDeeperFile_OnShowsIt_AndStaysWithin50ms()
    {
        if (!new LiveEverythingHostEnvironment().IsIpcUp())
            Assert.Fail("ENVIRONMENT: Everything is not running.");

        string folder = Path.Combine(_root, "pdfs");
        Directory.CreateDirectory(Path.Combine(folder, "recent", "new"));
        await File.WriteAllTextAsync(Path.Combine(folder, "a.pdf"), "a");
        await File.WriteAllTextAsync(Path.Combine(folder, "recent", "new", "finder.pdf"), "f");

        var engine = new EverythingSearchService();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        bool indexed = await WaitForBothAsync(engine, folder, cts.Token);
        Assert.True(indexed, "ENVIRONMENT: Everything did not index the pdfs fixture in time.");

        var off = new SubfolderSearchDecorator(engine, new SubfolderSearchOptions());
        var onOptions = new SubfolderSearchOptions { IncludeSubfolders = true };
        var on = new SubfolderSearchDecorator(engine, onOptions);

        var offResults = await off.SearchAsync(folder, "pdf", 20, cts.Token);
        Assert.Contains(offResults, r => r.Name.Equals("a.pdf", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(offResults, r => r.Name.Equals("finder.pdf", StringComparison.OrdinalIgnoreCase));

        var onResults = await on.SearchAsync(folder, "pdf", 20, cts.Token);
        int directAt = IndexOf(onResults, "a.pdf");
        int deeperAt = IndexOf(onResults, "finder.pdf");
        Assert.True(directAt >= 0 && deeperAt > directAt, "direct hits then finder.pdf");
        Assert.Equal(@"recent\new\", onResults[deeperAt].RelativeDir);

        var offFetch = new List<double>();
        var onFetch = new List<double>();
        var offRender = new List<double>();
        var onRender = new List<double>();
        var offDispatch = new List<double>();
        var onDispatch = new List<double>();
        var probe = new DispatchProbe(engine);

        for (int i = 0; i < 5; i++)
        {
            await off.SearchAsync(folder, "pdf", 20, cts.Token);
            await on.SearchAsync(folder, "pdf", 20, cts.Token);
        }

        var offDecor = new SubfolderSearchDecorator(probe, new SubfolderSearchOptions());
        var onDecor = new SubfolderSearchDecorator(probe, onOptions);
        for (int i = 0; i < 31; i++)
        {
            probe.Arm();
            var sw = Stopwatch.StartNew();
            var offList = await offDecor.SearchAsync(folder, "pdf", 20, cts.Token);
            sw.Stop();
            offFetch.Add(sw.Elapsed.TotalMilliseconds);
            offDispatch.Add(probe.DispatchMs);

            probe.Arm();
            sw.Restart();
            var onList = await onDecor.SearchAsync(folder, "pdf", 20, cts.Token);
            sw.Stop();
            onFetch.Add(sw.Elapsed.TotalMilliseconds);
            onDispatch.Add(probe.DispatchMs);

            offRender.Add(TimeRender(offList));
            onRender.Add(TimeRender(onList));
        }

        double dispatchDeltaP50 = Percentile(onDispatch, 0.50) - Percentile(offDispatch, 0.50);
        double dispatchDeltaP95 = Percentile(onDispatch, 0.95) - Percentile(offDispatch, 0.95);
        double fetchDeltaP50 = Percentile(onFetch, 0.50) - Percentile(offFetch, 0.50);
        double fetchDeltaP95 = Percentile(onFetch, 0.95) - Percentile(offFetch, 0.95);
        double renderDeltaP50 = Percentile(onRender, 0.50) - Percentile(offRender, 0.50);
        double renderDeltaP95 = Percentile(onRender, 0.95) - Percentile(offRender, 0.95);
        var offEnd = offFetch.Zip(offRender, (a, b) => a + b).ToList();
        var onEnd = onFetch.Zip(onRender, (a, b) => a + b).ToList();
        double endDeltaP50 = Percentile(onEnd, 0.50) - Percentile(offEnd, 0.50);
        double endDeltaP95 = Percentile(onEnd, 0.95) - Percentile(offEnd, 0.95);

        string report =
            "dispatch p50 " + dispatchDeltaP50.ToString("0.00") + " p95 " + dispatchDeltaP95.ToString("0.00")
            + "\nfetch p50 " + fetchDeltaP50.ToString("0.00") + " p95 " + fetchDeltaP95.ToString("0.00")
            + "\nrender p50 " + renderDeltaP50.ToString("0.00") + " p95 " + renderDeltaP95.ToString("0.00")
            + "\nkeystroke-to-paint p50 " + endDeltaP50.ToString("0.00") + " p95 " + endDeltaP95.ToString("0.00")
            + "\noff fetch p50 " + Percentile(offFetch, 0.50).ToString("0.00")
            + " on fetch p50 " + Percentile(onFetch, 0.50).ToString("0.00")
            + "\noff fetch p95 " + Percentile(offFetch, 0.95).ToString("0.00")
            + " on fetch p95 " + Percentile(onFetch, 0.95).ToString("0.00");
        await File.WriteAllTextAsync(_report, report);
        _output.WriteLine(report);

        Assert.True(dispatchDeltaP50 <= 50 && dispatchDeltaP95 <= 50, report);
        Assert.True(fetchDeltaP50 <= 50 && fetchDeltaP95 <= 50, report);
        Assert.True(renderDeltaP50 <= 50 && renderDeltaP95 <= 50, report);
        Assert.True(endDeltaP50 <= 50 && endDeltaP95 <= 50, report);
    }

    private static double TimeRender(IReadOnlyList<SearchResult> results)
    {
        double ms = 0;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                TestApplication.Ensure();
                popup = new SearchPopup();
                popup.ShowFor(IntPtr.Zero, @"C:\pdfs");
                popup.SetIncludeSubfolders(true, 0.5);
                var sw = Stopwatch.StartNew();
                popup.SetResults(results, "pdf");
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
                popup.UpdateLayout();
                sw.Stop();
                ms = sw.Elapsed.TotalMilliseconds;
                _ = (ListBox)popup.FindName("ResultsList")!;
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Render timing hung.");
        Assert.True(error is null, error?.ToString());
        return ms;
    }

    private static async Task<bool> WaitForBothAsync(
        EverythingSearchService service, string folder, CancellationToken token)
    {
        var deadline = DateTime.UtcNow.AddSeconds(90);
        var on = new SubfolderSearchDecorator(
            service, new SubfolderSearchOptions { IncludeSubfolders = true });
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var results = await on.SearchAsync(folder, "pdf", 20, token);
                bool direct = results.Any(r => r.Name.Equals("a.pdf", StringComparison.OrdinalIgnoreCase)
                    && string.IsNullOrEmpty(r.RelativeDir));
                bool deeper = results.Any(r => r.Name.Equals("finder.pdf", StringComparison.OrdinalIgnoreCase)
                    && r.RelativeDir.Equals(@"recent\new\", StringComparison.OrdinalIgnoreCase));
                if (direct && deeper)
                    return true;
            }
            catch { }
            await Task.Delay(1000, token);
        }
        return false;
    }

    private static int IndexOf(IReadOnlyList<SearchResult> results, string name)
    {
        for (int i = 0; i < results.Count; i++)
        {
            if (results[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private static double Percentile(IReadOnlyList<double> values, double p)
    {
        var sorted = values.OrderBy(v => v).ToList();
        double rank = p * (sorted.Count - 1);
        int lo = (int)Math.Floor(rank);
        int hi = (int)Math.Ceiling(rank);
        if (lo == hi)
            return sorted[lo];
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (rank - lo);
    }

    private sealed class DispatchProbe : ISearchService
    {
        private readonly EverythingSearchService _inner;
        private Stopwatch? _sw;
        public double DispatchMs { get; private set; } = -1;

        public DispatchProbe(EverythingSearchService inner) => _inner = inner;

        public void Arm()
        {
            DispatchMs = -1;
            _sw = Stopwatch.StartNew();
        }

        public Task<IReadOnlyList<SearchResult>> SearchAsync(
            string folder, string text, int maxResults, CancellationToken cancellationToken)
        {
            if (_sw is not null && DispatchMs < 0)
                DispatchMs = _sw.Elapsed.TotalMilliseconds;
            return _inner.SearchAsync(folder, text, maxResults, cancellationToken);
        }

        public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
            string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
        {
            return _inner.QueryCandidatesAsync(preparedQuery, fetchLimit, matchPath, cancellationToken);
        }
    }
}
