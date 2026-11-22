using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Recording <see cref="IGlobalSearchView"/> for controller tests. Mirrors the
/// production view's public contract; captures the last render so assertions
/// read the screen the owner would see.
/// </summary>
internal sealed class FakeGlobalSearchView : IGlobalSearchView
{
    public bool IsVisible { get; private set; }

    /// <summary>
    /// Foreground state as the production window reports it. Defaults true so
    /// ordinary toggle tests describe the normal "the window owns the
    /// keyboard" case; the failed-activation tests set it false.
    /// </summary>
    public bool IsForeground { get; set; } = true;

    public bool RestoreFocusOnHide { get; set; } = true;

    /// <summary>
    /// Value of <see cref="RestoreFocusOnHide"/> at the moment Hide ran, so a
    /// controller test can pin "an opened row keeps the focus".
    /// </summary>
    public bool RestoreFocusWhenHidden { get; private set; }

    public int ShowCount { get; private set; }
    public int HideCount { get; private set; }
    public int FocusSearchCount { get; private set; }

    /// <summary>Call names in order, so tests can pin paint-before-show.</summary>
    public List<string> Calls { get; } = new();

    public IReadOnlyList<GlobalSearchSection> Sections { get; private set; } = Array.Empty<GlobalSearchSection>();
    public int SelectedIndex { get; private set; } = -1;
    public string Query { get; private set; } = string.Empty;
    public string? Footer { get; private set; }
    public string ShortcutLabel { get; private set; } = string.Empty;
    public bool EnabledPainted { get; private set; }
    public int RenderCount { get; private set; }

    /// <summary>The scope's own empty sentence (null = the default sentence).</summary>
    public string? EmptyText { get; private set; }

    /// <summary>True while an alias scope was live (the query is green).</summary>
    public bool AliasScoped { get; private set; }

    /// <summary>True when the paint asked for one finished frame (the open).</summary>
    public bool CompleteFrame { get; private set; }

    public bool SettingsOpen { get; private set; }
    public bool RecorderOpen { get; private set; }
    public string? RecorderError { get; private set; }

    public double Left { get; private set; }
    public double Top { get; private set; }
    public double Width { get; private set; }
    public double Height { get; private set; }
    public double MonitorScale { get; private set; }

    /// <summary>All flat paths currently painted, in screen order.</summary>
    public IReadOnlyList<string> Paths =>
        Sections.SelectMany(s => s.Rows).Select(r => r.Path).ToList();

    public void ShowAt(double left, double top, double width, double height, double monitorScale)
    {
        Calls.Add("show");
        ShowCount++;
        IsVisible = true;
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        MonitorScale = monitorScale;
        ShowRaised?.Invoke();
    }

    public Action? ShowRaised { get; set; }

    public void Hide()
    {
        HideCount++;
        RestoreFocusWhenHidden = RestoreFocusOnHide;
        IsVisible = false;
    }

    public void Render(
        IReadOnlyList<GlobalSearchSection> sections,
        int selectedIndex,
        string query,
        string? footer,
        string shortcutLabel,
        bool enabled,
        string? notice,
        string? emptyText = null,
        bool aliasScoped = false,
        int skeletonRows = 0,
        bool completeFrame = false)
    {
        Calls.Add("render");
        RenderCount++;
        Sections = sections ?? Array.Empty<GlobalSearchSection>();
        SelectedIndex = selectedIndex;
        Query = query ?? string.Empty;
        Footer = footer;
        ShortcutLabel = shortcutLabel ?? string.Empty;
        EnabledPainted = enabled;
        EmptyText = emptyText;
        AliasScoped = aliasScoped;
        SkeletonRows = skeletonRows;
        CompleteFrame = completeFrame;
    }

    /// <summary>Grey placeholder rows the controller asked the view to paint.</summary>
    public int SkeletonRows { get; private set; }

    public void FocusSearch() => FocusSearchCount++;

    /// <summary>Warm-show requests, so a test can pin that Warm pays the
    /// first-show bill once and never becomes visible.</summary>
    public int PrepareCount { get; private set; }

    public void Prepare() => PrepareCount++;

    public void ShowSettings(
        bool open,
        bool enabled,
        string shortcutLabel,
        bool showHistory,
        string folderKeyword,
        string fileKeyword,
        string? keywordError,
        int maxResults,
        bool hasRecentItems,
        int exclusionCount = 0,
        int aliasCount = 0,
        int listCount = 0,
        bool showHidden = false,
        GlobalSearchOrder order = GlobalSearchOrder.Relevance)
    {
        SettingsOpen = open;
        GlobalSearchHistory = showHistory;
        FolderKeyword = folderKeyword;
        FileKeyword = fileKeyword;
        KeywordError = keywordError;
        MaxResultsPainted = maxResults;
        HasRecentItems = hasRecentItems;
        ExclusionCount = exclusionCount;
        AliasCount = aliasCount;
        ListCount = listCount;
        ShowHiddenPainted = showHidden;
        OrderPainted = order;
        SettingsPaintCount++;
    }

    /// <summary>Show hidden switch as last painted on the settings page.</summary>
    public bool ShowHiddenPainted { get; private set; }

    /// <summary>Whole-disk order as last painted on the settings page.</summary>
    public GlobalSearchOrder OrderPainted { get; private set; } = GlobalSearchOrder.Relevance;

    /// <summary>Live sizes the settings page was told to show.</summary>
    public int ExclusionCount { get; private set; }

    public int AliasCount { get; private set; }

    public int ListCount { get; private set; }

    /// <summary>True when the settings page was told Recent has paths.</summary>
    public bool HasRecentItems { get; private set; }

    public void ShowRowMenu(IReadOnlyList<GlobalSearchMenuEntry> items)
    {
        MenuEntries = items ?? Array.Empty<GlobalSearchMenuEntry>();
        MenuOpenCount++;
    }

    public IReadOnlyList<GlobalSearchMenuEntry> MenuEntries { get; private set; } =
        Array.Empty<GlobalSearchMenuEntry>();
    public int MenuOpenCount { get; private set; }
    public string FolderKeyword { get; private set; } = string.Empty;
    public string FileKeyword { get; private set; } = string.Empty;
    public string? KeywordError { get; private set; }
    /// <summary>Whole-disk limit as last painted on the settings page.</summary>
    public int MaxResultsPainted { get; private set; }
    /// <summary>How many times the settings page was painted.</summary>
    public int SettingsPaintCount { get; private set; }

    public void ShowFavouritesPage(
        bool open, IReadOnlyList<FavouriteEntry> entries, string? error)
    {
        FavouritesPageOpen = open;
        FavouriteEntries = entries ?? Array.Empty<FavouriteEntry>();
        FavouritePageError = error;
    }

    public void ShowExclusionsPage(
        bool open, IReadOnlyList<ExcludedPathEntry> entries, string? error)
    {
        ExclusionsPageOpen = open;
        ExcludedEntries = entries ?? Array.Empty<ExcludedPathEntry>();
        ExclusionsPageError = error;
    }

    public bool ExclusionsPageOpen { get; private set; }
    public IReadOnlyList<ExcludedPathEntry> ExcludedEntries { get; private set; } =
        Array.Empty<ExcludedPathEntry>();
    public string? ExclusionsPageError { get; private set; }

    public void ShowAliasesPage(
        bool open, IReadOnlyList<FolderAliasPageEntry> entries, string? error)
    {
        AliasesPageOpen = open;
        AliasEntries = entries ?? Array.Empty<FolderAliasPageEntry>();
        AliasesPageError = error;
    }

    public bool AliasesPageOpen { get; private set; }
    public IReadOnlyList<FolderAliasPageEntry> AliasEntries { get; private set; } =
        Array.Empty<FolderAliasPageEntry>();
    public string? AliasesPageError { get; private set; }

    public void ShowListsPage(
        bool open, IReadOnlyList<ListAliasPageEntry> entries, string? error)
    {
        ListsPageOpen = open;
        ListEntries = entries ?? Array.Empty<ListAliasPageEntry>();
        ListsPageError = error;
    }

    public bool ListsPageOpen { get; private set; }
    public IReadOnlyList<ListAliasPageEntry> ListEntries { get; private set; } =
        Array.Empty<ListAliasPageEntry>();
    public string? ListsPageError { get; private set; }

    public void ShowListItemsPage(
        bool open, string alias, IReadOnlyList<ListAliasItemEntry> entries, string? error)
    {
        ListItemsPageOpen = open;
        ListItemsAlias = alias ?? string.Empty;
        ListItemEntries = entries ?? Array.Empty<ListAliasItemEntry>();
        ListItemsPageError = error;
    }

    public bool ListItemsPageOpen { get; private set; }
    public string ListItemsAlias { get; private set; } = string.Empty;
    public IReadOnlyList<ListAliasItemEntry> ListItemEntries { get; private set; } =
        Array.Empty<ListAliasItemEntry>();
    public string? ListItemsPageError { get; private set; }

    public bool GlobalSearchHistory { get; private set; }
    public bool FavouritesPageOpen { get; private set; }
    public IReadOnlyList<FavouriteEntry> FavouriteEntries { get; private set; } =
        Array.Empty<FavouriteEntry>();
    public string? FavouritePageError { get; private set; }

    public void SetRecorder(bool open, string? captureLabel, string? error)
    {
        RecorderOpen = open;
        RecorderError = error;
    }

    public ShortcutGesture? DismissGesture { get; private set; }

    public void SetDismissGesture(ShortcutGesture gesture) => DismissGesture = gesture;

    public event Action<string>? QueryChanged;
    public event Action<string, bool>? RowActivated;
    public event Action<string>? CommandRequested;
    public event Action<string, bool>? RowMenuRequested;
    public event Action<int>? SelectionChanged;
    public event Action<GlobalSearchAction, string, bool>? RowActionRequested;
    public event Action<string, string>? KeywordsSubmitted;
    public event EventHandler? DismissRequested;
    public event EventHandler? FavouritesManageRequested;
    public event EventHandler? FavouritesPageClosed;
    public event Action<string>? FavouritePathSubmitted;
    public event Action<string>? FavouritePanelVisibilityRequested;
    public event Action<string>? FavouriteGlobalVisibilityRequested;
    public event Action<string>? FavouriteMoveUpRequested;
    public event Action<string>? FavouriteMoveDownRequested;
    public event Action<string>? FavouriteRemoveRequested;
    public event EventHandler? ExclusionsManageRequested;
    public event EventHandler? ExclusionsPageClosed;
    public event Action<string>? ExcludedPathSubmitted;
    public event Action<string>? ExcludedPathRemoveRequested;
    public event EventHandler? AliasesManageRequested;
    public event EventHandler? AliasesPageClosed;
    public event Action<string, string>? AliasSubmitted;
    public event Action<string>? AliasRemoveRequested;
    public event Action<string, string>? AliasRenameRequested;
    public event EventHandler? ListsManageRequested;
    public event EventHandler? ListsPageClosed;
    public event Action<string>? ListSubmitted;
    public event Action<string, string>? ListRenameRequested;
    public event Action<string>? ListRemoveRequested;
    public event Action<string>? ListOpenRequested;
    public event EventHandler? ListItemsPageClosed;
    public event Action<string, string>? ListItemSubmitted;
    public event Action<string, string>? ListItemRemoveRequested;
    public event Action<string, string, int>? ListItemMoveRequested;
    public event Action<string>? ListSortRequested;
    public event EventHandler? EmptyEnterPressed;
    public event EventHandler? SettingsRequested;
    public event EventHandler? SettingsClosed;
    public event EventHandler? ClearRecentRequested;
    public event Action<string>? RecentRemoveRequested;
    public event Action<bool>? EnabledChanged;
    public event EventHandler? ShortcutRecordingRequested;
    public event Action<string>? ShortcutRecorded;
    public event EventHandler? ShortcutRecordingCancelled;
    public event EventHandler? ShortcutResetRequested;
    public event Action<bool>? HistoryToggled;
    public event Action<int>? MaxResultsChanged;
    public event Action<GlobalSearchOrder>? OrderChanged;
    public event Action<bool>? ShowHiddenChanged;

    public bool ContainsPhysicalPoint(int x, int y) => IsVisible;
    public IntPtr Handle => new(0x1234);

    // ---- simulated user input ----
    public void Type(string text) => QueryChanged?.Invoke(text);
    /// <summary>
    /// Simulates Up/Down in the window: the view moves its own highlight and
    /// reports it, exactly as the production window does.
    /// </summary>
    public void MoveSelection(int index)
    {
        SelectedIndex = index;
        SelectionChanged?.Invoke(index);
    }
    public void Activate(string path, bool isFolder = true) => RowActivated?.Invoke(path, isFolder);
    /// <summary>Simulates Enter/click on a command row.</summary>
    public void ActivateCommand(string word) => CommandRequested?.Invoke(word);
    public void ActivateFile(string path) => RowActivated?.Invoke(path, false);

    public void ActivateFolder(string path) => RowActivated?.Invoke(path, true);
    public void RequestMenu(string path, bool isFolder = true) =>
        RowMenuRequested?.Invoke(path, isFolder);
    public void RequestFileMenu(string path) => RowMenuRequested?.Invoke(path, false);
    public void Choose(GlobalSearchAction action, string path, bool isFolder = true) =>
        RowActionRequested?.Invoke(action, path, isFolder);
    public void SubmitKeywords(string folder, string file) =>
        KeywordsSubmitted?.Invoke(folder, file);
    public void Dismiss() => DismissRequested?.Invoke(this, EventArgs.Empty);
    public void OpenFavouritesPage() => FavouritesManageRequested?.Invoke(this, EventArgs.Empty);
    public void CloseFavouritesPage() => FavouritesPageClosed?.Invoke(this, EventArgs.Empty);
    public void SubmitFavourite(string path) => FavouritePathSubmitted?.Invoke(path);
    public void TogglePanel(string path) => FavouritePanelVisibilityRequested?.Invoke(path);
    public void ToggleGlobalSearch(string path) => FavouriteGlobalVisibilityRequested?.Invoke(path);
    public void MovePinUp(string path) => FavouriteMoveUpRequested?.Invoke(path);
    public void MovePinDown(string path) => FavouriteMoveDownRequested?.Invoke(path);
    public void RemovePin(string path) => FavouriteRemoveRequested?.Invoke(path);
    public void OpenExclusions() => ExclusionsManageRequested?.Invoke(this, EventArgs.Empty);
    public void CloseExclusions() => ExclusionsPageClosed?.Invoke(this, EventArgs.Empty);
    public void SubmitExcludedPath(string path) => ExcludedPathSubmitted?.Invoke(path);
    public void RemoveExcludedPath(string path) => ExcludedPathRemoveRequested?.Invoke(path);
    public void OpenAliases() => AliasesManageRequested?.Invoke(this, EventArgs.Empty);
    public void CloseAliases() => AliasesPageClosed?.Invoke(this, EventArgs.Empty);
    public void SubmitAlias(string alias, string path) =>
        AliasSubmitted?.Invoke(alias, path);
    public void RemoveAlias(string alias) => AliasRemoveRequested?.Invoke(alias);
    public void RenameAlias(string oldAlias, string newAlias) =>
        AliasRenameRequested?.Invoke(oldAlias, newAlias);
    public void OpenLists() => ListsManageRequested?.Invoke(this, EventArgs.Empty);
    public void CloseLists() => ListsPageClosed?.Invoke(this, EventArgs.Empty);
    public void SubmitList(string alias) => ListSubmitted?.Invoke(alias);
    public void RenameList(string oldAlias, string newAlias) =>
        ListRenameRequested?.Invoke(oldAlias, newAlias);
    public void RemoveList(string alias) => ListRemoveRequested?.Invoke(alias);
    public void OpenListItems(string alias) => ListOpenRequested?.Invoke(alias);
    public void CloseListItems() => ListItemsPageClosed?.Invoke(this, EventArgs.Empty);
    public void SubmitListItem(string alias, string path) =>
        ListItemSubmitted?.Invoke(alias, path);
    public void RemoveListItem(string alias, string path) =>
        ListItemRemoveRequested?.Invoke(alias, path);
    public void MoveListItem(string alias, string path, int delta) =>
        ListItemMoveRequested?.Invoke(alias, path, delta);
    public void SortList(string alias) => ListSortRequested?.Invoke(alias);
    public void PressEnterWithNoRow() => EmptyEnterPressed?.Invoke(this, EventArgs.Empty);
    public void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);
    public void CloseSettings() => SettingsClosed?.Invoke(this, EventArgs.Empty);
    public void RequestClearRecent() => ClearRecentRequested?.Invoke(this, EventArgs.Empty);
    public void RemoveRecent(string path) => RecentRemoveRequested?.Invoke(path);
    public void SetEnabled(bool on) => EnabledChanged?.Invoke(on);
    public void StartRecording() => ShortcutRecordingRequested?.Invoke(this, EventArgs.Empty);
    public void CancelRecording() => ShortcutRecordingCancelled?.Invoke(this, EventArgs.Empty);
    public void RecordShortcut(string saved) => ShortcutRecorded?.Invoke(saved);
    public void ResetShortcut() => ShortcutResetRequested?.Invoke(this, EventArgs.Empty);
    public void Toggle(bool on) => HistoryToggled?.Invoke(on);

    /// <summary>Moves the settings page's Max results control (owner pick).</summary>
    public void PickMaxResults(int value) => MaxResultsChanged?.Invoke(value);

    /// <summary>Picks a whole-disk order on the settings page (owner pick).</summary>
    public void PickOrder(GlobalSearchOrder order) => OrderChanged?.Invoke(order);

    /// <summary>Flips the Show hidden switch on the settings page.</summary>
    public void ToggleShowHidden(bool on) => ShowHiddenChanged?.Invoke(on);
}

/// <summary>
/// Scripted streaming whole-disk search: the test decides when the early
/// name-band rows are reported and when the final answer lands, so the
/// controller's partial-paint and late-partial guard are deterministic.
/// </summary>
internal sealed class FakePartialGlobalSearchSource : IPartialGlobalSearchSource
{
    private readonly TaskCompletionSource<IReadOnlyList<SearchResult>> _final =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int Calls { get; private set; }
    public string? LastText { get; private set; }
    public Action<IReadOnlyList<SearchResult>>? Partial { get; private set; }

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken) =>
        SearchAsync(text, maxResults, cancellationToken, _ => { });

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken,
        Action<IReadOnlyList<SearchResult>> onPartial)
    {
        Calls++;
        LastText = text;
        Partial = onPartial;
        cancellationToken.Register(() => _final.TrySetCanceled(cancellationToken));
        return _final.Task;
    }

    /// <summary>Reports the early name-band rows, as the real source does.</summary>
    public void ReportPartial(IReadOnlyList<SearchResult> rows) => Partial?.Invoke(rows);

    /// <summary>Completes the query with the final answer.</summary>
    public void Complete(IReadOnlyList<SearchResult> rows) => _final.TrySetResult(rows);

    /// <summary>Fails the query (shadow path).</summary>
    public void Fail(Exception error) => _final.TrySetException(error);
}

/// <summary>
/// Scripted whole-disk search: each call waits on a gate the test opens, so
/// supersession and ordering are deterministic instead of timed.
/// </summary>
internal sealed class FakeGlobalSearchSource : IGlobalSearchSource
{
    private readonly List<(string Text, TaskCompletionSource<IReadOnlyList<SearchResult>> Gate)> _calls = new();

    public IReadOnlyList<IReadOnlyList<SearchResult>> Answers { get; set; } =
        Array.Empty<IReadOnlyList<SearchResult>>();
    public int AnswerIndex { get; set; }
    public Exception? Failure { get; set; }
    public int Calls => _calls.Count;
    public IReadOnlyList<string> Texts => _calls.Select(c => c.Text).ToList();
    /// <summary>Visible limit the controller last asked for.</summary>
    public int LastMaxResults { get; private set; }

    public Task<IReadOnlyList<SearchResult>> SearchAsync(
        string text, int maxResults, CancellationToken cancellationToken)
    {
        var gate = new TaskCompletionSource<IReadOnlyList<SearchResult>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        LastMaxResults = maxResults;
        _calls.Add((text, gate));
        cancellationToken.Register(() => gate.TrySetCanceled(cancellationToken));
        return gate.Task;
    }

    /// <summary>Completes the pending call at <paramref name="index"/>.</summary>
    public void Complete(int index, IReadOnlyList<SearchResult>? rows = null)
    {
        IReadOnlyList<SearchResult> answer = rows
            ?? (Answers.Count > AnswerIndex ? Answers[AnswerIndex++] : Array.Empty<SearchResult>());
        _calls[index].Gate.TrySetResult(answer);
    }

    public void CompleteAll()
    {
        for (int i = 0; i < _calls.Count; i++)
            if (!_calls[i].Gate.Task.IsCompleted)
                Complete(i);
    }

    /// <summary>Fails the pending call at <paramref name="index"/>.</summary>
    public void Fail(int index, Exception error) =>
        _calls[index].Gate.TrySetException(error);
}
