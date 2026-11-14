namespace ExplorerTypeSearch.Services;

/// <summary>
/// Global Search-view seam. Production is <c>UI.GlobalSearchWindow</c>; tests
/// substitute a recording fake so show/hide/render policy stays deterministic
/// without a live window. Coordinates are physical pixels.
/// </summary>
public interface IGlobalSearchView
{
    /// <summary>True while Global Search window is on screen.</summary>
    bool IsVisible { get; }

    /// <summary>
    /// True while Global Search is the foreground (activated) window. The
    /// activation can be refused by Windows when the hotkey is pressed while
    /// another app owns the foreground; the window is then visible but the
    /// owner's keystrokes still go to the app behind it. The controller uses
    /// this to recover that state instead of closing it.
    /// </summary>
    bool IsForeground { get; }

    /// <summary>Shows Global Search filled to this physical rect, then re-renders.</summary>
    void ShowAt(double left, double top, double width, double height, double monitorScale);

    /// <summary>Hides Global Search (no activation change of the window behind).</summary>
    void Hide();

    /// <summary>
    /// True (default) when <see cref="Hide"/> hands the foreground back to the
    /// window that owned it before Global Search appeared. The controller
    /// clears it for a close that follows opening a file or folder: that
    /// target is the window that must end up in front, never the app the
    /// owner came from.
    /// </summary>
    bool RestoreFocusOnHide { get; set; }

    /// <summary>
    /// Renders the visible state: sections, flat highlight (-1 for none),
    /// the typed query, the footer sentence (null = count line), the current
    /// shortcut label, whether Global Search is the component's master switch
    /// being ON, and an optional plain notice. <paramref name="emptyText"/>
    /// replaces the "No files or folders match “…”" sentence when it is
    /// non-empty and there are no rows (an alias scope's own sentence).
    /// <paramref name="aliasScoped"/> draws the typed query in the app's green
    /// while an <c>@alias</c> scope is live. Must run on the UI thread.
    /// Never throws.
    /// </summary>
    void Render(
        IReadOnlyList<GlobalSearchSection> sections,
        int selectedIndex,
        string query,
        string? footer,
        string shortcutLabel,
        bool enabled,
        string? notice,
        string? emptyText = null,
        bool aliasScoped = false);

    /// <summary>Puts keyboard focus on the search box (window already shown).</summary>
    void FocusSearch();

    /// <summary>
    /// Renders the settings page instead of the list.
    /// <paramref name="hasRecentItems"/> decides the Clear recent row's
    /// sentence and whether its button is enabled.
    /// </summary>
    void ShowSettings(
        bool open,
        bool enabled,
        string shortcutLabel,
        bool showHistory,
        bool globalSearchShowHistory,
        string folderKeyword,
        string fileKeyword,
        string? keywordError,
        int maxResults,
        bool hasRecentItems);

    /// <summary>
    /// Opens the row action menu (Ctrl+K / right-click) for the already
    /// highlighted row, filled with these plain entries. Must run on the UI
    /// thread. Never throws.
    /// </summary>
    void ShowRowMenu(IReadOnlyList<GlobalSearchMenuEntry> items);

    /// <summary>
    /// Renders the Favourites page (add line + every favourite with its two
    /// switches). Closed restores the list. Must run on the UI thread.
    /// Never throws.
    /// </summary>
    void ShowFavouritesPage(
        bool open,
        IReadOnlyList<FavouriteEntry> entries,
        string? error);

    /// <summary>
    /// Renders the Excluded folders page (add line + every excluded path).
    /// Closed restores the settings page. Must run on the UI thread.
    /// Never throws.
    /// </summary>
    void ShowExclusionsPage(
        bool open,
        IReadOnlyList<ExcludedPathEntry> entries,
        string? error);

    /// <summary>
    /// Renders the Folder aliases page (alias box, folder box, every saved
    /// alias). Closed restores the settings page. Must run on the UI thread.
    /// Never throws.
    /// </summary>
    void ShowAliasesPage(
        bool open,
        IReadOnlyList<FolderAliasPageEntry> entries,
        string? error);

    /// <summary>Opens/closes the shortcut recorder overlay.</summary>
    void SetRecorder(bool open, string? captureLabel, string? error);

    /// <summary>
    /// Tells the window which gesture the owner uses. The window detects a
    /// second double-tap itself while it is focused and closes, because the
    /// global low-level hook chain is not reliable while our own window owns
    /// the foreground. Chord gestures are opened by RegisterHotKey and are
    /// not handled here (null/ignored).
    /// </summary>
    void SetDismissGesture(ShortcutGesture gesture);

    /// <summary>
    /// Raised when the typed text changes (typing or clearing by the owner).
    /// </summary>
    event Action<string>? QueryChanged;

    /// <summary>
    /// Raised on Enter/click for the highlighted row's path and kind
    /// (true = folder, false = file).
    /// </summary>
    event Action<string, bool>? RowActivated;

    /// <summary>
    /// Raised when Ctrl+K or a right-click asks for the action menu of the
    /// highlighted row (path + kind).
    /// </summary>
    event Action<string, bool>? RowMenuRequested;

    /// <summary>
    /// Raised with the new flat index when the highlight moves without the
    /// controller asking for it (Up/Down, or a right-click on a row). The
    /// controller stores that index, so a later repaint (a footer sentence, a
    /// disk answer, a pin) re-renders the row the owner is on instead of
    /// snapping the cursor back to the first row.
    /// </summary>
    event Action<int>? SelectionChanged;

    /// <summary>Raised by an action-menu click with the chosen action and row.</summary>
    event Action<GlobalSearchAction, string, bool>? RowActionRequested;

    /// <summary>
    /// Raised when the settings page's keyword boxes are saved (raw text,
    /// before normalisation).
    /// </summary>
    event Action<string, string>? KeywordsSubmitted;

    /// <summary>
    /// Raised when Esc is pressed (any query text, any page) or Global Search
    /// loses focus — clicking outside it. Both close the whole Global Search.
    /// </summary>
    event EventHandler? DismissRequested;

    /// <summary>Raised when the Favourites header's manage button is clicked.</summary>
    event EventHandler? FavouritesManageRequested;

    /// <summary>Raised by the page's Back button or Esc on an empty add box.</summary>
    event EventHandler? FavouritesPageClosed;

    /// <summary>Raised with the new path when the page's Add/Enter is used.</summary>
    event Action<string>? FavouritePathSubmitted;

    /// <summary>Raised by a page row's PANEL switch. Carries the row path.</summary>
    event Action<string>? FavouritePanelVisibilityRequested;

    /// <summary>Raised by a page row's SEARCH switch. Carries the row path.</summary>
    event Action<string>? FavouriteGlobalVisibilityRequested;

    /// <summary>Raised by a pinned row's ▲.</summary>
    event Action<string>? FavouriteMoveUpRequested;

    /// <summary>Raised by a pinned row's ▼.</summary>
    event Action<string>? FavouriteMoveDownRequested;

    /// <summary>Raised by a pinned row's ×.</summary>
    event Action<string>? FavouriteRemoveRequested;

    /// <summary>Raised by the settings page's Excluded folders → Manage… button.</summary>
    event EventHandler? ExclusionsManageRequested;

    /// <summary>Raised by the Exclusions page's Back button or Esc on an empty add box.</summary>
    event EventHandler? ExclusionsPageClosed;

    /// <summary>Raised with the typed path when the page's Add/Enter is used.</summary>
    event Action<string>? ExcludedPathSubmitted;

    /// <summary>Raised by an excluded row's ×. Carries the row path.</summary>
    event Action<string>? ExcludedPathRemoveRequested;

    /// <summary>Raised by the settings page's Folder aliases → Manage… button.</summary>
    event EventHandler? AliasesManageRequested;

    /// <summary>Raised by the Aliases page's Back button or Esc on empty boxes.</summary>
    event EventHandler? AliasesPageClosed;

    /// <summary>
    /// Raised with the typed alias and folder path when the Aliases page's
    /// Add/Enter is used. The controller owns every validation sentence.
    /// </summary>
    event Action<string, string>? AliasSubmitted;

    /// <summary>Raised by an alias row's ×. Carries the alias row path.</summary>
    event Action<string>? AliasRemoveRequested;

    /// <summary>
    /// Raised on Enter while no row is highlighted — the bare-alias jump
    /// (<c>@od</c> + Enter opens the folder). A highlighted row keeps opening
    /// through <see cref="RowActivated"/>; this event never fires then.
    /// </summary>
    event EventHandler? EmptyEnterPressed;

    /// <summary>Raised when the settings page's Max results control moves.</summary>
    event Action<int>? MaxResultsChanged;

    /// <summary>Raised by the gear button (opens the settings page).</summary>
    event EventHandler? SettingsRequested;

    /// <summary>Raised when the settings page is closed.</summary>
    event EventHandler? SettingsClosed;

    /// <summary>
    /// Raised by the settings page's Recent → Clear button. The controller
    /// forgets only the Recent store; History, Favourites, aliases,
    /// exclusions, and files on disk stay untouched.
    /// </summary>
    event EventHandler? ClearRecentRequested;

    /// <summary>Raised when the master switch is flipped.</summary>
    event Action<bool>? EnabledChanged;

    /// <summary>Raised when the owner asks to record a new shortcut.</summary>
    event EventHandler? ShortcutRecordingRequested;

    /// <summary>Raised with the finished gesture text when recording succeeds.</summary>
    event Action<string>? ShortcutRecorded;

    /// <summary>Raised when shortcut recording is cancelled.</summary>
    event EventHandler? ShortcutRecordingCancelled;

    /// <summary>Raised when the owner asks for the factory shortcut again.</summary>
    event EventHandler? ShortcutResetRequested;

    /// <summary>Raised by the four "show here" switches.</summary>
    event Action<GlobalSearchSwitch, bool>? SectionToggled;

    /// <summary>Physical-pixel hit test for the outside-click dismissal rule.</summary>
    bool ContainsPhysicalPoint(int x, int y);

    /// <summary>Window handle, or zero before first show.</summary>
    IntPtr Handle { get; }
}

/// <summary>The two whole-section "show here" switches for History. Favourites are per entry.</summary>
public enum GlobalSearchSwitch
{
    PanelHistory,
    GlobalSearchHistory,
}

/// <summary>One row action the Ctrl+K / right-click menu can request.</summary>
public enum GlobalSearchAction
{
    Open,
    OpenContainingFolder,
    CopyPath,
    CopyQuotedPath,
    CopyName,
    Properties,
    Pin,
    Unpin,
}

/// <summary>One action-menu row: the action plus its plain-English label.</summary>
public readonly record struct GlobalSearchMenuEntry(GlobalSearchAction Action, string Label);

/// <summary>
/// One excluded-folder row. <see cref="Exists"/> is false when the folder is
/// gone; the row is still listed so the owner can remove it.
/// </summary>
public readonly record struct ExcludedPathEntry(string Path, bool Exists);

/// <summary>
/// One folder-alias row (docs/Folder-Aliases-Logic.md). <see cref="Exists"/>
/// is false when the folder is gone; the row is still listed as `Folder not
/// found` so the owner can remove it with ×. <see cref="Alias"/> never carries
/// a leading <c>@</c>; the page draws the sign.
/// </summary>
public readonly record struct FolderAliasPageEntry(string Alias, string Path, bool Exists);

/// <summary>
/// Whole-disk search seam. Production asks Everything for files and folders
/// with <see cref="GlobalSearchQuery"/>; tests substitute a fake so the
/// debounce, supersession, and merge rules are deterministic. Never throws.
/// </summary>
public interface IGlobalSearchSource
{
    Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken);
}

/// <summary>
/// Global Search placement input: the monitor under the mouse (physical px) and
/// its DPI scale. Null means Global Search must not open (no screens).
/// </summary>
public readonly record struct GlobalSearchPlacement(
    double WorkLeftPx,
    double WorkTopPx,
    double WorkRightPx,
    double WorkBottomPx,
    double MonitorScale);
