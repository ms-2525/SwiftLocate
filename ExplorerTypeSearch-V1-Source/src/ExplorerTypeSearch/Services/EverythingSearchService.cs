using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ExplorerTypeSearch.Services;

public sealed class EverythingSearchService : ISearchService
{
    private const uint EVERYTHING_REQUEST_FILE_NAME = 0x00000001;
    private const uint EVERYTHING_REQUEST_PATH = 0x00000002;
    private const uint EVERYTHING_REQUEST_FULL_PATH_AND_FILE_NAME = 0x00000004;
    private const uint EVERYTHING_REQUEST_ATTRIBUTES = 0x00000100;
    private const uint EVERYTHING_SORT_NAME_ASCENDING = 1;

    // The Everything SDK holds process-global query state (SetSearch/Query/Reset).
    // The gate is STATIC so the single serialized boundary holds process-wide,
    // even if more than one service instance ever exists (proven live: two
    // parallel instances without this corrupted each other's folder scope).
    // Cancellation applies to gate-waiting and result handling; an in-flight
    // native query is not abortable (SDK limitation) but completes in milliseconds.
    private static readonly SemaphoreSlim _gate = new(1, 1);

    // The SDK sorts alphabetically only and may match against paths: we
    // over-fetch, then the pure SearchResultRanker (unit-tested) enforces
    // the real contract — file-name matches only, prefix matches first,
    // then alphabetical — before truncating to what the caller asked for.
    // Over-fetch is cheap (in-memory filter over ≤ FetchLimit rows) and
    // required: the best prefix match can sit far down an alphabetical
    // SDK list.
    private const int FetchLimit = 100;

    /// <summary>
    /// Candidate ceiling for a prepared query. Global Search can SHOW up to
    /// <see cref="GlobalSearchSettings.MaxMaxResults"/> (100) rows, so its
    /// candidate pool has to be a multiple of that — otherwise ranking would
    /// cut the list down to its own visible count before the first row ranked.
    /// </summary>
    public const int PreparedFetchLimit = 4 * GlobalSearchSettings.MaxMaxResults;

    private readonly ExcludedPaths? _exclusions;

    /// <summary>
    /// Creates the engine boundary. <paramref name="exclusions"/> is the one
    /// live exclusion list (docs/Excluded-Paths-Logic.md); every row it holds
    /// is dropped before ranking or returning, so no search surface can show
    /// an excluded path. Null means no exclusions (tests, pre-feature files).
    /// </summary>
    public EverythingSearchService(ExcludedPaths? exclusions = null)
    {
        _exclusions = exclusions;
    }

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string folder, string text, int maxResults, CancellationToken cancellationToken) =>
        SearchCore(folder, text, maxResults, null, cancellationToken);

    public Task<IReadOnlyList<SearchResult>> SearchInFolderAsync(
        string folder, string text, int maxResults, string fileTypeGroup, CancellationToken cancellationToken) =>
        SearchCore(folder, text, maxResults, fileTypeGroup, cancellationToken);

    private Task<IReadOnlyList<SearchResult>> SearchCore(
        string folder, string text, int maxResults, string? fileTypeGroup, CancellationToken cancellationToken)
    {
        return Task.Run(async () =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Query construction lives in ONE builder (unit-tested):
            // folder scope + literal-escaped user text. Never concatenate
            // raw input here. A file-type group is appended only when it
            // matches the closed grammar.
            ParsedSearch parsed = EverythingQueryBuilder.Parse(text);
            // Both kind words: list nothing. Do not ask Everything.
            if (parsed.IsConflict)
                return Array.Empty<SearchResult>();

            // Read the open folder before taking the engine gate, so a
            // slow disk does not block every other search. The index can
            // miss files that are already in the folder.
            DialogFileTypeFilter type = DialogFileTypeFilter.FromQueryGroup(fileTypeGroup);
            List<SearchResult> disk = DirectFolderListing.Read(folder, parsed, type);

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                string search = EverythingQueryBuilder.Build(folder, text, fileTypeGroup);
                var list = QueryNative(
                    search, Math.Max(maxResults, FetchLimit), matchPath: false, cancellationToken);
                DirectFolderListing.Merge(list, disk);

                // Exclusions run BEFORE ranking so the kept slots backfill
                // from the rest of the fetched candidates (one rule owner:
                // ExcludedPaths.Keep). This covers the Explorer popup, the
                // dialog popup, the file-picker search, the subfolder deeper
                // query, and Global Search's whole-disk source.
                IReadOnlyList<SearchResult> candidates = _exclusions is null
                    ? list
                    : _exclusions.Keep(list);

                // Ground truth shaping (filter + tiered rank + cap):
                // the SDK list is alphabetical and version-dependent, the
                // popup list is relevance-ordered by contract. Single words
                // take the legacy path (byte-identical ordering); multiple
                // words rank AND-style here — OR fan-out is orchestrated
                // above (one single-word call per word) and re-ranked there,
                // so this service never needs to know the user's mode.
                // A kind word alone has no name word: alphabetical of that kind.
                return SearchResultRanker.ShapeParsed(candidates, parsed, maxResults);
            }
            finally
            {
                // Always restore neutral SDK state, even on failure/cancellation,
                // so the next gated operation starts clean.
                try { Native.Everything_Reset(); } catch { }
                _gate.Release();
            }
        }, cancellationToken);
    }

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    /// <summary>
    /// Already-built query, same static gate as <see cref="SearchAsync"/>.
    /// Rows are not name-ranked. <paramref name="matchPath"/> is true for
    /// the deeper scope so a folder word can be returned for the client
    /// ranker to accept or reject.
    /// </summary>
    public Task<IReadOnlyList<SearchResult>> QueryCandidatesAsync(
        string preparedQuery, int fetchLimit, bool matchPath, CancellationToken cancellationToken)
    {
        return Task.Run(async () =>
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(preparedQuery))
                    throw new ArgumentException("Prepared query must be non-empty.", nameof(preparedQuery));
                int budget = Math.Clamp(fetchLimit, 1, PreparedFetchLimit);
                IReadOnlyList<SearchResult> rows = QueryNative(
                    preparedQuery, budget, matchPath, cancellationToken);
                // Prepared queries feed Global Search's whole-disk list and
                // the subfolder deeper query; both must honour exclusions.
                return _exclusions is null ? rows : _exclusions.Keep(rows);
            }
            finally
            {
                try { Native.Everything_Reset(); } catch { }
                _gate.Release();
            }
        }, cancellationToken);
    }
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    private static List<SearchResult> QueryNative(
        string search, int setMax, bool matchPath, CancellationToken cancellationToken)
    {
        Native.Everything_SetSearchW(search);
        // Name-only unless the caller is collecting deeper path candidates.
        // Wildcards stay Everything's (* / ? unquoted in the builder).
        Native.Everything_SetMatchPath(matchPath);
        Native.Everything_SetMatchCase(false);
        Native.Everything_SetMatchWholeWord(false);
        Native.Everything_SetRegex(false);
        Native.Everything_SetMax((uint)setMax);
        Native.Everything_SetOffset(0);
        Native.Everything_SetSort(EVERYTHING_SORT_NAME_ASCENDING);
        Native.Everything_SetRequestFlags(
            EVERYTHING_REQUEST_FILE_NAME |
            EVERYTHING_REQUEST_PATH |
            EVERYTHING_REQUEST_FULL_PATH_AND_FILE_NAME |
            EVERYTHING_REQUEST_ATTRIBUTES);

        if (!Native.Everything_QueryW(true))
            throw new EverythingQueryException((int)Native.Everything_GetLastError());

        uint count = Native.Everything_GetNumResults();
        var list = new List<SearchResult>((int)Math.Min(count, FetchLimit));
        var sb = new StringBuilder(1024);
        for (uint i = 0; i < count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            sb.Clear();
            Native.Everything_GetResultFullPathNameW(i, sb, (uint)sb.Capacity);
            if (sb.Length >= sb.Capacity - 1)
            {
                sb.EnsureCapacity(32768);
                sb.Clear();
                Native.Everything_GetResultFullPathNameW(i, sb, (uint)sb.Capacity);
            }

            var path = sb.ToString();
            if (string.IsNullOrWhiteSpace(path))
                continue;

            uint attributes = Native.Everything_GetResultAttributes(i);
            if (DirectFolderListing.IsHiddenResult(attributes, path))
                continue;

            bool isFolder = Native.Everything_IsFolderResult(i);
            var nameSpan = Path.GetFileName(
                path.AsSpan().TrimEnd(Path.DirectorySeparatorChar));
            string name = nameSpan.IsEmpty ? path : nameSpan.ToString();
            if (string.IsNullOrEmpty(name))
                name = path;

            list.Add(new SearchResult(name, path, isFolder));
        }

        return list;
    }

    private static class Native
    {
        private const string Dll = "Everything64.dll";

        [DllImport(Dll, CharSet = CharSet.Unicode)]
        public static extern void Everything_SetSearchW(string search);

        [DllImport(Dll)]
        public static extern void Everything_SetMatchPath(bool enabled);

        [DllImport(Dll)]
        public static extern void Everything_SetMatchCase(bool enabled);

        [DllImport(Dll)]
        public static extern void Everything_SetMatchWholeWord(bool enabled);

        [DllImport(Dll)]
        public static extern void Everything_SetRegex(bool enabled);

        [DllImport(Dll)]
        public static extern void Everything_SetMax(uint max);

        [DllImport(Dll)]
        public static extern void Everything_SetOffset(uint offset);

        [DllImport(Dll)]
        public static extern void Everything_SetSort(uint sortType);

        [DllImport(Dll)]
        public static extern void Everything_SetRequestFlags(uint flags);

        [DllImport(Dll, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool Everything_QueryW(bool wait);

        [DllImport(Dll)]
        public static extern uint Everything_GetLastError();

        [DllImport(Dll)]
        public static extern uint Everything_GetNumResults();

        [DllImport(Dll)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool Everything_IsFolderResult(uint index);

        [DllImport(Dll, CharSet = CharSet.Unicode)]
        public static extern void Everything_GetResultFullPathNameW(
            uint index, StringBuilder buffer, uint maxCount);

        [DllImport(Dll)]
        public static extern uint Everything_GetResultAttributes(uint index);

        [DllImport(Dll)]
        public static extern void Everything_Reset();
    }
}

public sealed record SearchResult(string Name, string FullPath, bool IsFolder)
{
    /// <summary>
    /// Folders underneath the open folder, with a trailing backslash
    /// (for example <c>recent\new\</c>). Empty for a direct child and for
    /// every row while subfolder search is off.
    /// </summary>
    public string RelativeDir { get; init; } = "";
}

/// <summary>
/// Everything query failure carrying the native error code as data (no
/// message parsing needed). Still an <see cref="InvalidOperationException"/>
/// so existing catch sites behave identically; diagnostics read
/// <see cref="ErrorCode"/> (a safe int, never PII).
/// </summary>
public sealed class EverythingQueryException : InvalidOperationException
{
    public int ErrorCode { get; }

    public EverythingQueryException(int errorCode)
        : base($"Everything query failed. Error code: {errorCode}.") => ErrorCode = errorCode;
}
