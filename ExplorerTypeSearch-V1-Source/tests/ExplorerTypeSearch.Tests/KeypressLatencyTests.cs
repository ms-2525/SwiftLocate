using System.Diagnostics;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// End-to-end keypress→pixels timing (log.md honesty): the hook-thread press
/// stamp must flow into session.start / popup.show / popup.hide as keyMs, so
/// the log reports the perceived show/hide cost — not just the
/// session.start→popup.show middle slice, which understated it (live
/// sessions measured ~1s while the slice read ~13-30ms). The unlogged head
/// (hook→dispatch wait + classification) and tail (async first frame) are
/// where the missing time lives.
/// </summary>
[Collection("LoggerSerial")]
public sealed class KeypressLatencyTests : IDisposable
{
    private static readonly IntPtr Hwnd = new(0x6B65);
    private const string Folder = @"C:\Latency";

    public void Dispose() => TestTeardown.DrainLogger();

    private sealed class LatencyPopup : ISearchPopup
    {
        public bool Visible { get; private set; }
        public long ShowHookTs = -1;
        public long ShowSessionId = -1;

        bool ISearchPopup.IsVisible => Visible;
        public void ShowFor(IntPtr explorerHwnd, string folder, long hookTimestamp = 0, long sessionId = 0)
        {
            Visible = true;
            ShowHookTs = hookTimestamp;
            ShowSessionId = sessionId;
        }
        public void SetQuery(string query) { }
        public void ShowEmptyQuery() { }
        public void ShowEngineUnavailable() { }
        public void SetEverythingStatus(EverythingHostStatus status) { }
        public void SetQuerySelection(bool selected) { }
        public void SetSearching(bool searching) { }
        public void SetResults(IReadOnlyList<SearchResult> results, string query, bool truncated = false) { }
        public void SetError(string message) { }
        public void Hide() => Visible = false;
        public void MoveSelection(int delta) { }
        public void SelectFirst() { }
        public void SelectLast() { }
        public void ActivateSelected() { }
        public SearchResult? SelectedResult => null;
        public bool ContainsScreenPoint(int x, int y) => Visible;
    }

    private static bool WaitForCount(MemorySink sink, int count, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (sink.Count >= count) return true;
            Thread.Sleep(25);
        }
        return sink.Count >= count;
    }

    private static string? DetailFor(MemorySink sink, string @event) =>
        sink.Snapshot().Find(e => e.Event == @event)?.Detail;

    [Fact]
    public void KeyMs_UnknownStamp_ReturnsMinusOne()
    {
        Assert.Equal(-1, AppLogger.KeyMs(0));
        Assert.Equal(-1, AppLogger.KeyMs(-5));
    }

    [Fact]
    public void KeyMs_RecentStamp_ReturnsSmallNonNegative()
    {
        long ms = AppLogger.KeyMs(Stopwatch.GetTimestamp());
        Assert.True(ms >= 0 && ms < 5000, $"keyMs={ms}");
    }

    [Fact]
    public void KeyDispatchWait_LogsQueueMs()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.KeyDispatchWait(42);

        Assert.True(WaitForCount(sink, 1));
        string? detail = DetailFor(sink, AppLogEvents.KeyDispatchWait);
        Assert.NotNull(detail);
        Assert.Contains("queueMs=42", detail);
    }

    [Fact]
    public void WarmupDone_LogsElapsedAndOk()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.WarmupDone(12, ok: true);

        Assert.True(WaitForCount(sink, 1));
        string? detail = DetailFor(sink, AppLogEvents.AppWarmup);
        Assert.NotNull(detail);
        Assert.Contains("elapsedMs=12", detail);
        Assert.Contains("ok=True", detail);
    }

    [Fact]
    public void PopupColdShow_LogsColdMarker()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.PopupColdShow(9);

        Assert.True(WaitForCount(sink, 1));
        var line = sink.Snapshot().Find(e => e.Event == AppLogEvents.PopupCold);
        Assert.NotNull(line);
        Assert.Equal(9, line.SessionId);
    }

    [Fact]
    public void PopupFirstFrame_LogsKeyMs()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.PopupFirstFrame(3, 87);

        Assert.True(WaitForCount(sink, 1));
        string? detail = DetailFor(sink, AppLogEvents.PopupFirstFrame);
        Assert.NotNull(detail);
        Assert.Contains("keyMs=87", detail);
    }

    [Fact]
    public void FromVirtualKey_DefaultHookTimestamp_IsZero()
    {
        Assert.Equal(0, KeyboardEvent.FromVirtualKey(0x41).HookTimestamp);
        long ts = Stopwatch.GetTimestamp();
        Assert.Equal(ts, KeyboardEvent.FromVirtualKey(0x41, hookTimestamp: ts).HookTimestamp);
    }

    [Fact]
    public void StartSession_WithHookStamp_LogsKeyMsOnStartAndShow_AndForwardsToPopup()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new LatencyPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(Folder, "alpha.txt"), popup, new InlineInvoker());
        long ts = Stopwatch.GetTimestamp();

        orch.StartSessionAsync(Hwnd, Folder, 'a', default, ts);

        Assert.True(WaitForCount(sink, 4));
        string? startDetail = DetailFor(sink, AppLogEvents.SessionStart);
        string? showDetail = DetailFor(sink, AppLogEvents.PopupShow);
        Assert.NotNull(startDetail);
        Assert.NotNull(showDetail);
        Assert.Contains("keyMs=", startDetail);
        Assert.Contains("keyMs=", showDetail);
        Assert.Equal(ts, popup.ShowHookTs);
        Assert.True(popup.ShowSessionId > 0);
    }

    [Fact]
    public void StartSession_WithoutHookStamp_OmitsKeyMs()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new LatencyPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(Folder, "alpha.txt"), popup, new InlineInvoker());

        orch.StartSessionAsync(Hwnd, Folder, 'a');

        Assert.True(WaitForCount(sink, 4));
        Assert.DoesNotContain("keyMs=", DetailFor(sink, AppLogEvents.PopupShow) ?? string.Empty);
        Assert.Equal(0, popup.ShowHookTs);
    }

    [Fact]
    public void Escape_WithHookStamp_LogsKeyMsOnHide()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new LatencyPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(Folder, "alpha.txt"), popup, new InlineInvoker());
        orch.StartSessionAsync(Hwnd, Folder, 'a');
        Assert.True(WaitForCount(sink, 4));

        orch.Escape(Stopwatch.GetTimestamp());

        Assert.True(WaitForCount(sink, 6));
        string? hideDetail = DetailFor(sink, AppLogEvents.PopupHide);
        Assert.NotNull(hideDetail);
        Assert.Contains("keyMs=", hideDetail);
    }

    [Fact]
    public void Escape_WithoutHookStamp_OmitsKeyMs()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);
        var popup = new LatencyPopup();
        using var orch = new SearchOrchestrator(new InstantSearch(Folder, "alpha.txt"), popup, new InlineInvoker());
        orch.StartSessionAsync(Hwnd, Folder, 'a');
        Assert.True(WaitForCount(sink, 4));

        orch.Escape();

        Assert.True(WaitForCount(sink, 6));
        Assert.DoesNotContain("keyMs=", DetailFor(sink, AppLogEvents.PopupHide) ?? string.Empty);
    }
}
