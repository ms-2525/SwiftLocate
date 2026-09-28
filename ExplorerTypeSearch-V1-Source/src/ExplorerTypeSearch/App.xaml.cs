using System.Windows;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch;

public partial class App : System.Windows.Application
{
    /// <summary>
    /// Test-harness seam: the xUnit host constructs <see cref="App"/> for its
    /// XAML resources only. WPF queues <see cref="OnStartup"/> on the new
    /// Application's dispatcher, so the first pump inside a test would
    /// otherwise run the whole production boot in the test process
    /// (single-instance guard, hooks, tray, popup). Tests set this before
    /// constructing the Application; production never sets it. Set it BOTH
    /// before the ctor (it is read when the queued callback runs) — a plain
    /// static is enough because the callback runs on the same AppDomain.
    /// </summary>
    internal static bool ResourceOnlyHost { get; set; }

    private SingleInstanceGuard? _instanceGuard;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (ResourceOnlyHost)
            return;

        // Diagnostics first: every later lifecycle event must be capturable.
        // File sink drains on a background thread; logging never blocks startup.
        // Single home: %LocalAppData%\SwiftLocate\log.md beside settings.json
        // (owner request 2026-09-28 — never beside the exe). Release stays
        // Information unless ETS_DIAG_LEVEL=debug or a debug.on file sits
        // beside log.md (see StartupLogLevel: neither launch path carries
        // environments reliably).
        AppLogger.Configure(AppLogFileSink.CreateDefault(), StartupLogLevel());
        // Single instance first: a second launch must never install hooks,
        // tray, or popup (double hooks = swallowed-key races + two popups).
        // Best-effort log line, then silent exit — this is a tray-only app
        // with no main window to foreground.
        if (!SingleInstanceGuard.TryAcquire(out _instanceGuard))
        {
            AppLogger.AppAlreadyRunning();
            AppLogger.Shutdown(TimeSpan.FromSeconds(2));
            Shutdown();
            return;
        }
        AppLogger.AppStartup();
        // Rich crash line first: the exception object carries type + HResult
        // (no message/stack — PII), so the log alone names the root cause.
        DispatcherUnhandledException += (_, args) =>
            AppLogger.AppUnhandled(args.Exception);
        // Backstop for fatals OUTSIDE the dispatcher (background continuations
        // that escape, native-boundary throws): without this they die silent
        // with no log line at all. Best-effort flush, never throws. A crash
        // that passes through BOTH handlers logs twice — duplicates are
        // preferable to gaps in a crash line.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            try
            {
                AppLogger.AppUnhandled(args.ExceptionObject as Exception);
                AppLogger.Shutdown(TimeSpan.FromSeconds(2));
            }
            catch { }
        };

        try
        {
            _controller = AppController.CreateDefault(Dispatcher);
            _controller.Start();
        }
        catch (Exception ex)
        {
            // Fail fast per TDD §15, but leave the diagnostic behind.
            AppLogger.Unexpected("startup", AppLogger.ErrorCategory(ex));
            throw;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _controller?.Dispose();
            _instanceGuard?.Dispose();
            _instanceGuard = null;
            AppLogger.AppShutdown();
            AppLogger.Shutdown(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            // Shutdown must never crash the exit path, but it must not go
            // silent either: make a best-effort log attempt, then exit anyway.
            try { AppLogger.Unexpected("shutdown", AppLogger.ErrorCategory(ex)); } catch { }
        }
        base.OnExit(e);
    }

    /// <summary>
    /// Debug-folder builds always capture Debug lines. Release uses
    /// Information unless <c>ETS_DIAG_LEVEL=debug</c> or the file switch
    /// below is present. Never throws.
    /// </summary>
    private static AppLogLevel StartupLogLevel()
    {
        try
        {
            AppLogLevel level = AppLogger.ResolveStartupLevel(
#if DEBUG
                debugBuild: true,
#else
                debugBuild: false,
#endif
                Environment.GetEnvironmentVariable("ETS_DIAG_LEVEL"));
            if (level != AppLogLevel.Debug && DebugMarkerPresent())
                return AppLogLevel.Debug;
            return level;
        }
        catch
        {
            return AppLogLevel.Information;
        }
    }

    /// <summary>
    /// File-based diagnostics switch (owner request 2026-09-28): a
    /// <c>debug.on</c> file beside <c>log.md</c> forces Debug lines in ANY
    /// build. The rebuild script starts the app through WMI and the login
    /// shortcut inherits Explorer's logon-time block, so a User-scope
    /// <c>ETS_DIAG_LEVEL</c> never reliably reaches the process — a file
    /// beside the log does. Create/delete the file and restart the app.
    /// Content is ignored (empty file is fine). Never throws.
    /// </summary>
    private static bool DebugMarkerPresent()
    {
        try
        {
            string? path = AppLogFileSink.TryDebugMarkerPath();
            return path is not null && System.IO.File.Exists(path);
        }
        catch
        {
            return false;
        }
    }
}
