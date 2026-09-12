using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Shared test doubles for orchestrator suites (one owner — F2 audit):
/// <see cref="InlineInvoker"/> (synchronous UI dispatch), <see
/// cref="InstantSearch"/> (one canned result, parameterized by the two
/// strings that actually varied across suites), and <see cref="MemorySink"/>
/// (plain recording log sink). Scenario fakes stay local to their suite
/// (recording popups asserting different contracts, gated/capturing
/// invokers, failure-simulating sinks) — unifying those would rename
/// members inside test bodies.
/// <see cref="DrainLogger"/> is the shared teardown behind it: detach the
/// sink, bound-drain the queue, reset counters. <c>EverythingHostOrchestratorTests</c>
/// keeps its shorter drain-free reset (no queued logging on that path —
/// forcing the drain there would add teardown timing, not remove a fork).
/// </summary>
internal sealed class InlineInvoker : IUiInvoker
{
    public Task<bool> InvokeAsync(Func<bool> render) => Task.FromResult(render());

    /// <summary>Tests run single-threaded: the post-paint post runs inline,
    /// preserving production order (render, then mirror) with zero timing.</summary>
    public void Post(Action work) => work();
}

/// <summary>Instantly-completing search returning one canned file result.</summary>
internal sealed class InstantSearch : ISearchService
{
    private readonly IReadOnlyList<SearchResult> _results;

    public InstantSearch(string folder, string fileName) =>
        _results = new[] { new SearchResult(fileName, folder + "\\" + fileName, false) };

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken) =>
        Task.FromResult(_results);
}

/// <summary>Plain thread-safe recording log sink (no failure simulation —
/// <c>AppLoggerTests</c> keeps its own simulating sink).</summary>
internal sealed class MemorySink : IAppLogSink
{
    private readonly object _gate = new();
    private readonly List<AppLogEvent> _events = new();
    public void Emit(AppLogEvent e) { lock (_gate) { _events.Add(e); } }
    public List<AppLogEvent> Snapshot() { lock (_gate) { return new List<AppLogEvent>(_events); } }
    public int Count { get { lock (_gate) { return _events.Count; } } }
}

/// <summary>Shared xUnit teardown: detach the log sink, bound-drain any
/// queued events (10s ceiling — a wedged queue fails the suite by timeout,
/// never hangs it), reset counters. Never throws.</summary>
internal static class TestTeardown
{
    public static void DrainLogger()
    {
        try
        {
            AppLogger.Configure(null, AppLogLevel.Information);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (AppLogger.PendingCount > 0 && DateTime.UtcNow < deadline)
                Thread.Sleep(20);
            AppLogger.ResetCounters();
        }
        catch { }
    }
}
