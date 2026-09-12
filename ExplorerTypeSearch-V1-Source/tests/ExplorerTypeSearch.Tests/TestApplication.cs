using System.Windows;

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

    /// <summary>
    /// Ensures <see cref="Application.Current"/> exists and its XAML
    /// resources are loaded. NOTE: an Application ctor does NOT load its
    /// XAML (production Main() calls InitializeComponent explicitly), so a
    /// bare instance would leave every StaticResource lookup failing.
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
        lock (Gate)
        {
            if (Application.Current is null)
            {
                var app = new App();
                app.InitializeComponent();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            }
        }
    }
}
