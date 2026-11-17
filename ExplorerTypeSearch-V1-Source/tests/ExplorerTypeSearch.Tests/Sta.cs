using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Runs a body on a dedicated STA thread with the shared test
/// <see cref="System.Windows.Application"/> loaded, and re-throws whatever the
/// body threw on the xUnit thread. New WPF tests use this instead of copying
/// the same eight lines again.
/// </summary>
internal static class Sta
{
    public static void Run(Action action, int secondsTimeout = 15)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(secondsTimeout)), "STA thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    public static T Run<T>(Func<T> action, int secondsTimeout = 15)
    {
        T result = default!;
        Run(new Action(() => result = action()), secondsTimeout);
        return result;
    }
}
