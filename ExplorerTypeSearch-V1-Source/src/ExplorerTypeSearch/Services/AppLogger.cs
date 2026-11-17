using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Log severity. Exact vocabulary from TDD §16: Debug, Information, Warning, Error.
/// Default minimum is Information: per-keystroke Debug events are filtered in
/// production (TDD: "Do not log every keyboard event in production").
/// </summary>
public enum AppLogLevel
{
    Debug = 0,
    Information = 1,
    Warning = 2,
    Error = 3,
}

/// <summary>
/// Fixed event categories. One per subsystem so a session can be followed
/// keystroke → request → Everything → render → activation/cancel by grep.
/// </summary>
public static class AppLogCategories
{
    public const string App = "app";
    public const string Hook = "hook";
    public const string Context = "context";
    public const string Search = "search";
    public const string Popup = "popup";
    public const string Activation = "activation";
    public const string Dialog = "dialog";
    public const string Panel = "panel";
    public const string GlobalSearch = "globalsearch";
    public const string Snippet = "snippet";
}

/// <summary>
/// Fixed event names. Closed vocabulary: adding a new event means adding a
/// const here plus one typed <see cref="AppLogger"/> method, so the log
/// stream stays greppable and no free-text PII can sneak into the stream.
/// </summary>
public static class AppLogEvents
{
    public const string AppStartup = "app.startup";
    public const string AppAlreadyRunning = "app.already-running";
    public const string AppShutdown = "app.shutdown";
    public const string AppUnhandled = "app.unhandled";
    public const string HookInstalled = "hook.installed";
    public const string HookRemoved = "hook.removed";
    public const string HookReinstalled = "hook.reinstalled";
    public const string HookInstallFailed = "hook.install.failed";
    public const string KeyOwned = "hook.key.owned";
    public const string KeyDispatchWait = "key.dispatch";
    public const string KeyIgnored = "key.ignored";
    public const string SessionStart = "session.start";
    public const string SessionEnd = "session.end";
    public const string ContextClassified = "context.classified";
    public const string ContextPrimed = "context.primed";
    /// <summary>A keystroke in a foreground dialog could not start a search; detail carries the gate word.</summary>
    public const string FilePickerSkipped = "picker.skip";
    public const string QueryDispatch = "query.dispatch";
    public const string QueryComplete = "query.complete";
    public const string QueryFetch = "query.fetch";
    public const string ResultOptimistic = "result.optimistic";
    public const string ResultStale = "result.stale";
    public const string QueryCancelled = "query.cancelled";
    public const string EverythingError = "everything.error";
    public const string EverythingQueryFailed = "everything.query.failed";
    public const string EverythingHost = "everything.host";
    public const string EverythingRestart = "everything.restart";
    public const string PopupShow = "popup.show";
    public const string PopupHide = "popup.hide";
    public const string PopupFirstFrame = "popup.firstframe";
    public const string PopupCold = "popup.cold";
    public const string AppWarmup = "app.warmup";
    public const string SelectionSynced = "selection.synced";
    public const string SelectionPainted = "selection.painted";
    public const string ActivationDecision = "activation.decision";
    public const string ActivationSuccess = "activation.success";
    public const string ActivationFallback = "activation.fallback";
    public const string ActivationFailed = "activation.failed";
    public const string DeletionDecision = "deletion.decision";
    public const string DeletionSuccess = "deletion.success";
    public const string DeletionFailed = "deletion.failed";
    public const string DeletionFocus = "deletion.focus";
    public const string DialogSync = "dialog.sync";
    public const string DialogSkipped = "dialog.skip";
    public const string DialogSeen = "dialog.seen";
    public const string DialogExplorer = "dialog.explorer";
    public const string DialogCommit = "dialog.commit";
    public const string DialogSteer = "dialog.steer";
    public const string DialogVerify = "dialog.verify";
    public const string PanelShow = "panel.show";
    public const string PanelJump = "panel.jump";
    public const string GlobalSearchChanged = "globalsearch.changed";
    public const string GlobalSearchQuery = "globalsearch.query";
    public const string GlobalSearchQueryCancelled = "globalsearch.query.cancelled";
    public const string GlobalSearchStages = "globalsearch.stages";
    public const string GlobalSearchPaint = "globalsearch.paint";
    public const string GlobalSearchIcon = "globalsearch.icon";
    public const string GlobalSearchOpen = "globalsearch.open";
    public const string GlobalSearchShown = "globalsearch.shown";
    public const string GlobalSearchFocus = "globalsearch.focus";
    public const string GlobalSearchSearchFailed = "globalsearch.search.failed";
    public const string GlobalSearchPinned = "globalsearch.pinned";
    public const string GlobalSearchShortcutSet = "globalsearch.shortcut";
    public const string GlobalSearchShortcutFailed = "globalsearch.shortcut.failed";
    public const string GlobalSearchShortcutObserved = "globalsearch.shortcut.observed";
    public const string GlobalSearchShortcutArmed = "globalsearch.shortcut.armed";
    public const string GlobalSearchShortcutFired = "globalsearch.shortcut.fired";
    public const string SnippetExpanded = "snippet.expanded";
    public const string SnippetInjectFailed = "snippet.inject.failed";
    public const string SnippetChanged = "snippet.changed";
    public const string DialogPlaced = "dialog.placed";
    public const string ForegroundMoved = "foreground.moved";
    public const string Unexpected = "unexpected";
}

/// <summary>
/// Fixed dialog-sync skip reasons (dialog.skip detail). Closed vocabulary
/// like <see cref="SessionEndReasons"/> — callers pass only these.
/// </summary>
public static class DialogSyncReasons
{
    public const string NoFolder = "no-folder";
    public const string NotReturn = "not-return";
    public const string AlreadySynced = "already";
    public const string Unsupported = "unsupported";
    public const string MovedOn = "moved-on";
    /// <summary>A search is open on this dialog, so Quick Switch must not steer it.</summary>
    public const string SearchActive = "search";
}

/// <summary>
/// Fixed session-end reasons (session.end detail).
/// </summary>
public static class SessionEndReasons
{
    public const string Esc = "esc";
    public const string ContextLost = "context";
    public const string Activated = "activated";
    public const string ForegroundLost = "foreground";
    public const string OutsideClick = "outside-click";
    public const string Deleted = "deleted";
    /// <summary>Enter in a file-picker search ended the search without opening a file.</summary>
    public const string PickerEnter = "picker-enter";
}

/// <summary>
/// Fixed selection-mirror paint targets (selection.painted detail). Closed
/// vocabulary like <see cref="SessionEndReasons"/> — callers pass only these.
/// </summary>
public static class SelectionPaintKinds
{
    public const string Explorer = "explorer";
    public const string Dialog = "dialog";
}

/// <summary>
/// Fixed dialog-paint miss reasons (selection.painted detail, ok=False
/// only). Closed vocabulary like <see cref="SessionEndReasons"/> —
/// callers pass only these, so no free-text PII can sneak into the stream.
/// not-ready = never attempted (bad name / dead window, queued paint
/// skipped); not-found = no UIA row to click (virtualized / capped walk /
/// suffix miss); not-shown = clicked but the verify never saw the name
/// (select didn't stick); superseded = a newer, different choice was
/// queued and this paint abandoned its remaining work on purpose (the
/// newest row is painted next, not a failure of the list). Empty (default)
/// omits the miss slot — success and Explorer paints carry kind + ok only.
/// </summary>
public static class SelectionPaintMiss
{
    public const string NotReady = "not-ready";
    public const string NotFound = "not-found";
    public const string NotShown = "not-shown";
    public const string Superseded = "superseded";
}

/// <summary>
/// One sanitized diagnostic event. The <see cref="Detail"/> field carries
/// <c>key=value</c> metadata ONLY (counts, lengths, timings, enum names,
/// hashes, HWNDs) — never raw queries, filenames, or paths. The typed
/// <see cref="AppLogger"/> methods make PII structurally impossible: they
/// accept no free-text slots for user content.
/// </summary>
public sealed record AppLogEvent(
    DateTimeOffset TimestampUtc,
    AppLogLevel Level,
    string Category,
    string Event,
    long? SessionId,
    long? RequestId,
    string Detail)
{
    /// <summary>
    /// Single-line JSON (JSONL) rendering for the file sink. Session/request
    /// IDs are omitted when null so unset correlation reads clean.
    /// </summary>
    public string ToJsonLine()
    {
        try
        {
            var sb = new StringBuilder(160);
            sb.Append("{\"t\":\"");
            sb.Append(TimestampUtc.ToUniversalTime().ToString("o"));
            sb.Append("\",\"lvl\":\"");
            sb.Append(Level.ToString());
            sb.Append("\",\"cat\":");
            AppendJsonString(sb, Category ?? string.Empty);
            sb.Append(",\"ev\":");
            AppendJsonString(sb, Event ?? string.Empty);
            if (SessionId.HasValue) { sb.Append(",\"s\":"); sb.Append(SessionId.Value.ToString()); }
            if (RequestId.HasValue) { sb.Append(",\"r\":"); sb.Append(RequestId.Value.ToString()); }
            sb.Append(",\"d\":");
            AppendJsonString(sb, Detail ?? string.Empty);
            sb.Append('}');
            return sb.ToString();
        }
        catch
        {
            return "{\"t\":\"?\",\"lvl\":\"Error\",\"cat\":\"app\",\"ev\":\"unexpected\",\"d\":\"render=failure\"}";
        }
    }

    private static void AppendJsonString(StringBuilder sb, string value)
    {
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) { sb.Append("\\u"); sb.Append(((int)c).ToString("x4")); }
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
}

/// <summary>
/// Receives drained events on the logger's background thread. May throw:
/// <see cref="AppLogger"/> swallows sink exceptions and counts them.
/// </summary>
public interface IAppLogSink
{
    void Emit(AppLogEvent e);
}

/// <summary>
/// Async, non-blocking, never-throws sanitized logger (TDD §16).
///
/// Threading contract (load-bearing for the hook boundary):
/// - <see cref="Log"/>-family calls only level-filter, increment, enqueue,
///   and signal — O(1), no I/O, no locks held across I/O. Safe to call from
///   the dispatcher and worker threads. The low-level hook callback itself
///   makes ZERO logger calls by design (see KeyboardHookService).
/// - One long-running background task drains to the sink. A wedged or slow
///   sink blocks only that task; once the bounded queue (1024) fills,
///   further events are dropped and counted, never blocking callers.
/// - Every public method swallows all exceptions: logging failures must
///   never crash or stall the application.
///
/// Privacy contract: typed methods accept only safe metadata (IDs, counts,
/// lengths, timings, enum names, hashes, HWNDs). Raw queries, filenames,
/// and paths have no parameter slot anywhere in this API.
/// </summary>
public static class AppLogger
{
    private const int MaxQueue = 1024;

    // Diagnostics thresholds: a stage slower than this is a felt lag, so it
    // is logged at Warning and survives the Release log's Information filter.
    // The numbers are the product's own budget (AGENTS/Performance doc: ~100 ms
    // keystroke-to-paint), raised to a level that is unambiguous, not noisy.
    private const long SlowKeyDispatchMs = 200;
    private const long SlowSearchMs = 500;
    private const long SlowBandMs = 500;
    private const long SlowPaintMs = 150;

    private static readonly ConcurrentQueue<AppLogEvent> _queue = new();
    private static int _queued;
    private static int _dropped;
    private static int _sinkErrors;
    private static IAppLogSink _sink = NullSink.Instance;
    private static readonly object _workerLock = new();
    private static Task? _worker;
    private static volatile bool _shutdown;
    private static readonly ManualResetEventSlim _signal = new(false);

    private static AppLogLevel _minimumLevel = AppLogLevel.Information;

    /// <summary>
    /// Events below this level are discarded before enqueue (no allocation
    /// of consequence). A locked level (<see cref="DiagnosticsLocked"/>)
    /// ignores writes.
    /// </summary>
    public static AppLogLevel MinimumLevel
    {
        get => _minimumLevel;
        set
        {
            if (!DiagnosticsLocked)
                _minimumLevel = value;
        }
    }

    /// <summary>
    /// True for the dev exe: its startup level is fixed, so the Diagnostics
    /// toggle can never quiet it (owner request 2026-11-12). Set once at
    /// startup; tests reset it after use.
    /// </summary>
    public static bool DiagnosticsLocked { get; set; }

    /// <summary>Events dropped because the queue was full (slow/wedged sink). Never blocks.</summary>
    public static long DroppedCount => Volatile.Read(ref _dropped);

    /// <summary>Sink Emit calls that threw (swallowed). A rising count means the sink is broken.</summary>
    public static long SinkErrorCount => Volatile.Read(ref _sinkErrors);

    /// <summary>
    /// Approximate events waiting to drain. Health telemetry (soak tests,
    /// test quiescence): a monotonically growing value means the sink
    /// cannot keep up. Never blocks.
    /// </summary>
    public static long PendingCount => Volatile.Read(ref _queued);

    public static bool IsEnabled(AppLogLevel level) => level >= MinimumLevel;

    /// <summary>
    /// Startup log level for the two shipped builds (owner split 2026-10-11):
    /// the Release exe the owner runs is Information-only — it can never be
    /// raised to Debug. The dev exe (Debug build) always logs Debug so an
    /// agent can read <c>log.md</c>; its level is locked, so the Diagnostics
    /// toggle cannot quiet it (owner request 2026-11-12). Never throws.
    /// </summary>
    public static AppLogLevel ResolveStartupLevel(bool debugBuild)
    {
        try
        {
            return debugBuild ? AppLogLevel.Debug : AppLogLevel.Information;
        }
        catch
        {
            return debugBuild ? AppLogLevel.Debug : AppLogLevel.Information;
        }
    }

    /// <summary>
    /// Installs the drain sink (production: <see cref="AppLogFileSink"/>).
    /// Safe to re-call (tests install memory sinks). Never throws.
    /// </summary>
    public static void Configure(IAppLogSink? sink, AppLogLevel minimumLevel = AppLogLevel.Information)
    {
        try
        {
            _sink = sink ?? NullSink.Instance;
            MinimumLevel = minimumLevel;
            EnsureWorker();
        }
        catch { }
    }

    /// <summary>Resets drop/error counters. Primarily for tests; harmless in production.</summary>
    public static void ResetCounters()
    {
        try
        {
            Interlocked.Exchange(ref _dropped, 0);
            Interlocked.Exchange(ref _sinkErrors, 0);
        }
        catch { }
    }

    /// <summary>
    /// Best-effort drain on process exit. Production only — tests must NOT
    /// call this (the worker is process-shared).
    /// </summary>
    public static void Shutdown(TimeSpan timeout)
    {
        try
        {
            _shutdown = true;
            _signal.Set();
            _worker?.Wait(timeout);
        }
        catch { }
    }

    // ---- typed events: no free-text slots, PII structurally impossible ----

    public static void AppStartup() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.App, AppLogEvents.AppStartup, null, null, "v=1");

    /// <summary>
    /// Second launch while the single instance is alive: exits without
    /// hooks/tray/popup. Best-effort line (the first instance holds the
    /// log file with <c>FileShare.Read</c>, so this may not reach disk).
    /// </summary>
    public static void AppAlreadyRunning() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.App, AppLogEvents.AppAlreadyRunning, null, null, "exit=true");

    public static void AppShutdown() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.App, AppLogEvents.AppShutdown, null, null, "clean=true");

    public static void AppUnhandled(string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.App, AppLogEvents.AppUnhandled, null, null, $"cat={errorCategory}");

    /// <summary>
    /// Fatal-error line with root-cause metadata: category + CLR exception
    /// TYPE full name + HResult. Added after the 2026-09-10 first-render
    /// crash, where <c>cat=unknown</c> alone forced a trip to Event Viewer —
    /// the type (<c>XamlParseException</c>) would have named it instantly.
    /// Still PII-free by construction: no <see cref="Exception.Message"/>
    /// (may embed paths/queries) and no stack (may embed user frames).
    /// </summary>
    public static void AppUnhandled(Exception? ex) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.App, AppLogEvents.AppUnhandled,
            null, null, $"cat={ErrorCategory(ex)};type={ExceptionType(ex)};hr={HResultHex(ex)}");

    public static void HookInstalled() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Hook, AppLogEvents.HookInstalled, null, null, "once=true");

    public static void HookRemoved() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Hook, AppLogEvents.HookRemoved, null, null, "once=true");

    /// <summary>
    /// The global input hooks were re-armed after a system-attention return
    /// (sleep/hibernate resume, unlock, display change). Detail is the closed
    /// reason token only — no timestamps, no paths, no user content. One line
    /// per signal, never per keystroke.
    /// </summary>
    public static void HookReinstalled(string reason) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Hook, AppLogEvents.HookReinstalled, null, null, $"reason={reason}");

    public static void HookInstallFailed(string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.Hook, AppLogEvents.HookInstallFailed, null, null, $"cat={errorCategory}");

    /// <summary>
    /// A session-owned key was swallowed by the hook (unmodified typing
    /// keys + Up/Down/Delete/Enter/Backspace while a session is active —
    /// see KeyOwnershipPolicy). Debug: key codes are actions, not content,
    /// but per-key lines stay out of production logs per TDD §16. Logged
    /// from the dispatcher (the hook itself never logs).
    /// </summary>
    public static void KeyOwned(long sessionId, int virtualKey) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Hook, AppLogEvents.KeyOwned,
            sessionId, null, $"vk=0x{virtualKey:x}");

    /// <summary>
    /// Hook→dispatcher queue wait per keystroke, measured at HandleKey entry
    /// from the hook-thread stamp. Debug (per-key, like context.classified):
    /// splits the keypress→session.start head into queue wait vs
    /// classification, so a blown 200ms budget points at the right half.
    /// A wait past <see cref="SlowKeyDispatchMs"/> is a real UI-thread stall
    /// and is logged at Warning, so the Release log captures it too.
    /// -1 (unknown stamp) logs nothing — callers check.
    /// </summary>
    public static void KeyDispatchWait(long queueMs) =>
        Enqueue(queueMs >= SlowKeyDispatchMs ? AppLogLevel.Warning : AppLogLevel.Debug,
            AppLogCategories.Hook, AppLogEvents.KeyDispatchWait,
            null, null, $"queueMs={queueMs}");

    /// <summary>
    /// A keystroke the router deliberately ignored (Debug): WHY no session
    /// started or extended — the attribution line for "typed but nothing
    /// showed". <paramref name="reason"/> is a <see cref="KeyIgnoreReasons"/>
    /// token, <paramref name="session"/> is "active" or "idle". Closed
    /// vocabulary only: never the character, key code, path, or title.
    /// </summary>
    public static void KeyIgnored(string reason, string session) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Hook, AppLogEvents.KeyIgnored,
            null, null, $"reason={reason};session={session}");

    public static void SessionStart(long sessionId, string contextKind, IntPtr hwnd, long keyToStartMs = -1) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Context, AppLogEvents.SessionStart,
            sessionId, null, keyToStartMs >= 0 ? $"kind={contextKind};hwnd={HwndHex(hwnd)};keyMs={keyToStartMs}" : $"kind={contextKind};hwnd={HwndHex(hwnd)}");

    public static void SessionEnd(long sessionId, string reason) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Context, AppLogEvents.SessionEnd,
            sessionId, null, $"reason={reason}");

    /// <summary>Per-keystroke classification. Debug: filtered by default (TDD: no per-key logs in production).</summary>
    public static void ContextClassified(string kind, IntPtr hwnd) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Context, AppLogEvents.ContextClassified,
            null, null, $"kind={kind};hwnd={HwndHex(hwnd)}");

    /// <summary>Fast-start prime stored (Debug): the next first keystroke in
    /// this window can skip full classification. One line per activation.</summary>
    public static void ContextPrimed(IntPtr hwnd) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Context, AppLogEvents.ContextPrimed,
            null, null, $"hwnd={HwndHex(hwnd)}");

    /// <summary>
    /// One keystroke in the foreground dialog was refused. Debug: one line per
    /// key while an ineligible dialog owns focus (same volume as key.ignored).
    /// Detail carries the closed gate word plus the focused control's class
    /// and id — OS metadata only, never a title or path — so a "typed in the
    /// file list and nothing opened" report names its own cause.
    /// </summary>
    public static void FilePickerSkipped(string reason, string? focusClass, int focusId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Context, AppLogEvents.FilePickerSkipped,
            null, null, FilePickerSkippedDetail(reason, focusClass, focusId));

    /// <summary>Pure detail formatter for <c>picker.skip</c> (pinned by tests).</summary>
    public static string FilePickerSkippedDetail(string reason, string? focusClass, int focusId) =>
        $"reason={reason};fclass={SanitizeProcessName(focusClass)};fid={focusId}";

    /// <summary>Per-query dispatch. Debug: enable for full keystroke→request tracing.</summary>
    public static void QueryDispatch(long sessionId, long requestId, int queryLength, string folderId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Search, AppLogEvents.QueryDispatch,
            sessionId, requestId, $"qLen={queryLength};folder={folderId}");

    public static void QueryComplete(long sessionId, long requestId, int resultCount, long elapsedMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Search, AppLogEvents.QueryComplete,
            sessionId, requestId, $"results={resultCount};elapsedMs={elapsedMs}");

    /// <summary>Engine fetch finished, before the UI-thread render. Debug:
    /// <c>query.complete</c> minus this line's timestamp is the
    /// marshal+render+mirror cost — the split that proves whether slow
    /// keystrokes are engine or paint. Sanitized: ms only.</summary>
    public static void QueryFetch(long sessionId, long requestId, long fetchMs) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Search, AppLogEvents.QueryFetch,
            sessionId, requestId, $"fetchMs={fetchMs}");

    /// <summary>Optimistic instant paint (Debug): an extending keystroke
    /// narrowed the last authoritative list synchronously. Sanitized:
    /// counts only — never query text.</summary>
    public static void ResultOptimistic(long sessionId, long requestId, int fromCount, int toCount) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Search, AppLogEvents.ResultOptimistic,
            sessionId, requestId, $"from={fromCount};to={toCount}");

    /// <summary>Superseded request discarded without rendering. Debug: the race-diagnosis line.</summary>
    public static void ResultStale(long sessionId, long requestId, string stage) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Search, AppLogEvents.ResultStale,
            sessionId, requestId, $"stage={stage}");

    public static void QueryCancelled(long sessionId, long requestId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Search, AppLogEvents.QueryCancelled,
            sessionId, requestId, "cancelled=true");

    public static void EverythingError(long sessionId, long requestId, int errorCode, string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.Search, AppLogEvents.EverythingError,
            sessionId, requestId, $"code={errorCode};cat={errorCategory}");

    /// <summary>
    /// Deeper indexed query failed. The direct hits are still shown.
    /// Category only — never the query or a path.
    /// </summary>
    public static void EverythingQueryFailed(string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.Search, AppLogEvents.EverythingQueryFailed,
            null, null, $"group=deeper;cat={errorCategory}");

    /// <summary>
    /// Host status/start line. <paramref name="status"/> and
    /// <paramref name="action"/> are closed-vocab enum names (never paths).
    /// Skip is Debug so a keystroke burst cannot flood production logs.
    /// </summary>
    public static void EverythingHost(string status, string action, int startCount)
    {
        var level = string.Equals(action, "skip", StringComparison.Ordinal)
            ? AppLogLevel.Debug
            : string.Equals(action, "start", StringComparison.Ordinal)
                ? AppLogLevel.Information
                : AppLogLevel.Warning;
        Enqueue(level, AppLogCategories.Search, AppLogEvents.EverythingHost,
            null, null, $"status={status};action={action};starts={startCount}");
    }

    /// <summary>
    /// Fast engine repair (lens-menu Everything row, owner decision
    /// 2026-09-15). <paramref name="outcome"/> is a closed-vocab token:
    /// "ok" | "fail" | "not-running" | "no-exit". No paths, no user text.
    /// </summary>
    public static void EverythingRestart(string outcome)
    {
        var level = string.Equals(outcome, "ok", StringComparison.Ordinal)
            ? AppLogLevel.Information
            : AppLogLevel.Warning;
        Enqueue(level, AppLogCategories.Search, AppLogEvents.EverythingRestart,
            null, null, $"outcome={outcome}");
    }

    public static void PopupShow(long sessionId, IntPtr hwnd, long keyToShowMs = -1) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Popup, AppLogEvents.PopupShow,
            sessionId, null, keyToShowMs >= 0 ? $"hwnd={HwndHex(hwnd)};keyMs={keyToShowMs}" : $"hwnd={HwndHex(hwnd)}");

    public static void PopupHide(long sessionId, string reason, long keyToHideMs = -1) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Popup, AppLogEvents.PopupHide,
            sessionId, null, keyToHideMs >= 0 ? $"reason={reason};keyMs={keyToHideMs}" : $"reason={reason}");

    /// <summary>
    /// First presented frame after <c>ShowFor</c> (one-shot <c>CompositionTarget.Rendering</c>
    /// tick): the closest log timestamp to "pixels on screen". <c>popup.show</c> fires when
    /// <c>Show()</c> RETURNS, but WPF renders asynchronously afterwards — and a cold D3D path
    /// costs 100s of ms there — so show-call latency alone understates perceived show time.
    /// <paramref name="keyToFrameMs"/> is keypress→first-frame (the true user-facing show cost).
    /// </summary>
    public static void PopupFirstFrame(long sessionId, long keyToFrameMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Popup, AppLogEvents.PopupFirstFrame,
            sessionId, null, $"keyMs={keyToFrameMs}");

    /// <summary>
    /// Startup GPU warmup outcome (ONE line per process, Information): how
    /// long the idle warmup took and whether the HWND stayed warm. A failed
    /// or skipped warmup means the first keystroke pays the 500-800ms cold
    /// D3D rebuild inside ShowFor — the prime suspect when keypress→pixels
    /// exceeds the 200ms budget.
    /// </summary>
    public static void WarmupDone(long elapsedMs, bool ok) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.App, AppLogEvents.AppWarmup,
            null, null, $"elapsedMs={elapsedMs};ok={ok}");

    /// <summary>
    /// A ShowFor that found the window NOT already visible (warm HWNDs stay
    /// shown off-screen): this show pays HWND creation + D3D rebuild +
    /// template inflation, the 500-800ms cold bill. Debug (per-session, like
    /// query.dispatch): present only when the budget is already blown.
    /// </summary>
    public static void PopupColdShow(long sessionId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Popup, AppLogEvents.PopupCold,
            sessionId, null, "cold=true");

    /// <summary>
    /// Milliseconds elapsed since a hook-thread <c>Stopwatch</c> timestamp
    /// (see <c>KeyboardEvent.HookTimestamp</c>). -1 when unknown (0/non-positive:
    /// synthetic or test events). Pure arithmetic on ticks — never wall-clock,
    /// never key content.
    /// </summary>
    public static long KeyMs(long hookTimestamp)
    {
        try
        {
            if (hookTimestamp <= 0)
                return -1;
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - hookTimestamp;
            if (elapsed < 0)
                return -1;
            return elapsed * 1000 / System.Diagnostics.Stopwatch.Frequency;
        }
        catch
        {
            return -1;
        }
    }

    /// <summary>
    /// Popup selection mirrored into Explorer's native selection (single
    /// shared selection). Debug: per-move line, filtered by default.
    /// Detail carries only success — never names/paths.
    /// </summary>
    public static void SelectionSynced(long sessionId, bool ok) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Popup, AppLogEvents.SelectionSynced,
            sessionId, null, $"ok={ok}");

    /// <summary>
    /// Selection-mirror paint outcome: the Explorer COM select or the dialog
    /// UIA highlight actually applied (or missed). Debug: one line per real
    /// paint, so a "the list didn't follow" report reads as painted-vs-never
    /// without guessing. HWND-keyed — the queue holds no session by paint
    /// time, so correlate via session.start's hwnd. Detail carries kind +
    /// success (+ miss reason when a dialog paint misses) — never names/paths.
    /// </summary>
    public static void SelectionPainted(IntPtr hwnd, string kind, bool ok) =>
        SelectionPainted(hwnd, kind, ok, string.Empty);

    /// <summary>
    /// Miss-attributed paint outcome (<paramref name="miss"/> takes only
    /// <see cref="SelectionPaintMiss"/> values; anything else is dropped to
    /// empty so the closed vocabulary cannot be pried open by a caller).
    /// </summary>
    public static void SelectionPainted(IntPtr hwnd, string kind, bool ok, string miss) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Popup, AppLogEvents.SelectionPainted,
            null, null, SelectionPaintedDetail(hwnd, kind, ok, miss));

    /// <summary>
    /// Pure detail builder behind <see cref="SelectionPainted"/>: unit-pinned
    /// without touching the process-global static sink (parallel suites
    /// steal and drain it — asserting through it flakes by construction).
    /// </summary>
    public static string SelectionPaintedDetail(IntPtr hwnd, string kind, bool ok) =>
        SelectionPaintedDetail(hwnd, kind, ok, string.Empty);

    /// <summary>
    /// Pure detail builder with miss attribution. Unknown miss values fall
    /// back to the plain shape (closed vocabulary is structural, not trust).
    /// </summary>
    public static string SelectionPaintedDetail(IntPtr hwnd, string kind, bool ok, string miss) =>
        IsKnownMiss(miss)
            ? $"hwnd={HwndHex(hwnd)};kind={kind};ok={ok};miss={miss}"
            : $"hwnd={HwndHex(hwnd)};kind={kind};ok={ok}";

    private static bool IsKnownMiss(string miss) =>
        miss == SelectionPaintMiss.NotReady
        || miss == SelectionPaintMiss.NotFound
        || miss == SelectionPaintMiss.NotShown
        || miss == SelectionPaintMiss.Superseded;

    public static void ActivationDecision(long sessionId, string action, bool isFolder, bool exists) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Activation, AppLogEvents.ActivationDecision,
            sessionId, null, $"action={action};isFolder={isFolder};exists={exists}");

    public static void ActivationSuccess(long sessionId, string action, long elapsedMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Activation, AppLogEvents.ActivationSuccess,
            sessionId, null, $"action={action};elapsedMs={elapsedMs}");

    public static void ActivationFallback(long sessionId, string action, string errorCategory) =>
        Enqueue(AppLogLevel.Warning, AppLogCategories.Activation, AppLogEvents.ActivationFallback,
            sessionId, null, $"action={action};cat={errorCategory}");

    public static void ActivationFailed(long sessionId, string action, string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.Activation, AppLogEvents.ActivationFailed,
            sessionId, null, $"action={action};cat={errorCategory}");

    /// <summary>
    /// Delete key on the popup's highlighted result (recycle vs permanent,
    /// folder vs file, target still on disk). Information: deletions are rare
    /// and destructive-adjacent — every one must read as one story in the
    /// log. Detail carries bools/enums only — never names/paths.
    /// </summary>
    public static void DeletionDecision(long sessionId, string action, bool isFolder, bool exists) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Activation, AppLogEvents.DeletionDecision,
            sessionId, null, $"action={action};isFolder={isFolder};exists={exists}");

    public static void DeletionSuccess(long sessionId, string action, long elapsedMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Activation, AppLogEvents.DeletionSuccess,
            sessionId, null, $"action={action};elapsedMs={elapsedMs}");

    public static void DeletionFailed(long sessionId, string action, string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.Activation, AppLogEvents.DeletionFailed,
            sessionId, null, $"action={action};cat={errorCategory}");

    /// <summary>
    /// Foreground window around a Shell delete (before the popup hides +
    /// after the Shell call returns). Debug: diagnoses "focus didn't come
    /// back to Explorer" — the two lines name exactly which window/process
    /// held foreground at each point, plus the focused child control inside
    /// it (typing needs the FileList, not just the frame). HWNDs + class +
    /// process name only (sanctioned safe metadata, same as
    /// <c>ForegroundMoved</c>).
    /// </summary>
    public static void DeletionFocus(
        long sessionId, string stage, IntPtr hwnd, string processName,
        IntPtr focusHwnd, string focusClass) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Activation, AppLogEvents.DeletionFocus,
            sessionId, null, $"stage={stage};hwnd={HwndHex(hwnd)};proc={SanitizeProcessName(processName)};focus={HwndHex(focusHwnd)};fclass={SanitizeProcessName(focusClass)}");

    /// <summary>
    /// A foreground file dialog was steered to the last Explorer folder.
    /// Information: foreground returns are rare (never per-keystroke).
    /// Detail carries the folder hash + dispatch success — never the path.
    /// </summary>
    public static void DialogSynced(string folderId, bool ok) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Dialog, AppLogEvents.DialogSync,
            null, null, $"folder={folderId};ok={ok}");

    /// <summary>
    /// A foreground file dialog was deliberately left alone. Debug: filtered
    /// by default (every foreign dialog sighting would otherwise log).
    /// </summary>
    public static void DialogSyncSkipped(string reason) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.DialogSkipped,
            null, null, $"reason={reason}");

    /// <summary>
    /// Every foreground change, as seen by folder-follow (Explorer, dialog,
    /// or anything else). Debug only: lets a "doesn't follow app X" report be
    /// attributed to the picker's window class + process without guessing.
    /// Class strings are fixed framework identifiers; the process name is
    /// sanitized — never titles (may embed filenames).
    /// </summary>
    public static void ForegroundMoved(IntPtr hwnd, string rootClass, string processName) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.ForegroundMoved,
            null, null, $"hwnd={HwndHex(hwnd)};class={SanitizeProcessName(rootClass)};proc={SanitizeProcessName(processName)}");

    /// <summary>
    /// A foreground file dialog was observed (first step of folder-follow).
    /// Debug: foreground returns are rare (never per-keystroke). Detail
    /// carries only the HWND + owning process name (product names, never
    /// titles — titles may embed filenames).
    /// </summary>
    public static void DialogSeen(IntPtr hwnd, string processName) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.DialogSeen,
            null, null, $"hwnd={HwndHex(hwnd)};proc={SanitizeProcessName(processName)}");

    /// <summary>
    /// An Explorer folder visit was recorded as the follow target. Debug:
    /// visits are rare (foreground moves + FileList keystrokes). Detail
    /// carries the one-way folder hash — never the path.
    /// </summary>
    public static void DialogExplorerNoted(string folderId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.DialogExplorer,
            null, null, $"folder={folderId}");

    /// <summary>
    /// A deferred dialog navigation is now being attempted (the idle
    /// callback re-verified the foreground and is committing). Debug: pairs
    /// with the <c>dialog.sync</c> / <c>dialog.skip</c> line that follows it.
    /// </summary>
    public static void DialogCommitStarted(IntPtr hwnd, string folderId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.DialogCommit,
            null, null, $"hwnd={HwndHex(hwnd)};folder={folderId}");

    /// <summary>
    /// Steering path a dispatched dialog navigation took
    /// (<c>steer=address</c> = one address-band Enter after picker-kind +
    /// focus gates). Debug: pairs with the <c>dialog.commit</c> line just
    /// before it. Closed vocabulary on <paramref name="steerKind"/> —
    /// callers pass only the navigator's <c>DialogSteerKinds</c> literals.
    /// Never throws.
    /// </summary>
    public static void DialogSteerKind(IntPtr hwnd, string steerKind) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.DialogSteer,
            null, null, $"hwnd={HwndHex(hwnd)};steer={steerKind}");

    /// <summary>
    /// Post-commit address check (did the picker actually move?). Debug: runs
    /// ~2s after a dispatched navigation. Detail carries one-way hashes of
    /// the address-band text before/after — never the text itself.
    /// </summary>
    public static void DialogVerifyResult(string beforeId, string afterId) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Dialog, AppLogEvents.DialogVerify,
            null, null, $"before={beforeId};after={afterId};changed={!string.Equals(beforeId, afterId, StringComparison.Ordinal)}");

    /// <summary>
    /// The folder panel appeared for a picker. Counts only (open folders,
    /// visible rows) — never folder paths. Information: appearances are rare
    /// (dialog foreground moves), like dialog syncs.
    /// </summary>
    public static void PanelShown(int openCount, int visibleCount) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Panel, AppLogEvents.PanelShow,
            null, null, $"open={openCount};visible={visibleCount}");

    /// <summary>
    /// A panel jump finished. Carries only success — never the folder.
    /// </summary>
    public static void PanelJumped(bool ok) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Panel, AppLogEvents.PanelJump,
            null, null, $"ok={ok}");

    /// <summary>
    /// The global search component was switched on or off. Carries
    /// the outcome word only — never a shortcut, folder, or count.
    /// Information: the owner flips this rarely.
    /// </summary>
    public static void GlobalSearchChanged(string state) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchChanged,
            null, null, $"state={state}");

    /// <summary>
    /// One whole-disk answer's latency, from the keystroke to the paint that
    /// used it. <paramref name="phase"/> is <c>partial</c> (the name band
    /// painted before the path tail) or <c>final</c>. Integers only — never
    /// the typed text, a path, or a row name. Debug normally; a slow answer
    /// escalates to Warning so the Release log keeps the number that makes a
    /// "feels slow" report provable without turning on diagnostics first.
    /// </summary>
    public static void GlobalSearchQuery(
        string phase, long elapsedMs, int rows, int words, int chars) =>
        Enqueue(elapsedMs >= SlowSearchMs ? AppLogLevel.Warning : AppLogLevel.Debug,
            AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchQuery,
            null, null,
            $"phase={phase};elapsedMs={elapsedMs};rows={rows};words={words};chars={chars}");

    /// <summary>
    /// A query that was superseded before it painted. Shows how long the
    /// abandoned query had been running (a burst of long cancels means the
    /// owner is typing faster than the engine answers). Debug normally;
    /// Warning past the same slow threshold.
    /// </summary>
    public static void GlobalSearchQueryCancelled(long elapsedMs) =>
        Enqueue(elapsedMs >= SlowSearchMs ? AppLogLevel.Warning : AppLogLevel.Debug,
            AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchQueryCancelled,
            null, null, $"elapsedMs={elapsedMs}");

    /// <summary>
    /// The stage breakdown behind one whole-disk answer: engine name band,
    /// known-path merge, early rank, path band, final rank. All integers —
    /// never the query text or a path. Debug normally; Warning when the whole
    /// answer crossed the slow threshold or the path tail failed (the name
    /// rows were kept, so the owner sees results but the engine needs a look).
    /// </summary>
    public static void GlobalSearchStages(
        long totalMs, long nameMs, int nameRows, long knownMs,
        long partialMs, long pathMs, int pathRows, long finalMs, long keepMs, int finalRows,
        bool matchPath, bool pathSkipped, bool pathFailed) =>
        Enqueue(totalMs >= SlowBandMs || pathFailed ? AppLogLevel.Warning : AppLogLevel.Debug,
            AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchStages,
            null, null,
            $"totalMs={totalMs};nameMs={nameMs};nameRows={nameRows};knownMs={knownMs};"
            + $"partialMs={partialMs};pathMs={pathMs};pathRows={pathRows};finalMs={finalMs};"
            + $"keepMs={keepMs};finalRows={finalRows};matchPath={matchPath};"
            + $"pathSkipped={pathSkipped};pathFailed={pathFailed}");

    /// <summary>
    /// One screen paint (filter + list render + the closed management pages).
    /// A paint over the UI budget blocks typing, so it is logged at Warning;
    /// otherwise Debug. Rows/sections are counts only — no paths.
    /// </summary>
    public static void GlobalSearchPaint(long elapsedMs, int rows, int sections) =>
        Enqueue(elapsedMs >= SlowPaintMs ? AppLogLevel.Warning : AppLogLevel.Debug,
            AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchPaint,
            null, null, $"elapsedMs={elapsedMs};rows={rows};sections={sections}");

    /// <summary>
    /// One shell icon lookup on the shared icon worker. Slow ones survive the
    /// Release filter so a freeze can name its cause without paths (kind only).
    /// </summary>
    public static void GlobalSearchIconLookup(long elapsedMs, bool isFolder) =>
        Enqueue(elapsedMs >= 100 ? AppLogLevel.Warning : AppLogLevel.Debug,
            AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchIcon,
            null, null, $"elapsedMs={elapsedMs};kind={(isFolder ? "folder" : "file")}");

    /// <summary>The whole window-open step (local paint + Show + focus), so the felt delay is one number.</summary>
    public static void GlobalSearchOpened(long elapsedMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch,
            AppLogEvents.GlobalSearchOpen, null, null, $"elapsedMs={elapsedMs}");

    /// <summary>The two Win32/WPF halves of a show: Show() and the foreground handover.</summary>
    public static void GlobalSearchShown(long showMs, long activateMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch,
            AppLogEvents.GlobalSearchShown, null, null,
            $"showMs={showMs};activateMs={activateMs}");

    /// <summary>A refocus of the already-open window (the toggle path), timed separately.</summary>
    public static void GlobalSearchFocus(long elapsedMs) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch,
            AppLogEvents.GlobalSearchFocus, null, null, $"elapsedMs={elapsedMs}");

    /// <summary>
    /// The Global Search's whole-disk query failed. Category/type/HResult only
    /// (never the typed text): the local lists keep working, but this is a
    /// real functional failure and must be visible in the Release log too.
    /// </summary>
    public static void GlobalSearchSearchFailed(
        string errorCategory, string exceptionType, string hresult) =>
        Enqueue(AppLogLevel.Warning, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchSearchFailed,
            null, null, $"cat={errorCategory};type={exceptionType};hr={hresult}");

    /// <summary>A folder was pinned from Global Search. Marker only, no path.</summary>
    public static void GlobalSearchPinned() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchPinned,
            null, null, "ok=true");

    /// <summary>
    /// A new Global Search shortcut was accepted. The gesture itself is NOT logged
    /// (it is user configuration); only that one was set.
    /// </summary>
    public static void GlobalSearchShortcutSet() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchShortcutSet,
            null, null, "ok=true");

    /// <summary>
    /// A Global Search shortcut could not be registered (another app owns it, or
    /// the listener failed). Stage + Win32 code only — never the gesture.
    /// Information: the owner must know the hotkey did not take effect.
    /// </summary>
    public static void GlobalSearchShortcutSetFailed(string stage, int errorCode) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchShortcutFailed,
            null, null, $"stage={stage};code={errorCode}");

    /// <summary>
    /// One modifier event seen by Global Search's double-tap listener. Debug
    /// only (per-keystroke volume): lets a "the hotkey does nothing" report
    /// be attributed to "not observed" vs "observed but not armed".
    /// </summary>
    public static void GlobalSearchShortcutObserved(bool isDown, bool armed, bool fired) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchShortcutObserved,
            null, null, $"down={isDown};armed={armed};fired={fired}");

    /// <summary>
    /// The Global Search shortcut is armed and listening. Shape only —
    /// <c>hook</c> for the double-tap listener, <c>chord</c> for
    /// RegisterHotKey — never the gesture's keys. Information: one line per
    /// Apply/Repair, so the Release log answers "was the hotkey armed at all"
    /// after a "the hotkey does nothing" report.
    /// </summary>
    public static void GlobalSearchShortcutArmed(string shape) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchShortcutArmed,
            null, null, $"shape={shape}");

    /// <summary>
    /// The Global Search shortcut fired. One line per press (low volume) so a
    /// "the hotkey did nothing" report can be split into "the hook never saw
    /// it" (no fired line) versus "it fired but the window did not open".
    /// </summary>
    public static void GlobalSearchShortcutFired() =>
        Enqueue(AppLogLevel.Information, AppLogCategories.GlobalSearch, AppLogEvents.GlobalSearchShortcutFired,
            null, null, "ok=true");

    /// <summary>
    /// One snippet replaced its trigger. Lengths only — never the trigger or
    /// the expansion text (the log stream carries no user content).
    /// </summary>
    public static void SnippetExpanded(int triggerLength, int textLength) =>
        Enqueue(AppLogLevel.Debug, AppLogCategories.Snippet, AppLogEvents.SnippetExpanded,
            null, null, $"triggerLen={triggerLength};textLen={textLength}");

    /// <summary>Windows refused the injected keys, or the injection threw.</summary>
    public static void SnippetInjectFailed(string errorCategory) =>
        Enqueue(AppLogLevel.Warning, AppLogCategories.Snippet, AppLogEvents.SnippetInjectFailed,
            null, null, $"cat={errorCategory}");

    /// <summary>The Snippets master switch changed (owner-visible, rare).</summary>
    public static void SnippetChanged(string state) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Snippet, AppLogEvents.SnippetChanged,
            null, null, $"state={state}");

    /// <summary>
    /// An Open/Save window was parked beside the folder panel (or the move
    /// was attempted). Cheap placement proof: anchor + both rect sizes +
    /// where the window was + computed target + move result — integers and
    /// the HWND only, never paths or titles. Information: placements are
    /// rare (one per new file window, plus a re-park only when an app
    /// undoes the move), like panel.show, so a "not at the gap" report can
    /// be attributed without guessing: cur= far from target= with
    /// moved=True means the app moved it back after the move (UpNote
    /// 2026-09-28; the ChatGPT picker 2026-10-11 came back 12 s later).
    /// </summary>
    public static void DialogPlaced(
        IntPtr hwnd, int anchorPx,
        int windowWidth, int windowHeight, int visibleWidth, int visibleHeight,
        int currentLeftPx, int currentTopPx,
        int targetLeft, int targetTop, int targetWidth, int targetHeight,
        bool moved) =>
        Enqueue(AppLogLevel.Information, AppLogCategories.Panel, AppLogEvents.DialogPlaced,
            null, null, DialogPlacedDetail(
                hwnd, anchorPx,
                windowWidth, windowHeight, visibleWidth, visibleHeight,
                currentLeftPx, currentTopPx,
                targetLeft, targetTop, targetWidth, targetHeight, moved));

    /// <summary>
    /// Pure detail builder behind <see cref="DialogPlaced"/>: unit-pinned
    /// without touching the process-global static sink (parallel suites
    /// steal and drain it — asserting through it flakes by construction).
    /// </summary>
    public static string DialogPlacedDetail(
        IntPtr hwnd, int anchorPx,
        int windowWidth, int windowHeight, int visibleWidth, int visibleHeight,
        int currentLeftPx, int currentTopPx,
        int targetLeft, int targetTop, int targetWidth, int targetHeight,
        bool moved) =>
        $"hwnd={HwndHex(hwnd)};anchor={anchorPx};win={windowWidth}x{windowHeight};vis={visibleWidth}x{visibleHeight};cur={currentLeftPx},{currentTopPx};target={targetLeft},{targetTop},{targetWidth}x{targetHeight};moved={moved}";

    public static void Unexpected(string where, string errorCategory) =>
        Enqueue(AppLogLevel.Error, AppLogCategories.App, AppLogEvents.Unexpected,
            null, null, $"where={where};cat={errorCategory}");

    // ---- sanitizers: the only sanctioned transforms of user content ----

    /// <summary>
    /// One-way correlation ID for a folder path (FNV-1a, 8 hex chars).
    /// Lets diagnostics tell "same folder as session 12?" without ever
    /// writing the path. Non-cryptographic; correlation only.
    /// </summary>
    public static string FolderId(string? folder)
    {
        try
        {
            if (string.IsNullOrEmpty(folder)) return "none";
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in folder) { h ^= c; h *= 16777619; }
                return h.ToString("x8");
            }
        }
        catch { return "none"; }
    }

    /// <summary>
    /// Process names are product metadata, but a hostile value must never
    /// break the line shape: letters/digits/dots/dashes only, capped,
    /// everything else folded. Never throws.
    /// </summary>
    public static string SanitizeProcessName(string? name)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(name))
                return "unknown";
            var sb = new StringBuilder(48);
            foreach (char c in name.Trim())
            {
                if (sb.Length >= 48)
                    break;
                sb.Append(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '#' ? c : '?');
            }
            return sb.Length == 0 ? "unknown" : sb.ToString();
        }
        catch { return "unknown"; }
    }

    /// <summary>
    /// Stable, PII-free error category from an exception. Never includes
    /// <see cref="Exception.Message"/> (messages may embed paths/queries).
    /// </summary>
    public static string ErrorCategory(Exception? ex)
    {
        try
        {
            return ex switch
            {
                null => "none",
                OperationCanceledException => "cancelled",
                System.Runtime.InteropServices.COMException => "com",
                System.ComponentModel.Win32Exception => "win32",
                UnauthorizedAccessException => "access",
                IOException => "io",
                TimeoutException => "timeout",
                ArgumentException => "argument",
                InvalidOperationException => "invalid-op",
                _ => "unknown",
            };
        }
        catch { return "unknown"; }
    }

    /// <summary>HWND as hex. Explicitly sanctioned safe metadata (owner-approved).</summary>
    public static string HwndHex(IntPtr hwnd)
    {
        try { return "0x" + hwnd.ToString("x"); }
        catch { return "0x0"; }
    }

    /// <summary>
    /// CLR exception TYPE full name (e.g. <c>System.Windows.Markup.XamlParseException</c>).
    /// Sanctioned safe metadata like <see cref="ErrorCategory"/>: a type name
    /// carries no user content (all exceptions here are framework/own types),
    /// and it is the single fastest root-cause discriminator in a crash line.
    /// </summary>
    public static string ExceptionType(Exception? ex)
    {
        try { return ex?.GetType().FullName ?? "none"; }
        catch { return "none"; }
    }

    /// <summary>Exception HResult as hex. Safe metadata (a code, never content).</summary>
    public static string HResultHex(Exception? ex)
    {
        try { return ex is null ? "0x0" : "0x" + ex.HResult.ToString("x"); }
        catch { return "0x0"; }
    }

    // ---- core (never throws, never blocks) ----

    private static void Enqueue(
        AppLogLevel level, string category, string @event,
        long? sessionId, long? requestId, string detail)
    {
        try
        {
            if (level < MinimumLevel || _shutdown) return;
            if (Interlocked.Increment(ref _queued) > MaxQueue)
            {
                Interlocked.Decrement(ref _queued);
                Interlocked.Increment(ref _dropped);
                return;
            }
            _queue.Enqueue(new AppLogEvent(
                DateTimeOffset.UtcNow, level, category, @event, sessionId, requestId, detail ?? string.Empty));
            EnsureWorker();
            _signal.Set();
        }
        catch { }
    }

    private static void EnsureWorker()
    {
        try
        {
            if (_worker != null && !_worker.IsCompleted) return;
            lock (_workerLock)
            {
                if (_worker != null && !_worker.IsCompleted) return;
                _shutdown = false;
                _worker = Task.Factory.StartNew(
                    DrainLoop, CancellationToken.None,
                    TaskCreationOptions.LongRunning, TaskScheduler.Default);
            }
        }
        catch { }
    }

    private static void DrainLoop()
    {
        while (!_shutdown)
        {
            try
            {
                _signal.Wait(TimeSpan.FromMilliseconds(200));
                _signal.Reset();
                DrainBatch();
            }
            catch { }
        }
        try { DrainBatch(); } catch { }
    }

    private static void DrainBatch()
    {
        int n = 0;
        while (n++ < MaxQueue * 2 && _queue.TryDequeue(out var e))
        {
            Interlocked.Decrement(ref _queued);
            try { _sink.Emit(e); }
            catch { Interlocked.Increment(ref _sinkErrors); }
        }
    }

    private sealed class NullSink : IAppLogSink
    {
        public static readonly NullSink Instance = new();
        public void Emit(AppLogEvent e) { }
    }
}
