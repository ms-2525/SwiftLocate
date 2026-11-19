namespace ExplorerTypeSearch.Services;

/// <summary>
/// Sole owner of the Snippets page (docs/Snippets-Logic.md): the one master
/// switch, the ordered list, the add/edit form, and every plain message.
/// Validation lives in <see cref="SnippetStore"/>, matching in
/// <see cref="SnippetEngine"/>, injection in <see cref="SnippetInjector"/>.
/// This type only sequences them and persists through the one injected save
/// funnel. Never throws into the caller's UI loop.
/// </summary>
public sealed class SnippetsController : IDisposable
{
    /// <summary>
    /// Page width in DIPs at 100%. Global Search's, not a second number
    /// (owner request 2026-11-19): one size for both pages, so they can never
    /// drift apart again.
    /// </summary>
    public const double BaseWidth = GlobalSearchController.BaseWidth;

    /// <summary>Page height in DIPs at 100%, also taken from Global Search.</summary>
    public const double BaseHeight = GlobalSearchController.BaseHeight;

    private readonly Func<ISnippetView> _viewFactory;
    private readonly Func<GlobalSearchPlacement?> _placement;
    private readonly SnippetStore _store;
    private readonly SnippetSettings _settings;
    private readonly ISnippetExpander _expander;
    private readonly Action _persist;
    private readonly Func<string, bool>? _triggerReserved;
    private readonly Func<string, bool>? _triggerListReserved;

    private ISnippetView? _view;
    private string? _editing;
    private string? _error;
    private string? _warning;
    private bool _formOpen;
    private bool _disposed;

    /// <summary>
    /// Creates the controller. The expander is owned here and disposed with
    /// it; <paramref name="persist"/> is the composition root's save funnel.
    /// Never throws.
    /// </summary>
    public SnippetsController(
        Func<ISnippetView> viewFactory,
        Func<GlobalSearchPlacement?> placement,
        SnippetStore store,
        SnippetSettings settings,
        ISnippetExpander expander,
        Action persist,
        Func<string, bool>? triggerReserved = null,
        Func<string, bool>? triggerListReserved = null)
    {
        _viewFactory = viewFactory;
        _placement = placement;
        _store = store;
        _settings = settings;
        _expander = expander;
        _persist = persist;
        _triggerReserved = triggerReserved;
        _triggerListReserved = triggerListReserved;
        _expander.SetEnabled(_settings.Enabled);
        _expander.SetSnippets(_store.Items);
    }

    /// <summary>True while the Snippets page is on screen.</summary>
    public bool IsVisible => _view?.IsVisible == true;

    /// <summary>True while the master switch is on.</summary>
    public bool IsEnabled => _settings.Enabled;

    /// <summary>Number of saved snippets (tests + diagnostics).</summary>
    public int Count => _store.Count;

    /// <summary>Starts the expander's listener thread and applies the saved switch.</summary>
    public void Start()
    {
        try { _expander.Start(); }
        catch { }
    }

    /// <summary>
    /// A mouse click happened somewhere (Rule 5): forget the typed tail.
    /// The controller only forwards; the expander decides the thread.
    /// Never throws.
    /// </summary>
    public void NotifyExternalClick()
    {
        try { _expander.NotifyExternalClick(); }
        catch { }
    }

    /// <summary>
    /// Opens the page (tray row). Works while the feature is off, so the
    /// switch is always reachable. Never throws.
    /// </summary>
    public void Open()
    {
        try
        {
            if (_disposed)
                return;
            GlobalSearchPlacement? spot = _placement();
            if (spot is null)
                return;
            ISnippetView view = EnsureView();
            _formOpen = false;
            _editing = null;
            _error = null;
            _warning = null;
            Render(view);
            view.SetDraft(string.Empty, string.Empty);
            ShowCentred(view, spot.Value);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Closes the page (Esc, close ×). Never throws.</summary>
    public void Close()
    {
        try
        {
            _formOpen = false;
            _editing = null;
            _error = null;
            _warning = null;
            _view?.Hide();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Applies the master switch: persist, then turn the global hook on or
    /// off. The list stays editable while off. Never throws.
    /// </summary>
    public void SetEnabled(bool enabled)
    {
        try
        {
            if (_disposed)
                return;
            _settings.Enabled = enabled;
            _expander.SetEnabled(enabled);
            Persist();
            Render(null);
            AppLogger.SnippetChanged(enabled ? "on" : "off");
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Validates and saves the form. Add and edit share the same rules; a
    /// refused save keeps the boxes and paints the exact sentence. Never throws.
    /// </summary>
    public void Submit(string? trigger, string? text)
    {
        try
        {
            // The built-in `@recent` owns its two exact trigger shapes. A
            // legacy snippet already saved with that trigger may still edit
            // its TEXT (its unchanged trigger is never re-judged).
            string typed = (trigger ?? string.Empty).Trim();
            bool sameAsBefore = _editing is not null &&
                string.Equals(typed, _editing.Trim(), StringComparison.OrdinalIgnoreCase);
            if (!sameAsBefore && RecentScope.IsReservedTrigger(typed))
            {
                _error = RecentScope.TriggerReservedSentence;
                _warning = null;
                Render(null);
                return;
            }
            SnippetStore.SaveResult result = _editing is null
                ? _store.TryAdd(trigger, text, _triggerReserved, _triggerListReserved)
                : _store.TryUpdate(_editing, trigger, text, _triggerReserved, _triggerListReserved);
            if (result is not (SnippetStore.SaveResult.Added or SnippetStore.SaveResult.Updated))
            {
                _error = SnippetStore.Message(result);
                _warning = null;
                Render(null);
                return;
            }

            _editing = null;
            _formOpen = false;
            _error = null;
            _warning = SnippetStore.EndsMidWord(trigger) ? SnippetStore.MidWordWarning : null;
            SyncSettings();
            Persist();
            _expander.SetSnippets(_store.Items);
            _view?.SetDraft(string.Empty, string.Empty);
            Render(null);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Opens the add form (toolbar + Add snippet) with empty boxes. Never throws.</summary>
    public void BeginAdd()
    {
        try
        {
            _formOpen = true;
            _editing = null;
            _error = null;
            _warning = null;
            _view?.SetDraft(string.Empty, string.Empty);
            Render(null);
            _view?.FocusTrigger();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Loads a row into the add/edit form. Never throws.</summary>
    public void BeginEdit(string? trigger)
    {
        try
        {
            SnippetItem? item = Find(trigger);
            if (item is null)
                return;
            _formOpen = true;
            _editing = item.Trigger;
            _error = null;
            _warning = null;
            // Render first: the view must know which snippet is being edited
            // before SetDraft's TextChanged runs its duplicate check, or the
            // snippet's own trigger looks like a duplicate and Save is dimmed.
            Render(null);
            _view?.SetDraft(item.Trigger, item.Text);
            _view?.FocusTrigger();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Leaves edit mode without saving. Never throws.</summary>
    public void CancelEdit()
    {
        try
        {
            _formOpen = false;
            _editing = null;
            _error = null;
            _warning = null;
            _view?.SetDraft(string.Empty, string.Empty);
            Render(null);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Removes one snippet. Never throws.</summary>
    public void Remove(string? trigger)
    {
        try
        {
            if (!_store.Remove(trigger))
                return;
            if (string.Equals(_editing, (trigger ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase))
            {
                _editing = null;
                _formOpen = false;
                _view?.SetDraft(string.Empty, string.Empty);
            }
            AfterListChange();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Moves one snippet up. Never throws.</summary>
    public void MoveUp(string? trigger)
    {
        try
        {
            if (_store.MoveUp(trigger))
                AfterListChange();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Moves one snippet down. Never throws.</summary>
    public void MoveDown(string? trigger)
    {
        try
        {
            if (_store.MoveDown(trigger))
                AfterListChange();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>Flips one snippet's pause switch. Never throws.</summary>
    public void Toggle(string? trigger)
    {
        try
        {
            if (_store.Toggle(trigger))
                AfterListChange();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try { _view?.Hide(); } catch { }
        try { _expander.Dispose(); } catch { }
    }

    private void AfterListChange()
    {
        _error = null;
        SyncSettings();
        Persist();
        _expander.SetSnippets(_store.Items);
        Render(null);
    }

    private void SyncSettings()
    {
        try { _settings.Items = _store.ToSaved(); }
        catch { }
    }

    private void Persist()
    {
        try { _persist(); }
        catch { }
    }

    private SnippetItem? Find(string? trigger)
    {
        string needle = (trigger ?? string.Empty).Trim();
        foreach (SnippetItem item in _store.Items)
        {
            if (string.Equals(item.Trigger, needle, StringComparison.OrdinalIgnoreCase))
                return item;
        }
        return null;
    }

    private ISnippetView EnsureView()
    {
        if (_view is not null)
            return _view;
        ISnippetView view = _viewFactory();
        view.AddRequested += (_, _) => BeginAdd();
        view.Submitted += (trigger, text) => Submit(trigger, text);
        view.EditCancelled += (_, _) => CancelEdit();
        view.EditRequested += BeginEdit;
        view.RemoveRequested += Remove;
        view.MoveUpRequested += MoveUp;
        view.MoveDownRequested += MoveDown;
        view.ToggleRequested += Toggle;
        view.EnabledChanged += SetEnabled;
        view.DismissRequested += (_, _) => Close();
        _view = view;
        return view;
    }

    private void Render(ISnippetView? view)
    {
        try
        {
            view ??= _view;
            view?.Render(new SnippetPageState(
                _settings.Enabled,
                _store.Items,
                _editing,
                _error,
                _warning,
                _formOpen,
                _triggerReserved,
                _triggerListReserved));
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("snippet", AppLogger.ErrorCategory(ex));
        }
    }

    private static void ShowCentred(ISnippetView view, GlobalSearchPlacement spot)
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
}
