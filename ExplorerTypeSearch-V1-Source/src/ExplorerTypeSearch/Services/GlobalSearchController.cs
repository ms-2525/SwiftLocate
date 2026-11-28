using System.Diagnostics;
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
    /// <summary>
    /// Card sentence while the whole-disk answer is still on its way. It
    /// replaces the "No files or folders match …" sentence, because a box
    /// waiting for Everything is not a verdict: the owner saw "no result" and
    /// then the rows arrive (owner report 2026-11-15).
    /// </summary>
    public const string SearchingSentence = "Searching the whole disk…";

    /// <summary>
    /// Footer once the whole-disk answer is late (owner decision 18/11/2026).
    /// Everything's single native query cannot be cancelled or timed out, and
    /// it blocked for 6.7-11.5 s three times (log 2026-11-16/17/18) while
    /// ordinary answers take 100-900 ms. The wait stays; the sentence stops
    /// implying a normal wait and names the slow part.
    /// </summary>
    public const string SlowEngineSentence = "Everything is slow to answer — still searching…";

    /// <summary>
    /// The card once every attempt has gone unanswered (owner decision
    /// 18/11/2026). It replaces the "no files or folders match" verdict,
    /// which would blame the query for the engine's silence, and it tells the
    /// owner the two things that actually help.
    /// </summary>
    public const string SilentEngineSentence =
        "Unable to search — Everything is not answering. Check that it is running, "
        + "or close Global Search and open it again.";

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

    /// <summary>
    /// Refusal when the typed folder-alias name is already a saved list
    /// alias (one name is either kind, never both).
    /// </summary>
    public const string ListAliasReservedSentence =
        "That word is a list alias — pick a different name.";

    /// <summary>
    /// Refusal when the typed list name is already a saved folder alias
    /// (one name is either kind, never both).
    /// </summary>
    public const string FolderAliasReservedSentence =
        "That word is a folder alias — pick a different name.";

    /// <summary>Exact empty sentence for a list alias with no rows.</summary>
    public const string ListEmptySentence =
        "This list is empty — add files or folders from Manage.";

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
    private readonly ListAliases _lists;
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
    private readonly Func<CancellationToken, Task> _quietWait;
    private readonly Func<CancellationToken, Task> _slowEngineWait;

    private IGlobalSearchView? _view;
    private CancellationTokenSource? _diskCts;
    // The quiet wait before the whole-disk search (docs/Global-Search-Phased-
    // Loading-Logic.md rule 2). Separate from _diskCts because it starts
    // BEFORE any engine call exists; a new key cancels both.
    private CancellationTokenSource? _quietCts;
    private long _diskStartedAt;
    // The key that started the current query, so the logged elapsed time
    // includes the quiet wait (the felt time, not just the engine time).
    private long _lastKeyAt;
    private int _diskRequest;
    // Stage 1's painted answer for the live query (null: no name band, or no
    // streaming source). It is what splits the final answer into "Search
    // results" and the "Also matching folder paths" divider.
    private IReadOnlyList<SearchResult>? _nameBand;
    // The path-only tail of the final answer, painted under the divider.
    private IReadOnlyList<SearchResult>? _pathTail;
    private GlobalSearchLoadStage _loadStage = GlobalSearchLoadStage.None;
    // True once the live query has passed the slow-engine wait: the footer
    // then names the engine instead of implying a normal wait.
    private bool _engineSlow;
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
    private bool _listsPageOpen;
    private string? _listsPageError;
    private string? _listItemsAlias;
    private string? _listItemsError;
    // True while the page on screen was opened by a typed command word, so its
    // Back returns to the search list instead of the settings page
    // (docs/Search-Commands-Logic.md rule 6).
    private bool _commandPage;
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
    /// Creates the controller. Never throws.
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
        FolderAliases? aliases = null,
        Func<string, bool>? aliasReserved = null,
        GlobalSearchRecent? recent = null,
        ListAliases? lists = null,
        Func<CancellationToken, Task>? quietWait = null,
        Func<CancellationToken, Task>? slowEngineWait = null)
    {
        _viewFactory = viewFactory;
        _placement = placement;
        _search = search;
        _history = history;
        _favourites = favourites;
        _recent = recent ?? new GlobalSearchRecent();
        _exclusions = exclusions;
        _aliases = aliases ?? new FolderAliases();
        _lists = lists ?? new ListAliases();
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
        _quietWait = quietWait ?? DefaultQuietWait;
        _slowEngineWait = slowEngineWait ?? DefaultSlowEngineWait;
    }

    /// <summary>
    /// Production quiet wait: the owner's 150 ms code value. Zero is a valid
    /// value and means "search on every key" — the behaviour before this step.
    /// </summary>
    private static Task DefaultQuietWait(CancellationToken token) =>
        GlobalSearchPhasePolicy.QuietWaitMs <= 0
            ? Task.CompletedTask
            : Task.Delay(GlobalSearchPhasePolicy.QuietWaitMs, token);

    /// <summary>
    /// How long a sent whole-disk query may stay silent before the controller
    /// asks the engine again (<see cref="GlobalSearchPhasePolicy.SlowEngineMs"/>).
    /// </summary>
    private static Task DefaultSlowEngineWait(CancellationToken token) =>
        Task.Delay(GlobalSearchPhasePolicy.SlowEngineMs, token);

    /// <summary>True while Global Search window is on screen.</summary>
    public bool IsVisible => _view?.IsVisible == true;

    /// <summary>True while the component's master switch is on.</summary>
    public bool IsEnabled => _settings.Enabled;

    /// <summary>
    /// Opens the Snippets window for the "snippets" command word. Wired by the
    /// composition root after the Snippets controller exists (a constructor
    /// parameter would churn every test call site). Null (tests) only skips
    /// the open; the command row still paints.
    /// </summary>
    public Action? OpenSnippets { get; set; }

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
    /// Raised when turning Global Search ON could not arm its saved shortcut,
    /// with the plain-English refusal. The recorder page shows its own
    /// refusal, so only the master switch raises this (audit 17/11/2026, J2).
    /// </summary>
    public event Action<string>? ShortcutRefused;

    /// <summary>
    /// Builds the window at idle so the owner's first shortcut does not pay
    /// the XAML/JIT bill (measured 2026-11-16: 276 ms in a cold process).
    /// Off stays inert: no window is created while the component is switched
    /// off. Never throws.
    /// </summary>
    public void Warm()
    {
        try
        {
            if (_disposed || !_settings.Enabled)
                return;
            IGlobalSearchView view = EnsureView();
            // Pay the row-builder bill at idle, not on the owner's first
            // shortcut: a cold first open spent ~600 ms building the same
            // ~40 rows it builds here (owner report 2026-11-20). The window
            // is hidden, so nothing is visible, and Open() repaints fresh
            // data anyway.
            Paint(view, completeFrame: true);
            // Then pay the first-show layout bill off-screen: the rows just
            // painted are laid out once while nothing is on screen, so the
            // owner's first shortcut skips ~500 ms of first-time layout.
            view.Prepare();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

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
            long openStartedAt = Stopwatch.GetTimestamp();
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
            _listsPageOpen = false;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
            _commandPage = false;
            _scopeEntry = null;
            _emptyText = null;
            _keywordError = null;
            _recentOnly = false;
            _query = string.Empty;
            _selected = 0;
            _selectedPath = null;
            _selectedKind = null;
            _disk = null;
            _nameBand = null;
            _pathTail = null;
            _loadStage = GlobalSearchLoadStage.None;
            CancelDisk();
            view.SetRecorder(false, null, null);
            view.ShowSettings(false, true, Gesture.ToDisplay(),
                _settings.ShowHistory,
                _rootSettings.Keywords.Folder, _rootSettings.Keywords.File, null,
                _settings.MaxResults, _recent.Count > 0);
            view.ShowFavouritesPage(false, Array.Empty<FavouriteEntry>(), null);
            // Paint BEFORE showing (owner report 2026-11-12: the window
            // "sometimes flashes" when triggered). The OPEN builds its whole
            // list in this one pass, so the first visible frame is already the
            // finished list: no placeholder, no rows filling in afterwards
            // and nothing jumps (owner report 2026-11-20).
            Paint(view, completeFrame: true);
            ShowCentred(view, spot.Value);
            view.FocusSearch();
            AppLogger.GlobalSearchOpened(ElapsedMs(openStartedAt));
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
            _nameBand = null;
            _pathTail = null;
            _loadStage = GlobalSearchLoadStage.None;
            CancelDisk();
            view.SetRecorder(false, null, null);
            _settingsOpen = true;
            _favouritesPageOpen = false;
            _favouritesPageError = null;
            _exclusionsPageOpen = false;
            _exclusionsPageError = null;
            _aliasesPageOpen = false;
            _aliasesPageError = null;
            _listsPageOpen = false;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
            _commandPage = false;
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
                    long focusStartedAt = Stopwatch.GetTimestamp();
                    _view.FocusSearch();
                    AppLogger.GlobalSearchFocus(ElapsedMs(focusStartedAt));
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
            _listsPageOpen = false;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
            _commandPage = false;
            _scopeEntry = null;
            _emptyText = null;
            _recentOnly = false;
            _query = string.Empty;
            _disk = null;
            _nameBand = null;
            _pathTail = null;
            _loadStage = GlobalSearchLoadStage.None;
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
    /// Applies the whole-disk ordering (owner requirement 2026-11-22). The
    /// setting is saved and the live query re-run, so the list the owner is
    /// looking at already shows the new order. Never throws.
    /// </summary>
    public void SetOrder(GlobalSearchOrder order)
    {
        try
        {
            if (_settings.Order == order)
                return;
            _settings.Order = order;
            Persist();
            // A discrete pick (not a drag), so the page is rebuilt at once:
            // the new pill, the row's own sentence, and the list behind it
            // must all agree. The live query then re-runs in the new order.
            if (_view is not null)
            {
                Paint(_view);
                if (IsVisible)
                    StartDiskQuery(_view);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Applies the Show hidden switch (owner requirement 2026-11-22). Off is
    /// today's behaviour; ON lets Global Search keep a Hidden row such as
    /// <c>C:\Users\&lt;name&gt;\AppData</c>. Saved, then the live query re-runs
    /// so the list matches at once. Never throws.
    /// </summary>
    public void SetShowHidden(bool show)
    {
        try
        {
            if (_settings.ShowHidden == show)
                return;
            _settings.ShowHidden = show;
            Persist();
            // The pill and its sentence repaint from the saved value, then the
            // live query re-runs so the list matches the switch at once.
            if (_view is not null)
            {
                Paint(_view);
                if (IsVisible)
                    StartDiskQuery(_view);
            }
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
            string? refusal = ApplyShortcut();
            if (enabled && refusal is not null)
            {
                try { ShortcutRefused?.Invoke(refusal); } catch { }
            }
            if (!enabled)
                Close();
            else
                // Full paint, not a bare list render: the settings page must
                // show the new ON state (the OFF pill and the shortcut note
                // otherwise stay stale and a second click early-returns).
                Paint(_view);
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
            _lastKeyAt = Stopwatch.GetTimestamp();
            // The slow note belongs to the text that was waiting, and this
            // paint happens before the quiet wait can reset it.
            _engineSlow = false;
            _selected = 0;
            // A new query is a new list: the highlight goes back to the first
            // row, so the remembered row must not be re-found in it.
            _selectedPath = null;
            _selectedKind = null;
            _disk = null;
            _nameBand = null;
            _pathTail = null;
            _loadStage = GlobalSearchLoadStage.None;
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
            else if (parsed.ListAlias is not null)
            {
                // A list alias is the same kind of closed list: local and
                // instant, no disk query, in-flight answers cancelled.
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
            // Rule 3: the old whole-disk rows are gone from the moment the
            // text changes. Rule 2: the disk search itself waits for the
            // quiet window; the local lists and the skeleton paint now.
            bool willQuery = !_recentOnly
                && parsed.ListAlias is null
                && ShouldQueryDisk(parsed);
            if (willQuery)
            {
                _loadStage = GlobalSearchLoadStage.Names;
            }
            else
            {
                // Rules 3 and 6: every key cancels the answer for the previous
                // text, including a key that starts no new query (an emptied
                // box, a conflict, a dead or bare alias). Without this, a late
                // answer for the old text could paint under the new text.
                CancelDisk();
            }
            Paint(view);
            if (willQuery)
                BeginDiskQueryAfterQuietWait(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Parses the box with the live alias stores, so the same rules apply to
    /// the controller's state and to the source's scoped query.
    /// Never throws.
    /// </summary>
    private GlobalSearchQuery.ParsedQuery ParseQuery() =>
        GlobalSearchQuery.Parse(_query, _aliases.Exists, _lists.Exists);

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
    /// The exact empty sentence for a list-alias scope (docs/List-Aliases-Logic.md
    /// rule 2), or null while rows are visible. Never throws.
    /// </summary>
    private string? ListEmptyText(
        GlobalSearchQuery.ParsedQuery parsed, GlobalSearchResult result, string alias)
    {
        try
        {
            if (result.FlatRows.Count != 0)
                return null;
            // Both keywords keep the existing refusal footer and the generic
            // empty card, exactly like an ordinary search.
            if (parsed.IsConflict)
                return null;
            if (_lists.ItemCount(alias) == 0)
                return ListEmptySentence;
            if (parsed.Words.Count != 0)
                return $"No items in @{alias} match “{string.Join(" ", parsed.Words)}”.";
            return $"No items in @{alias} match this filter.";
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
    private void RecordRecent(string path, bool isFolder)    {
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
    private void SyncRecentSettings()    {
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

    /// <summary>
    /// A Recent row's ×: forgets only that path and saves at once. History,
    /// Favourites, aliases, exclusions, and disk files stay untouched. An
    /// unknown or blank path changes nothing. Never throws.
    /// </summary>
    private void OnRecentRemoveRequested(IGlobalSearchView view, string path)
    {
        try
        {
            if (!_recent.Remove(path))
                return;
            _footer = null;
            SyncRecentSettings();
            Persist();
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Starts the quiet wait for a typed query (docs/Global-Search-Phased-
    /// Loading-Logic.md rule 2): each keystroke restarts the wait and cancels
    /// the search it superseded. The local lists and the skeleton were
    /// already painted by the caller. Never throws.
    /// </summary>
    private void BeginDiskQueryAfterQuietWait(IGlobalSearchView view)
    {
        CancelDisk();
        var cts = new CancellationTokenSource();
        _quietCts = cts;
        _ = RunAfterQuietWaitAsync(view, cts);
    }

    /// <summary>
    /// Awaits the quiet window, then sends the whole-disk query. The token is
    /// cancelled by the next key, a close, or a master-switch change, so a
    /// superseded wait never sends anything. ConfigureAwait(true) keeps the
    /// send on the UI context the view's query event came from, because
    /// <see cref="StartDiskQuery"/> captures that context for its partial
    /// callback. Never throws.
    /// </summary>
    private async Task RunAfterQuietWaitAsync(
        IGlobalSearchView view, CancellationTokenSource cts)
    {
        try
        {
            await _quietWait(cts.Token).ConfigureAwait(true);
            cts.Token.ThrowIfCancellationRequested();
            if (_disposed || !ReferenceEquals(_quietCts, cts))
                return;
            _quietCts = null;
            StartDiskQuery(view);
            // The typed path owns the engine resend: if Everything stays
            // silent past the slow-engine wait, ask it again (owner decision
            // 18/11/2026). The wait uses the query's own token, so a newer
            // key, a close, or the answer itself ends it.
            if (_diskCts is { })
                _ = ResendWhenLateAsync(view, _diskRequest);
        }
        catch (OperationCanceledException)
        {
            // A newer key (or a close): nothing is sent, nothing is painted.
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
        finally
        {
            try { cts.Dispose(); } catch { }
        }
    }

    /// <summary>
    /// Everything's single native query cannot be cancelled or timed out: when
    /// the engine takes 6.7-11.5 s (log 2026-11-16/17/18) the popup can only
    /// wait. The owner's decision (18/11/2026) is to ask again rather than keep
    /// waiting on the same silent request: the abandoned answer is thrown away
    /// and the same text is sent again, up to
    /// <see cref="GlobalSearchPhasePolicy.EngineAttempts"/> sends in total
    /// (3 s apart), and the footer names the slow part meanwhile. When every
    /// attempt is spent the card says the engine is not answering and what to
    /// do (<see cref="SilentEngineSentence"/>). A resend cannot jump the queue
    /// — the engine boundary serves one query at a time — so this never
    /// answers sooner than the first request would have; it recovers a request
    /// whose answer never comes (a lost reply or an engine error), which is the
    /// one case the wait alone cannot fix. The loop is armed once per query,
    /// so a resend never starts a second loop. Never throws.
    /// </summary>
    private async Task ResendWhenLateAsync(
        IGlobalSearchView view, int request)
    {
        try
        {
            for (int attempt = 2; attempt <= GlobalSearchPhasePolicy.EngineAttempts; attempt++)
            {
                // Each wait belongs to the LIVE request: a resend replaces it,
                // and a new key or a close cancels it, which ends this loop.
                if (!TryCurrentDiskToken(out CancellationToken token))
                    return;
                await _slowEngineWait(token).ConfigureAwait(true);
                if (!CanResend(request))
                    return;
                long feltStart = _diskStartedAt;
                // Keep the owner's clock: the answer (or the give-up) must log
                // the wait from the key, not from the resend
                // (Global-Search-Diagnostics rule).
                _lastKeyAt = feltStart;
                StartDiskQuery(view);
                if (_diskCts is null)
                    return;
                request = _diskRequest;
                _engineSlow = true;
                Paint(view);
            }
            // Every attempt is out and the engine still has not answered.
            if (!TryCurrentDiskToken(out CancellationToken last))
                return;
            await _slowEngineWait(last).ConfigureAwait(true);
            if (!CanResend(request))
                return;
            GiveUpOnSilentEngine(view);
        }
        catch (OperationCanceledException)
        {
            // Superseded, closed, or answered: nothing to do.
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// True while this query may still be resent: a newer key, a close, a
    /// finished/failed query, or the answer itself ends the loop. Only the
    /// "nothing at all has arrived" stage is resent: a slow path band already
    /// has its name rows on screen, and throwing them away to ask again would
    /// blank a working list.
    /// </summary>
    private bool CanResend(int request) =>
        !_disposed
        && request == _diskRequest
        && _loadStage == GlobalSearchLoadStage.Names;

    /// <summary>
    /// The live whole-disk request's token, or false when there is none (the
    /// query finished, failed, closed, or was superseded).
    /// </summary>
    private bool TryCurrentDiskToken(out CancellationToken token)
    {
        token = default;
        try
        {
            CancellationTokenSource? cts = _diskCts;
            if (cts is null || cts.IsCancellationRequested)
                return false;
            token = cts.Token;
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Stops waiting on an engine that has not answered any attempt: the silent
    /// request is abandoned (so a late answer can never paint), the skeleton is
    /// removed, and the card carries the plain sentence instead of a "no match"
    /// verdict the engine never gave. Never throws.
    /// </summary>
    private void GiveUpOnSilentEngine(IGlobalSearchView view)
    {
        CancelDisk();
        _loadStage = GlobalSearchLoadStage.None;
        _pathTail = null;
        _disk = Array.Empty<SearchResult>();
        _footer = null;
        _emptyText = SilentEngineSentence;
        Paint(view);
    }

    private void StartDiskQuery(IGlobalSearchView view)
    {
        CancelDisk();
        string text = _query.Trim();
        if (text.Length == 0)
            return;
        GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
        // The one rule for both the send and the pending card: `@recent` never
        // reaches Everything, a dead alias folder sends nothing (rule 7), a
        // bare alias is a jump (rule 8), and a conflict builds no query.
        if (!ShouldQueryDisk(parsed))
            return;
        // A query is on its way: the skeleton marks the waiting area until
        // the name band paints (stage changes in ApplyPartial / the final).
        // Stage 1 state from a previous query is never reused by this one:
        // SetMaxResults and the page refreshes call this method directly,
        // without passing through OnQueryChanged.
        _nameBand = null;
        _pathTail = null;
        _loadStage = GlobalSearchLoadStage.Names;
        var cts = new CancellationTokenSource();
        _diskCts = cts;
        int request = ++_diskRequest;
        int limit = Math.Clamp(_settings.MaxResults, 1, DiskResultCap);
        // The view must be painted on the thread that created it. The partial
        // callback arrives on a worker thread, so the UI context is captured
        // here, at the view's own query event.
        SynchronizationContext? ui = SynchronizationContext.Current;
        // The felt clock starts at the last key, not after the quiet wait, so
        // the logged final elapsedMs matches what the owner waited through.
        long startedAt = _lastKeyAt;
        _lastKeyAt = 0;
        if (startedAt == 0)
            startedAt = Stopwatch.GetTimestamp();
        _diskStartedAt = startedAt;
        _ = RunDiskQueryAsync(
            view, text, limit, request, cts.Token, ui, startedAt,
            parsed.Words.Count, text.Length);
    }

    /// <summary>
    /// True when this box must ask Everything something. The one rule behind
    /// both the send (<see cref="StartDiskQuery"/>) and the pending card, so
    /// the two can never disagree. Never throws.
    /// </summary>
    private bool ShouldQueryDisk(GlobalSearchQuery.ParsedQuery parsed)
    {
        if (parsed.RecentOnly)
            return false;
        // The folder-alias picker is a local list: an empty box or a lone
        // `@prefix` never asks Everything (docs/Folder-Aliases-Logic.md rule
        // 20). The same predicate draws the picker, so they cannot disagree.
        if (GlobalSearchFilter.IsAliasPicker(_aliases.Entries, _query))
            return false;
        if (parsed.Alias is not null)
            return IsAliasFolderLive(parsed) && GlobalSearchQuery.CanQuery(parsed);
        return GlobalSearchQuery.Build(parsed).Length != 0;
    }

    private async Task RunDiskQueryAsync(
        IGlobalSearchView view, string text, int limit, int request, CancellationToken token,
        SynchronizationContext? ui, long startedAt, int words, int chars)
    {
        var state = new PartialState();
        try
        {
            // The quiet wait already happened in BeginDiskQueryAfterQuietWait
            // (docs/Global-Search-Phased-Loading-Logic.md rule 2), so this
            // method runs only after 150 ms of no key: the name band paints
            // first, and the only expensive band — the whole-disk path scan —
            // carries its own settle window inside the source
            // (EverythingGlobalSearchSource.PathBandSettleMs), where it can be
            // dropped without waiting. A keystroke itself therefore costs a
            // local paint plus three skeleton rows (7.9-9.6 ms, measured
            // 2026-11-17), never a disk call.
            token.ThrowIfCancellationRequested();
            IReadOnlyList<SearchResult> rows;
            if (_search is IPartialGlobalSearchSource streaming)
            {
                // Name matches paint while the slower path tail is still being
                // fetched (docs/Global-Search-Files-Logic.md §6).
                rows = await streaming.SearchAsync(
                        text, limit, token,
                        early => OnPartialRows(
                            view, early, request, token, ui, state, startedAt, words, chars, limit))
                    .ConfigureAwait(true);
            }
            else
            {
                rows = await _search.SearchAsync(text, limit, token)
                    .ConfigureAwait(true);
            }
            // The final answer owns the list from here: a partial that was
            // posted but not yet run must never overwrite it.
            Interlocked.Exchange(ref state.Final, 1);
            token.ThrowIfCancellationRequested();
            if (request != _diskRequest || _disposed)
                return;
            IReadOnlyList<SearchResult> finalRows = rows ?? Array.Empty<SearchResult>();
            SetFinalDiskRows(finalRows);
            AppLogger.GlobalSearchQuery("final", ElapsedMs(startedAt), finalRows.Count, words, chars);
            Refresh(view);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke or a close: nothing to paint.
            Interlocked.Exchange(ref state.Final, 1);
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref state.Final, 1);
            if (request != _diskRequest)
                return;
            // Fail-soft (spec shadow path 4): local lists stay usable. A name
            // stage that already painted is the truth for the new text, so it
            // stays too (docs/Global-Search-Phased-Loading-Logic.md rule 11);
            // only a failure before any name row shows an empty disk area.
            _loadStage = GlobalSearchLoadStage.None;
            _pathTail = null;
            _disk = _nameBand is { Count: > 0 } ? _nameBand : Array.Empty<SearchResult>();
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

    /// <summary>
    /// Hands the early name-band rows to the UI thread. The source calls this
    /// on a worker thread; <see cref="ApplyPartial"/> re-checks the request so
    /// a late post for a superseded query paints nothing. Never throws.
    /// </summary>
    private void OnPartialRows(
        IGlobalSearchView view, IReadOnlyList<SearchResult> rows, int request,
        CancellationToken token, SynchronizationContext? ui, PartialState state,
        long startedAt, int words, int chars, int limit)
    {
        try
        {
            if (rows is null || rows.Count == 0)
                return;
            if (ui is null)
            {
                ApplyPartial(view, rows, request, token, state, startedAt, words, chars, limit);
                return;
            }
            ui.Post(
                _ => ApplyPartial(view, rows, request, token, state, startedAt, words, chars, limit),
                null);
        }
        catch
        {
            // A shut-down UI context is not a search failure.
        }
    }

    /// <summary>
    /// Paints the early name-band answer. It is the same screen state the
    /// final answer paints, only sooner; the final answer replaces it when
    /// the path tail lands. Never throws.
    /// </summary>
    private void ApplyPartial(
        IGlobalSearchView view, IReadOnlyList<SearchResult> rows, int request,
        CancellationToken token, PartialState state, long startedAt, int words, int chars,
        int limit)
    {
        try
        {
            if (Volatile.Read(ref state.Final) != 0
                || _disposed
                || request != _diskRequest
                || token.IsCancellationRequested)
                return;
            // Stage 1 owns the list until the final answer. Its rows are kept
            // so the final split can name the divider's boundary instead of
            // guessing it from match quality (the source ranked both bands
            // together).
            _disk = rows;
            _nameBand = rows;
            _pathTail = null;
            _loadStage = GlobalSearchPhasePolicy.StageAfterNameStage(rows.Count, limit);
            AppLogger.GlobalSearchQuery("partial", ElapsedMs(startedAt), rows.Count, words, chars);
            Refresh(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Adopts the final whole-disk answer (docs/Global-Search-Phased-Loading-
    /// Logic.md rules 4 and 5). When Stage 1 painted name rows, the rows that
    /// came from that band stay in their own section and every later row is
    /// the path tail under the divider; name rows never move. With no name
    /// band (no name match, <c>~</c>, a keyword-only box, an <c>@alias</c>
    /// scope) the answer paints as one section, exactly as before. Never
    /// throws.
    /// </summary>
    private void SetFinalDiskRows(IReadOnlyList<SearchResult> rows)
    {
        _loadStage = GlobalSearchLoadStage.None;
        _pathTail = null;
        if (_nameBand is null || _nameBand.Count == 0)
        {
            SplitOneStageAnswer(rows);
            return;
        }
        var namePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SearchResult row in _nameBand)
        {
            if (row is not null && !string.IsNullOrWhiteSpace(row.FullPath))
                namePaths.Add(row.FullPath);
        }
        var names = new List<SearchResult>();
        var paths = new List<SearchResult>();
        foreach (SearchResult row in rows)
        {
            if (row is null || string.IsNullOrWhiteSpace(row.FullPath))
                continue;
            (namePaths.Contains(row.FullPath) ? names : paths).Add(row);
        }
        // Every Stage 1 row can be missing from the final list (a hidden row
        // or the visible cap). Then the answer is one list, not a divider
        // over an empty name section.
        if (names.Count == 0)
        {
            _disk = rows;
            return;
        }
        _disk = names;
        _pathTail = paths.Count == 0 ? null : paths;
    }

    /// <summary>
    /// Splits a ONE-STAGE answer for display: a folder-alias scope
    /// (docs/Global-Search-Phased-Loading-Logic.md rule 10) and any source
    /// that does not stream deliver name and path matches in a single answer.
    /// The name matches keep the <c>Search results</c> header and the
    /// path-only rows move under the divider, so the sheet's two named bands
    /// are true inside the scope too — with no second scan (rule 8). A
    /// name-only (<c>~</c>) or keyword-only box has no path rows to move, so
    /// it keeps one section. Never throws.
    /// </summary>
    private void SplitOneStageAnswer(IReadOnlyList<SearchResult> rows)
    {
        _disk = rows;
        IReadOnlyList<string> words = ParseQuery().Words;
        if (words.Count == 0)
            return;
        var names = new List<SearchResult>();
        var paths = new List<SearchResult>();
        foreach (SearchResult row in rows)
        {
            if (row is null || string.IsNullOrWhiteSpace(row.FullPath))
                continue;
            (SearchResultRanker.IsNameMatch(row, words) ? names : paths).Add(row);
        }
        // Nothing to divide: a pure name or pure path answer keeps one list.
        if (names.Count == 0 || paths.Count == 0)
            return;
        _disk = names;
        _pathTail = paths;
    }

    /// <summary>Milliseconds since the keystroke that started this query.</summary>
    private static long ElapsedMs(long startedAt) =>
        (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

    /// <summary>
    /// Per-query phase flag: 0 while the name band may still paint, 1 once the
    /// final answer (or a failure/cancel) owns the list.
    /// </summary>
    private sealed class PartialState
    {
        public int Final;
    }

    private void CancelDisk()
    {
        if (_diskCts is not null)
            AppLogger.GlobalSearchQueryCancelled(ElapsedMs(_diskStartedAt));
        // A new query is never slow until it has waited: the note belongs to
        // the request that is being abandoned, not to the one replacing it.
        _engineSlow = false;
        // The quiet wait is part of the same supersession: a new key must
        // never let the previous wait fire a query for the old text.
        try { _quietCts?.Cancel(); } catch { }
        try { _quietCts?.Dispose(); } catch { }
        _quietCts = null;
        try
        {
            _diskCts?.Cancel();
            _diskCts?.Dispose();
        }
        catch { }
        _diskCts = null;
        _diskRequest++;
    }

    private void Paint(IGlobalSearchView? view, bool completeFrame = false)
    {
        if (view is null)
            return;
        long paintStartedAt = Stopwatch.GetTimestamp();
        GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
        _recentOnly = parsed.RecentOnly;
        // The scope holds whenever the first word names a saved alias, even if
        // its folder is gone (rule 7): Favourites and History stay hidden. A
        // list scope is always live: its rows are picked by hand.
        bool listScoped = parsed.ListAlias is not null;
        bool scoped = parsed.Alias is not null || listScoped;
        bool live = (parsed.Alias is not null && IsAliasFolderLive(parsed)) || listScoped;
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
        else if (listScoped)
        {
            string listName = parsed.ListAlias ?? string.Empty;
            result = GlobalSearchFilter.ApplyList(
                _lists.Items(listName),
                listName,
                _query,
                parsed.Kind,
                (path, isFolder) => isFolder ? _folderExists(path) : _fileExists(path),
                _recent.OpensOf);
            _emptyText = ListEmptyText(parsed, result, listName);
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
                scoped,
                _recent.OpensOf,
                _aliases.Entries,
                _pathTail);
        }
        // Rule 3 (docs/Search-Commands-Logic.md): the typed command word paints
        // ONE row above everything and stays a row of the same list, so the
        // highlight, Up/Down, the count line and the empty card need no special
        // case. The ordinary search below is untouched — a real folder named
        // "snippets" is still one Down away.
        SearchCommand? command = SearchCommands.Match(_query);
        if (command is not null)
        {
            var commandRow = new GlobalSearchRow(
                command.Word,
                GlobalSearchSectionKind.Commands,
                Name: command.Title,
                Detail: command.Description);
            result = result with
            {
                Sections = new[]
                    {
                        new GlobalSearchSection(
                            GlobalSearchSectionKind.Commands,
                            GlobalSearchFilter.CommandsTitle,
                            GlobalSearchFilter.CommandsTitle,
                            new[] { commandRow }),
                    }
                    .Concat(result.Sections)
                    .ToList(),
                FlatRows = new[] { commandRow }.Concat(result.FlatRows).ToList(),
                VisibleCount = result.VisibleCount + 1,
            };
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
        // A bare list with rows keeps its hint in the footer: the empty card
        // only ever shows when there are no rows to narrow.
        if (footer is null && listScoped && result.FlatRows.Count != 0
            && parsed.Words.Count == 0 && parsed.Kind == SearchKind.Any)
            footer = $"Type to narrow @{parsed.ListAlias}, or press Enter to open the highlighted item.";
        // No disk answer yet (the quiet wait or a band is still running) with
        // nothing local to show: the skeleton marks the waiting area. The
        // sentence below is the fail-safe when a caller painted without a
        // started query — "still looking", never "nothing matches".
        string? emptyText = _emptyText;
        if (emptyText is null
            && result.FlatRows.Count == 0
            && _loadStage == GlobalSearchLoadStage.None
            && _disk is null
            && ShouldQueryDisk(parsed))
        {
            emptyText = SearchingSentence;
        }
        // While a stage is pending the footer carries the existing searching
        // sentence (the count is not final yet), so the skeleton is never
        // paired with a "0 matches" line.
        int skeletonRows = GlobalSearchPhasePolicy.SkeletonRows(_loadStage);
        if (footer is null && _loadStage != GlobalSearchLoadStage.None)
            footer = _engineSlow ? SlowEngineSentence : SearchingSentence;
        view.Render(
            result.Sections,
            selected,
            _query,
            footer,
            Gesture.ToDisplay(),
            _settings.Enabled,
            null,
            emptyText,
            live || parsed.RecentOnly,
            skeletonRows,
            completeFrame);
        view.ShowSettings(
            _settingsOpen,
            _settings.Enabled,
            Gesture.ToDisplay(),
            _settings.ShowHistory,
            _rootSettings.Keywords.Folder,
            _rootSettings.Keywords.File,
            _keywordError,
            _settings.MaxResults,
            _recent.Count > 0,
            _exclusions.Count,
            _aliases.Count,
            _lists.Count,
            _settings.ShowHidden,
            _settings.Order);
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
        IReadOnlyList<ListAliasPageEntry> listRows =
            Array.Empty<ListAliasPageEntry>();
        if (_listsPageOpen && _listItemsAlias is null)
        {
            try
            {
                var rows = new List<ListAliasPageEntry>(_lists.Count);
                foreach (string name in _lists.Names)
                    rows.Add(new ListAliasPageEntry(name, _lists.ItemCount(name)));
                listRows = rows;
            }
            catch { }
        }
        view.ShowListsPage(_listsPageOpen && _listItemsAlias is null, listRows, _listsPageError);
        IReadOnlyList<ListAliasItemEntry> itemRows =
            Array.Empty<ListAliasItemEntry>();
        if (_listItemsAlias is not null)
        {
            try
            {
                var rows = new List<ListAliasItemEntry>();
                foreach (ListAliasItem item in _lists.Items(_listItemsAlias))
                {
                    bool exists = true;
                    try
                    {
                        exists = item.IsFolder
                            ? _folderExists(item.Path)
                            : _fileExists(item.Path);
                    }
                    catch { exists = true; }
                    rows.Add(new ListAliasItemEntry(item.Path, item.IsFolder, exists));
                }
                itemRows = rows;
            }
            catch { }
        }
        view.ShowListItemsPage(
            _listItemsAlias is not null,
            _listItemsAlias ?? string.Empty,
            itemRows,
            _listItemsError);
        AppLogger.GlobalSearchPaint(
            ElapsedMs(paintStartedAt), result.FlatRows.Count, result.Sections.Count);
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

    /// <summary>
    /// A command row's Enter/click (docs/Search-Commands-Logic.md rule 5): the
    /// five Global Search pages open right here through their existing open
    /// methods; "snippets" closes Global Search first because the Snippets page
    /// is its own focused window. The origin flag is set AFTER the open, so the
    /// page's Back knows where it came from (rule 6). "settings" opens the
    /// settings page itself, so Back already returns to the list and the
    /// origin flag stays cleared (a Manage… opened from there still returns
    /// to settings).
    /// Never throws.
    /// </summary>
    private void OnCommandRequested(IGlobalSearchView view, string word)
    {
        try
        {
            if (!view.IsVisible)
                return;
            SearchCommand? command = SearchCommands.Match(word);
            if (command is null)
                return;
            if (command.Page == SearchCommandPage.Snippets)
            {
                // Same focus rule as opening a row: the page must own the next
                // focus, never the app the owner came from.
                CloseAfterOpening();
                try { OpenSnippets?.Invoke(); } catch { }
                return;
            }
            if (command.Page == SearchCommandPage.Settings)
            {
                _settingsOpen = true;
                _favouritesPageOpen = false;
                _favouritesPageError = null;
                _exclusionsPageOpen = false;
                _exclusionsPageError = null;
                _aliasesPageOpen = false;
                _aliasesPageError = null;
                _listsPageOpen = false;
                _listsPageError = null;
                _listItemsAlias = null;
                _listItemsError = null;
                _commandPage = false;
                view.SetRecorder(false, null, null);
                Paint(view);
                return;
            }
            switch (command.Page)
            {
                case SearchCommandPage.MyLists:
                    OpenListsPage(view);
                    break;
                case SearchCommandPage.FolderAliases:
                    OpenAliasesPage(view);
                    break;
                case SearchCommandPage.Favourites:
                    OpenFavouritesPage(view);
                    break;
                case SearchCommandPage.ExcludedFolders:
                    OpenExclusionsPage(view);
                    break;
                default:
                    return;
            }
            _commandPage = true;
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
            // This page already returns to the list, so a command origin only
            // needs the flag cleared.
            _commandPage = false;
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
            _listsPageOpen = false;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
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

    /// <summary>
    /// Back from the Exclusions page returns to the settings page that opened
    /// it, or to the search list when a command word opened it.
    /// </summary>
    private void CloseExclusionsPage(IGlobalSearchView view)
    {
        try
        {
            _exclusionsPageOpen = false;
            _exclusionsPageError = null;
            _settingsOpen = !_commandPage;
            _commandPage = false;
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
        _nameBand = null;
        _pathTail = null;
        _loadStage = GlobalSearchLoadStage.None;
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
            _listsPageOpen = false;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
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

    /// <summary>
    /// Back from the Aliases page returns to the settings page that opened it,
    /// or to the search list when a command word opened it.
    /// </summary>
    private void CloseAliasesPage(IGlobalSearchView view)
    {
        try
        {
            _aliasesPageOpen = false;
            _aliasesPageError = null;
            _settingsOpen = !_commandPage;
            _commandPage = false;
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
            // One name is either a folder alias or a list alias, never both.
            if (_lists.Exists(alias))
            {
                _aliasesPageError = ListAliasReservedSentence;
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

    /// <summary>Never throws.</summary>
    private void OnAliasRenameRequested(IGlobalSearchView view, string? oldAlias, string? newRaw)
    {
        try
        {
            string next = (newRaw ?? string.Empty).Trim();
            if (next.Length == 0)
            {
                _aliasesPageError = "Type a new name first.";
                Paint(view);
                return;
            }
            if (RecentScope.IsReservedAlias(next))
            {
                _aliasesPageError = RecentScope.AliasReservedSentence;
                Paint(view);
                return;
            }
            if (_lists.Exists(next))
            {
                _aliasesPageError = ListAliasReservedSentence;
                Paint(view);
                return;
            }
            switch (_aliases.TryRename(oldAlias, next, _aliasReserved))
            {
                case FolderAliases.RenameResult.Renamed:
                    _aliasesPageError = null;
                    Persist();
                    RefreshAfterAliasChange(view);
                    break;
                case FolderAliases.RenameResult.NotFound:
                    break;
                case FolderAliases.RenameResult.Duplicate:
                    _aliasesPageError = "That alias is already used.";
                    Paint(view);
                    break;
                case FolderAliases.RenameResult.InvalidAlias:
                    _aliasesPageError = "An alias is 1–16 letters, numbers, - or _.";
                    Paint(view);
                    break;
                default:
                    _aliasesPageError = AliasReservedSentence;
                    Paint(view);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OpenListsPage(IGlobalSearchView view)
    {
        try
        {
            _settingsOpen = false;
            _favouritesPageOpen = false;
            _exclusionsPageOpen = false;
            _aliasesPageOpen = false;
            _listsPageOpen = true;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
            view.SetRecorder(false, null, null);
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Back from the My lists page returns to the settings page that opened it,
    /// or to the search list when a command word opened it.
    /// </summary>
    private void CloseListsPage(IGlobalSearchView view)
    {
        try
        {
            _listsPageOpen = false;
            _listsPageError = null;
            _listItemsAlias = null;
            _listItemsError = null;
            _settingsOpen = !_commandPage;
            _commandPage = false;
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListSubmitted(IGlobalSearchView view, string? aliasRaw)
    {
        try
        {
            string alias = (aliasRaw ?? string.Empty).Trim();
            if (alias.Length == 0)
            {
                _listsPageError = "Type an alias name to start a list.";
                Paint(view);
                return;
            }
            if (RecentScope.IsReservedAlias(alias))
            {
                _listsPageError = RecentScope.AliasReservedSentence;
                Paint(view);
                return;
            }
            if (_aliases.Exists(alias))
            {
                _listsPageError = FolderAliasReservedSentence;
                Paint(view);
                return;
            }
            switch (_lists.TryAddList(alias, _aliasReserved))
            {
                case ListAliases.AddListResult.Added:
                    _listsPageError = null;
                    SyncListSettings();
                    Persist();
                    RefreshAfterListChange(view);
                    break;
                case ListAliases.AddListResult.Duplicate:
                    _listsPageError = "That alias is already used.";
                    Paint(view);
                    break;
                case ListAliases.AddListResult.InvalidAlias:
                    _listsPageError = "An alias is 1–16 letters, numbers, - or _.";
                    Paint(view);
                    break;
                default:
                    _listsPageError = AliasReservedSentence;
                    Paint(view);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListRenameRequested(IGlobalSearchView view, string? oldAlias, string? newRaw)
    {
        try
        {
            string next = (newRaw ?? string.Empty).Trim();
            if (next.Length == 0)
            {
                _listsPageError = "Type a new name first.";
                Paint(view);
                return;
            }
            if (RecentScope.IsReservedAlias(next))
            {
                _listsPageError = RecentScope.AliasReservedSentence;
                Paint(view);
                return;
            }
            if (_aliases.Exists(next))
            {
                _listsPageError = FolderAliasReservedSentence;
                Paint(view);
                return;
            }
            switch (_lists.TryRename(oldAlias, next, _aliasReserved))
            {
                case ListAliases.RenameResult.Renamed:
                    _listsPageError = null;
                    if (string.Equals(_listItemsAlias, (oldAlias ?? string.Empty).Trim(),
                        StringComparison.OrdinalIgnoreCase))
                        _listItemsAlias = FolderAliases.NormalizeAlias(next);
                    SyncListSettings();
                    Persist();
                    RefreshAfterListChange(view);
                    break;
                case ListAliases.RenameResult.NotFound:
                    break;
                case ListAliases.RenameResult.Duplicate:
                    _listsPageError = "That alias is already used.";
                    Paint(view);
                    break;
                case ListAliases.RenameResult.InvalidName:
                    _listsPageError = "An alias is 1–16 letters, numbers, - or _.";
                    Paint(view);
                    break;
                default:
                    _listsPageError = AliasReservedSentence;
                    Paint(view);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListRemoved(IGlobalSearchView view, string? alias)
    {
        try
        {
            if (!_lists.RemoveList(alias))
                return;
            if (string.Equals(_listItemsAlias, (alias ?? string.Empty).Trim(),
                StringComparison.OrdinalIgnoreCase))
                _listItemsAlias = null;
            _listsPageError = null;
            _listItemsError = null;
            SyncListSettings();
            Persist();
            RefreshAfterListChange(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListOpenRequested(IGlobalSearchView view, string? alias)
    {
        try
        {
            if (!_lists.Exists(alias))
                return;
            _listItemsAlias = FolderAliases.NormalizeAlias(alias);
            _listItemsError = null;
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Back from a list's Items page returns to the My lists page.</summary>
    private void CloseListItems(IGlobalSearchView view)
    {
        try
        {
            _listItemsAlias = null;
            _listItemsError = null;
            Paint(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListItemSubmitted(IGlobalSearchView view, string? alias, string? pathRaw)
    {
        try
        {
            string name = FolderAliases.NormalizeAlias(alias);
            if (!_lists.Exists(name))
                return;
            string path = (pathRaw ?? string.Empty).Trim();
            if (path.Length == 0)
            {
                _listItemsError = "Type a file or folder path to add.";
                Paint(view);
                return;
            }
            switch (_lists.TryAddItem(name, path, _fileExists, _folderExists))
            {
                case ListAliases.AddItemResult.Added:
                    _listItemsError = null;
                    SyncListSettings();
                    Persist();
                    RefreshAfterListChange(view);
                    break;
                case ListAliases.AddItemResult.NoSuchList:
                    break;
                case ListAliases.AddItemResult.Duplicate:
                    _listItemsError = "That file or folder is already in this list.";
                    Paint(view);
                    break;
                case ListAliases.AddItemResult.InvalidPath:
                    _listItemsError = "Type a file or folder path to add.";
                    Paint(view);
                    break;
                case ListAliases.AddItemResult.NotFoundOnDisk:
                    _listItemsError = "That file or folder was not found.";
                    Paint(view);
                    break;
                default:
                    _listItemsError = "This list holds 200 items — remove one to add another.";
                    Paint(view);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListItemRemoved(IGlobalSearchView view, string? alias, string? path)
    {
        try
        {
            if (!_lists.RemoveItem(alias, path))
                return;
            _listItemsError = null;
            SyncListSettings();
            Persist();
            RefreshAfterListChange(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListItemMoved(IGlobalSearchView view, string? alias, string? path, int delta)
    {
        try
        {
            if (!_lists.MoveItem(alias, path, delta))
                return;
            _listItemsError = null;
            SyncListSettings();
            Persist();
            RefreshAfterListChange(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnListSorted(IGlobalSearchView view, string? alias)
    {
        try
        {
            if (!_lists.Sort(alias))
                return;
            _listItemsError = null;
            SyncListSettings();
            Persist();
            RefreshAfterListChange(view);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Copies the live list aliases into the root settings object before the
    /// one save funnel runs. Never throws.
    /// </summary>
    private void SyncListSettings()
    {
        try { _rootSettings.ListAliases = _lists.ToSaved().ToList(); }
        catch { }
    }

    /// <summary>
    /// Drops any painted disk answer and asks again, so a list change applies
    /// to the next query at once. The box itself keeps its text. Never throws.
    /// </summary>
    private void RefreshAfterListChange(IGlobalSearchView view)
    {
        _disk = null;
        _nameBand = null;
        _pathTail = null;
        _loadStage = GlobalSearchLoadStage.None;
        _emptyText = null;
        GlobalSearchQuery.ParsedQuery parsed = ParseQuery();
        if (parsed.IsConflict)
            _footer = ConflictFooter();
        Paint(view);
        StartDiskQuery(view);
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
        _nameBand = null;
        _pathTail = null;
        _loadStage = GlobalSearchLoadStage.None;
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

    private void OnHistoryToggled(IGlobalSearchView view, bool on)
    {
        try
        {
            _settings.ShowHistory = on;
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
        view.CommandRequested += word => OnCommandRequested(view, word);
        view.KeywordsSubmitted += (folder, file) => OnKeywordsSubmitted(view, folder, file);
        view.DismissRequested += (_, _) => Close();
        view.SettingsRequested += (_, _) =>
        {
            _settingsOpen = true;
            _commandPage = false;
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
        view.RecentRemoveRequested += path => OnRecentRemoveRequested(view, path);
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
        view.AliasRenameRequested += (oldAlias, newAlias) => OnAliasRenameRequested(view, oldAlias, newAlias);
        view.ListsManageRequested += (_, _) => OpenListsPage(view);
        view.ListsPageClosed += (_, _) => CloseListsPage(view);
        view.ListSubmitted += alias => OnListSubmitted(view, alias);
        view.ListRenameRequested += (oldAlias, newAlias) => OnListRenameRequested(view, oldAlias, newAlias);
        view.ListRemoveRequested += alias => OnListRemoved(view, alias);
        view.ListOpenRequested += alias => OnListOpenRequested(view, alias);
        view.ListItemsPageClosed += (_, _) => CloseListItems(view);
        view.ListItemSubmitted += (alias, path) => OnListItemSubmitted(view, alias, path);
        view.ListItemRemoveRequested += (alias, path) => OnListItemRemoved(view, alias, path);
        view.ListItemMoveRequested += (alias, path, delta) => OnListItemMoved(view, alias, path, delta);
        view.ListSortRequested += alias => OnListSorted(view, alias);
        view.EmptyEnterPressed += (_, _) => OpenScope(view);
        view.ShortcutRecordingRequested += (_, _) => view.SetRecorder(true, null, null);
        view.ShortcutRecordingCancelled += (_, _) => view.SetRecorder(false, null, null);
        view.ShortcutRecorded += saved => OnShortcutRecorded(view, saved);
        view.ShortcutResetRequested += (_, _) => OnShortcutReset(view);
        view.HistoryToggled += on => OnHistoryToggled(view, on);
        view.MaxResultsChanged += SetMaxResults;
        view.OrderChanged += SetOrder;
        view.ShowHiddenChanged += SetShowHidden;
        _view = view;
        return view;
    }

    /// <summary>
    /// Base Global Search width in DIPs at 100% — 1352, the prototype's 640 plus
    /// the owner's +25% (2026-11-12), a further +30% (2026-11-13), and +30%
    /// again (2026-11-16).
    /// </summary>
    public const double BaseWidth = 1352;

    /// <summary>Base Global Search height in DIPs at 100% — 520 plus the owner's +50% (2026-11-12) and +10% (2026-11-16).</summary>
    public const double BaseHeight = 858;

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

    /// <summary>
    /// True while at least one surface can show the shared History list. The
    /// Open/Save folder panel always shows it while the panel feature is on
    /// (owner decision 2026-11-14); Global Search follows its own switch.
    /// </summary>
    private bool HistoryActive() =>
        (_settings.Enabled && _settings.ShowHistory) || _panelSettings.Enabled;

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
