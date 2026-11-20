using System.Diagnostics;
using System.Runtime.InteropServices;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// TDD §16 diagnostics: level filtering, PII sanitization, session/request
/// correlation, sink-failure survival, and hook-boundary non-blocking.
/// Single class (xUnit runs one class sequentially) because AppLogger's
/// sink/level are process-shared statics; Dispose restores + quiesces.
/// Shares the LoggerSerial collection with StaleOrderingTests for the same
/// reason (both classes reconfigure the shared static sink/level).
/// </summary>
[Collection("LoggerSerial")]
public sealed class AppLoggerTests : IDisposable
{
    private sealed class MemorySink : IAppLogSink
    {
        private readonly object _gate = new();
        private readonly List<AppLogEvent> _events = new();

        /// <summary>When set and returning true, Emit throws (broken-sink simulation).</summary>
        public Func<AppLogEvent, bool>? ThrowOn { get; set; }

        /// <summary>When set, Emit blocks until the event fires (wedged-sink simulation).</summary>
        public ManualResetEventSlim? BlockOn { get; set; }

        public void Emit(AppLogEvent e)
        {
            BlockOn?.Wait();
            if (ThrowOn?.Invoke(e) == true)
                throw new InvalidOperationException("sink boom");
            lock (_gate) { _events.Add(e); }
        }

        public List<AppLogEvent> Snapshot()
        {
            lock (_gate) { return new List<AppLogEvent>(_events); }
        }

        public int Count
        {
            get { lock (_gate) { return _events.Count; } }
        }
    }

    public void Dispose()
    {
        try
        {
            // Leave no trace: drop leftovers to the null sink, wait for the
            // shared worker to quiesce, restore defaults. The wedge test
            // already released + drained inside its own finally.
            AppLogger.DiagnosticsLocked = false;
            AppLogger.Configure(null, AppLogLevel.Information);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (AppLogger.PendingCount > 0 && DateTime.UtcNow < deadline)
                Thread.Sleep(20);
            AppLogger.ResetCounters();
        }
        catch { }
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

    [Fact]
    public void LevelFiltering_OnlyMinimumAndAboveAreDelivered()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Warning);

        Assert.False(AppLogger.IsEnabled(AppLogLevel.Debug));
        Assert.False(AppLogger.IsEnabled(AppLogLevel.Information));
        Assert.True(AppLogger.IsEnabled(AppLogLevel.Warning));
        Assert.True(AppLogger.IsEnabled(AppLogLevel.Error));

        AppLogger.ContextClassified("FileList", new IntPtr(1)); // Debug
        AppLogger.SessionStart(1, "FileList", new IntPtr(1));    // Information
        AppLogger.ActivationFallback(1, "RevealWithSelect", "invalid-op"); // Warning
        AppLogger.ActivationFailed(1, "RevealWithSelect", "com");          // Error

        Assert.True(WaitForCount(sink, 2), "warning + error must be delivered");
        Thread.Sleep(300); // let any straggler arrive; there must be none
        var events = sink.Snapshot();
        Assert.Equal(2, events.Count);
        Assert.All(events, e => Assert.True(e.Level >= AppLogLevel.Warning));
        Assert.Contains(events, e => e.Event == AppLogEvents.ActivationFallback);
        Assert.Contains(events, e => e.Event == AppLogEvents.ActivationFailed);
    }

    [Fact]
    public void SanitizedContent_NeverContainsRawUserContent()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        string evilPath = "C:\\Users\\secret-user\\invoice-final-QUX.txt";
        string evilQuery = "secret invoice qux 123";
        var evilError = new IOException("access denied: " + evilPath);

        AppLogger.SessionStart(7, "FileList", new IntPtr(0x1234));
        AppLogger.QueryDispatch(7, 42, evilQuery.Length, AppLogger.FolderId(evilPath));
        AppLogger.QueryComplete(7, 42, 4, 9);
        AppLogger.EverythingError(7, 42, 3, AppLogger.ErrorCategory(evilError));
        AppLogger.EverythingHost("InstalledStopped", "start", 1);
        AppLogger.ActivationDecision(7, "OpenWithShell", isFolder: false, exists: true);
        AppLogger.ActivationSuccess(7, "OpenWithShell", 11);
        AppLogger.SessionEnd(7, SessionEndReasons.Activated);

        Assert.True(WaitForCount(sink, 8), "all 8 events must arrive");
        string log = string.Join("\n", sink.Snapshot().ConvertAll(e => e.ToJsonLine()));

        Assert.DoesNotContain("secret-user", log);
        Assert.DoesNotContain("invoice-final", log);
        Assert.DoesNotContain("C:\\", log);
        Assert.DoesNotContain("C:/", log);
        Assert.DoesNotContain(evilQuery, log);
        Assert.DoesNotContain("access denied", log);
        // Safe metadata survives: lengths, counts, timings, codes, categories.
        Assert.Contains($"qLen={evilQuery.Length}", log);
        Assert.Contains("results=4;elapsedMs=9", log);
        Assert.Contains("code=3;cat=io", log);
        Assert.Contains("status=InstalledStopped;action=start;starts=1", log);
        Assert.Contains("\"ev\":\"everything.host\"", log);
        Assert.Contains("action=OpenWithShell;isFolder=False;exists=True", log);
    }

    [Fact]
    public void Sanitizers_FolderIdIsStableHash_ErrorCategoryIsFixedVocab()
    {
        string a = "C:\\Users\\someone\\Documents";
        string b = "C:\\Users\\someone\\Downloads";

        string idA1 = AppLogger.FolderId(a);
        string idA2 = AppLogger.FolderId(a);
        Assert.Equal(idA1, idA2);
        Assert.Equal(8, idA1.Length);
        Assert.NotEqual(a, idA1);
        Assert.NotEqual(idA1, AppLogger.FolderId(b));
        Assert.Equal("none", AppLogger.FolderId(null));
        Assert.Equal("none", AppLogger.FolderId(string.Empty));

        Assert.Equal("none", AppLogger.ErrorCategory(null));
        Assert.Equal("cancelled", AppLogger.ErrorCategory(new OperationCanceledException()));
        Assert.Equal("com", AppLogger.ErrorCategory(new COMException("x")));
        Assert.Equal("win32", AppLogger.ErrorCategory(new System.ComponentModel.Win32Exception(2)));
        Assert.Equal("access", AppLogger.ErrorCategory(new UnauthorizedAccessException()));
        Assert.Equal("io", AppLogger.ErrorCategory(new IOException("x")));
        Assert.Equal("timeout", AppLogger.ErrorCategory(new TimeoutException()));
        Assert.Equal("argument", AppLogger.ErrorCategory(new ArgumentException("x")));
        Assert.Equal("invalid-op", AppLogger.ErrorCategory(new InvalidOperationException("x")));
        Assert.Equal("unknown", AppLogger.ErrorCategory(new Exception("x")));

        Assert.Equal("none", AppLogger.ExceptionType(null));
        Assert.Equal("System.InvalidOperationException",
            AppLogger.ExceptionType(new InvalidOperationException("x")));
        Assert.Equal("0x0", AppLogger.HResultHex(null));
        Assert.Equal("0x80131509", AppLogger.HResultHex(new InvalidOperationException("x")));
    }

    /// <summary>
    /// Crash-line diagnostics (added after the 2026-09-10 first-render crash):
    /// the unhandled-event line must carry the exception TYPE + HResult so
    /// the log alone names the root cause — while the message (may embed
    /// paths/queries) must never appear.
    /// </summary>
    [Fact]
    public void AppUnhandledException_LogsTypeAndHResultWithoutMessage()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.AppUnhandled(new InvalidOperationException("secret-path-C:\\boom"));

        Assert.True(WaitForCount(sink, 1), "crash line must be delivered");
        string log = string.Join("\n", sink.Snapshot().ConvertAll(e => e.ToJsonLine()));
        Assert.Contains("\"ev\":\"app.unhandled\"", log);
        Assert.Contains("cat=invalid-op", log);
        Assert.Contains("type=System.InvalidOperationException", log);
        Assert.Contains("hr=0x80131509", log);
        Assert.DoesNotContain("secret-path", log);
    }

    [Fact]
    public void Correlation_SessionFlowSharesIdsInOrder()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.SessionStart(7, "FileList", new IntPtr(0xABCD));
        AppLogger.PopupShow(7, new IntPtr(0xABCD));
        AppLogger.QueryDispatch(7, 42, 5, "a1b2c3d4");
        AppLogger.ResultStale(7, 41, "superseded");
        AppLogger.QueryComplete(7, 42, 3, 12);
        AppLogger.ActivationDecision(7, "NavigateInExistingWindow", isFolder: true, exists: true);
        AppLogger.ActivationSuccess(7, "NavigateInExistingWindow", 30);
        AppLogger.SessionEnd(7, SessionEndReasons.Activated);
        AppLogger.PopupHide(7, SessionEndReasons.Activated);

        Assert.True(WaitForCount(sink, 9), "full session flow must arrive");
        var events = sink.Snapshot();
        string[] expected =
        [
            AppLogEvents.SessionStart, AppLogEvents.PopupShow,
            AppLogEvents.QueryDispatch, AppLogEvents.ResultStale,
            AppLogEvents.QueryComplete, AppLogEvents.ActivationDecision,
            AppLogEvents.ActivationSuccess, AppLogEvents.SessionEnd,
            AppLogEvents.PopupHide,
        ];
        Assert.Equal(expected, events.ConvertAll(e => e.Event).ToArray());
        Assert.All(events, e => Assert.Equal(7, e.SessionId));
        foreach (var e in events)
        {
            if (e.Event is AppLogEvents.QueryDispatch or AppLogEvents.ResultStale or AppLogEvents.QueryComplete)
                Assert.True(e.RequestId is 42 or 41, $"request id on {e.Event}");
        }
    }

    [Fact]
    public void SinkFailure_NeverThrowsAndIsCounted()
    {
        var sink = new MemorySink { ThrowOn = _ => true };
        AppLogger.Configure(sink, AppLogLevel.Debug);
        AppLogger.ResetCounters();

        // None of these may throw even though every Emit explodes.
        AppLogger.AppStartup();
        AppLogger.HookInstalled();
        AppLogger.SessionStart(9, "FileList", IntPtr.Zero);
        AppLogger.QueryDispatch(9, 1, 3, "deadbeef");
        AppLogger.QueryComplete(9, 1, 2, 5);
        AppLogger.EverythingError(9, 1, 1, "com");
        AppLogger.ActivationFailed(9, "OpenWithShell", "unknown");
        AppLogger.Unexpected("test", "unknown");
        AppLogger.AppShutdown();

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (AppLogger.SinkErrorCount == 0 && DateTime.UtcNow < deadline)
            Thread.Sleep(25);
        Assert.True(AppLogger.SinkErrorCount > 0, "sink explosions must be counted, not raised");
        Assert.Equal(0, sink.Count);
    }

    [Fact]
    public void WedgedSink_LoggingNeverBlocksCallers_DropsAreCounted()
    {
        var gate = new ManualResetEventSlim(false);
        var sink = new MemorySink { BlockOn = gate };
        try
        {
            AppLogger.Configure(sink, AppLogLevel.Debug);
            AppLogger.ResetCounters();

            // Wedge the background drain, then burst far past the 1024 cap.
            // Every call must still return promptly: drops, never blocks.
            const int burst = 3000;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < burst; i++)
                AppLogger.QueryDispatch(99, i, 4, "wedged");
            sw.Stop();

            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10),
                $"3000 log calls with a wedged sink took {sw.Elapsed} — logging blocked the caller");
            Assert.True(AppLogger.DroppedCount > 0, "overflow must drop + count, never block");

            // Release the wedge and wait until every queued event drained
            // into THIS sink, so the next test starts from an empty queue.
            long target = burst - AppLogger.DroppedCount;
            gate.Set();
            Assert.True(WaitForCount(sink, (int)target, 15000),
                $"wedged events never drained (got {sink.Count}, want {target})");
        }
        finally
        {
            gate.Set();
            sink.BlockOn = null;
        }
    }

    /// <summary>
    /// Owner split 2026-10-11, locked 2026-11-12: the shipped Release exe is
    /// Information-only. The dev (Debug) build always logs Debug — its level
    /// is locked, so no toggle can quiet it.
    /// </summary>
    [Theory]
    [InlineData(true, AppLogLevel.Debug)]
    [InlineData(false, AppLogLevel.Information)]
    public void ResolveStartupLevel_ShippedIsInformation_DevIsAlwaysDebug(
        bool debugBuild, AppLogLevel expected)
    {
        Assert.Equal(expected, AppLogger.ResolveStartupLevel(debugBuild));
    }

    [Fact]
    public void DiagnosticsLocked_RefusesLevelChanges_UntilUnlocked()
    {
        AppLogLevel previous = AppLogger.MinimumLevel;
        try
        {
            AppLogger.MinimumLevel = AppLogLevel.Debug;
            AppLogger.DiagnosticsLocked = true;

            AppLogger.MinimumLevel = AppLogLevel.Information;

            Assert.Equal(AppLogLevel.Debug, AppLogger.MinimumLevel);
        }
        finally
        {
            AppLogger.DiagnosticsLocked = false;
            AppLogger.MinimumLevel = previous;
        }
    }

    [Fact]
    public void FileSink_WritesSanitizedJsonLines()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ets-logtest-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var fileSink = new AppLogFileSink(dir))
            {
                fileSink.Emit(new AppLogEvent(
                    DateTimeOffset.UtcNow, AppLogLevel.Information,
                    AppLogCategories.Search, AppLogEvents.QueryComplete, 5, 6,
                    "results=4;elapsedMs=9"));
            } // disposed (handle released) before reading: AV scanners may briefly hold new files

            string path = Path.Combine(dir, AppLogFileSink.FileName);
            Assert.True(File.Exists(path), "exe-folder log.md must be created");
            string content = string.Empty;
            bool read = false;
            for (int i = 0; i < 10 && !read; i++)
            {
                try
                {
                    content = File.ReadAllText(path);
                    read = true;
                }
                catch (IOException)
                {
                    Thread.Sleep(200);
                }
            }
            Assert.True(read, "log file must become readable");
            Assert.StartsWith("# SwiftLocate diagnostics", content);
            Assert.Contains("Give this file to an AI agent", content);
            Assert.Contains("\"ev\":\"query.complete\"", content);
            Assert.Contains("\"s\":5", content);
            Assert.Contains("\"r\":6", content);
            Assert.Contains("results=4;elapsedMs=9", content);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void DialogTraceEvents_CarryHashesAndHwndsOnly()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        string folder = "C:\\Users\\secret-user\\Documents";
        AppLogger.DialogSeen(new IntPtr(0xD1A6), "notepad");
        AppLogger.DialogExplorerNoted(AppLogger.FolderId(folder));
        AppLogger.DialogCommitStarted(new IntPtr(0xD1A6), AppLogger.FolderId(folder));
        AppLogger.DialogSynced(AppLogger.FolderId(folder), true);
        AppLogger.DialogVerifyResult("aaaa1111", "bbbb2222");
        AppLogger.DialogSyncSkipped(DialogSyncReasons.MovedOn);

        Assert.True(WaitForCount(sink, 6), "all 6 dialog trace events must arrive");
        string log = string.Join("\n", sink.Snapshot().ConvertAll(e => e.ToJsonLine()));
        Assert.DoesNotContain("secret-user", log);
        Assert.DoesNotContain("C:\\", log);
        Assert.Contains("\"ev\":\"dialog.seen\"", log);
        Assert.Contains("\"ev\":\"dialog.explorer\"", log);
        Assert.Contains("\"ev\":\"dialog.commit\"", log);
        Assert.Contains("\"ev\":\"dialog.sync\"", log);
        Assert.Contains("\"ev\":\"dialog.verify\"", log);
        Assert.Contains("reason=moved-on", log);
        Assert.Contains("hwnd=0xd1a6;proc=notepad", log);
        Assert.Contains("before=aaaa1111;after=bbbb2222;changed=True", log);
    }

    [Fact]
    public void SanitizeProcessName_FoldsHostileValues()
    {
        Assert.Equal("notepad", AppLogger.SanitizeProcessName("notepad"));
        Assert.Equal("#32770", AppLogger.SanitizeProcessName("#32770"));
        Assert.Equal("unknown", AppLogger.SanitizeProcessName(null));
        Assert.Equal("unknown", AppLogger.SanitizeProcessName("   "));
        // Path separators and spaces never survive into the line shape.
        Assert.DoesNotContain("\\", AppLogger.SanitizeProcessName("C:\\evil\\x.exe"));
        Assert.DoesNotContain(" ", AppLogger.SanitizeProcessName("evil proc"));
    }

    [Fact]
    public void EverythingQueryException_CarriesErrorCode()
    {
        var ex = new EverythingQueryException(7);
        Assert.Equal(7, ex.ErrorCode);
        Assert.Contains("7", ex.Message);
        Assert.IsAssignableFrom<InvalidOperationException>(ex);
        Assert.Equal("invalid-op", AppLogger.ErrorCategory(ex));
    }

    [Fact]
    public void KeyIgnored_IsDebugHookEventWithReasonOnly()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.KeyIgnored(KeyIgnoreReasons.Nav, "idle");

        Assert.True(WaitForCount(sink, 1), "key-ignored event must arrive");
        var e = sink.Snapshot()[0];
        Assert.Equal(AppLogLevel.Debug, e.Level);
        Assert.Equal(AppLogCategories.Hook, e.Category);
        Assert.Equal(AppLogEvents.KeyIgnored, e.Event);
        Assert.Equal("reason=nav;session=idle", e.Detail);
    }

    [Fact]
    public void KeyOwned_IsDebugHookEventWithKeyCodeOnly()
    {
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.KeyOwned(11, KeyOwnershipPolicy.VkBack);

        Assert.True(WaitForCount(sink, 1), "key-owned event must arrive");
        var e = sink.Snapshot()[0];
        Assert.Equal(AppLogLevel.Debug, e.Level);
        Assert.Equal(AppLogCategories.Hook, e.Category);
        Assert.Equal(AppLogEvents.KeyOwned, e.Event);
        Assert.Equal(11, e.SessionId);
        Assert.Equal("vk=0x8", e.Detail);
    }

    [Fact]
    public void FilePickerSkipped_IsDebugContextEvent_WithGateAndFocusOnly()
    {
        // Owner report 2026-11-14: the popup's refusal used to be silent, so
        // "typed in the file list and nothing opened" had no cause in log.md.
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.FilePickerSkipped(
            FilePickerSkipReasons.Focus, "DirectUIHWND", 0);

        Assert.True(WaitForCount(sink, 1), "picker.skip event must arrive");
        var e = sink.Snapshot()[0];
        Assert.Equal(AppLogLevel.Debug, e.Level);
        Assert.Equal(AppLogCategories.Context, e.Category);
        Assert.Equal(AppLogEvents.FilePickerSkipped, e.Event);
        Assert.Equal("reason=focus;fclass=DirectUIHWND;fid=0", e.Detail);
    }

    [Fact]
    public void FilePickerSkippedDetail_FoldsAHostileClass_AndNullFocus()
    {
        // A class name is OS metadata, but the line shape still wins: path
        // separators, spaces and quotes never survive into the detail.
        Assert.Equal("reason=folder;fclass=unknown;fid=0",
            AppLogger.FilePickerSkippedDetail(FilePickerSkipReasons.Folder, null, 0));
        Assert.DoesNotContain("\\",
            AppLogger.FilePickerSkippedDetail(FilePickerSkipReasons.Focus, "C:\\evil class", 1148));
        Assert.DoesNotContain(" ",
            AppLogger.FilePickerSkippedDetail(FilePickerSkipReasons.Focus, "C:\\evil class", 1148));
    }

    [Fact]
    public void LogEvent_ToJsonLine_EscapesControlCharacters()
    {
        var e = new AppLogEvent(
            new DateTimeOffset(2026, 9, 10, 12, 0, 0, TimeSpan.Zero),
            AppLogLevel.Information, AppLogCategories.App, AppLogEvents.Unexpected,
            null, null, "a\"b\nc\tde");

        string line = e.ToJsonLine();

        Assert.Contains("\\\"", line);
        Assert.Contains("\\n", line);
        Assert.Contains("\\t", line);
        Assert.DoesNotContain("\n", line);
        Assert.DoesNotContain("\r", line);
    }

    [Fact]
    public void FileSink_RolloverOnOversize_CreatesSequencedFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ets-logroll-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, AppLogFileSink.FileName), new byte[5L * 1024 * 1024 + 1]);

            using (var fileSink = new AppLogFileSink(dir))
            {
                fileSink.Emit(new AppLogEvent(
                    DateTimeOffset.UtcNow, AppLogLevel.Information,
                    AppLogCategories.App, AppLogEvents.AppStartup, null, null, "v=1"));
            }

            Assert.True(File.Exists(Path.Combine(dir, "log-1.md")),
                "oversize log.md must roll to a sequenced file");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void FileSink_Rotation_KeepsThreeFiles_RingOrder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ets-logring-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "log-1.md"), "middle");
            File.WriteAllText(Path.Combine(dir, "log-2.md"), "oldest");
            Oversize(Path.Combine(dir, AppLogFileSink.FileName));

            for (int i = 0; i < 3; i++)
            {
                using (var fileSink = new AppLogFileSink(dir))
                {
                    fileSink.Emit(new AppLogEvent(
                        DateTimeOffset.UtcNow, AppLogLevel.Information,
                        AppLogCategories.App, AppLogEvents.AppStartup, null, null, $"v={i}"));
                }

                Assert.Equal(3, Directory.GetFiles(dir, "log*.md").Length);

                if (i == 0)
                {
                    // log-1 moved down to log-2; the old log-2 ("oldest") is gone.
                    Assert.Equal("middle", File.ReadAllText(Path.Combine(dir, "log-2.md")));
                }

                Oversize(Path.Combine(dir, AppLogFileSink.FileName));
            }

            Assert.Contains("v=2", File.ReadAllText(Path.Combine(dir, AppLogFileSink.FileName)));
            Assert.Contains("v=1", File.ReadAllText(Path.Combine(dir, "log-1.md")));
            Assert.Contains("v=0", File.ReadAllText(Path.Combine(dir, "log-2.md")));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static void Oversize(string path)
    {
        using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        fs.Write(new byte[5L * 1024 * 1024 + 1]);
    }

    [Fact]
    public void FileSink_BlankDirectory_FallsBackWithoutThrowing_AndDisposeIsIdempotent()
    {
        var sink = new AppLogFileSink("   ");
        try
        {
            sink.Emit(new AppLogEvent(
                DateTimeOffset.UtcNow, AppLogLevel.Information,
                AppLogCategories.App, AppLogEvents.AppStartup, null, null, "v=1"));
        }
        finally
        {
            sink.Dispose();
            sink.Dispose();
        }
    }

    [Fact]
    public void FileSink_DefaultLocation_IsBesideTheConfig()
    {
        // Single log home (owner request 2026-09-28): every build writes
        // beside settings.json (%LocalAppData%\SwiftLocate\log.md) — never
        // beside the exe, so a TFM/publish move cannot strand the
        // diagnostics. Pure path pin with no emit, so the test never
        // appends to the owner's real log.
        string? expected = AppLogFileSink.TryAppDataDirectory();
        Assert.False(string.IsNullOrWhiteSpace(expected));
        Assert.Equal(expected, AppLogFileSink.ResolveDirectory());
    }

    [Fact]
    public void FileSink_ExplicitDirectory_WritesHeaderAndLine()
    {
        // The old default-location test only showed the call did not throw
        // (audit 2026-09-28). Write behavior is pinned here against an
        // isolated temp dir (never the resolved home, which is the owner's
        // real log): header prefix plus the emitted line must land.
        string directory = Path.Combine(
            Path.GetTempPath(), "ets-sink-" + Guid.NewGuid().ToString("N"));
        using (var sink = new AppLogFileSink(directory))
        {
            sink.Emit(new AppLogEvent(
                DateTimeOffset.UtcNow, AppLogLevel.Information,
                AppLogCategories.App, AppLogEvents.AppStartup, null, null, "v=1"));
        }

        string path = Path.Combine(directory, AppLogFileSink.FileName);
        Assert.True(File.Exists(path), "the sink must create log.md in the given directory");
        string content = string.Empty;
        bool read = false;
        for (int i = 0; i < 10 && !read; i++)
        {
            try
            {
                content = File.ReadAllText(path);
                read = true;
            }
            catch (IOException)
            {
                Thread.Sleep(200); // AV scanners may briefly hold a new file
            }
        }
        Assert.True(read, "the default log file must become readable");
        Assert.StartsWith("# SwiftLocate diagnostics", content);
        Assert.Contains("\"ev\":\"app.startup\"", content);
    }

    [Fact]
    public void FileSink_UnwritableDirectory_DropsWithoutThrowing()
    {
        // A broken disk path must never take down the app: the open fails,
        // every Emit is dropped, Dispose stays safe.
        using var sink = new AppLogFileSink("C:\\ets-unwritable-\0-dir");
        var exception = Record.Exception(() =>
        {
            sink.Emit(new AppLogEvent(
                DateTimeOffset.UtcNow, AppLogLevel.Information,
                AppLogCategories.App, AppLogEvents.AppStartup, null, null, "v=1"));
            sink.Dispose();
        });
        Assert.Null(exception);
    }

    [Fact]
    public void FileSink_UnwritablePrimary_FallsBackToFallbackDirectory()
    {
        // The MSIX shape: the primary (package folder) cannot be written;
        // the sink must open in the fallback instead of giving up.
        string fallback = Path.Combine(
            Path.GetTempPath(), "ets-logfallback-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var sink = new AppLogFileSink("C:\\ets-unwritable-\0-dir", fallback))
            {
                sink.Emit(new AppLogEvent(
                    DateTimeOffset.UtcNow, AppLogLevel.Information,
                    AppLogCategories.App, AppLogEvents.AppStartup, null, null, "v=1"));
            }

            string path = Path.Combine(fallback, AppLogFileSink.FileName);
            Assert.True(File.Exists(path), "fallback log.md must be created");
            Assert.Contains("app.startup", File.ReadAllText(path));
        }
        finally
        {
            try { Directory.Delete(fallback, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SlowStages_EscalateToWarning_SoTheReleaseLogCapturesThem()
    {
        // The owner's report is "3-4 seconds". The Release exe logs
        // Information and above, so a slow stage must be a Warning; a Debug
        // line would be invisible in exactly the log we need.
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.KeyDispatchWait(250);
        AppLogger.GlobalSearchQuery("final", 1200, 85, 2, 14);
        AppLogger.GlobalSearchQueryCancelled(900);
        AppLogger.GlobalSearchStages(
            900, 100, 20, 2, 30, 600, 340, 40, 0, 85, true, false, false);
        AppLogger.GlobalSearchPaint(400, 106, 3);

        Assert.True(WaitForCount(sink, 5), "all five slow events must arrive");
        Assert.All(sink.Snapshot(), e => Assert.Equal(AppLogLevel.Warning, e.Level));
    }

    [Fact]
    public void FastStages_StayAtDebug()
    {
        // Normal typing must not fill the log with warnings.
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.KeyDispatchWait(5);
        AppLogger.GlobalSearchQuery("final", 80, 20, 1, 4);
        AppLogger.GlobalSearchQueryCancelled(10);
        AppLogger.GlobalSearchStages(
            80, 30, 20, 1, 10, 0, 0, 10, 0, 20, true, true, false);
        AppLogger.GlobalSearchPaint(40, 21, 3);

        Assert.True(WaitForCount(sink, 5), "all five fast events must arrive");
        Assert.All(sink.Snapshot(), e => Assert.Equal(AppLogLevel.Debug, e.Level));
    }

    [Fact]
    public void FailedPathTail_IsAWarning_EvenWhenTheAnswerWasFast()
    {
        // The name rows were kept, so the owner saw results; the engine still
        // needs a look, and the Release log must carry that fact.
        var sink = new MemorySink();
        AppLogger.Configure(sink, AppLogLevel.Debug);

        AppLogger.GlobalSearchStages(
            100, 50, 10, 1, 10, 40, 0, 10, 0, 10, true, false, true);

        Assert.True(WaitForCount(sink, 1));
        AppLogEvent e = Assert.Single(sink.Snapshot());
        Assert.Equal(AppLogLevel.Warning, e.Level);
        Assert.Contains("pathFailed=True", e.Detail);
    }
}
