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
        AppLogger.Configure(AppLogFileSink.CreateDefault(), AppLogLevel.Information);
        AppLogger.AppStartup();
        DispatcherUnhandledException += (_, args) =>
            AppLogger.AppUnhandled(AppLogger.ErrorCategory(args.Exception));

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
}
