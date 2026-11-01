using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using ExplorerTypeSearch;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Regression for the 2026-09-28 suite collapse. The WPF Application
/// constructor queues OnStartup on the new dispatcher, and the first
/// dispatcher pump used to run the REAL <see cref="App.OnStartup"/> inside
/// the test host:
/// <list type="bullet">
/// <item>with the owner's SwiftLocate already running, the single-instance
/// guard logged app.already-running and called Shutdown(), which nulled
/// <c>Application.Current</c> — every later WPF test then failed with
/// "Cannot create more than one System.Windows.Application";</item>
/// <item>with no SwiftLocate running, the test host quietly booted the whole
/// production app (global hooks, tray, popup) on a test thread.</item>
/// </list>
/// The harness now marks the Application as a resources-only host. This test
/// pumps the dispatcher exactly like the failing tests did and pins that the
/// shared Application survives and that no production controller/guard was
/// ever started.
/// </summary>
[Collection("LoggerSerial")]
public sealed class TestHarnessTests
{
    [Fact]
    public void SharedApplication_SurvivesADispatcherPump_AndNeverBootsProduction()
    {
        Exception? error = null;
        bool alive = false;
        bool explicitMode = false;
        bool productionBooted = true;
        bool guardAcquired = true;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                // The pump that used to trigger the queued production OnStartup.
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Send);
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Background);
                alive = Application.Current is not null;
                if (alive)
                {
                    // The shared Application lives on the harness's dedicated
                    // thread (never a throwaway worker), so its
                    // DispatcherObject state is read through its own
                    // dispatcher — the same assertions, without depending on
                    // this test running first.
                    var current = Application.Current!;
                    explicitMode = (bool)current.Dispatcher.Invoke(
                        new Func<bool>(() => current.ShutdownMode == ShutdownMode.OnExplicitShutdown));
                    productionBooted = typeof(App)
                        .GetField("_controller", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(current) is not null;
                    guardAcquired = typeof(App)
                        .GetField("_instanceGuard", BindingFlags.NonPublic | BindingFlags.Instance)!
                        .GetValue(current) is not null;
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "The dispatcher pump thread hung.");

        Assert.Null(error);
        Assert.True(alive, "Application.Current died after a dispatcher pump — the production OnStartup ran in the test host.");
        Assert.True(explicitMode, "The shared Application must stay in OnExplicitShutdown.");
        Assert.False(productionBooted, "The test host booted the real AppController — production startup leaked into tests.");
        Assert.False(guardAcquired, "The test host acquired the real single-instance guard — production startup leaked into tests.");
    }
}
