using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole owner of the global search's lifecycle (owner requirements
/// 2026-11-11): a separate component with ONE master switch, opened by a
/// user-defined global shortcut, showing the SHARED pinned and History lists above
/// whole-disk folder results. Off is fully inert — no window, no query, no
/// writes. Nothing here touches the Explorer search popup or the Open/Save
/// panel. Rules live in <see cref="GlobalSearchFilter"/> /
/// <see cref="GlobalSearchQuery"/>; this type only sequences them, guards
/// staleness, and persists through the one injected save funnel.
/// Never throws into the caller's UI loop.
/// </summary>
public sealed class GlobalSearchController : IDisposable
{
    /// <summary>Typing pause before the whole-disk query is sent.</summary>
    public const int DebounceMs = 300;

    /// <summary>
    /// How long one close suppresses the next trigger. This exists only for
    /// the same-gesture race: the window's own second-tap close and the global
    /// hook's trigger for that same release land a few milliseconds apart, so
    /// a reopen inside this window would resurrect the window the gesture just
    /// hid. It must stay well below the time a person needs to deliberately
    /// press the hotkey again — the old 600 ms swallowed real presses made
    /// right after clicking back into another app.
    /// </summary>
    private const int ReopenSuppressionMs = 250;

    /// <summary>
    /// Refusal when the typed alias is already a saved snippet trigger
    /// (an alias and a snippet can never be the same word).
    /// </summary>
    public const string AliasReservedSentence =
        "That word is a snippet trigger — pick a different alias.";

    /// <summary>Exact empty sentence when nothing has been opened yet.</summary>
    public const string RecentNothingOpenedSentence =
        "Nothing has been opened from Global Search yet.";

    /// <summary>Exact empty sentence when every remembered path is missing.</summary>
    public const string RecentNoneAvailableSentence =
        "No recent items are available.";

    /// <summary>Exact empty sentence for a keyword-only filter with no match.</summary>
    public const string RecentFilterSentence =
        "No recent items match this filter.";

    /// <summary>
    /// Row cap for the whole-disk section. Aliases the Global Search limit
    /// ceiling so one constant owns it — never re-declare 100 here.
    /// </summary>
    public const int DiskResultCap = GlobalSearchSettings.MaxMaxResults;

    private readonly Func<IGlobalSearchView> _viewFactory;
    private readonly Func<GlobalSearchPlacement?> _placement;
    private readonly IGlobalSearchSource _search;
    private readonly FolderPanelHistory _history;
    private readonly FolderPanelFavourites _favourites;
    private readonly GlobalSearchRecent _recent;
    private readonly ExcludedPaths _exclusions;
    private readonly FolderAliases _aliases;
    private readonly GlobalSearchSettings _settings;
    private readonly FolderPanelSettings _panelSettings;
    private readonly SearchSettings _rootSettings;
    private readonly Action _persist;
    private readonly Func<string, bool> _folderExists;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, bool> _openFile;
    private readonly Func<string, bool> _revealInExplorer;
    private readonly Func<string, bool> _copyText;
    private readonly Func<string, bool> _showProperties;
    private readonly Func<string, bool> _navigateExisting;
    private readonly Func<string, bool> _openNewWindow;
    private readonly Func<string, bool>? _aliasReserved;

    private IGlobalSearchView? _view;
    private CancellationTokenSource? _diskCts;
    private int _diskRequest;
    private IReadOnlyList<SearchResult>? _disk;
    private string _query = string.Empty;
    private int _selected;
    // The owner's highlighted row, remembered by PATH as well as index: a
    // repaint that inserts or removes a row above (pinning from the menu, a
    // disk answer landing) shifts every index, so an index alone drifts off
    // the row the owner is on. Same rule, and same resolve order, as the
    // folder panel's IndexOfSelected: exact stored index, else path+section,
    // else path, else the first row.
    private string? _selectedPath;
    private GlobalSearchSectionKind? _selectedKind;
    // The flat rows behind the last paint, so a view-reported move resolves
    // to the row the owner actually sees.
    private IReadOnlyList<GlobalSearchRow> _paintedRows = Array.Empty<GlobalSearchRow>();
    private bool _settingsOpen;
    private bool _favouritesPageOpen;
    private string? _favouritesPageError;
    private bool _exclusionsPageOpen;
    private string? _exclusionsPageError;
    private bool _aliasesPageOpen;
    private string? _aliasesPageError;
    // The alias that currently scopes the box (null = ordinary search). Holds
    // the live entry only while a bare alias is on screen, so the view's
    // empty-Enter can open that folder.
    private FolderAliasEntry? _scopeEntry;
    private string? _emptyText;
    private string? _keywordError;
    private string? _footer;
    // True while the first word is exactly `@recent`: the closed remembered
    // list, never a whole-disk query.
    private bool _recentOnly;
    private bool _disposed;
    // A window-local second-tap close and the global hotkey trigger can run
    // within a few milliseconds of each other; this suppresses the reopen.
    private long _lastCloseMs;

    /// <summary>
    /// Creates the controller. <paramref name="debounce"/> lets tests run
    /// without a dispatcher timer; production passes the dispatcher-backed
    /// timer factory. Never throws.
    /// </summary>
    public GlobalSearchController(
        Func<IGlobalSearchView> viewFactory,
        Func<GlobalSearchPlacement?> placement,
        IGlobalSearchSource search,
        FolderPanelHistory history,
        FolderPanelFavourites favourites,
        ExcludedPaths exclusions,
        GlobalSearchSettings settings,
        FolderPanelSettings panelSettings,
        SearchSettings rootSettings,
        Action persist,
        Func<string, bool> folderExists,
        Func<string, bool> fileExists,
        Func<string, bool> openFile,
        Func<string, bool> revealInExplorer,
        Func<string, bool> copyText,
        Func<string, bool> showProperties,
        Func<string, bool> navigateExisting,
        Func<string, bool> openNewWindow,
        Func<Action, CancellationToken, Task>? delay = null,
        FolderAliases? aliases = null,
        Func<string, bool>? aliasReserved = null,
        GlobalSearchRecent? recent = null)
    {
        _viewFactory = viewFactory;
        _placement = placement;
        _search = search;
        _history = history;
        _favourites = favourites;
        _recent = recent ?? new GlobalSearchRecent();
        _exclusions = exclusions;
        _aliases = aliases ?? new FolderAliases();
        _settings = settings;
        _panelSettings = panelSettings;
        _rootSettings = rootSettings;
        _persist = persist;
        _folderExists = folderExists;
        _fileExists = fileExists;
        _openFile = openFile;
        _revealInExplorer = revealInExplorer;
        _copyText = copyText;
        _showProperties = showProperties;
        _navigateExisting = navigateExisting;
        _openNewWindow = openNewWindow;
        _aliasReserved = aliasReserved;
        Delay = delay ?? DefaultDelay;
    }

    private Func<Action, CancellationToken, Task> Delay { get; }

    /// <summary>True while Global Search window is on screen.</summary>
    public bool IsVisible => _view?.IsVisible == true;

    /// <summary>True while the component's master switch is on.</summary>
    public bool IsEnabled => _settings.Enabled;

    /// <summary>The gesture the shortcut service should register.</summary>
    public ShortcutGesture Gesture => _settings.Gesture();

    /// <summary>
    /// Raised after the master switch or the gesture changes, so the
    /// composition root can re-apply the global shortcut. Returns the
    /// plain-English refusal (null when the shortcut is live), so the page can
    /// say why a gesture was not accepted instead of silently losing it
    /// (docs/Global-Search-Spec.md rule 9). Never thrown by listeners.
    /// </summary>
    public event Func<ShortcutGesture, bool, string?>? ShortcutNeedsApply;

    /// <summary>
    /// Opens Global Search (shortcut). No-op while the component is off —
    /// the lens row opens its settings instead via
    /// <see cref="OpenSettings"/>, and the tray row toggles the master
    /// switch through <see cref="SetEnabled"/>. Never throws.
    /// </summary>
    public void Open()
    {
        try
        {
            if (_disposed || !_settings.Enabled)
                return;
            GlobalSearchPlacement? spot = _placement();
            if (spot is null)
                return;
            IGlobalSearchView view = EnsureView();
            view.SetDismissGesture(_settings.Gesture());
            _settingsOpen = false;
            _favouritesPageOpen = false;
            _favouritesPageError = null;
            _exclusionsPageOpen = false;
            _exclusionsPageError = null;
            _aliasesPageOpen = false;
            _aliasesPageError = null;
            _scopeEntry = null;
            _emptyText = null;
            _keywordError = null;
            _recentOnly = false;
            _query = string.Empty;
            _selected = 0;
            _selectedPath = null;
            _selectedKind = null;
            _disk = null;
            CancelDisk();
            view.SetRecorder(false, null, null);
            view.ShowSettings(false, true, Gesture.ToDisplay(),
                _panelSettings.ShowHistory, _settings.ShowHistory,
                _rootSettings.Keywords.Folder, _rootSettings.Keywords.File, null,
                _settings.MaxResults, _recent.Count > 0);
            view.ShowFavouritesPage(false, Array.Empty<FavouriteEntry>(), null);
            // Paint BEFORE showing (owner report 2026-11-12: the window
            // "sometimes flashes" when triggered). Rows built while hidden
            // mean the first visible frame is already the finished list, not
            // an empty window that fills in one frame later.
            Paint(view);
            ShowCentred(view, spot.Value);
            view.FocusSearch();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Opens the settings page (tray/lens "Global Search settings…"). Works
    /// while the component is off, so the switch is always reachable.
    /// Never throws.
    /// </summary>
    public void OpenSettings()
    {
        try
        {
            if (_disposed)
                return;
            GlobalSearchPlacement? spot = _placement();
            if (spot is null)
                return;
            IGlobalSearchView view = EnsureView();
            view.SetDismissGesture(_settings.Gesture());
            _query = string.Empty;
            _selected = 0;
            _selectedPath = null;
            _selectedKind = null;
            _disk = null;
            CancelDisk();
            view.SetRecorder(false, null, null);
            _settingsOpen = true;
            _favouritesPageOpen = false;
            _favouritesPageError = null;
            _exclusionsPageOpen = false;
            _exclusionsPageError = null;
            _aliasesPageOpen = false;
            _aliasesPageError = null;
            _scopeEntry = null;
            _emptyText = null;
            _keywordError = null;
            _recentOnly = false;
            // Settings content is built before the window appears: same
            // no-first-frame-flash rule as Open above.
            Paint(view);
            ShowCentred(view, spot.Value);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// One shortcut press is Global Search's own toggle (owner decision
    /// 2026-11-12): hidden → open, already open → close (from the search
    /// page or its settings page). Never throws.
    /// </summary>
    public void Toggle()
    {
        try
        {
            if (_disposed)
                return;
            if (IsVisible)
            {
                // Visible but not the foreground window is the failed-
                // activation state: the hotkey fired, Windows refused the
                // foreground change (the app behind — e.g. a terminal — still
                // owns the keyboard). Closing here would consume the press
                // and leave nothing on screen, which is exactly the "the
                // hotkey did nothing" report. Re-assert it instead.
                if (_view is not null && !_view.IsForeground)
                {
                    _view.FocusSearch();
                    return;
                }
                Close();
                return;
            }
            // The window's own second-tap close races the global trigger by
            // a few milliseconds; do not reopen what that close just hid.
            if (Environment.TickCount64 - _lastCloseMs < ReopenSuppressionMs)
                return;
            Open();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Closes Global Search (Esc, outside click, focus loss, master switch off).</summary>
    public void Close()
    {
        try
        {
            _lastCloseMs = Environment.TickCount64;
            CancelDisk();
            _settingsOpen = false;
            _favouritesPageOpen = false;
            _favouritesPageError = null;
            _exclusionsPageOpen = false;
            _exclusionsPageError = null;
            _aliasesPageOpen = false;
            _aliasesPageError = null;
            _scopeEntry = null;
            _emptyText = null;
            _recentOnly = false;
            _query = string.Empty;
            _disk = null;
            _footer = null;
            _view?.Hide();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Applies the whole-disk row limit chosen on the settings page: clamp,
    /// store, persist, then re-run the live query so the list the owner is
    /// looking at matches the new number immediately. Independent of the
    /// Explorer popup's Max results row. Never throws.
    /// </summary>
    public void SetMaxResults(int value)
    {
        try
        {
            int clamped = GlobalSearchSettings.ClampMaxResults(value);
            if (clamped == _settings.MaxResults)
                return;
            _settings.MaxResults = clamped;
            Persist();
            // No repaint here on purpose: the settings page owns the control,
            // and rebuilding it mid-drag would tear the slider out from under
            // the thumb. The page paints the new number itself; only the list
            // behind it needs refreshing.
            if (_view is not null && IsVisible)
                StartDiskQuery(_view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Closes after the owner opened a row: the file or folder that was just
    /// launched is the window that must end up in front, so this close must
    /// not hand the foreground back to the app the owner came from.
    /// Never throws.
    /// </summary>
    private void CloseAfterOpening()
    {
        if (_view is not null)
        {
            try { _view.RestoreFocusOnHide = false; } catch { }
        }
        try
        {
            Close();
        }
        finally
        {
            if (_view is not null)
            {
                try { _view.RestoreFocusOnHide = true; } catch { }
            }
        }
    }

    /// <summary>
    /// Applies the master switch: on registers nothing here (the composition
    /// root owns the shortcut service), off closes the window and cancels any
    /// query. The choice is persisted through the one save funnel.
    /// Never throws.
    /// </summary>
    public void SetEnabled(bool enabled)
    {
        try
        {
            if (_settings.Enabled == enabled)
                return;
            _settings.Enabled = enabled;
            Persist();
            ApplyShortcut();
            if (!enabled)
                Close();
            else
                _view?.Render(Array.Empty<GlobalSearchSection>(), -1, string.Empty,
                    null, Gesture.ToDisplay(), true, null);
            AppLogger.GlobalSearchChanged(enabled ? "on" : "off");
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Records a visit in the SHARED History list while either surface is
    /// enabled (never while both are off). Called by the composition root for
    /// Explorer visits. Never throws.
    /// </summary>
    public void RecordVisit(string? folder)
    {
        try
        {
            if (_disposed || !HistoryActive())
                return;
            if (!_history.RecordVisit(folder))
                return;
            _panelSettings.History = _history.ToSaved().ToList();
            Persist();
            if (IsVisible && !_settingsOpen)
                Paint(_view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    // ---------------- query / paint ----------------

    private void OnQueryChanged(IGlobalSearchView view, string text)
    {
        try
        {
            _query = text ?? string.Empty;
            _selected = 0;
            // A new query is a new list: the highlight goes back to the first
            // row, so the remembered row must not be re-found in it.
            _selectedPath = null;
            _selectedKind = null;
            _disk = null;
            _footer = null;
            _scopeEntry = null;
            _emptyText = null;
            GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
            _recentOnly = parsed.RecentOnly;
            if (parsed.RecentOnly)
            {
                // The recent list is local and instant: only the keyword
                // refusal can produce a footer, and no disk query is sent.
                // Cancel any answer already in flight from the previous text,
                // so a Search results section can never appear in the mode.
                CancelDisk();
                _footer = parsed.IsConflict ? ConflictFooter() : null;
            }
            else if (parsed.Alias is not null)
            {
                ResolveAliasState(parsed);
            }
            else if (parsed.IsConflict)
            {
                _footer = ConflictFooter();
            }
            Paint(view);
            if (!_recentOnly)
                StartDiskQuery(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Parses the box with the live alias store, so the same rules apply to
    /// the controller's state and to the source's scoped query.
    /// Never throws.
    /// </summary>
    private GlobalSearchQuery.ParsedQuery ParseQuery() =>
        GlobalSearchQuery.Parse(_query, _aliases.Exists);

    /// <summary>
    /// Sets the screen state for a resolved alias (docs/Folder-Aliases-Logic.md
    /// §7): a dead folder keeps the scope but paints the plain sentence and
    /// sends no query; a live folder with nothing to search shows the
    /// "type what to find" sentence and parks the entry for the empty Enter.
    /// A live folder with words or a keyword is an ordinary scoped search.
    /// Never throws.
    /// </summary>
    private void ResolveAliasState(GlobalSearchQuery.ParsedQuery parsed)
    {
        FolderAliasEntry? entry = _aliases.Find(parsed.Alias);
        string name = parsed.Alias ?? string.Empty;
        if (entry is null)
            return; // the store and the parser disagreed: ordinary search
        FolderAliasEntry? live = LiveAliasEntry(parsed);
        if (live is null)
        {
            // Rule 7: the scope still holds, so no query and no rows — but the
            // query text keeps the normal colour because it cannot run. The
            // entry is parked so Enter can say why instead of doing nothing.
            _footer = null;
            _emptyText = $"The folder for @{name} was not found.";
            _scopeEntry = entry;
            return;
        }
        if (parsed.IsConflict)
        {
            // Rule 9: both keywords is still the existing refusal, inside or
            // outside a scope. No query, no rows, no jump.
            _footer = ConflictFooter();
            return;
        }
        if (!GlobalSearchQuery.CanQuery(parsed))
        {
            // Rule 8: a bare alias is a jump, not a dump.
            _footer = null;
            _emptyText = $"Type what to find in {DisplayName(live.Path)}, or press Enter to open the folder.";
            _scopeEntry = live;
            return;
        }
        _emptyText = null;
        _scopeEntry = null;
    }

    /// <summary>Folder name for the alias sentences (a root keeps its path).</summary>
    private static string DisplayName(string path)
    {
        string name = GlobalSearchFilter.NameOfPath(path);
        return name.Length == 0 ? path : name;
    }

    /// <summary>
    /// True when the parsed alias still points at a folder on disk — the one
    /// condition that turns the query green and lets a query run.
    /// Never throws.
    /// </summary>
    private bool IsAliasFolderLive(GlobalSearchQuery.ParsedQuery parsed) =>
        LiveAliasEntry(parsed) is not null;

    /// <summary>
    /// The saved entry for the parsed alias when its folder still exists, else
    /// null. The one existence check for the scope's colour and its query.
    /// Never throws.
    /// </summary>
    private FolderAliasEntry? LiveAliasEntry(GlobalSearchQuery.ParsedQuery parsed)
    {
        if (parsed.Alias is null)
            return null;
        FolderAliasEntry? entry = _aliases.Find(parsed.Alias);
        if (entry is null)
            return null;
        try { return _folderExists(entry.Path) ? entry : null; }
        catch { return null; }
    }

    /// <summary>
    /// The view's empty Enter: a bare alias opens its folder exactly like a
    /// folder row — reuse the existing Explorer window, else open a new one;
    /// record Recent through the shared gate; close on success. Nothing is
    /// opened when no alias is parked. Never throws.
    /// </summary>
    private void OpenScope(IGlobalSearchView view)
    {
        try
        {
            // The same one-open rule as a row: a second Enter after the first
            // successful jump closed the window records nothing.
            if (!view.IsVisible)
                return;
            FolderAliasEntry? entry = _scopeEntry;
            if (entry is null)
                return;
            string folder = entry.Path;
            if (!IsAliasFolderLive(ParseQuery()))
            {
                _footer = $"The folder for @{entry.Alias} was not found.";
                Paint(view);
                return;
            }
            bool navigated = false;
            try { navigated = _navigateExisting(folder); } catch { navigated = false; }
            if (!navigated)
            {
                try { navigated = _openNewWindow(folder); } catch { navigated = false; }
            }
            if (!navigated)
            {
                _footer = "Could not open that folder.";
                Paint(view);
                return;
            }
            if (HistoryActive())
            {
                _history.RecordVisit(folder);
                _panelSettings.History = _history.ToSaved().ToList();
                Persist();
            }
            RecordRecent(folder, isFolder: true);
            CloseAfterOpening();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// The exact empty sentence for the recent mode (docs/Recent-Logic.md
    /// rule 9), or null while rows are visible. Never throws.
    /// </summary>
    private string? RecentEmptyText(
        GlobalSearchQuery.ParsedQuery parsed, GlobalSearchResult result)
    {
        try
        {
            if (result.FlatRows.Count != 0)
                return null;
            // Both keywords keep the existing refusal footer and the generic
            // empty card, exactly like an ordinary search.
            if (parsed.IsConflict)
                return null;
            if (_recent.Count == 0)
                return RecentNothingOpenedSentence;
            int live = 0;
            foreach (RecentItem item in _recent.Entries)
            {
                bool exists = true;
                try
                {
                    exists = item.IsFolder ? _folderExists(item.Path) : _fileExists(item.Path);
                }
                catch { exists = true; }
                if (exists)
                    live++;
            }
            if (live == 0)
                return RecentNoneAvailableSentence;
            if (parsed.Words.Count != 0)
                return $"No recent items match “{string.Join(" ", parsed.Words)}”.";
            return RecentFilterSentence;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Records one successful open in the Recent list and saves through the
    /// one funnel. The count and time are never shown and never logged.
    /// Never throws.
    /// </summary>
    private void RecordRecent(string path, bool isFolder)
    {
        try
        {
            if (!_recent.Record(path, isFolder, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()))
                return;
            SyncRecentSettings();
            Persist();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Copies the live Recent list into the root settings object before the
    /// one save funnel runs. Never throws.
    /// </summary>
    private void SyncRecentSettings()
    {
        try { _rootSettings.RecentItems = _recent.ToSaved().ToList(); }
        catch { }
    }

    /// <summary>
    /// Settings → Recent → Clear: empties ONLY the Recent store and saves at
    /// once. History, Favourites, aliases, exclusions, and disk files stay
    /// untouched. Works while Global Search is off. Never throws.
    /// </summary>
    private void OnClearRecentRequested(IGlobalSearchView view)
    {
        try
        {
            _footer = null;
            _recent.Clear();
            SyncRecentSettings();
            Persist();
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void StartDiskQuery(IGlobalSearchView view)
    {
        CancelDisk();
        string text = _query.Trim();
        if (text.Length == 0)
            return;
        GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
        // `@recent` is a closed remembered list: it never reaches Everything.
        if (parsed.RecentOnly)
            return;
        // A dead alias folder must never reach Everything (rule 7); a bare
        // alias is a jump (rule 8). Both send nothing.
        if (parsed.Alias is not null)
        {
            if (!IsAliasFolderLive(parsed) || !GlobalSearchQuery.CanQuery(parsed))
                return;
        }
        else if (GlobalSearchQuery.Build(parsed).Length == 0)
        {
            return;
        }
        var cts = new CancellationTokenSource();
        _diskCts = cts;
        int request = ++_diskRequest;
        int limit = Math.Clamp(_settings.MaxResults, 1, DiskResultCap);
        _ = RunDiskQueryAsync(view, text, limit, request, cts.Token);
    }

    private async Task RunDiskQueryAsync(
        IGlobalSearchView view, string text, int limit, int request, CancellationToken token)
    {
        try
        {
            await Delay(() => { }, token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            IReadOnlyList<SearchResult> rows = await _search.SearchAsync(text, limit, token)
                .ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (request != _diskRequest || _disposed)
                return;
            _disk = rows ?? Array.Empty<SearchResult>();
            Refresh(view);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke or a close: nothing to paint.
        }
        catch (Exception ex)
        {
            if (request != _diskRequest)
                return;
            // Fail-soft (spec shadow path 4): local lists stay usable.
            _disk = Array.Empty<SearchResult>();
            _footer = "Whole-disk search needs Everything x64 running.";
            AppLogger.GlobalSearchSearchFailed(
                AppLogger.ErrorCategory(ex), AppLogger.ExceptionType(ex), AppLogger.HResultHex(ex));
            Refresh(view);
        }
        finally
        {
            if (request == _diskRequest)
                _diskCts = null;
        }
    }

    private void CancelDisk()
    {
        try
        {
            _diskCts?.Cancel();
            _diskCts?.Dispose();
        }
        catch { }
        _diskCts = null;
        _diskRequest++;
    }

    private void Paint(IGlobalSearchView? view)
    {
        if (view is null)
            return;
        GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
        _recentOnly = parsed.RecentOnly;
        // The scope holds whenever the first word names a saved alias, even if
        // its folder is gone (rule 7): Favourites and History stay hidden.
        bool scoped = parsed.Alias is not null;
        bool live = scoped && IsAliasFolderLive(parsed);
        GlobalSearchResult result;
        if (parsed.RecentOnly)
        {
            result = GlobalSearchFilter.ApplyRecent(
                _recent.Entries,
                parsed.RecentText,
                parsed.Kind,
                (path, isFolder) => isFolder ? _folderExists(path) : _fileExists(path));
            _emptyText = RecentEmptyText(parsed, result);
        }
        else
        {
            result = GlobalSearchFilter.Apply(
                _favourites.GlobalSearchEntries,
                _history.Entries,
                _disk,
                _query,
                _settings.ShowHistory,
                parsed.Kind,
                _folderExists,
                scoped);
        }
        int selected = IndexOfSelected(result);
        _selected = selected;
        _paintedRows = result.FlatRows;
        if (selected >= 0 && selected < result.FlatRows.Count)
        {
            _selectedPath = result.FlatRows[selected].Path;
            _selectedKind = result.FlatRows[selected].Kind;
        }
        else
        {
            _selectedPath = null;
            _selectedKind = null;
        }
        string? footer = _footer ?? result.Notice;
        view.Render(
            result.Sections,
            selected,
            _query,
            footer,
            Gesture.ToDisplay(),
            _settings.Enabled,
            null,
            _emptyText,
            live || parsed.RecentOnly);
        view.ShowSettings(
            _settingsOpen,
            _settings.Enabled,
            Gesture.ToDisplay(),
            _panelSettings.ShowHistory,
            _settings.ShowHistory,
            _rootSettings.Keywords.Folder,
            _rootSettings.Keywords.File,
            _keywordError,
            _settings.MaxResults,
            _recent.Count > 0);
        IReadOnlyList<FavouriteEntry> entries = Array.Empty<FavouriteEntry>();
        try { entries = _favourites.DisplayEntries; } catch { }
        view.ShowFavouritesPage(_favouritesPageOpen, entries, _favouritesPageError);
        IReadOnlyList<ExcludedPathEntry> excludedRows =
            Array.Empty<ExcludedPathEntry>();
        if (_exclusionsPageOpen)
        {
            try
            {
                var rows = new List<ExcludedPathEntry>(_exclusions.Count);
                foreach (string path in _exclusions.Entries)
                {
                    bool exists = false;
                    try { exists = _folderExists(path); } catch { exists = false; }
                    rows.Add(new ExcludedPathEntry(path, exists));
                }
                excludedRows = rows;
            }
            catch { }
        }
        view.ShowExclusionsPage(_exclusionsPageOpen, excludedRows, _exclusionsPageError);
        IReadOnlyList<FolderAliasPageEntry> aliasRows =
            Array.Empty<FolderAliasPageEntry>();
        if (_aliasesPageOpen)
        {
            try
            {
                var rows = new List<FolderAliasPageEntry>(_aliases.Count);
                foreach (FolderAliasEntry entry in _aliases.Entries)
                {
                    bool exists = false;
                    try { exists = _folderExists(entry.Path); } catch { exists = false; }
                    rows.Add(new FolderAliasPageEntry(entry.Alias, entry.Path, exists));
                }
                aliasRows = rows;
            }
            catch { }
        }
        view.ShowAliasesPage(_aliasesPageOpen, aliasRows, _aliasesPageError);
    }

    /// <summary>
    /// The flat index to paint as highlighted (-1 = no rows). The stored index
    /// wins only while it still points at the remembered path AND section;
    /// otherwise the row is found again by path+section, so a repaint that
    /// inserted or removed a row above (pinning from the menu, the disk answer
    /// landing) keeps the cursor on the owner's row instead of drifting. The
    /// section check matters when the same path lives in two lists: pinning
    /// can put it at the old numeric index in Favourites while the owner was
    /// on the Recent row. Mirrors the folder panel's
    /// <c>FolderPanelController.IndexOfSelected</c>. Never throws.
    /// </summary>
    private int IndexOfSelected(GlobalSearchResult result)
    {
        try
        {
            if (result.FlatRows.Count == 0)
                return -1;
            if (_selectedPath is not null
                && _selected >= 0
                && _selected < result.FlatRows.Count
                && (!_selectedKind.HasValue
                    || result.FlatRows[_selected].Kind == _selectedKind.Value)
                && string.Equals(
                    result.FlatRows[_selected].Path, _selectedPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return _selected;
            }
            if (_selectedPath is not null && _selectedKind.HasValue)
            {
                for (int i = 0; i < result.FlatRows.Count; i++)
                {
                    if (result.FlatRows[i].Kind == _selectedKind.Value
                        && string.Equals(
                            result.FlatRows[i].Path, _selectedPath,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return i;
                    }
                }
            }
            if (_selectedPath is not null)
            {
                for (int i = 0; i < result.FlatRows.Count; i++)
                {
                    if (string.Equals(
                        result.FlatRows[i].Path, _selectedPath,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return i;
                    }
                }
            }
            return Math.Clamp(_selected, 0, result.FlatRows.Count - 1);
        }
        catch
        {
            return result.FlatRows.Count == 0
                ? -1
                : Math.Clamp(_selected, 0, result.FlatRows.Count - 1);
        }
    }

    private void Refresh(IGlobalSearchView? view) => Paint(view);

    // ---------------- activation ----------------

    private void OnRowActivated(IGlobalSearchView view, string path, bool isFolder)
    {
        try
        {
            // A double-click and its Enter can both arrive before the first
            // open hides the window. The window is already gone after the
            // first successful open, so a late second activation must not
            // launch it again or add a second Recent count (path 4).
            if (!view.IsVisible)
                return;
            string fullPath = (path ?? string.Empty).Trim();
            if (fullPath.Length == 0)
                return;
            if (!isFolder)
            {
                if (!_fileExists(fullPath))
                {
                    _footer = "That file was not found.";
                    Paint(view);
                    return;
                }
                bool opened = false;
                try { opened = _openFile(fullPath); } catch { opened = false; }
                if (!opened)
                {
                    _footer = "Could not open that file.";
                    Paint(view);
                    return;
                }
                RecordRecent(fullPath, isFolder: false);
                CloseAfterOpening();
                return;
            }
            string folder = fullPath;
            if (!_folderExists(folder))
            {
                _footer = "That folder was not found.";
                Paint(view);
                return;
            }
            bool navigated = false;
            try { navigated = _navigateExisting(folder); } catch { navigated = false; }
            if (!navigated)
            {
                try { navigated = _openNewWindow(folder); } catch { navigated = false; }
            }
            if (!navigated)
            {
                _footer = "Could not open that folder.";
                Paint(view);
                return;
            }
            if (HistoryActive())
            {
                _history.RecordVisit(folder);
                _panelSettings.History = _history.ToSaved().ToList();
                Persist();
            }
            RecordRecent(folder, isFolder: true);
            CloseAfterOpening();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    // ---------------- row shortcuts / action menu ----------------

    private void OnRowMenuRequested(IGlobalSearchView view, string path, bool isFolder)
    {
        try
        {
            string fullPath = (path ?? string.Empty).Trim();
            if (fullPath.Length == 0)
                return;
            var items = new List<GlobalSearchMenuEntry>(6)
            {
                new(GlobalSearchAction.Open, "Open"),
                new(GlobalSearchAction.OpenContainingFolder, "Open containing folder"),
                new(GlobalSearchAction.CopyPath, "Copy path"),
                new(GlobalSearchAction.CopyName, "Copy name"),
                new(GlobalSearchAction.Properties, "Properties"),
            };
            if (isFolder)
            {
                items.Add(IsPinned(fullPath)
                    ? new GlobalSearchMenuEntry(GlobalSearchAction.Unpin, "Remove from favourites")
                    : new GlobalSearchMenuEntry(GlobalSearchAction.Pin, "Pin to favourites"));
            }
            view.ShowRowMenu(items);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnRowActionRequested(
        IGlobalSearchView view, GlobalSearchAction action, string path, bool isFolder)
    {
        try
        {
            switch (action)
            {
                case GlobalSearchAction.Open:
                    OnRowActivated(view, path, isFolder);
                    break;
                case GlobalSearchAction.OpenContainingFolder:
                    RevealInExplorer(view, path, isFolder);
                    break;
                case GlobalSearchAction.CopyPath:
                    CopyText(view, path, quoted: false, "Path copied.");
                    break;
                case GlobalSearchAction.CopyQuotedPath:
                    CopyText(view, path, quoted: true, "Quoted path copied.");
                    break;
                case GlobalSearchAction.CopyName:
                    CopyText(view, GlobalSearchFilter.NameOfPath(path), quoted: false,
                        "Name copied.");
                    break;
                case GlobalSearchAction.Properties:
                    ShowProperties(view, path, isFolder);
                    break;
                case GlobalSearchAction.Pin:
                    PinFolder(view, path);
                    break;
                case GlobalSearchAction.Unpin:
                    UnpinFolder(view, path);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void RevealInExplorer(IGlobalSearchView view, string path, bool isFolder)
    {
        string fullPath = (path ?? string.Empty).Trim();
        if (fullPath.Length == 0)
            return;
        bool exists = isFolder ? _folderExists(fullPath) : _fileExists(fullPath);
        if (!exists)
        {
            _footer = isFolder ? "That folder was not found." : "That file was not found.";
            Paint(view);
            return;
        }
        string? parent = ParentFolder(fullPath);
        if (parent is null)
        {
            _footer = "That folder has no parent.";
            Paint(view);
            return;
        }
        bool revealed = false;
        try { revealed = _revealInExplorer(fullPath); } catch { revealed = false; }
        if (!revealed)
        {
            _footer = "Could not open that folder.";
            Paint(view);
            return;
        }
        if (HistoryActive())
        {
            _history.RecordVisit(parent);
            _panelSettings.History = _history.ToSaved().ToList();
            Persist();
        }
        CloseAfterOpening();
    }

    /// <summary>The folder that contains <paramref name="path"/>; null for a drive root.</summary>
    private static string? ParentFolder(string path)
    {
        try
        {
            string trimmed = path.Trim();
            string root = Path.GetPathRoot(trimmed) ?? string.Empty;
            if (root.Length != 0 &&
                string.Equals(
                    trimmed.TrimEnd('\\', '/'),
                    root.TrimEnd('\\', '/'),
                    StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            string? parent = Path.GetDirectoryName(trimmed);
            return string.IsNullOrWhiteSpace(parent) ? null : parent;
        }
        catch
        {
            return null;
        }
    }

    private void CopyText(IGlobalSearchView view, string text, bool quoted, string okSentence)
    {
        string value = quoted ? "\"" + (text ?? string.Empty) + "\"" : (text ?? string.Empty);
        bool copied = false;
        try { copied = _copyText(value); } catch { copied = false; }
        _footer = copied ? okSentence : "Could not copy that path.";
        Paint(view);
    }

    private void ShowProperties(IGlobalSearchView view, string path, bool isFolder)
    {
        string fullPath = (path ?? string.Empty).Trim();
        if (fullPath.Length == 0)
            return;
        bool exists = isFolder ? _folderExists(fullPath) : _fileExists(fullPath);
        if (!exists)
        {
            _footer = isFolder ? "That folder was not found." : "That file was not found.";
            Paint(view);
            return;
        }
        bool shown = false;
        try { shown = _showProperties(fullPath); } catch { shown = false; }
        if (!shown)
        {
            _footer = "Could not show properties.";
            Paint(view);
        }
    }

    private void PinFolder(IGlobalSearchView view, string path)
    {
        switch (_favourites.TryAdd(path, _folderExists))
        {
            case FolderPanelFavourites.AddResult.Added:
                SyncFavouriteSettings();
                Persist();
                _footer = "Pinned.";
                try { Changed?.Invoke(); } catch { }
                break;
            case FolderPanelFavourites.AddResult.Duplicate:
                _footer = "That folder is already in favourites.";
                break;
            default:
                _footer = "That folder was not found.";
                break;
        }
        Paint(view);
    }

    private void UnpinFolder(IGlobalSearchView view, string path)
    {
        if (_favourites.Remove(path))
        {
            SyncFavouriteSettings();
            Persist();
            _footer = "Removed from favourites.";
            try { Changed?.Invoke(); } catch { }
        }
        else
        {
            _footer = "That folder is not in favourites.";
        }
        Paint(view);
    }

    private bool IsPinned(string path)
    {
        try
        {
            foreach (string entry in _favourites.Entries)
            {
                if (string.Equals(entry, path, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { }
        return false;
    }

    // ---------------- favourites ----------------

    private void OpenFavouritesPage(IGlobalSearchView view)
    {
        try
        {
            _settingsOpen = false;
            _favouritesPageOpen = true;
            _favouritesPageError = null;
            view.SetRecorder(false, null, null);
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void CloseFavouritesPage(IGlobalSearchView view)
    {
        try
        {
            _favouritesPageOpen = false;
            _favouritesPageError = null;
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnFavouriteSubmitted(IGlobalSearchView view, string raw)
    {
        try
        {
            string typed = (raw ?? string.Empty).Trim();
            if (typed.Length == 0)
            {
                _favouritesPageError = "Type a folder path.";
                Paint(view);
                return;
            }
            FolderPanelFavourites.AddResult outcome = _favourites.TryAdd(typed, _folderExists);
            switch (outcome)
            {
                case FolderPanelFavourites.AddResult.Added:
                    SyncFavouriteSettings();
                    Persist();
                    _favouritesPageError = null;
                    _footer = null;
                    AppLogger.GlobalSearchPinned();
                    break;
                case FolderPanelFavourites.AddResult.Duplicate:
                    _favouritesPageError = "That folder is already in favourites.";
                    break;
                default:
                    _favouritesPageError = "That folder was not found.";
                    break;
            }
            Paint(view);
            // The list is SHARED with the folder panel: every mutation must
            // repaint the other surface (docs/Favourites-Logic.md), exactly as
            // the two toggle handlers and the panel's own page do.
            if (outcome == FolderPanelFavourites.AddResult.Added)
                try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnFavouriteMove(IGlobalSearchView view, string path, bool up)
    {
        try
        {
            bool moved = up ? _favourites.MoveUp(path) : _favourites.MoveDown(path);
            if (!moved)
                return;
            SyncFavouriteSettings();
            Persist();
            Paint(view);
            try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnFavouriteRemove(IGlobalSearchView view, string path)
    {
        try
        {
            if (!_favourites.Remove(path))
                return;
            SyncFavouriteSettings();
            Persist();
            _footer = "Removed from favourites.";
            Paint(view);
            try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnFavouritePanelToggled(IGlobalSearchView view, string path)
    {
        try
        {
            if (!_favourites.TogglePanel(path))
                return;
            SyncFavouriteSettings();
            Persist();
            Paint(view);
            try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnFavouriteGlobalToggled(IGlobalSearchView view, string path)
    {
        try
        {
            if (!_favourites.ToggleGlobalSearch(path))
                return;
            SyncFavouriteSettings();
            Persist();
            Paint(view);
            try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void SyncFavouriteSettings()
    {
        _panelSettings.Favourites = _favourites.ToSaved().ToList();
        _panelSettings.FavouriteDisplay = _favourites.ToSavedDisplay();
    }

    // ---------------- excluded folders ----------------

    private void OpenExclusionsPage(IGlobalSearchView view)
    {
        try
        {
            _settingsOpen = false;
            _favouritesPageOpen = false;
            _exclusionsPageOpen = true;
            _exclusionsPageError = null;
            view.SetRecorder(false, null, null);
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Back from the Exclusions page returns to the settings page that opened it.</summary>
    private void CloseExclusionsPage(IGlobalSearchView view)
    {
        try
        {
            _exclusionsPageOpen = false;
            _exclusionsPageError = null;
            _settingsOpen = true;
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnExcludedPathSubmitted(IGlobalSearchView view, string raw)
    {
        try
        {
            string typed = (raw ?? string.Empty).Trim();
            if (typed.Length == 0)
            {
                _exclusionsPageError = "Type a folder path.";
                Paint(view);
                return;
            }
            switch (_exclusions.TryAdd(typed, _folderExists))
            {
                case ExcludedPaths.AddResult.Added:
                    _exclusionsPageError = null;
                    _footer = null;
                    Persist();
                    RefreshAfterExclusionChange(view);
                    break;
                case ExcludedPaths.AddResult.Duplicate:
                    _exclusionsPageError = "That folder is already excluded.";
                    Paint(view);
                    break;
                default:
                    _exclusionsPageError = "That folder was not found.";
                    Paint(view);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnExcludedPathRemoved(IGlobalSearchView view, string path)
    {
        try
        {
            if (!_exclusions.Remove(path))
                return;
            _exclusionsPageError = null;
            Persist();
            RefreshAfterExclusionChange(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Drops any painted disk answer and asks again, so an exclusion change
    /// applies at once instead of waiting for the next keystroke.
    /// Never throws.
    /// </summary>
    private void RefreshAfterExclusionChange(IGlobalSearchView view)
    {
        _disk = null;
        Paint(view);
        StartDiskQuery(view);
    }

    // ---------------- folder aliases ----------------

    private void OpenAliasesPage(IGlobalSearchView view)
    {
        try
        {
            _settingsOpen = false;
            _favouritesPageOpen = false;
            _exclusionsPageOpen = false;
            _aliasesPageOpen = true;
            _aliasesPageError = null;
            view.SetRecorder(false, null, null);
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Back from the Aliases page returns to the settings page that opened it.</summary>
    private void CloseAliasesPage(IGlobalSearchView view)
    {
        try
        {
            _aliasesPageOpen = false;
            _aliasesPageError = null;
            _settingsOpen = true;
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnAliasSubmitted(IGlobalSearchView view, string aliasRaw, string pathRaw)
    {
        try
        {
            string alias = (aliasRaw ?? string.Empty).Trim();
            string path = (pathRaw ?? string.Empty).Trim();
            if (alias.Length == 0 || path.Length == 0)
            {
                _aliasesPageError = "Type an alias and a folder path.";
                Paint(view);
                return;
            }
            // The built-in `@recent` owns its word: no new alias may claim it,
            // whatever its casing. An alias already saved in an older file is
            // never deleted — this refuses only a NEW one.
            if (RecentScope.IsReservedAlias(alias))
            {
                _aliasesPageError = RecentScope.AliasReservedSentence;
                Paint(view);
                return;
            }
            switch (_aliases.TryAdd(alias, path, _folderExists, _aliasReserved))
            {
                case FolderAliases.AddResult.Added:
                    _aliasesPageError = null;
                    _footer = null;
                    Persist();
                    RefreshAfterAliasChange(view);
                    break;
                case FolderAliases.AddResult.Duplicate:
                    _aliasesPageError = "That alias is already used.";
                    Paint(view);
                    break;
                case FolderAliases.AddResult.InvalidAlias:
                    _aliasesPageError = "An alias is 1–16 letters, numbers, - or _.";
                    Paint(view);
                    break;
                case FolderAliases.AddResult.ReservedBySnippet:
                    _aliasesPageError = AliasReservedSentence;
                    Paint(view);
                    break;
                default:
                    _aliasesPageError = "That folder was not found.";
                    Paint(view);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnAliasRemoved(IGlobalSearchView view, string alias)
    {
        try
        {
            if (!_aliases.Remove(alias))
                return;
            _aliasesPageError = null;
            Persist();
            RefreshAfterAliasChange(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Drops any painted disk answer and asks again, so an alias change
    /// applies to the next query at once (rule 11). The box itself keeps its
    /// text, so removing the alias in use makes it an ordinary search
    /// immediately. Never throws.
    /// </summary>
    private void RefreshAfterAliasChange(IGlobalSearchView view)
    {
        _disk = null;
        _scopeEntry = null;
        _emptyText = null;
        GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
        if (parsed.Alias is not null)
            ResolveAliasState(parsed);
        else if (parsed.IsConflict)
            _footer = ConflictFooter();
        Paint(view);
        StartDiskQuery(view);
    }

    /// <summary>
    /// Repaints after the other surface changed a shared favourite or flag.
    /// Never creates the window; never throws.
    /// </summary>
    public void RefreshPresentation()
    {
        try
        {
            if (_view is not null)
                Paint(_view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnSectionToggled(IGlobalSearchView view, GlobalSearchSwitch which, bool on)
    {
        try
        {
            switch (which)
            {
                case GlobalSearchSwitch.PanelHistory:
                    _panelSettings.ShowHistory = on;
                    break;
                default:
                    _settings.ShowHistory = on;
                    break;
            }
            Persist();
            Paint(view);
            try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnKeywordsSubmitted(IGlobalSearchView view, string folderRaw, string fileRaw)
    {
        try
        {
            if (!SearchKindWords.TryNormalize(
                    folderRaw, fileRaw, out SearchKeywords pair, out string? error))
            {
                _keywordError = error;
                Paint(view);
                return;
            }
            _keywordError = null;
            SearchKindWords.Apply(pair);
            _rootSettings.Keywords = pair;
            Persist();
            Paint(view);
            // The same box text may now narrow differently: re-ask the disk.
            StartDiskQuery(view);
            try { Changed?.Invoke(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnShortcutRecorded(IGlobalSearchView view, string saved)
    {
        try
        {
            ShortcutGesture gesture = ShortcutGesture.Parse(saved);
            string previous = _settings.Shortcut;
            _settings.Shortcut = gesture.ToSaved();
            // Apply BEFORE saving: a gesture another app owns must not replace
            // the one that works (docs/Global-Search-Spec.md rule 9).
            string? error = ApplyShortcut();
            if (error is not null)
            {
                _settings.Shortcut = previous;
                Persist();
                // Keep the recorder open so the refusal is readable, and leave
                // the page showing the shortcut that is actually live.
                view.SetRecorder(true, null, error);
                Paint(view);
                return;
            }
            Persist();
            view.SetRecorder(false, null, null);
            Paint(view);
            AppLogger.GlobalSearchShortcutSet();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnShortcutReset(IGlobalSearchView view)
    {
        try
        {
            _settings.Shortcut = ShortcutGesture.DefaultText;
            string? error = ApplyShortcut();
            if (error is not null)
            {
                view.SetRecorder(true, null, error);
                Paint(view);
                return;
            }
            Persist();
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    // ---------------- wiring ----------------

    private IGlobalSearchView EnsureView()
    {
        if (_view is not null)
            return _view;
        IGlobalSearchView view = _viewFactory();
        view.QueryChanged += text => OnQueryChanged(view, text);
        view.RowActivated += (path, isFolder) => OnRowActivated(view, path, isFolder);
        view.RowMenuRequested += (path, isFolder) => OnRowMenuRequested(view, path, isFolder);
        view.SelectionChanged += index =>
        {
            // Keep the controller's highlight in step with a move the owner
            // made in the window, so the next repaint keeps that row. The
            // PATH is what actually holds it: an index drifts as soon as a
            // repaint inserts or removes a row above.
            if (index < 0)
                return;
            _selected = index;
            if (index < _paintedRows.Count)
            {
                _selectedPath = _paintedRows[index].Path;
                _selectedKind = _paintedRows[index].Kind;
            }
        };
        view.RowActionRequested += (action, path, isFolder) =>
            OnRowActionRequested(view, action, path, isFolder);
        view.KeywordsSubmitted += (folder, file) => OnKeywordsSubmitted(view, folder, file);
        view.DismissRequested += (_, _) => Close();
        view.SettingsRequested += (_, _) =>
        {
            _settingsOpen = true;
            view.SetRecorder(false, null, null);
            Paint(view);
        };
        view.SettingsClosed += (_, _) =>
        {
            _settingsOpen = false;
            view.SetRecorder(false, null, null);
            Paint(view);
        };
        view.ClearRecentRequested += (_, _) => OnClearRecentRequested(view);
        view.EnabledChanged += enabled => SetEnabled(enabled);
        view.FavouritesManageRequested += (_, _) => OpenFavouritesPage(view);
        view.FavouritesPageClosed += (_, _) => CloseFavouritesPage(view);
        view.FavouritePathSubmitted += path => OnFavouriteSubmitted(view, path);
        view.FavouritePanelVisibilityRequested += path => OnFavouritePanelToggled(view, path);
        view.FavouriteGlobalVisibilityRequested += path => OnFavouriteGlobalToggled(view, path);
        view.FavouriteMoveUpRequested += path => OnFavouriteMove(view, path, up: true);
        view.FavouriteMoveDownRequested += path => OnFavouriteMove(view, path, up: false);
        view.FavouriteRemoveRequested += path => OnFavouriteRemove(view, path);
        view.ExclusionsManageRequested += (_, _) => OpenExclusionsPage(view);
        view.ExclusionsPageClosed += (_, _) => CloseExclusionsPage(view);
        view.ExcludedPathSubmitted += path => OnExcludedPathSubmitted(view, path);
        view.ExcludedPathRemoveRequested += path => OnExcludedPathRemoved(view, path);
        view.AliasesManageRequested += (_, _) => OpenAliasesPage(view);
        view.AliasesPageClosed += (_, _) => CloseAliasesPage(view);
        view.AliasSubmitted += (alias, path) => OnAliasSubmitted(view, alias, path);
        view.AliasRemoveRequested += alias => OnAliasRemoved(view, alias);
        view.EmptyEnterPressed += (_, _) => OpenScope(view);
        view.ShortcutRecordingRequested += (_, _) => view.SetRecorder(true, null, null);
        view.ShortcutRecordingCancelled += (_, _) => view.SetRecorder(false, null, null);
        view.ShortcutRecorded += saved => OnShortcutRecorded(view, saved);
        view.ShortcutResetRequested += (_, _) => OnShortcutReset(view);
        view.SectionToggled += (which, on) => OnSectionToggled(view, which, on);
        view.MaxResultsChanged += SetMaxResults;
        _view = view;
        return view;
    }

    /// <summary>
    /// Base Global Search width in DIPs at 100% — 1040, the prototype's 640 plus
    /// the owner's +25% (2026-11-12) and a further +30% (2026-11-13).
    /// </summary>
    public const double BaseWidth = 1040;

    /// <summary>Base Global Search height in DIPs at 100% — 520 plus the owner's +50% (2026-11-12).</summary>
    public const double BaseHeight = 780;

    /// <summary>
    /// Places Global Search on the mouse monitor: dead-centred horizontally and
    /// one third down vertically (Raycast feel), shrinking on a small screen.
    /// Placement math stays in <see cref="PopupPlacement"/> (the one owner).
    /// </summary>
    private static void ShowCentred(IGlobalSearchView view, GlobalSearchPlacement spot)
    {
        double scale = double.IsFinite(spot.MonitorScale) && spot.MonitorScale > 0
            ? spot.MonitorScale
            : 1.0;
        (double left, double top, double width, double height) = PopupPlacement.ComputeCentred(
            BaseWidth * scale, BaseHeight * scale,
            spot.WorkLeftPx, spot.WorkTopPx, spot.WorkRightPx, spot.WorkBottomPx,
            topBias: 1.0 / 3.0);
        view.ShowAt(left, top, width, height, scale);
    }

    private bool HistoryActive() =>
        (_settings.Enabled && _settings.ShowHistory) || _panelSettings.ShowHistory;

    /// <summary>Plain refusal for both keywords in one box (current words).</summary>
    private static string ConflictFooter() =>
        $"Use {SearchKindWords.Folder} or {SearchKindWords.File}, not both.";

    private void Persist()
    {
        try { _persist(); }
        catch { }
    }

    /// <summary>
    /// Asks the composition root to re-apply the global shortcut after the
    /// switch or gesture changed, and returns its refusal (null = live).
    /// Never throws.
    /// </summary>
    private string? ApplyShortcut()
    {
        string? error = null;
        try { error = ShortcutNeedsApply?.Invoke(Gesture, _settings.Enabled); }
        catch { error = null; }
        try { Changed?.Invoke(); }
        catch { }
        return error;
    }

    /// <summary>
    /// Raised whenever the component's own state changed (switch, gesture,
    /// show switches), so the composition root can repaint the lens/tray rows.
    /// Never throws.
    /// </summary>
    public event Action? Changed;

    private static async Task DefaultDelay(Action _, CancellationToken token)
    {
        await Task.Delay(DebounceMs, token).ConfigureAwait(false);
    }

    public void Dispose()
    {
        try
        {
            _disposed = true;
            CancelDisk();
            _view?.Hide();
        }
        catch { }
    }
}
