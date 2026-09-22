using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Single-instance mutex: second acquire fails while the first guard is
/// alive, succeeds again after dispose. Throwaway mutex names per test so
/// they never collide with a real running SwiftLocate.
/// <para/>
/// Serialized via LoggerSerial: AppLogger_AlreadyRunning reconfigures the
/// GLOBAL AppLogger sink and asserts a single queued event, so any parallel
/// logger writer (session.start/popup.show from AppControllerTests) would
/// pollute its snapshot — the same hazard the WPF suites serialize for.
/// </summary>
[Collection("LoggerSerial")]
public sealed class SingleInstanceGuardTests
{
    private static string UniqueName(string tag) =>
        $"Local\\SwiftLocateTest-{tag}-{Guid.NewGuid():N}";

    [Fact]
    public void SecondAcquire_FailsWhileFirstGuardAlive()
    {
        string name = UniqueName(nameof(SecondAcquire_FailsWhileFirstGuardAlive));
        Assert.True(SingleInstanceGuard.TryAcquire(name, out var first));
        try
        {
            Assert.NotNull(first);
            Assert.False(SingleInstanceGuard.TryAcquire(name, out var second));
            Assert.Null(second);
        }
        finally
        {
            first?.Dispose();
        }
    }

    [Fact]
    public void Acquire_SucceedsAgainAfterDispose()
    {
        string name = UniqueName(nameof(Acquire_SucceedsAgainAfterDispose));
        Assert.True(SingleInstanceGuard.TryAcquire(name, out var first));
        first?.Dispose();
        first?.Dispose();

        Assert.True(SingleInstanceGuard.TryAcquire(name, out var second));
        try
        {
            Assert.NotNull(second);
        }
        finally
        {
            second?.Dispose();
        }
    }

    [Fact]
    public void TryAcquire_RejectsBlankName()
    {
        Assert.False(SingleInstanceGuard.TryAcquire(string.Empty, out var guard));
        Assert.Null(guard);
    }

    [Fact]
    public void TryAcquire_WhitespaceName_FalseNullGuard()
    {
        Assert.False(SingleInstanceGuard.TryAcquire("   ", out var guard));
        Assert.Null(guard);
    }

    [Fact]
    public void MutexName_IsLocalSessionScope()
    {
        Assert.StartsWith("Local\\", SingleInstanceGuard.MutexName, StringComparison.Ordinal);
        Assert.Contains("SwiftLocate", SingleInstanceGuard.MutexName, StringComparison.Ordinal);
    }

    [Fact]
    public void AppLogger_AlreadyRunning_EnqueuesClosedVocabEvent()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Information);
        try
        {
            AppLogger.AppAlreadyRunning();
            Assert.True(WaitForCount(sink, 1), "already-running line must be delivered");
            var e = Assert.Single(sink.Snapshot());
            Assert.Equal(AppLogEvents.AppAlreadyRunning, e.Event);
            Assert.Equal(AppLogCategories.App, e.Category);
        }
        finally
        {
            TestTeardown.DrainLogger();
        }
    }

    private static bool WaitForCount(MemorySink sink, int count, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (sink.Count >= count)
                return true;
            Thread.Sleep(20);
        }
        return sink.Count >= count;
    }
}
