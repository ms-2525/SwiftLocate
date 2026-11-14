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
        bool aliasScoped = false)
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
    }

    public void FocusSearch() => FocusSearchCount++;

    public void ShowSettings(
        bool open,
        bool enabled,
        string shortcutLabel,
        bool showHistory,
        bool globalSearchShowHistory,
        string folderKeyword,
        string fileKeyword,
        string? keywordError,
        int maxResults,
        bool hasRecentItems)
    {
        SettingsOpen = open;
        PanelHistory = showHistory;
        GlobalSearchHistory = globalSearchShowHistory;
        FolderKeyword = folderKeyword;
        FileKeyword = fileKeyword;
        KeywordError = keywordError;
        MaxResultsPainted = maxResults;
        HasRecentItems = hasRecentItems;
        SettingsPaintCount++;
    }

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

    public bool PanelHistory { get; private set; }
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
    public event EventHandler? EmptyEnterPressed;
    public event EventHandler? SettingsRequested;
    public event EventHandler? SettingsClosed;
    public event EventHandler? ClearRecentRequested;
    public event Action<bool>? EnabledChanged;
    public event EventHandler? ShortcutRecordingRequested;
    public event Action<string>? ShortcutRecorded;
    public event EventHandler? ShortcutRecordingCancelled;
    public event EventHandler? ShortcutResetRequested;
    public event Action<GlobalSearchSwitch, bool>? SectionToggled;
    public event Action<int>? MaxResultsChanged;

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
    public void ActivateFile(string path) => RowActivated?.Invoke(path, false);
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
    public void PressEnterWithNoRow() => EmptyEnterPressed?.Invoke(this, EventArgs.Empty);
    public void OpenSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);
    public void CloseSettings() => SettingsClosed?.Invoke(this, EventArgs.Empty);
    public void RequestClearRecent() => ClearRecentRequested?.Invoke(this, EventArgs.Empty);
    public void SetEnabled(bool on) => EnabledChanged?.Invoke(on);
    public void StartRecording() => ShortcutRecordingRequested?.Invoke(this, EventArgs.Empty);
    public void CancelRecording() => ShortcutRecordingCancelled?.Invoke(this, EventArgs.Empty);
    public void RecordShortcut(string saved) => ShortcutRecorded?.Invoke(saved);
    public void ResetShortcut() => ShortcutResetRequested?.Invoke(this, EventArgs.Empty);
    public void Toggle(GlobalSearchSwitch which, bool on) => SectionToggled?.Invoke(which, on);

    /// <summary>Moves the settings page's Max results control (owner pick).</summary>
    public void PickMaxResults(int value) => MaxResultsChanged?.Invoke(value);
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
