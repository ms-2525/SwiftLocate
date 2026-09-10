namespace ExplorerTypeSearch.Services;

/// <summary>
/// Monotonic request-version authority for search coordination.
/// Every query takes <see cref="Next"/>; only the latest ID may update the UI.
/// Thread-safe; the single source of truth for "is this result still current".
/// </summary>
public sealed class SearchRequestTracker
{
    private long _current;

    /// <summary>Issues the next request ID, invalidating all previous ones.</summary>
    public long Next() => Interlocked.Increment(ref _current);

    /// <summary>Current (latest) request ID. Older IDs are stale by definition.</summary>
    public long Current => Interlocked.Read(ref _current);

    /// <summary>True only if <paramref name="requestId"/> is the latest issued ID.</summary>
    public bool IsCurrent(long requestId) => requestId == Interlocked.Read(ref _current);
}
