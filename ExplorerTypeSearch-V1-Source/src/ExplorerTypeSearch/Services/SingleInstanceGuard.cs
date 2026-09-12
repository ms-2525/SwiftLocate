namespace ExplorerTypeSearch.Services;

/// <summary>
/// Single-instance guard: one running SwiftLocate per Windows session.
/// The first process owns a named mutex for its whole lifetime; a second
/// launch sees the mutex held and exits without installing hooks, tray,
/// or popup. <c>Local\</c> (per-session) so two logged-in users each get
/// their own instance; no admin rights needed (unlike <c>Global\</c>).
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    /// <summary>Production mutex name. Do not rename without updating tests.</summary>
    public const string MutexName = "Local\\SwiftLocateSingleInstance";

    private Mutex? _mutex;
    private bool _disposed;

    private SingleInstanceGuard(Mutex mutex)
    {
        _mutex = mutex;
    }

    /// <summary>
    /// Tries to become the single instance. True + guard = first instance
    /// (caller must keep the guard alive). False = another instance holds
    /// it; guard is null and nothing was installed. Never throws.
    /// <paramref name="mutexName"/> exists only so tests can use a throwaway
    /// name instead of colliding with a real running app.
    /// </summary>
    public static bool TryAcquire(out SingleInstanceGuard? guard)
        => TryAcquire(MutexName, out guard);

    public static bool TryAcquire(string mutexName, out SingleInstanceGuard? guard)
    {
        guard = null;
        if (string.IsNullOrWhiteSpace(mutexName))
            return false;
        try
        {
            bool createdNew;
            var mutex = new Mutex(initiallyOwned: true, mutexName, out createdNew);
            if (createdNew)
            {
                guard = new SingleInstanceGuard(mutex);
                return true;
            }
            try { mutex.Dispose(); } catch { }
            return false;
        }
        catch (AbandonedMutexException)
        {
            // Previous owner crashed without releasing: the OS hands us
            // ownership, so we ARE the single instance now.
            try
            {
                var mutex = new Mutex(initiallyOwned: true, mutexName, out _);
                guard = new SingleInstanceGuard(mutex);
                return true;
            }
            catch
            {
                return false;
            }
        }
        catch
        {
            // No mutex support (e.g. restricted session): fail OPEN so the
            // app still runs rather than refusing to start at all.
            return true;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            try { _mutex?.ReleaseMutex(); } catch { }
            _mutex?.Dispose();
        }
        catch { }
        finally
        {
            _mutex = null;
        }
    }
}
