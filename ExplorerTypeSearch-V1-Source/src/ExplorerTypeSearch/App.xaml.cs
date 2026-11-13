using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        // (owner request 2026-09-28 — never beside the exe). The Release exe
        // the owner runs is Information-only; the dev exe logs Debug and its
        // level is locked (owner split 2026-10-11, locked 2026-11-12) — see
        // StartupLogLevel.
        AppLogger.Configure(AppLogFileSink.CreateDefault(), StartupLogLevel());
#if DEBUG
        AppLogger.DiagnosticsLocked = true;
#endif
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

    /// <summary>
    /// App-wide wheel scrolling (implicit ScrollViewer style in App.xaml):
    /// delta-proportional, so precision-trackpad bursts no longer over-scroll.
    /// </summary>
    private void OnScrollViewerPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scroller
            && WheelScroll.Handle(scroller, e.Delta, e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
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
    /// Log level for this build (owner split 2026-10-11): the Release exe the
    /// owner runs is Information-only; the dev exe (Debug build) always
    /// captures Debug lines and its level is locked. Never throws.
    /// </summary>
    private static AppLogLevel StartupLogLevel()
    {
        try
        {
            return AppLogger.ResolveStartupLevel(
#if DEBUG
                debugBuild: true
#else
                debugBuild: false
#endif
            );
        }
        catch
        {
            return AppLogLevel.Information;
        }
    }
}
