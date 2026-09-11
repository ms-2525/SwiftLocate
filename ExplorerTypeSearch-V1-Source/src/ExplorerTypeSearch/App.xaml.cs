using System.Windows;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch;

public partial class App : System.Windows.Application
{
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Diagnostics first: every later lifecycle event must be capturable.
        // File sink drains on a background thread; logging never blocks startup.
        // Support lever (fail-soft, default Information): set ETS_DIAG_LEVEL=debug
        // in the process environment to capture Debug lines (context
        // classifications, dialog-sync skips) when diagnosing a report.
        AppLogger.Configure(AppLogFileSink.CreateDefault(), DiagLevelFromEnvironment());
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
    /// Support log-level lever. <c>ETS_DIAG_LEVEL=debug</c> captures Debug
    /// lines for a diagnosis run; anything else (including unset) keeps the
    /// production default. Never throws.
    /// </summary>
    private static AppLogLevel DiagLevelFromEnvironment()
    {
        try
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("ETS_DIAG_LEVEL"),
                "debug", StringComparison.OrdinalIgnoreCase)
                ? AppLogLevel.Debug
                : AppLogLevel.Information;
        }
        catch
        {
            return AppLogLevel.Information;
        }
    }
}
