using System.Windows;
using System.Windows.Threading;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Shared, thread-safe access to the single WPF <see cref="Application"/>.
/// xUnit runs test classes in parallel, and more than one class needs the
/// app's resource dictionary (theme tokens) on its own STA thread. The
/// singleton can be constructed exactly once per AppDomain, so the
/// check-then-create MUST be serialized — unguarded private copies in two
/// classes raced and threw "Cannot create more than one System.Windows.
/// Application instance" intermittently (observed 2026-09-11).
/// </summary>
internal static class TestApplication
{
    private static readonly object Gate = new();
    private static bool _started;
    private static readonly ManualResetEventSlim Ready = new(false);
    private static Exception? _startupError;

    /// <summary>
    /// Ensures <see cref="Application.Current"/> exists and its XAML
    /// resources are loaded. NOTE: an Application ctor does NOT load its
    /// XAML (production Main() calls InitializeComponent explicitly), so a
    /// bare instance would leave every StaticResource lookup failing.
    /// <para/>
    /// The singleton is created on a dedicated, process-long STA thread
    /// with a running dispatcher — never on a test worker thread. A worker
    /// dies when its test ends, and any <see cref="Application"/> it owned
    /// would take cross-thread reads (and dispatcher calls) down with it:
    /// first-creator-wins on throwaway threads made the whole suite's
    /// greenness depend on which test happened to run first.
    /// <para/>
    /// Mirrors production shutdown (<c>App.OnStartup</c> sets
    /// <c>OnExplicitShutdown</c>): tests show and close popups constantly,
    /// and the default <c>OnLastWindowClose</c> would shut the shared
    /// Application down the first time zero windows remain — every later
    /// <c>Show()</c> then silently no-ops (HWND exists via EnsureHandle but
    /// the window never becomes visible). Explicit shutdown keeps later
    /// shows working; test windows still close explicitly in finallys.
    /// </summary>
    public static void Ensure()
    {
        bool startedHere;
        lock (Gate)
        {
            startedHere = _started;
            // Only the FIRST caller starts the host. A caller that arrives
            // while the host is still creating must wait for Ready, not
            // return on a non-null Application.Current: the ctor publishes
            // Current BEFORE InitializeComponent loads the resources, so an
            // early return made a parallel test read an empty dictionary and
            // see theme tokens as missing (intermittent, ordering-dependent).
            if (!startedHere && Application.Current is null)
            {
                startedHere = _started = true;
                // Resources only: the WPF Application ctor queues OnStartup
                // on the new dispatcher, so the FIRST pump inside any test
                // would otherwise run the whole production boot in the test
                // host (single-instance guard, hooks, tray). With the owner's
                // app already running the guard called Shutdown(), nulling
                // Application.Current and cascading "Cannot create more than
                // one Application" through every later WPF test.
                App.ResourceOnlyHost = true;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var app = new App();
                        app.InitializeComponent();
                        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    }
                    catch (Exception ex)
                    {
                        _startupError = ex;
                    }
                    finally
                    {
                        Ready.Set();
                    }
                    Dispatcher.Run();
                });
                thread.SetApartmentState(ApartmentState.STA);
                thread.IsBackground = true;
                thread.Name = "TestApplication";
                thread.Start();
            }
        }
        // A host this harness did not create (a production App already in
        // the process) has no Ready event to wait for.
        if (!startedHere)
            return;
        if (!Ready.Wait(TimeSpan.FromSeconds(15)))
            throw new TimeoutException("The shared test Application did not start.");
        if (_startupError is not null)
            throw new InvalidOperationException("The shared test Application failed to start.", _startupError);
        if (Application.Current is null)
            throw new InvalidOperationException("The shared test Application is missing after startup.");
    }
}
