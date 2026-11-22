using System.IO;
using System.Text;
using System.Windows.Threading;
using System.Drawing;
using System.Windows.Forms;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;

namespace ExplorerTypeSearch;

public sealed class AppController : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly KeyboardHookService _keyboard;
    private readonly MouseHookService _mouse;
    private readonly ForegroundWatcherService _foreground;
    private readonly ExplorerContextService _explorer;
    private readonly SearchOrchestrator _sessions;
    private readonly ISearchPopupChrome _popup;
    private readonly SearchSettings _settings;
    // Listary Quick Switch parity (dialog folder-follow): last-Explorer-folder
    // state + the Win32 navigator that steers native file dialogs. The service
    // owns the state, the policy owns the decision, the coordinator executes
    // Observe + idle steer. The controller only feeds FileList keystroke
    // visits and forwards foreground events.
    private readonly DialogFolderSyncService _dialogSync;
    private readonly IFileDialogNavigator _dialogNavigator;
    private readonly DialogFollowCoordinator _dialogFollow;
    private readonly NotifyIcon _tray;
    // Product icon backing the tray. Owned (disposed with the controller)
    // unless the load fell back to the shared system icon, which must never
    // be disposed.
    private readonly Icon _trayIcon;
    private readonly bool _ownsTrayIcon;
    // True while the tray context menu is open. Right-clicking the tray icon
    // must not end the session: the menu is our own app, not attention loss
    // (reported live: opening it hid the search box). Tracked via the menu's
    // own Opened/Closed events — never via foreground heuristics.
    private bool _trayMenuOpen;
    private readonly ToolStripMenuItem _startOnLoginItem;
    // Tray mirrors of the lens-menu toggles: the tray is the only chrome
    // reachable when no session (and no popup) is showing, so the same
    // flips live here too. Checked state is the paint (same tick shape as
    // Start on login); the controller re-syncs all three on every open.
    private readonly ToolStripMenuItem _folderPanelItem;
    private readonly ToolStripMenuItem _globalSearchItem;
    private readonly ToolStripMenuItem _snippetsItem;
    private readonly ToolStripMenuItem _diagnosticsItem;
    private readonly IEverythingHost _host;
    private readonly Func<IntPtr, int, int, bool> _fileTypeClick;
    // System-attention return (sleep/hibernate resume, unlock, display
    // change): re-arms the input hooks and the warm popup so typing survives
    // a sleep instead of dying until the process restarts (see
    // ResyncAfterSystemAttention).
    private readonly PowerSessionWatcher _power;
    // Keyboard listener on its own thread, on only while a file window is
    // in front, with a backup so a dropped hook still opens the list.
    // Null until Start. Tests that never call Start do not install a hook.
    private FileWindowListener? _listener;
    private bool _listeningToFileWindow;
    private DispatcherTimer? _fileTypeTimer;
    // Folder panel (Open/Save folder switcher): shown bottom-left of a
    // picker's monitor while that dialog is in front. Null in tests that do
    // not wire it — null means the feature is unreachable (off-mode proof).
    private readonly FolderPanelController? _folderPanel;
    // Global Search (separate component). Null in tests that do not
    // wire it — null means the feature is unreachable (off-mode proof).
    private readonly GlobalSearchController? _globalSearch;
    // Snippets (separate component). Null in tests that do not wire it —
    // null means the feature is unreachable (off-mode proof).
    private readonly SnippetsController? _snippets;
    // Components owned by the composition root (Global Search controller + its
    // shortcut service): disposed with the controller so no hotkey or window
    // outlives the app.
    private readonly IReadOnlyList<IDisposable> _extraDisposables;
    // Re-arms Global Search's own low-level shortcut hook. Windows removes a
    // low-level hook silently on sleep/unlock exactly like the typing hook
    // (see ResyncAfterSystemAttention); without this the hotkey stayed dead
    // until the app restarted. Null in tests that do not wire it.
    private readonly Action? _repairGlobalShortcut;
    // Settings-write seam: production saves to the user file; tests inject a
    // counter so no handler can write the real settings.json.
    private readonly Action _persistSettings;

    public AppController(
        Dispatcher dispatcher,
        KeyboardHookService keyboard,
        MouseHookService mouse,
        ForegroundWatcherService foreground,
        ExplorerContextService explorer,
        SearchOrchestrator sessions,
        ISearchPopupChrome popup,
        SearchSettings? settings = null,
        DialogFolderSyncService? dialogSync = null,
        IFileDialogNavigator? dialogNavigator = null,
        IEverythingHost? host = null,
        Func<IntPtr, int, int, bool>? fileTypeClick = null,
        FolderPanelController? folderPanel = null,
        Action? persistSettings = null,
        PowerSessionWatcher? power = null,
        GlobalSearchController? globalSearch = null,
        SnippetsController? snippets = null,
        IReadOnlyList<IDisposable>? extraDisposables = null,
        Action? repairGlobalShortcut = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
        _mouse = mouse ?? throw new ArgumentNullException(nameof(mouse));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _explorer = explorer ?? throw new ArgumentNullException(nameof(explorer));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _popup = popup ?? throw new ArgumentNullException(nameof(popup));
        _power = power ?? new PowerSessionWatcher();
        _settings = settings ?? new SearchSettings();
        _dialogSync = dialogSync ?? new DialogFolderSyncService();
        _dialogNavigator = dialogNavigator ?? new FileDialogNavigator();
        _dialogFollow = DialogFollowCoordinator.ForDispatcher(
            _dialogSync, _dialogNavigator, _dispatcher,
            hwnd => _sessions.IsSessionActive
                && _sessions.SessionKind == SearchSessionKind.FilePicker
                && _sessions.SessionHwnd == hwnd);
        _host = host ?? EverythingHostService.AlwaysReady;
        _fileTypeClick = fileTypeClick ?? DialogFileType.IsChoiceClick;
        _persistSettings = persistSettings ?? (() => _settings.Save());
        _folderPanel = folderPanel;
        _globalSearch = globalSearch;
        _snippets = snippets;
        _extraDisposables = extraDisposables ?? Array.Empty<IDisposable>();
        _repairGlobalShortcut = repairGlobalShortcut;
        _folderPanel?.SetEnabled(_settings.FolderPanel.Enabled);
        // One additive visit notification: every Explorer visit the existing
        // rule records also feeds panel history (no second visit rule). The
        // controller gates on its own switch — while OFF nothing is recorded
        // or written (the OFF contract: with the panel off the app is
        // today's app).
        if (_folderPanel is not null)
            _dialogSync.ExplorerVisitRecorded += folder => _folderPanel.OnExplorerVisit(folder);
        // Same single visit rule feeds the SHARED History list Global Search
        // shows. Global Search gates on either surface being enabled, so with
        // both off nothing is recorded or written.
        if (_globalSearch is not null)
            _dialogSync.ExplorerVisitRecorded += folder => _globalSearch.RecordVisit(folder);

        if (_globalSearch is not null)
            _globalSearch.ShortcutRefused += ShowShortcutRefused;

        _trayIcon = LoadProductIcon(out _ownsTrayIcon);
        _tray = new NotifyIcon
        {
            Icon = _trayIcon,
            Visible = true,
            Text = "SwiftLocate"
        };
        var menu = new ContextMenuStrip();
        _startOnLoginItem = new ToolStripMenuItem("Start on login")
        {
            Name = "StartOnLogin",
        };
        _startOnLoginItem.Click += (_, _) => ToggleStartOnLogin();
        menu.Items.Add(_startOnLoginItem);
        _folderPanelItem = new ToolStripMenuItem("Folder panel")
        {
            Name = "FolderPanel",
        };
        _folderPanelItem.Click += (_, _) => ToggleFolderPanel();
        menu.Items.Add(_folderPanelItem);
        // Global Search: a master switch, same shape as the Folder panel
        // row above. The lens row stays the door to the component's own
        // settings page (shortcut recorder, Recent switch).
        _globalSearchItem = new ToolStripMenuItem("Global Search")
        {
            Name = "GlobalSearch",
        };
        _globalSearchItem.Click += (_, _) => ToggleGlobalSearch();
        menu.Items.Add(_globalSearchItem);
        // Snippets: a page opener, not a toggle (owner request 2026-11-13).
        // The master switch lives on the page, so this row carries no tick.
        _snippetsItem = new ToolStripMenuItem("Snippets…")
        {
            Name = "Snippets",
        };
        _snippetsItem.Click += (_, _) =>
        {
            try { _snippets?.Open(); } catch { }
        };
        menu.Items.Add(_snippetsItem);
        _diagnosticsItem = new ToolStripMenuItem("Diagnostics")
        {
            Name = "Diagnostics",
        };
        _diagnosticsItem.Click += (_, _) => ToggleDiagnostics();
        menu.Items.Add(_diagnosticsItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => System.Windows.Application.Current.Shutdown());
        // Re-read every source of truth each time the menu opens: the
        // shortcut file (a hand-delete via shell:startup cannot leave a
        // stale check), the live log level, and the saved panel switch —
        // so a level or switch changed anywhere cannot lie here.
        menu.Opening += (_, _) => SyncTrayUi();
        menu.Opened += (_, _) => _trayMenuOpen = true;
        menu.Closed += (_, _) => _trayMenuOpen = false;
        _tray.ContextMenuStrip = menu;

        _popup.ResultActivated += (_, result) => ActivateResult(result);
        // Match-mode menu (concrete popup — the ISearchPopup seam stays
        // untouched): reflect the persisted mode, then persist + re-search
        // on every change. Fire-and-forget like the other session entries.
        _popup.SetMatchMode(_settings.MatchMode);
        _popup.MatchModeChanged += (_, mode) =>
        {
            if (mode == _settings.MatchMode)
                return;
            _settings.MatchMode = mode;
            PersistSettings();
            _ = _sessions.RefreshAsync();
        };
        // Result-limit menu (same concrete-popup rule as the match mode:
        // the ISearchPopup seam stays untouched). Paint the persisted limit,
        // then persist + re-search on every change. The popup repaints from
        // the clamped setting afterwards so the pill can never lie.
        _popup.SetMaxResults(_settings.MaxResults);
        _popup.MaxResultsChanged += (_, value) =>
        {
            int clamped = SearchSettings.ClampMaxResults(value);
            if (clamped == _settings.MaxResults)
            {
                _popup.SetMaxResults(clamped);
                return;
            }
            _settings.MaxResults = clamped;
            PersistSettings();
            _popup.SetMaxResults(_settings.MaxResults);
            _ = _sessions.RefreshAsync();
        };
        // Popup-size menu (same concrete-popup rule as the match mode:
        // the ISearchPopup seam stays untouched). Paint the persisted scale,
        // then persist + apply live on every change. Pure view: no re-search
        // (there is nothing to re-query — only pixels moved). The popup
        // repaints from the normalized setting afterwards so the pill can
        // never lie. 100% is today's exact tree.
        _popup.SetPopupScale(_settings.PopupScale);
        _popup.PopupSizeChanged += (_, scale) => ApplyPopupScale(scale);
        // Dragged popup height (top-border resize, shared by the Explorer
        // and the Open/Save sessions — one window, one value). Paint the
        // persisted base, then persist + apply live on every drag commit.
        // Pure view: no re-search (only pixels moved). Pre-drag files paint
        // the theme token (today's exact tree).
        try
        {
            if (SearchSettings.NormalizePopupHeight(_settings.PopupHeightDip) is double persistedHeight)
                _popup.SetPopupBaseHeight(persistedHeight);
        }
        catch { }
        _popup.PopupHeightChanged += (_, height) => ApplyPopupHeight(height);
        // Start-on-login is NOT a settings.json key: the Startup-folder
        // shortcut is the source of truth (same rule as the tray tick).
        _popup.StartOnLoginMenuOpening += (_, _) =>
        {
            SyncStartOnLoginUi();
            SyncEverythingStatusUi();
            SyncDiagnosticsUi();
        };
        _popup.StartOnLoginClicked += (_, _) => ToggleStartOnLogin();
        // SUBFOLDER-EXT: start — delete with the Subfolder feature
        _popup.SetIncludeSubfolders(
            _settings.Subfolders.IncludeSubfolders, _settings.Subfolders.SubfolderShare);
        _popup.SubfoldersToggled += (_, _) => ToggleSubfolders();
        // SUBFOLDER-EXT: end — delete with the Subfolder feature
        // Folder-panel row (same toggle shape as the subfolders row, placed
        // right after it): flip the saved choice, repaint the pill, show or
        // hide the panel. Pure view: no re-search.
        _popup.SetFolderPanelEnabled(_settings.FolderPanel.Enabled);
        _popup.FolderPanelToggled += (_, _) => ToggleFolderPanel();
        // Global Search row: a door to the component's own settings
        // page (master switch + shortcut recorder live there). The row never
        // toggles anything, so a mis-click can never register a hotkey.
        _popup.SetGlobalSearch(_settings.GlobalSearch.Enabled, _globalSearch?.Gesture.ToDisplay() ?? "Ctrl Ctrl");
        _popup.GlobalSearchClicked += (_, _) =>
        {
            try { _globalSearch?.OpenSettings(); } catch { }
        };
        // Diagnostics row (session-only log-level switch, default OFF):
        // flip the live level, repaint the pill. Never persisted — a
        // restart always repaints OFF from the startup level above. Pure
        // view: no re-search.
        _popup.SetDiagnosticsEnabled(AppLogger.MinimumLevel <= AppLogLevel.Debug);
        _popup.DiagnosticsToggled += (_, _) => ToggleDiagnostics();
        // Folder-panel lens button: same shared menu, dispatched from the
        // panel. The popup still owns every row; the panel never does.
        if (_folderPanel is not null)
        {
            _folderPanel.OptionsClicked += (_, _) =>
            {
                try { _popup.OpenOptionsMenu(); } catch { }
            };
            try { _folderPanel.SetOptionsStatus(_host.Probe()); } catch { }
        }
        // Everything row (owner decision 2026-09-15, extended 2026-09-16):
        // the row is the engine-repair action now — a running engine is
        // quietly restarted, a stopped one is started (explicit user click,
        // Menu trigger). The view only dispatches; this controller owns the
        // probe → paint → action → re-search order, and a missing engine
        // stays a dead click (nothing to start).
        _popup.EverythingRestartClicked += (_, _) => _ = RestartEverythingAsync();
        SyncTrayUi();
        SyncEverythingStatusUi();
    }

    /// <summary>
    /// Flip the Startup-folder shortcut, then paint both menus from the
    /// file that actually exists — a failed write must never leave the
    /// tick / ON pill lying.
    /// </summary>
    private void ToggleStartOnLogin()
    {
        StartupShortcutService.Toggle();
        SyncStartOnLoginUi();
    }

    /// <summary>
    /// Single settings-write funnel. Production is
    /// <see cref="SearchSettings.Save()"/>; tests inject a recording action
    /// so no handler can write the real user file. Fail-soft like the owner.
    /// </summary>
    private void PersistSettings()
    {
        try { _persistSettings(); } catch { }
    }

    /// <summary>
    /// Popup-size change (slider or preset pill): persist, apply live, and
    /// re-anchor the folder panel with the same shared scale. Pure view: no
    /// re-search. 100% is today's exact tree.
    /// </summary>
    private void ApplyPopupScale(double scale)
    {
        double normalized = SearchSettings.NormalizePopupScale(scale);
        if (normalized == _settings.PopupScale)
        {
            _popup.SetPopupScale(normalized);
            return;
        }
        _settings.PopupScale = normalized;
        PersistSettings();
        _popup.SetPopupScale(_settings.PopupScale);
        try { _folderPanel?.OnScaleChanged(); } catch { }
    }

    /// <summary>
    /// Popup-height drag commit: persist, apply live (the popup already
    /// painted it, this repaints from the normalized setting so a corrupt
    /// value can never lie). Pure view: no re-search, no panel re-anchor.
    /// Today's exact tree is the default (null = theme token).
    /// </summary>
    private void ApplyPopupHeight(double baseHeightDip)
    {
        double? normalized = SearchSettings.NormalizePopupHeight(baseHeightDip);
        if (normalized is null)
            return;
        if (normalized == SearchSettings.NormalizePopupHeight(_settings.PopupHeightDip))
        {
            _popup.SetPopupBaseHeight(normalized.Value);
            return;
        }
        _settings.PopupHeightDip = normalized;
        PersistSettings();
        _popup.SetPopupBaseHeight(_settings.PopupHeightDip.Value);
    }

    // SUBFOLDER-EXT: start — delete with the Subfolder feature
    private void ToggleSubfolders()
    {
        _settings.Subfolders.IncludeSubfolders = !_settings.Subfolders.IncludeSubfolders;
        PersistSettings();
        _popup.SetIncludeSubfolders(
            _settings.Subfolders.IncludeSubfolders, _settings.Subfolders.SubfolderShare);
        _ = _sessions.RefreshAsync();
    }
    // SUBFOLDER-EXT: end — delete with the Subfolder feature

    /// <summary>
    /// Flip the folder-panel switch, persist it, repaint the lens pill, and
    /// show or hide the panel. A failed write must never leave the pill
    /// lying, so the pill repaints from the saved value.
    /// </summary>
    private void ToggleFolderPanel()
    {
        _settings.FolderPanel.Enabled = !_settings.FolderPanel.Enabled;
        PersistSettings();
        _popup.SetFolderPanelEnabled(_settings.FolderPanel.Enabled);
        try { _folderPanelItem.Checked = _settings.FolderPanel.Enabled; } catch { }
        try { _folderPanel?.SetEnabled(_settings.FolderPanel.Enabled); } catch { }
    }

    /// <summary>
    /// Flip the Global Search master switch from the tray, persist it,
    /// repaint the lens pill, and re-tick the tray row. The controller owns
    /// shortcut re-application and closes the window when switched off; the
    /// direct branch keeps the switch usable when no controller is wired
    /// (tests).
    /// </summary>
    private void ToggleGlobalSearch()
    {
        bool enabled = !_settings.GlobalSearch.Enabled;
        if (_globalSearch is not null)
        {
            _globalSearch.SetEnabled(enabled);
        }
        else
        {
            _settings.GlobalSearch.Enabled = enabled;
            PersistSettings();
        }
        SyncGlobalSearchUi();
    }

    /// <summary>
    /// Paint the Global Search master switch everywhere it is mirrored: the
    /// lens ON/OFF pill (with the gesture label) and the tray tick.
    /// </summary>
    private void SyncGlobalSearchUi()
    {
        try
        {
            bool on = _settings.GlobalSearch.Enabled;
            _globalSearchItem.Checked = on;
            _popup.SetGlobalSearch(on, _globalSearch?.Gesture.ToDisplay() ?? "Ctrl Ctrl");
        }
        catch { }
    }

    /// <summary>
    /// Re-syncs every tray tick from its source of truth (shortcut file,
    /// live log level, saved panel switch) each time the menu opens, so a
    /// change made anywhere — lens row, another click, a test — cannot show
    /// a stale tick here.
    /// </summary>
    private void SyncTrayUi()
    {
        SyncStartOnLoginUi();
        try { _folderPanelItem.Checked = _settings.FolderPanel.Enabled; } catch { }
        SyncGlobalSearchUi();
        SyncDiagnosticsUi();
    }

    private void SyncStartOnLoginUi()
    {
        bool on = StartupShortcutService.IsEnabled;
        _startOnLoginItem.Checked = on;
        _popup.SetStartOnLogin(on);
    }

    /// <summary>
    /// Paint the Diagnostics pill from the live log level (the row's SSOT —
    /// never settings.json) and mirror it onto the tray tick. Re-read on
    /// every menu open so a level changed anywhere (toggle, test) cannot
    /// leave either chrome lying.
    /// </summary>
    private void SyncDiagnosticsUi()
    {
        try
        {
            bool on = AppLogger.MinimumLevel <= AppLogLevel.Debug;
            _popup.SetDiagnosticsEnabled(on);
            _diagnosticsItem.Checked = on;
        }
        catch { }
    }

    /// <summary>
    /// Flip the live log level between Information and Debug and repaint the
    /// pill from the new level. Session-only: nothing is persisted, so the
    /// next restart starts quiet again. Lets the owner log a flaky window
    /// (per-keystroke <c>context.classified</c> lines) without swapping to
    /// the dev exe — turn on, reproduce, turn off.
    /// </summary>
    private void ToggleDiagnostics()
    {
        try
        {
            AppLogger.MinimumLevel = AppLogger.MinimumLevel <= AppLogLevel.Debug
                ? AppLogLevel.Information
                : AppLogLevel.Debug;
        }
        catch { }
        SyncDiagnosticsUi();
    }

    /// <summary>
    /// Paint lens + Everything row from the host. Probe only — never starts
    /// a process (start is EnsureRunning on launch / typed search).
    /// </summary>
    private void SyncEverythingStatusUi()
    {
        try
        {
            var status = _host.Probe();
            _popup.SetEverythingStatus(status);
            try { _folderPanel?.SetOptionsStatus(status); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            _popup.SetEverythingStatus(EverythingHostStatus.NotInstalled);
            try { _folderPanel?.SetOptionsStatus(EverythingHostStatus.NotInstalled); } catch { }
        }
    }

    /// <summary>
    /// Everything row click action (owner decision 2026-09-15, extended
    /// 2026-09-16). Runs on the UI thread (click) and never throws:
    /// Running → paint "Restarting…" first (visible while the engine is
    /// down, 1–3 s), quiet restart, refresh once on success;
    /// InstalledStopped → paint "Starting…", start once through the
    /// explicit Menu trigger, refresh once on success;
    /// NotInstalled → dead click (nothing to start). Fire-and-forget like
    /// the other chrome entries.
    /// </summary>
    private async Task RestartEverythingAsync()
    {
        try
        {
            var status = _host.Probe();
            if (status == EverythingHostStatus.Running)
            {
                _popup.ShowEngineRestarting();
                if (await _host.RestartAsync())
                    await _sessions.RefreshAsync();
            }
            else if (status == EverythingHostStatus.InstalledStopped)
            {
                _popup.ShowEngineStarting();
                var started = await _host.EnsureRunningAsync(
                    EverythingStartTrigger.Menu, CancellationToken.None);
                if (started == EverythingHostStatus.Running)
                    await _sessions.RefreshAsync();
            }

            // A failed restart, or an empty box that does not search again,
            // leaves the transient sentence up. Repaint the real status.
            // A search that did paint has already replaced that sentence.
            // Both lens icons (popup + panel) repaint from the same probe.
            var repaint = _host.Probe();
            _popup.SetEverythingStatus(repaint);
            try { _folderPanel?.SetOptionsStatus(repaint); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Loads the product icon (embedded <c>assets/app.ico</c>) for the tray.
    /// Fail-soft to the generic system icon: a missing resource must never
    /// break startup — the tray still works, just with a plainer glyph.
    /// Embedded resource: the tray never depends on a loose file next to
    /// the exe (folder publish is the ship form; single-file is banned).
    /// </summary>
    private static Icon LoadProductIcon(out bool owned)
    {
        try
        {
            using var stream = typeof(AppController).Assembly
                .GetManifestResourceStream("SwiftLocate.assets.app.ico");
            if (stream is not null)
            {
                owned = true;
                return new Icon(stream);
            }
        }
        catch { }
        owned = false;
        return SystemIcons.Application;
    }

    /// <summary>
    /// Production composition root: wires the real hooks, context service,
    /// popup, and orchestrator (Everything search + popup adapter +
    /// dispatcher invoker + shell selection mirror). All construction lives
    /// here so the instance constructor only declares its collaborators
    /// (tests build <see cref="AppController"/> directly with substitutes).
    /// </summary>
    public static AppController CreateDefault(Dispatcher dispatcher)
    {
        var popup = new SearchPopup();
        var settings = SearchSettings.Load();
        // One shared keyword pair: apply before anything can parse a query so
        // the Explorer popup and Global Search start with the owner's words.
        SearchKindWords.Apply(settings.Keywords);
        var host = new EverythingHostService();
        // One live exclusion list for every search surface. Global Search's
        // switch does not own it: the Explorer popup reads the same list.
        var exclusions = new ExcludedPaths(settings.Exclusions);
        // One live alias store for Global Search: typed `@alias` as the first
        // word scopes the whole query to that folder (docs/Folder-Aliases-Logic.md).
        var aliases = new FolderAliases(settings.Aliases);
        // One live list-alias store: typed `@name` shows only its picked
        // files and folders (docs/List-Aliases-Logic.md).
        var lists = new ListAliases(settings.ListAliases);
        // The Recent list is separate from History: files and folders opened
        // from Global Search, count-ranked and capped at 50.
        var recent = new GlobalSearchRecent(settings.RecentItems);
        // The snippet list is created here so an alias and a snippet can never
        // be the same word: each store is told about the other one.
        var snippetStore = new SnippetStore(settings.Snippets.Items);
        ISearchService search = new EverythingSearchService(exclusions);
        // SUBFOLDER-EXT: start — delete with the Subfolder feature
        search = new SubfolderSearchDecorator(search, settings.Subfolders);
        // SUBFOLDER-EXT: end — delete with the Subfolder feature
        var dialogs = new FileDialogNavigator();
        var dialogSync = new DialogFolderSyncService();
        var panelHistory = new FolderPanelHistory(settings.FolderPanel.History);
        var panelFavourites = new FolderPanelFavourites(
            settings.FolderPanel.Favourites,
            settings.FolderPanel.FavouriteDisplay,
            settings.FolderPanel.LegacyShowFavourites,
            settings.GlobalSearch.LegacyShowFavourites);
        FolderPanelController? folderPanel = null;
        void SyncPanelData()
        {
            try
            {
                settings.FolderPanel.History = panelHistory.ToSaved().ToList();
                settings.FolderPanel.Favourites = panelFavourites.ToSaved().ToList();
                settings.FolderPanel.FavouriteDisplay = panelFavourites.ToSavedDisplay();
                settings.FolderPanel.PanelHeightDip = folderPanel?.PanelHeightSetting;
                settings.Save();
            }
            catch { }
        }
        // The panel window is created lazily on first show only: with the
        // feature OFF no panel object exists at all (off-mode contract).
        folderPanel = new FolderPanelController(
            () =>
            {
                var panelView = new FolderPanelWindow();
                panelView.SetPanelScale(settings.PopupScale);
                return panelView;
            },
            LiveFolderPanelProbe.Instance,
            () => settings.PopupScale,
            () => ExplorerFolderSource.ReadLiveAsync(),
            dialogs,
            panelHistory,
            panelFavourites,
            readClipboardText: () =>
            {
                try { return System.Windows.Clipboard.GetText(); }
                catch { return null; }
            },
            folderExists: path => SafeDirectoryExists(path),
            persist: SyncPanelData,
            panelHeightDip: settings.FolderPanel.PanelHeightDip,
            // The search list sits above the parked file window: while a
            // picker session is on screen its HWND is what the file window
            // is kept BELOW (owner report 2026-11-15 — the list was painted
            // behind the Open/Save window).
            dialogPlacement: new DialogBesidePanel(
                () => popup.IsSessionVisible ? popup.WindowHandle : IntPtr.Zero));
        // Global Search: a separate component sharing the one pin and
        // recent store. The window is created lazily on first open, and the
        // shortcut is registered below only while the master switch is on.
        var globalSearch = new GlobalSearchController(
            () => new UI.GlobalSearchWindow(),
            () => MouseMonitorPlacement(),
            new EverythingGlobalSearchSource(
                search,
                aliases,
                recent,
                // A path the owner already opened is always a candidate, so it
                // has to be one that may be shown at all: still on disk and not
                // in the excluded list (the one rule every search surface obeys).
                (path, isFolder) => !exclusions.IsExcluded(path)
                    && (isFolder ? SafeDirectoryExists(path) : SafeFileExists(path)),
                // `@od~` is that folder's own children: read the folder instead
                // of paying Everything's 250-500 ms parent: scan. Exclusions are
                // applied here, because this answer never reaches the service
                // that normally applies them.
                (folder, parsed) =>
                {
                    DirectFolderListing.FolderRead read =
                        DirectFolderListing.ReadFolder(
                            folder, parsed, DialogFileTypeFilter.ShowAll,
                            showHidden: settings.GlobalSearch.ShowHidden);
                    return new DirectFolderListing.FolderRead(
                        exclusions.Keep(read.Rows), read.Complete);
                },
                // Both presentation choices are read live, so a change on the
                // settings page orders the very next query.
                order: () => settings.GlobalSearch.Order,
                showHidden: () => settings.GlobalSearch.ShowHidden),
            panelHistory,
            panelFavourites,
            exclusions,
            settings.GlobalSearch,
            settings.FolderPanel,
            settings,
            persist: () =>
            {
                try
                {
                    settings.FolderPanel.History = panelHistory.ToSaved().ToList();
                    settings.FolderPanel.Favourites = panelFavourites.ToSaved().ToList();
                    settings.FolderPanel.FavouriteDisplay = panelFavourites.ToSavedDisplay();
                    settings.Exclusions = exclusions.ToSaved().ToList();
                    settings.Aliases = aliases.ToSaved().ToList();
                    settings.ListAliases = lists.ToSaved().ToList();
                    settings.RecentItems = recent.ToSaved().ToList();
                    settings.Save();
                }
                catch { }
            },
            folderExists: path => SafeDirectoryExists(path),
            fileExists: path => SafeFileExists(path),
            openFile: path => SafeOpenFile(path),
            revealInExplorer: path => SafeRevealInExplorer(path),
            copyText: text => SafeCopyText(text),
            showProperties: path => ShellProperties.Show(path),
            navigateExisting: path => SafeFocusExistingFolder(path),
            openNewWindow: path => SafeOpenFolder(path),
            aliases: aliases,
            aliasReserved: snippetStore.OwnsAliasWord,
            recent: recent,
            lists: lists);
        // The trigger runs on the shortcut's own listener thread for a
        // double-tap gesture (a low-level hook callback). A WPF window can
        // only be built on the dispatcher thread, so marshal first — this is
        // the same "hook thread enqueues, dispatcher acts" rule the typing
        // hook follows. Toggle, not Open: a second press closes Global Search
        // (owner decision 2026-11-12). The trigger itself is handed to the
        // thread pool inside GlobalShortcutService so the hook callback can
        // never be late (Windows removes late low-level hooks).
        var shortcut = new GlobalShortcutService(
            () => dispatcher.BeginInvoke(DispatcherPriority.Send, () => globalSearch.Toggle()));
        string? startupShortcutError = shortcut.Apply(globalSearch.Gesture, settings.GlobalSearch.Enabled);
        // Changes made inside Global Search must reach the live hotkey and both
        // menu rows, otherwise the saved gesture and the working gesture
        // diverge until a restart.
        globalSearch.ShortcutNeedsApply += (gesture, enabled) =>
        {
            try
            {
                return shortcut.Apply(gesture, enabled);
            }
            catch
            {
                return null;
            }
        };
        globalSearch.Changed += () =>
        {
            try
            {
                popup.SetGlobalSearch(settings.GlobalSearch.Enabled, globalSearch.Gesture.ToDisplay());
            }
            catch { }
            try { folderPanel.RefreshDisplayOptions(); } catch { }
        };
        // A change made on the folder panel's Favourites page must repaint an
        // open Global Search at once (the list and both flags are shared).
        folderPanel.FavouritesChanged += (_, _) =>
        {
            try { globalSearch.RefreshPresentation(); } catch { }
        };
        // One orchestrator instance: the Snippets own-surface guard reads its
        // live session state (a foreground-process check alone cannot see the
        // NOACTIVATE search list, folder panel, or lens menu).
        var sessions = new SearchOrchestrator(
            search,
            new SearchPopupAdapter(popup),
            new DispatcherUiInvoker(dispatcher),
            new SessionSelectionSync(dispatcher, dialogs),
            settings,
            host,
            fileTypeFilter: DialogFileType.ReadFilter,
            // The popup's first paint reads the open folder directly;
            // filter here so a pre-paint can never flash an excluded row.
            openFolder: (folder, parsed, type, mode) => exclusions.Keep(
                DirectFolderListing.Read(folder, parsed, type, mode)));
        // Snippets: one observational hook while the switch is on, its own
        // page, and one settings write funnel. The window is created lazily
        // on first open; OFF installs no hook and expands nothing.
        var snippets = new SnippetsController(
            () => new UI.SnippetWindow(),
            () => MouseMonitorPlacement(),
            snippetStore,
            settings.Snippets,
            new SnippetExpander(
                ownSurfaceActive: () =>
                {
                    try { if (sessions.IsSessionActive) return true; } catch { }
                    try { if (popup.IsMenuOpen) return true; } catch { }
                    try { if (folderPanel is not null && folderPanel.OwnsKeyboard) return true; } catch { }
                    return false;
                },
                onExpanded: SnippetSound.Play),
            persist: () =>
            {
                try
                {
                    settings.Snippets.Items = snippetStore.ToSaved();
                    settings.Save();
                }
                catch { }
            },
            triggerReserved: aliases.Has,
            triggerListReserved: lists.Has);
        // The "snippets" command word opens this page (docs/Search-Commands-
        // Logic.md). Set here because the page is created after Global Search.
        globalSearch.OpenSnippets = () => snippets.Open();
        var controller = new AppController(
            dispatcher,
            new KeyboardHookService(),
            new MouseHookService(),
            new ForegroundWatcherService(),
            new ExplorerContextService(),
            sessions,
            popup,
            settings,
            dialogSync: dialogSync,
            dialogNavigator: dialogs,
            host: host,
            folderPanel: folderPanel,
            globalSearch: globalSearch,
            snippets: snippets,
            extraDisposables: [globalSearch, shortcut, snippets],
            repairGlobalShortcut: shortcut.Repair);
        // A refused saved shortcut used to be dropped here, so the shortcut
        // simply did nothing with no word why (audit 17/11/2026, J2).
        if (startupShortcutError is not null)
            controller.ShowShortcutRefused(startupShortcutError);
        return controller;
    }

    /// <summary>
    /// Mouse monitor work area + DPI for Global Search, or null when no screen
    /// can be read (Global Search then stays closed rather than guessing).
    /// </summary>
    private static GlobalSearchPlacement? MouseMonitorPlacement()
    {
        try
        {
            return UI.ScreenProbe.MonitorUnderMouse();
        }
        catch
        {
            return null;
        }
    }

    private static bool SafeDirectoryExists(string path)
    {
        try { return !string.IsNullOrWhiteSpace(path) && Directory.Exists(path); }
        catch { return false; }
    }

    private static bool SafeFileExists(string path)
    {
        try { return !string.IsNullOrWhiteSpace(path) && File.Exists(path); }
        catch { return false; }
    }

    /// <summary>
    /// Opens the row's containing folder in Explorer with the row selected —
    /// a new window via <c>/select</c>, because Global Search owns no Explorer
    /// session window to navigate in place. Navigation only: never launches
    /// the row itself.
    /// </summary>
    private static bool SafeRevealInExplorer(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.Exists(path))
                return false;
            ExplorerSelectionService.SelectInExplorer(IntPtr.Zero, path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool SafeCopyText(string text)
    {
        try
        {
            System.Windows.Clipboard.SetText(text ?? string.Empty);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Opens a file with its registered Windows app — the owner's explicit
    /// Enter/click on a file row is the only caller. Returns false when the
    /// Shell refused, so the controller can show the plain sentence.
    /// </summary>
    private static bool SafeOpenFile(string file)
    {
        try
        {
            if (!SafeFileExists(file))
                return false;
            ExplorerSelectionService.OpenPath(file);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// The "existing window" half of a Global Search folder open: brings
    /// forward the Explorer window already showing exactly that folder
    /// (docs/Open-Folder-Focus-Logic.md). False means "nothing provably
    /// showing it" and the caller opens a new window, exactly as before.
    /// Never navigates, moves or resizes the window; never throws.
    /// </summary>
    private static bool SafeFocusExistingFolder(string folder)
    {
        try
        {
            return ExplorerSelectionService.TryFocusExistingFolder(folder);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Opens a folder with the Shell (the same call the app already uses for
    /// folders): an existing Explorer window is reused when Windows can, and
    /// a new one opens otherwise. A folder open is navigation only — never a
    /// selection, never a file launch. Returns false when the Shell refused.
    /// </summary>
    private static bool SafeOpenFolder(string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return false;
            ExplorerSelectionService.OpenPath(folder);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>The tray sentence for a refused Global Search shortcut.</summary>
    internal static string ShortcutRefusedNotice(string refusal) =>
        refusal + " Open the tray menu → Global Search settings to pick another shortcut.";

    /// <summary>
    /// Tells the owner, once, that the saved Global Search shortcut is not
    /// working (another app owns it, or it could not be registered). Never
    /// throws.
    /// </summary>
    internal void ShowShortcutRefused(string refusal)
    {
        try
        {
            _tray.ShowBalloonTip(
                10000, "SwiftLocate — Global Search shortcut",
                ShortcutRefusedNotice(refusal), ToolTipIcon.Warning);
        }
        catch { }
    }

    /// <summary>
    /// One standard Windows notification when the app has started (owner
    /// request 2026-11-20). It uses the tray icon's own balloon, so it lands in
    /// the normal notification area/Action Center — no custom window — and
    /// follows the owner's Windows notification settings. The shortcut line is
    /// read from the saved settings, never hardcoded; the title carries no
    /// version number (owner request 2026-11-20). Never throws.
    /// </summary>
    private void ShowStartedNotice()
    {
        try
        {
            GlobalSearchSettings search = _settings.GlobalSearch;
            string body = search.Enabled
                ? $"Global Search: {search.Gesture().ToDisplay()}. "
                : "Global Search is off. ";
            _tray.ShowBalloonTip(
                5000, "SwiftLocate is running",
                body + "Right-click the tray icon for its menu.",
                ToolTipIcon.Info);
        }
        catch { }
    }

    public void Start()
    {
        // Non-blocking dispatch by contract: the hook thread only enqueues
        // to the dispatcher and returns; classification/COM/search/UI all
        // happen in HandleKey on the dispatcher. Session-owned keys
        // (unmodified typing keys + Up/Down/Delete/Enter/Backspace while a
        // session is active — see KeyOwnershipPolicy) are additionally
        // swallowed so Explorer's native type-ahead/selection cannot fight
        // the popup mid-session. The hook callback itself makes ZERO logger
        // calls (it must stay O(1) with no I/O).
        try
        {
            // Send priority (200ms budget): keystrokes jump ahead of queued
            // Normal renders/mirrors instead of waiting behind them — input
            // always wins, and the stale-guard drops superseded renders when
            // the queue drains. Esc-to-hidden (400-750ms log-proven waits)
            // and second-keystroke appends were paying that queue.
            // The listener thread, not this screen thread, owns the hook, so
            // a busy window cannot make Windows drop it. It is installed
            // only when a file window is in front. A window that was already
            // open is checked now, again when the screen settles, and once
            // a second until the listener turns on.
            _listener = new FileWindowListener(_keyboard);
            _listener.Start(
                e => _dispatcher.BeginInvoke(DispatcherPriority.Send, () => HandleKeyGuarded(e)),
                ShouldSwallowOnHookThread,
                ListenNow(),
                () => _dispatcher.BeginInvoke(ArmForWindowInFront));
            ArmForWindowInFront();
        }
        catch (Exception ex)
        {
            // TDD §15: fail startup with a clear diagnostic. Log first (the
            // throw still fails fast so a dead hook can never run silent).
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            throw;
        }

        // Snippets: its own observational hook, installed only while the
        // master switch is on. Fail-soft — a refused hook must never fail the
        // whole app (the page still opens and the repair timer retries).
        try { _snippets?.Start(); }
        catch (Exception ex) { AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }

        // Session dismissal (owner requirement: a session is keyboard-driven;
        // ANY attention shift ends it) plus dialog folder-follow (which must
        // observe foreground moves with NO session active — the common case).
        // Both watchers are observe-only event sources with the same
        // non-blocking contract as the keyboard hook: O(1) capture on the
        // system thread, decisions here on the dispatcher. The mouse hook
        // stays session-gated (clicks only dismiss); the foreground watcher
        // is deliberately UNGATED — HandleForeground self-guards dismissal
        // with IsSessionActive, while folder-follow needs every move.
        // Install failures fail startup fast for the same reason
        // as the keyboard hook — a session that cannot be dismissed would go
        // silently stale. Typing is unaffected: no keystroke dismisses (see
        // SessionDismissalPolicy), only foreground moves and button-downs
        // outside the popup do.
        try
        {
            _mouse.Start(
                e => _dispatcher.BeginInvoke(() => HandleMouseClick(e)),
                () => _sessions.IsSessionActive || PanelOwnsKeyboard
                    || (_snippets?.IsEnabled == true));
            _foreground.Start(
                hwnd => _dispatcher.BeginInvoke(() => HandleForeground(hwnd)));
        }
        catch (Exception ex)
        {
            AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex));
            // The keyboard hook above is already installed: remove it before
            // failing fast so a half-started controller never leaves a live
            // global hook behind. Dispose never throws past this point.
            try { _keyboard.Dispose(); } catch { }
            throw;
        }

        // System-attention return (sleep/hibernate resume, unlock, display
        // change). Best-effort: a watcher that cannot start must never fail
        // the app; it only means a resume would keep today's restart-to-fix
        // behaviour.
        try
        {
            _power.Start(OnSystemAttention);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("power-watch", AppLogger.ErrorCategory(ex));
        }

        // Idle warmup (best-effort, never throws): first WPF Show is
        // 500-800ms log-proven (session.start→popup.show on a fresh process
        // vs ~4ms when the HWND stays composited). EnsureWarm keeps that
        // HWND off-screen instead of Hide-and-rebuild. Shell COM, screens,
        // and common icons pay here too. Explorer-focus re-arms the same
        // path so a pause in a live Explorer window does not go cold.
        try
        {
            _dispatcher.BeginInvoke(
                DispatcherPriority.ApplicationIdle, new Action(Warmup));
        }
        catch { }

        // One-shot Everything start (silent, no popup). Never blocks Start:
        // wait-for-IPC runs on a worker. A failed start stays fail-soft —
        // SwiftLocate remains in the tray. No further checks after this:
        // per the owner policy the host is probed here at startup and again
        // only on the lens menu (user looking) or after a proven query
        // failure — never per keystroke or per foreground move.
        try
        {
            var host = _host;
            var popup = _popup;
            var panel = _folderPanel;
            var dispatcher = _dispatcher;
            _ = Task.Run(async () =>
            {
                try
                {
                    var status = await host.EnsureRunningAsync(
                        EverythingStartTrigger.Launch, CancellationToken.None)
                        .ConfigureAwait(false);
                    // Paint the outcome directly (no second Probe): this is
                    // still the startup check, not a new one.
                    try
                    {
                        _ = dispatcher.BeginInvoke(new Action(() =>
                        {
                            try { popup.SetEverythingStatus(status); } catch { }
                            try { panel?.SetOptionsStatus(status); } catch { }
                        }));
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
                }
            });
        }
        catch { }

        ShowStartedNotice();
    }

    /// <summary>
    /// Pays the first-session cold bills at idle (see <c>Start</c>). Leaves
    /// the popup GPU-warm off-screen (no taskbar, no focus steal, no UIA
    /// id) so the first real ShowFor skips HWND creation, D3D rebuild, and
    /// template inflation. Then spins up Shell COM, the WinForms screen
    /// cache, and the common icon set. Every step is individually guarded:
    /// a failed warmup must never break startup, it only means the first
    /// keystroke stays as slow as before.
    /// </summary>
    private void Warmup()
    {
        // Timed (one app.warmup line per process): a failed/skipped warmup
        // leaves the first keystroke paying the 500-800ms cold D3D rebuild,
        // which alone blows the 200ms keypress→pixels budget.
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool ok = true;
        try
        {
            try { _popup.EnsureWarm(); } catch { ok = false; }
            try { _ = System.Windows.Forms.Screen.AllScreens.Length; } catch { }
            try { ShellWindowLocator.Warmup(); } catch { }
            try { SystemFileIcons.Warmup(); } catch { }
            // Global Search's window is built lazily on its first shortcut;
            // paying the XAML/JIT and first list-build bill at idle keeps that
            // first open instant. Warm() is inert while the component is off.
            try { _globalSearch?.Warm(); } catch { }
            // The window in front may already be File Explorer. It will not
            // send a "came to the front" signal for a window that was open
            // before this program started.
            try { ArmForWindowInFront(); } catch { }
        }
        finally
        {
            try
            {
                sw.Stop();
                AppLogger.WarmupDone(sw.ElapsedMilliseconds, ok);
            }
            catch { }
        }
    }

    /// <summary>
    /// System-attention return, on the SystemEvents thread: hop to the
    /// dispatcher (the re-arm touches hooks, WPF windows, and Shell COM; none
    /// of that may run there). Never throws.
    /// </summary>
    private void OnSystemAttention(SystemAttention attention)
    {
        try
        {
            // Background: the re-arm must never jump ahead of a keystroke
            // already queued at Send priority (input always wins).
            _dispatcher.BeginInvoke(
                DispatcherPriority.Background, new Action(() => ResyncAfterSystemAttention(attention)));
        }
        catch { }
    }

    /// <summary>
    /// Re-arms everything Windows can silently take away while the machine
    /// sleeps or the session is locked:
    /// <list type="bullet">
    /// <item>a live session is ended (attention was elsewhere);</item>
    /// <item>the keyboard, mouse, and foreground hooks are re-installed —
    /// Windows removes a low-level hook whose callback misses the system
    /// timeout and the old handle stays non-zero, so nothing else can notice
    /// that typing stopped working;</item>
    /// <item>the popup drops its pre-sleep placement pin and rebuilds the
    /// warm state from the current virtual screen (DPI/monitor may have
    /// changed);</item>
    /// <item>Shell COM and the fast-start Explorer prime are refreshed so the
    /// first keystroke after resume is immediate and bound to the right
    /// folder.</item>
    /// </list>
    /// One <c>hook.reinstalled</c> line per signal. Never throws: a failed
    /// re-arm leaves the app running and the next signal retries.
    /// </summary>
    private void ResyncAfterSystemAttention(SystemAttention attention)
    {
        try
        {
            if (_sessions.IsSessionActive)
                _sessions.ForegroundLost();
        }
        catch { }
        string reason = attention switch
        {
            SystemAttention.Resume => "resume",
            SystemAttention.Unlock => "unlock",
            _ => "display",
        };
        // One try per hook: a refusal on one must never stop the other two
        // from re-arming. Only a fully successful re-arm logs the one
        // hook.reinstalled line; each failure is logged separately.
        bool allReinstalled = true;
        // Keyboard reinstall runs on the listener thread. Restarting it here
        // would move the hook onto this screen thread, which is how a stall
        // makes Windows drop it again.
        try { _listener?.Repair(); }
        catch (Exception ex) { allReinstalled = false; AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
        // Global Search's shortcut hook is the same shape of low-level hook
        // and Windows takes it away on the same events, but nothing else
        // re-arms it — a dead hook means the hotkey (and only the hotkey)
        // silently stops until the next app start. Same best-effort rule.
        try { _repairGlobalShortcut?.Invoke(); }
        catch (Exception ex) { allReinstalled = false; AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
        try { FollowListener(NativeMethods.GetForegroundWindow()); }
        catch (Exception ex) { allReinstalled = false; AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
        try { _mouse.Restart(); }
        catch (Exception ex) { allReinstalled = false; AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
        try { _foreground.Restart(); }
        catch (Exception ex) { allReinstalled = false; AppLogger.HookInstallFailed(AppLogger.ErrorCategory(ex)); }
        if (allReinstalled)
            AppLogger.HookReinstalled(reason);
        try { _popup.RecoverAfterResume(); } catch { }
        // A display, DPI, or resolution change (or resume) can leave the
        // panel pinned to a rect that is now off the work area; look at the
        // window in front again so it re-parks now, not at the next
        // foreground change (audit 17/11/2026, E4).
        try { ObserveFolderPanel(NativeMethods.GetForegroundWindow()); } catch { }
        try { ShellWindowLocator.Warmup(); } catch { }
        try { WarmForExplorer(NativeMethods.GetForegroundWindow()); } catch { }
    }

    /// <summary>
    /// The one folder-panel look for a foreground window: our own windows go
    /// through the own-window rule (only our Browse picker shows the panel),
    /// every other program's through the picker gate. Never throws.
    /// </summary>
    private void ObserveFolderPanel(IntPtr foregroundHwnd)
    {
        try
        {
            if (IsOwnProcessWindow(foregroundHwnd))
                _folderPanel?.ObserveOwnWindow(foregroundHwnd);
            else
                _folderPanel?.Observe(foregroundHwnd);
        }
        catch { }
    }

    /// <summary>
    /// Foreground changed while a session may be active (Alt+Tab, taskbar
    /// switch, Win/Start, dialogs, lock). Ends the session unless the new
    /// foreground root IS our own chrome. GA_ROOT resolution first: the
    /// raw handle is often a child (DirectUIHWND) of the session window.
    /// Clicks anywhere inside the search app never dismiss: our own popup
    /// becoming foreground, the lens settings menu (a separate window
    /// outside the popup rect) taking foreground while open, the Features
    /// readme pop, and the tray menu all belong to the session being used —
    /// not attention loss. Own-chrome is recognized by PROCESS (any
    /// top-level window owned by us), never by the menu-open flags: the old
    /// unconditional <c>IsMenuOpen</c> / tray guards suppressed EVERY
    /// dismissal while a menu was open, so Alt+Tab or click-away with the
    /// lens menu showing stranded the session (the menu auto-closed but the
    /// missed dismissal never re-fired).
    /// </summary>
    private void HandleForeground(IntPtr foregroundHwnd)
    {
        try { FollowListener(foregroundHwnd); }
        catch (Exception ex)
        {
            AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex));
        }
        // Dialog folder-follow runs for EVERY foreground change, session or
        // not — the common case (picker open, no typing anywhere) has no
        // search session at all. Observe-only here; navigation is deferred to
        // ApplicationIdle and re-verified there. Never affects dismissal below.
        try { _dialogFollow.Observe(foregroundHwnd); }
        catch (Exception ex)
        {
            AppLogger.Unexpected("dialog-follow", AppLogger.ErrorCategory(ex));
        }
        // Folder panel follows the same foreground event (observe-only; the
        // panel controller shows/hides its own window). Never affects
        // dismissal below. Disabled (or unwired) is a no-op by contract.
        // Our own windows are never a search surface, but the file picker we
        // open ourselves (Browse on a Global Search page) IS a real Open
        // window: the panel follows it like any other program's, above Global
        // Search and below the picker, and hides when that picker closes and
        // its owner comes back (owner report 2026-11-16).
        ObserveFolderPanel(foregroundHwnd);
        try { WarmForExplorer(foregroundHwnd); } catch { }
        if (!_sessions.IsSessionActive)
            return;
        IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
        // Own chrome foreground is interacting with the search app,
        // never attention leaving it (popup, lens menu, Features pop,
        // tray menu — all our PID).
        if (_popup.IsOwnWindow(root))
            return;
        if (IsOwnProcessWindow(root))
            return;
        if (SessionDismissalPolicy.ShouldDismissOnForeground(
                true, _sessions.SessionHwnd, root)
            && FileWindowInFront(foregroundHwnd) != _sessions.SessionHwnd)
        {
            _sessions.ForegroundLost();
            try { _popup.CloseMenu(); } catch { }
        }
    }

    /// <summary>
    /// The one attention-loss decision for a non-picker dialog: a foreign
    /// dialog ends the session; our own chrome (lens menu, Features card,
    /// Snippets page, own Browse picker) never does. Pinned by the literal
    /// table in <c>AppControllerTests</c>. Never throws.
    /// </summary>
    internal static bool IsAttentionLoss(bool isDialog, bool ownProcess) =>
        isDialog && !ownProcess;

    /// <summary>
    /// True when <paramref name="hwnd"/> (GA_ROOT-resolved inside) belongs
    /// to this process — i.e. our own popup, lens menu, Features pop,
    /// tray menu, settings window, or our own file picker. Used for
    /// dismissal, panel follow, and session start: any such foreground /
    /// click is interacting with the search app, never attention loss, and
    /// our own windows are never a search surface. Zero or unreadable
    /// resolves to false (fail-safe toward closing). Never throws.
    /// </summary>
    private static bool IsOwnProcessWindow(IntPtr hwnd)
    {
        try
        {
            if (hwnd == IntPtr.Zero)
                return false;
            IntPtr root = ExplorerContextService.GetForegroundRoot(hwnd);
            if (root == IntPtr.Zero)
                root = hwnd;
            NativeMethods.GetWindowThreadProcessId(root, out uint pid);
            if (pid == 0)
                return false;
            return pid == (uint)Environment.ProcessId;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// True when the screen point lands on our own chrome (lens menu,
    /// Features pop, tray menu — anything our PID owns). Resolved via
    /// <c>WindowFromPoint</c> + <see cref="IsOwnProcessWindow"/> in physical
    /// pixels (the same space as the mouse hook). Unresolvable reads as
    /// false so the session ends rather than going stale. Never throws.
    /// </summary>
    private static bool IsClickOnOwnChrome(int x, int y)
    {
        try
        {
            IntPtr hwnd = NativeMethods.WindowFromPoint(
                new NativeMethods.POINT { X = x, Y = y });
            if (hwnd == IntPtr.Zero)
                return false;
            return IsOwnProcessWindow(hwnd);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Looks at the window already in front. Used at startup and while the
    /// listener is still off, because a File Explorer that was open before
    /// SwiftLocate started never sends a foreground-change signal.
    /// </summary>
    private void ArmForWindowInFront()
    {
        IntPtr foreground = NativeMethods.GetForegroundWindow();
        try { FollowListener(foreground); }
        catch (Exception ex) { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
        try { WarmForExplorer(foreground); }
        catch (Exception ex) { AppLogger.Unexpected("listener", AppLogger.ErrorCategory(ex)); }
    }

    /// <summary>
    /// The file window the keyboard follows. The window actually in front
    /// when that window is Explorer, a dialog, or our own menu. Otherwise
    /// the Open or Save window that program still has up — the same window
    /// the folder panel follows after a switch back. Zero means stay off.
    /// </summary>
    private IntPtr FileWindowInFront(IntPtr reportedHwnd)
    {
        try
        {
            IntPtr reported = reportedHwnd == IntPtr.Zero
                ? IntPtr.Zero
                : ExplorerContextService.GetForegroundRoot(reportedHwnd);
            IntPtr liveRaw = NativeMethods.GetForegroundWindow();
            IntPtr live = liveRaw == IntPtr.Zero
                ? IntPtr.Zero
                : ExplorerContextService.GetForegroundRoot(liveRaw);
            IntPtr look = FolderPanelForeground.NextLook(reported, live);
            string rootClass = ExplorerContextService.RootClassOf(look);
            bool own = look != IntPtr.Zero && (_popup.IsOwnWindow(look) || IsOwnProcessWindow(look));
            return FileWindowTarget.Resolve(
                look, rootClass, own,
                LiveFolderPanelProbe.IsPickerWindow,
                NativeMethods.GetEnabledPopup);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Arms or drops the keyboard listener for the window now in front, and
    /// re-reads Explorer's folder list when we return to an Explorer window
    /// (including after Explorer itself was restarted).
    /// </summary>
    private void FollowListener(IntPtr foregroundHwnd)
    {
        if (_listener is null)
            return;
        IntPtr target = FileWindowInFront(foregroundHwnd);
        string rootClass = ExplorerContextService.RootClassOf(target);
        bool own = target != IntPtr.Zero && (_popup.IsOwnWindow(target) || IsOwnProcessWindow(target));
        bool want = target != IntPtr.Zero && FileWindowListenerPolicy.ShouldListen(rootClass, own);
        if (want && !_listeningToFileWindow && ExplorerContextClassifier.IsExplorerRootClass(rootClass))
        {
            try { ShellWindowLocator.Warmup(); } catch { }
        }
        _listeningToFileWindow = want;
        _listener.Follow(want ? rootClass : null, want && own);
    }

    /// <summary>True when the window in front is one the listener should own.</summary>
    private bool ListenNow()
    {
        try
        {
            return FileWindowInFront(NativeMethods.GetForegroundWindow()) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Cheap keep-alive: when an Explorer frame is focused and no session
    /// is live, re-arm the off-screen popup so the first letter does not pay
    /// a cold D3D/IPC bill. ALSO primes the fast-start folder cache (200ms
    /// budget): full classification runs here — off any keystroke — so the
    /// next first keystroke can skip its own 150-650ms UIA walk + Shell COM.
    /// No-op while a session, our own chrome, or a non-Explorer window is in
    /// front. Never throws. Deliberately NO host Probe here (owner policy:
    /// checked at startup + on error only) — the one IPC ping per foreground
    /// move was pure repeated cost.
    /// </summary>
    private void WarmForExplorer(IntPtr foregroundHwnd)
    {
        if (_sessions.IsSessionActive)
            return;
        if (_trayMenuOpen || _popup.IsMenuOpen)
            return;
        IntPtr root = ExplorerContextService.GetForegroundRoot(foregroundHwnd);
        if (root == IntPtr.Zero || _popup.IsOwnWindow(root))
            return;
        string rootClass = ExplorerContextService.RootClassOf(root);
        if (!ExplorerContextClassifier.IsExplorerRootClass(rootClass))
            return;
        try { _popup.EnsureWarm(); } catch { }
        try { _explorer.PrimeFromForeground(root); } catch { }
    }

    /// <summary>
    /// Mouse button pressed while a session may be active. LEFT button
    /// outside the popup AND outside our own chrome ends the session (the
    /// click commits attention elsewhere); clicks INSIDE the popup never
    /// reach here (the view reports them as inside, and its own handlers
    /// select/double-click), and clicks on our own chrome (lens settings
    /// menu, Features pop, tray menu — all our PID via <see
    /// cref="IsClickOnOwnChrome"/>) belong to an open session being
    /// configured, so they must not dismiss it. Wheel events never arrive
    /// here — the hook does not dispatch them.
    /// Non-left buttons (right/middle/X) NEVER dismiss: they open context
    /// menus rather than committing focus — notably the tray icon's own
    /// right-click, which must leave the session alone (the button-down lands
    /// before the menu opens, so a menu-open guard alone would be too late).
    /// A foreign context menu still ends the session moments later when it
    /// takes foreground (see HandleForeground); ours is exempted there via
    /// the own-process check. The old unconditional IsMenuOpen / tray guards
    /// suppressed EVERY outside click while a menu was open — the low-level
    /// hook fires before WPF auto-closes the menu, so click-away closed the
    /// menu but the missed dismissal never re-fired and the session stuck.
    /// </summary>
    private void HandleMouseClick(MouseClickEvent e)
    {
        // Snippets Rule 5: any mouse click clears the typed tail — even with
        // no session and no panel keyboard (the mouse gate above stays open
        // while the snippet switch is on so this line is reached). First, so
        // the session-active early return below can never skip it.
        try { _snippets?.NotifyExternalClick(); } catch { }
        // Folder panel owns the keyboard: a click on the panel belongs to
        // it (the search-bar click acquires via the view event); any click
        // elsewhere hands the keyboard back FIRST, then routes as today
        // (so an outside click still ends a search exactly as before).
        if (PanelOwnsKeyboard)
        {
            if (_folderPanel!.ContainsPoint(e.X, e.Y))
                return;
            try { _folderPanel.ReleaseKeyboard(); } catch { }
        }
        if (!_sessions.IsSessionActive)
            return;
        if (e.Button != MouseButton.Left)
            return;
        if (_popup.ContainsPhysicalPoint(e.X, e.Y))
            return;
        // Own-chrome clicks (lens menu picks, tray menu picks, Features
        // reading) belong to the session being used — not attention loss.
        if (IsClickOnOwnChrome(e.X, e.Y))
            return;
        // The file-type box is how the owner changes which files are listed.
        // That click stays inside the search: the list is searched again for
        // the new type. Every other click still closes the search.
        if (_sessions.SessionKind == SearchSessionKind.FilePicker
            && _fileTypeClick(_sessions.SessionHwnd, e.X, e.Y))
        {
            ScheduleFileTypeRefresh();
            return;
        }
        if (SessionDismissalPolicy.ShouldDismissOnClick(true, false))
        {
            _sessions.OutsideClick();
            try { _popup.CloseMenu(); } catch { }
        }
    }

    /// <summary>
    /// Hook-thread swallow predicate (F-006 closure): a session-owned key is
    /// swallowed ONLY while the session's window is still the foreground
    /// root. When a dialog (or any other window) takes foreground, the
    /// dispatcher's dismissal is still queued behind the keystroke — without
    /// this gate the first characters typed into the newly focused window
    /// are eaten. Deliberately fail-open: an unreadable/Zero foreground root
    /// returns false (pass through), so the worst case is Explorer acting on
    /// one native keystroke — exactly the accepted session-start cost — never
    /// a lost key. Runs on the hook thread with the KeyboardHookService
    /// contract intact: only after the pure ownership table already said
    /// "would swallow" (idle keys and non-owned keys do zero window reads),
    /// two O(1) user32 reads, no allocation, no locks, no COM/UIA/logging.
    /// The popup itself never takes foreground (NOACTIVATE), so same-window
    /// typing keeps its keys; other own chrome holding foreground (lens menu,
    /// Features, tray) passes keys through instead of eating them, and the
    /// dispatcher's next classification ends the session exactly as before.
    /// </summary>
    private bool ShouldSwallowOnHookThread(KeyPress press)
    {
        // Lens menu open: unmodified Esc closes the menu only (the
        // dispatcher path below). Swallow it FIRST so neither Explorer nor
        // a file dialog acts on it — a file dialog treats Esc as Cancel and
        // would close. No foreground check: the menu itself (our own PID,
        // separate HWND) owns foreground while open, so a foreground-gated
        // read would fail open toward the dialog. Fail-open like every gate.
        try
        {
            if (!press.Ctrl && !press.Alt && !press.Win
                && press.VirtualKey == FilePickerKeyGate.VkEscape
                && _popup.IsMenuOpen)
                return true;
        }
        catch { }
        // Folder panel owns the keyboard: swallow its keys while the
        // picker's dialog (or the panel itself) is in front, so typing
        // reaches the panel only — never the dialog, never a new search.
        // Precedence over the session rules below; the dispatcher routes
        // panel keys first too. Fail-open like every gate here.
        if (PanelOwnsKeyboard
            && FolderPanelKeyPolicy.DecideOnHook(
                press, true, _folderPanel!.HasQueryText, _folderPanel.EditorOpen)
                != FolderPanelKeyAction.PassThrough
            && ForegroundIsPanelContext())
            return true;
        // Esc closes an Open or Save window. Swallow it while that search is
        // the foreground window, even if focus has moved to the file-name box.
        // The kind check is first so idle keys and Explorer Esc do no window read.
        if (FilePickerKeyGate.IsPickerEscape(_sessions.IsSessionActive, _sessions.SessionKind, press)
            && ForegroundIsSession())
            return true;
        if (KeyOwnershipPolicy.Decide(press, _sessions.IsSessionActive) != KeyOwnership.SessionOwned)
            return false;
        // File-name box, address bar, and buttons must receive the key.
        // Win32 focus only — no UI Automation on the hook thread.
        if (_sessions.SessionKind == SearchSessionKind.FilePicker
            && !FilePickerProbe.FocusIsItemsView(_sessions.SessionHwnd))
            return false;
        return ForegroundIsSession();
    }

    /// <summary>
    /// True when the session window is the foreground root, or an Open/Save
    /// search is still the enabled popup of that root. Fail-open (false)
    /// when the root cannot be read. A few user32 reads, no COM.
    /// </summary>
    private bool ForegroundIsSession()
    {
        // Read the HWND only AFTER the volatile active flag: StartSessionAsync
        // publishes the handle before setting active, CancelSession clears
        // active before the handle — a true read always pairs with the
        // session's own handle (see SearchOrchestrator field ordering).
        IntPtr session = _sessions.SessionHwnd;
        IntPtr foregroundRoot;
        try
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            foregroundRoot = foreground == IntPtr.Zero
                ? IntPtr.Zero
                : NativeMethods.GetRootWindow(foreground);
        }
        catch
        {
            foregroundRoot = IntPtr.Zero;
        }
        return SessionDismissalPolicy.IsForegroundOnSession(session, foregroundRoot)
            || FilePickerRemains(foregroundRoot);
    }

    /// <summary>
    /// True when an Open or Save search is still the enabled popup of the
    /// program in front. The compare is <see cref="FileWindowTarget.IsEnabledPopup"/>
    /// (one user32 read, no dialog walk) because this runs on the hook thread.
    /// </summary>
    private bool FilePickerRemains(IntPtr foregroundRoot)
    {
        if (_sessions.SessionKind != SearchSessionKind.FilePicker)
            return false;
        return FileWindowTarget.IsEnabledPopup(
            foregroundRoot, _sessions.SessionHwnd, NativeMethods.GetEnabledPopup);
    }

    /// <summary>
    /// True while the folder panel owns the keyboard (search-bar click with
    /// the feature on). Null-safe: an unwired panel never owns anything —
    /// the off-mode proof reads through this single property.
    /// </summary>
    private bool PanelOwnsKeyboard
    {
        get
        {
            try { return _folderPanel is not null && _folderPanel.OwnsKeyboard; }
            catch { return false; }
        }
    }

    /// <summary>
    /// True when the panel's dialog (or the panel window itself) is the
    /// foreground root. Fail-open (false) when unreadable. Two user32 reads,
    /// no COM — same shape as <see cref="ForegroundIsSession"/>.
    /// </summary>
    private bool ForegroundIsPanelContext()
    {
        IntPtr foregroundRoot;
        try
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            foregroundRoot = foreground == IntPtr.Zero
                ? IntPtr.Zero
                : NativeMethods.GetRootWindow(foreground);
        }
        catch
        {
            foregroundRoot = IntPtr.Zero;
        }
        try { return _folderPanel is not null && _folderPanel.IsPanelContext(foregroundRoot); }
        catch { return false; }
    }

    /// <summary>
    /// Closes the search. For an Open or Save search, puts the keyboard back
    /// on the file list so the file that was showing keeps focus. Does not
    /// change which file is selected and does not close the dialog.
    /// </summary>
    private void EndSearchOnEscape(long hookTimestamp)
    {
        bool picker = _sessions.SessionKind == SearchSessionKind.FilePicker;
        IntPtr hwnd = _sessions.SessionHwnd;
        _sessions.Escape(hookTimestamp);
        if (!picker || hwnd == IntPtr.Zero)
            return;
        try { _dialogNavigator.FocusItemsView(hwnd); } catch { }
    }

    /// <summary>
    /// Executes one folder-panel key action. Returns true when the key was
    /// consumed; false only for <see cref="FolderPanelKeyAction.Release"/>,
    /// which hands the keyboard back and lets the key route as it does
    /// everywhere else. The panel owns the keyboard only after a search-bar
    /// click, and every action here is that panel's own — nothing reaches
    /// Explorer or the dialog while this returns true. Never throws.
    /// </summary>
    private bool ApplyPanelKey(FolderPanelKeyAction action, bool shift)
    {
        if (_folderPanel is null)
            return false;
        switch (action)
        {
            case FolderPanelKeyAction.MoveUp:
                _folderPanel.MoveHighlight(-1);
                return true;
            case FolderPanelKeyAction.MoveDown:
                _folderPanel.MoveHighlight(1);
                return true;
            case FolderPanelKeyAction.Confirm:
                _folderPanel.ConfirmSelection();
                return true;
            case FolderPanelKeyAction.ClearText:
                _folderPanel.ClearQuery();
                return true;
            case FolderPanelKeyAction.CancelEditor:
                _folderPanel.CancelFavouriteEditor();
                return true;
            case FolderPanelKeyAction.BackspaceQuery:
                _folderPanel.BackspaceQuery();
                return true;
            case FolderPanelKeyAction.DeleteChar:
                _folderPanel.DeleteChar();
                return true;
            case FolderPanelKeyAction.MoveLeft:
                _folderPanel.MoveCaret(TextCaretMove.Left, shift);
                return true;
            case FolderPanelKeyAction.MoveRight:
                _folderPanel.MoveCaret(TextCaretMove.Right, shift);
                return true;
            case FolderPanelKeyAction.MoveHome:
                _folderPanel.MoveCaret(TextCaretMove.Home, shift);
                return true;
            case FolderPanelKeyAction.MoveEnd:
                _folderPanel.MoveCaret(TextCaretMove.End, shift);
                return true;
            case FolderPanelKeyAction.MoveWordLeft:
                _folderPanel.MoveCaret(TextCaretMove.WordLeft, shift);
                return true;
            case FolderPanelKeyAction.MoveWordRight:
                _folderPanel.MoveCaret(TextCaretMove.WordRight, shift);
                return true;
            case FolderPanelKeyAction.SelectAll:
                _folderPanel.SelectAll();
                return true;
            case FolderPanelKeyAction.DeleteWordBackward:
                _folderPanel.DeleteWord(forward: false);
                return true;
            case FolderPanelKeyAction.DeleteWordForward:
                _folderPanel.DeleteWord(forward: true);
                return true;
            case FolderPanelKeyAction.EditorBackspace:
                _folderPanel.BackspaceFavouriteEditor();
                return true;
            case FolderPanelKeyAction.EditorClearAll:
                _folderPanel.ClearFavouriteEditor();
                return true;
            case FolderPanelKeyAction.PasteFromClipboard:
                _folderPanel.PasteClipboardIntoEditor();
                return true;
            case FolderPanelKeyAction.Release:
                try { _folderPanel.ReleaseKeyboard(); } catch { }
                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// Dispatcher entry for one hook key. Runs on a bare <c>BeginInvoke</c>
    /// callback, so an escaping exception reaches the app-level handler and
    /// takes the whole process down mid-typing (observed 2026-11-14:
    /// IndexOutOfRangeException on a plain keypress in a file list, no
    /// <c>app.shutdown</c> line — the app simply vanished). One bad key must
    /// never cost the owner the session: log the category and swallow, exactly
    /// like every other background path. Never throws.
    /// </summary>
    private void HandleKeyGuarded(KeyboardEvent e)
    {
        try
        {
            HandleKey(e);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("key-dispatch", AppLogger.ErrorCategory(ex));
        }
    }

    private void HandleKey(KeyboardEvent e)
    {
        // Hook-thread press stamp (0 = unknown/synthetic): threaded into
        // session start/end below so log.md carries keypress→pixels latency.
        // session.start→popup.show alone understates perceived show/hide by
        // omitting hook→dispatch wait, classification, ShowFor, and the async
        // first frame — the user-measured ~1s lives in those gaps.
        long hookTimestamp = e.HookTimestamp;
        // Queue-wait split (Debug): keypress→HandleKey-entry, so the head
        // divides into dispatcher wait (here) vs classification (keyMs on
        // session.start). Only with a real hook stamp — synthetic/test keys
        // carry 0 and stay silent.
        if (hookTimestamp > 0)
            AppLogger.KeyDispatchWait(AppLogger.KeyMs(hookTimestamp));
        // LENS-MENU ESC (menu-first, standard menu behavior): an unmodified
        // Esc while the lens menu is open closes the menu ONLY — the search
        // session, the panel filter (text + keyboard ownership), and the file
        // dialog all stay exactly as they are. Ahead of the panel path (so a
        // filter with text is kept, not cleared) and ahead of the Esc fast
        // path below (so the session survives). The hook already swallowed
        // this key, which is also why the native menu never saw it: closing
        // here is the single close path, never a double. Never throws.
        if (e.IsEscape && !e.Ctrl && !e.Alt && !e.Win)
        {
            bool menuOpen = false;
            try { menuOpen = _popup.IsMenuOpen; } catch { }
            if (menuOpen)
            {
                try { _popup.CloseMenu(); } catch { }
                return;
            }
        }
        // FOLDER-PANEL PATH (precedence over every session rule below): the
        // panel owns the keyboard only after a search-bar click. Consumed
        // keys go to the panel and reach nothing else; Release (Esc on empty
        // text) hands the keyboard back and STILL routes the key as today;
        // anything else falls through untouched. No-op while disabled (the
        // property reads false for an unwired panel). Translate is sampled
        // ONLY when the key could be a panel character (never for Esc/arrows/
        // Enter/ignored keys — ToUnicode disturbs dead-key state, same rule
        // as the session fast path's own single sample); a fall-through
        // reuses that one sample below, never a second.
        (char? Character, bool IsPrintable, bool IsModified)? translated = null;
        if (PanelOwnsKeyboard)
        {
            FolderPanelKeyAction? keyed = FolderPanelKeyPolicy.DecideWithoutText(
                true, _folderPanel!.HasQueryText, e, _folderPanel.EditorOpen);
            if (keyed.HasValue)
            {
                if (ApplyPanelKey(keyed.Value, e.Shift))
                    return;
                // Only Release falls through (it hands the keyboard back and
                // the key still routes as today).
            }
            else
            {
                translated = e.Translate();
                if (FolderPanelKeyPolicy.DecideChar(translated.Value)
                    == FolderPanelKeyAction.AppendChar
                    && translated.Value.Character.HasValue)
                {
                    _folderPanel.AppendChar(translated.Value.Character.Value);
                    return;
                }
            }
        }
        // ESC FAST PATH (hide budget): an unmodified Esc with a live session
        // ends it with ZERO verification — no ToUnicode, no policy routing,
        // no UIA focus read, no Shell COM. Dismissal is correct wherever
        // focus sits (a switched window means the session must die anyway),
        // and the old route paid the 250ms-TTL UIA focus read on EVERY Esc —
        // 400-890ms log-proven Esc→hidden while the queue wait was ~2ms.
        // Modified Esc (Ctrl/Alt/Win at PRESS time) is untouched: it falls
        // through to the normal path exactly as before, preserving Start-menu
        // and window-cycling behavior. Idle Esc is a silent no-op inside.
        if (_sessions.IsSessionActive && e.IsEscape && !e.Ctrl && !e.Alt && !e.Win)
        {
            EndSearchOnEscape(hookTimestamp);
            return;
        }
        // Fast path: active session + handled (non-Ignore) key + window
        // triple still bound → reuse the folder snapshot, skipping the
        // UIA ancestor-walk + Shell-COM folder resolution that costs 100s
        // of ms on EVERY keystroke. This is what makes the popup appear
        // instantly while typing. ANY doubt (window switched, folder
        // navigated, focus left the file list, capture failed) falls
        // through to the slow verified path below — the fast path can only
        // skip work, never change a decision.
        // NOTE: Translate (ToUnicode) runs ONLY here and on the FileList
        // slow path — never for idle/background keystrokes. ToUnicode can
        // disturb dead-key state, so calling it for keys we will ignore
        // (e.g. typing in Notepad) would be a real regression. A panel
        // fall-through above already sampled once; reuse it (never sample
        // twice for one press).
        if (_sessions.IsSessionActive)
        {
            translated ??= e.Translate();
            var fast = KeyDispatchPolicy.Decide(true, e, translated.Value, _sessions.SessionKind);
            // Captured once: the continuity triple for the verify below AND
            // the session binding if this key starts/continues work (one UIA
            // read instead of two).
            var bindingNow = _explorer.CaptureWindowBinding();
            // HWND pre-check first (hang guard 2026-09-12): two Win32 reads.
            // A window switch skips CaptureWindowBinding's UIA read entirely
            // and falls to the slow verified path below; same-window bursts
            // reuse the focus-class read inside the capture (250ms TTL).
            IntPtr foregroundRoot = ExplorerContextService.GetForegroundRoot(
                NativeMethods.GetForegroundWindow());
            if (fast.Intent != KeyIntent.Ignore &&
                (ExplorerContextService.IsSameWindow(_sessions.SessionHwnd, foregroundRoot)
                    || FilePickerRemains(foregroundRoot)) &&
                _sessions.IsBoundToWindow(bindingNow) &&
                _sessions.FolderBinding is string boundFolder &&
                PickerFastPathStillValid())
            {
                ExecuteDecision(fast, _sessions.SessionHwnd, boundFolder, hookTimestamp, bindingNow);
                return;
            }
        }

        // SLOW VERIFIED PATH — fail-safe gate: intercept ONLY in a confident
        // FileList context. Any other state dismisses an active session and
        // passes the key through untouched (the hook passes everything
        // except session-owned keys).
        // PRIMED FAST START first (200ms budget): the foreground watcher
        // already paid full classification (UIA walk + Shell COM, 150-650ms
        // log-proven) off the keystroke path. Hit reuses it on three fresh
        // cheap reads; miss falls through to the full verify below. Either
        // way hwnd/folder/binding are freshly established here, never older
        // than this keystroke.
        IntPtr hwnd;
        string folder;
        SessionWindowBinding binding;
        string dialogFingerprint = string.Empty;
        bool filePicker = TryReadFilePicker(out hwnd, out folder, out binding, out dialogFingerprint, out bool isDialog);
        if (!filePicker && isDialog)
        {
            // Our own chrome (lens menu, Features card, Snippets page, or the
            // Browse picker we opened) is not attention loss. A key pressed
            // there must not end the live session; a foreign dialog still does.
            if (IsAttentionLoss(isDialog: true,
                    ownProcess: IsOwnProcessWindow(NativeMethods.GetForegroundWindow())))
            {
                _sessions.ContextLost();
            }
            return;
        }
        if (!filePicker && !_explorer.TryGetPrimedFileList(out hwnd, out folder, out binding))
        {
            if (_explorer.ClassifyActiveContext(out hwnd, out folder) != ExplorerContextKind.FileList)
            {
                _sessions.ContextLost();
                return;
            }
            binding = _explorer.CaptureWindowBinding();
        }
        // Folder visit for dialog folder-follow (covers Ctrl+S-style flows
        // where the dialog opens without an Explorer foreground event in
        // between). A dialog's own folder must not be recorded as the last
        // Explorer folder. The per-keystroke fast path above skips this.
        if (!filePicker)
            _dialogSync.NoteExplorerFolder(folder);

        // TDD §6: a session is bound to one HWND + folder snapshot. A
        // keystroke classified FileList in a DIFFERENT window/folder ends the
        // old session (context) so it cannot keep searching the old folder;
        // a printable below then rebinds by starting a fresh session in the
        // new context (INACTIVE/rebind). Previously the old binding was kept
        // silently — the session searched a folder the user had left.
        if (_sessions.IsSessionActive && !_sessions.IsBoundTo(hwnd, folder))
            _sessions.ContextLost();
        else if (filePicker)
            _sessions.NoteDialogFingerprint(dialogFingerprint);

        // Routing table lives in ONE pure place (KeyDispatchPolicy,
        // unit-tested): this adapter only executes the decided intent.
        // Translate stays here on the dispatcher (never on the hook thread),
        // and only on the FileList path, exactly as before. Reuses the
        // single Translate from the fast path when present: one ToUnicode
        // per keystroke (a second call would re-sample live modifiers AND
        // risk double-consuming dead-key state for the same press). The
        // sample stays valid across ContextLost above — it describes the
        // keystroke, not the session.
        var sample = translated ?? e.Translate();
        var decision = KeyDispatchPolicy.Decide(
            _sessions.IsSessionActive, e, sample,
            filePicker ? SearchSessionKind.FilePicker : SearchSessionKind.Explorer);
        // Attribution for "typed but nothing showed" (Debug): every Ignore
        // that reaches this terminal point logs WHY — reason token plus
        // session state, never the key. The fast path above only executes
        // non-Ignore decisions, so this single site sees them all.
        if (decision.Intent == KeyIntent.Ignore)
            AppLogger.KeyIgnored(
                KeyDispatchPolicy.IgnoreReason(e, sample),
                _sessions.IsSessionActive ? "active" : "idle");
        ExecuteDecision(
            decision, hwnd, folder, hookTimestamp, binding,
            filePicker ? SearchSessionKind.FilePicker : SearchSessionKind.Explorer,
            dialogFingerprint);
    }

    /// <summary>
    /// File-picker fast path stays on the snapped folder only while Win32
    /// focus is still the file list and the address line has not changed.
    /// Any doubt falls through to a fresh read.
    /// </summary>
    private bool PickerFastPathStillValid()
    {
        if (_sessions.SessionKind != SearchSessionKind.FilePicker)
            return true;
        if (!FilePickerProbe.FocusIsItemsView(_sessions.SessionHwnd))
            return false;
        string now = _dialogNavigator.ReadAddressFingerprint(_sessions.SessionHwnd);
        return now.Length != 0
            && now != "none"
            && string.Equals(now, _sessions.DialogFingerprint, StringComparison.Ordinal);
    }

    /// <summary>
    /// Eligible Open/Save file list, or not a dialog. <paramref name="isDialog"/>
    /// is true for every #32770 so a file-name box does not fall through into
    /// Explorer classification. Never throws.
    /// </summary>
    private bool TryReadFilePicker(
        out IntPtr hwnd, out string folder, out SessionWindowBinding binding,
        out string fingerprint, out bool isDialog)
    {
        hwnd = IntPtr.Zero;
        folder = string.Empty;
        binding = default;
        fingerprint = string.Empty;
        isDialog = false;
        try
        {
            // Our own windows are never a search surface — notably our own
            // file picker (Browse from a list): typing there stays native,
            // and no session, popup, or panel follow can hijack it. Marked
            // as a dialog so the keystroke never falls through into Explorer
            // classification either. Never throws.
            if (IsOwnProcessWindow(NativeMethods.GetForegroundWindow()))
            {
                isDialog = true;
                return false;
            }
            IntPtr root = FileWindowInFront(NativeMethods.GetForegroundWindow());
            if (root == IntPtr.Zero)
                return false;
            var cls = new StringBuilder(64);
            if (NativeMethods.GetClassName(root, cls, cls.Capacity) <= 0
                || !ExplorerContextClassifier.IsDialogRootClass(cls.ToString()))
                return false;
            isDialog = true;
            FilePickerFacts facts = FilePickerProbe.Observe(root);
            string? skip = FilePickerEligibility.Explain(facts);
            if (skip is not null)
            {
                // Never silent: the popup failing to appear while the folder
                // panel is showing was unattributable (owner report
                // 2026-11-14). The gate word + focused control are OS
                // metadata only — no title, no path.
                AppLogger.FilePickerSkipped(skip, facts.FocusClass, facts.FocusControlId);
                return false;
            }
            folder = FilePickerFolder.TryRead(root);
            if (folder.Length == 0)
            {
                AppLogger.FilePickerSkipped(
                    FilePickerSkipReasons.Folder, facts.FocusClass, facts.FocusControlId);
                return false;
            }
            hwnd = root;
            var title = new StringBuilder(512);
            string titleText = NativeMethods.GetWindowText(root, title, title.Capacity) > 0
                ? title.ToString()
                : string.Empty;
            binding = new SessionWindowBinding(root, titleText, facts.FocusClass ?? string.Empty);
            // Continuity hint, never a gate: a band shape that cannot be
            // fingerprinted used to refuse the session outright, so the panel
            // showed while typing in the list did nothing. Empty makes the
            // fast path re-resolve the folder every keystroke instead.
            fingerprint = FilePickerEligibility.ContinuityFingerprint(
                _dialogNavigator.ReadAddressFingerprint(root));
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Executes one routing decision. Shared by the fast path (bound HWND +
    /// folder snapshot, no reclassification) and the slow path (freshly
    /// classified HWND + folder). Session start additionally captures the
    /// window triple that later fast paths must match.
    /// <paramref name="hookTimestamp"/> is the press-time hook stamp, passed
    /// to session start/end for keypress→pixels log timing (0 = unknown).
    /// <paramref name="binding"/> is the continuity triple captured for this
    /// keystroke (primed or fresh) — passed in so session start never pays a
    /// second UIA read on the critical path.
    /// </summary>
    private void ExecuteDecision(
        KeyDecision decision, IntPtr hwnd, string folder, long hookTimestamp, SessionWindowBinding binding,
        SearchSessionKind kind = SearchSessionKind.Explorer, string? dialogFingerprint = null)
    {
        switch (decision.Intent)
        {
            // Session consumes UNMODIFIED Esc only: modified Esc (Ctrl+Esc Start
            // menu, Alt+Esc window cycling) keeps native behavior and the session
            // ignores it (the context gate ends the session on the next key).
            // Escape() is a silent no-op when idle, so idle Esc routes here too.
            case KeyIntent.Escape:
                EndSearchOnEscape(hookTimestamp);
                return;

            // IsSessionActive exactly tracks popup visibility (sole show path =
            // StartSessionAsync, sole hide path = CancelSession).
            case KeyIntent.StartSession:
                // Fire-and-forget: failures surface on the popup + logs inside.
                // Captures the window triple so later fast paths can verify
                // the session is still in the same window/folder/focus.
                _ = _sessions.StartSessionAsync(
                    hwnd, folder, decision.Character, binding, hookTimestamp, kind, dialogFingerprint);
                return;

            // Session consumes UNMODIFIED Backspace only (BRD FR-011: edit the
            // query; the session NEVER ends from Backspace — an emptied query
            // parks in "Type to search" and typing resumes). The hook
            // swallows it while a session is active so Explorer cannot
            // navigate to the parent folder mid-session (folder-snapshot
            // divergence). Modified Backspace keeps native behavior and the
            // session ignores it — EXCEPT exact Ctrl+Backspace, which routes
            // to DeleteWord (word-wise deletion) below.
            case KeyIntent.Backspace:
                _ = _sessions.BackspaceAsync();
                return;

            // Session consumes UNMODIFIED Enter only (ENTER-001: open the
            // selection immediately; the hook swallows it so Explorer does not
            // also natively activate the focused item). Modified Enter (Alt+Enter
            // Properties, Ctrl+Enter, …) keeps native behavior untouched.
            case KeyIntent.ActivateSelected:
                _sessions.ActivateSelected();
                return;

            // Unmodified Up/Down move OUR selection (TDD ACTIVE/selection-changed).
            // The hook swallows them while a session is active so Explorer's
            // native focus stops fighting the popup's selection (the reported
            // "two selectors" bug). Modified Up/Down (notably Alt+Up
            // parent-nav) keep native behavior and are ignored.
            case KeyIntent.MoveSelection:
                _sessions.MoveSelection(decision.MoveDelta);
                return;

            // Unmodified Home/End while active: jump to the first/last of
            // OUR results (the hook swallows them so Explorer's native focus
            // cannot slam to the first/last file). Modified/idle variants
            // route to Ignore (native behavior preserved).
            case KeyIntent.SelectFirst:
                _sessions.SelectFirst();
                return;

            case KeyIntent.SelectLast:
                _sessions.SelectLast();
                return;

            case KeyIntent.MoveCaret:
                if (Enum.IsDefined(typeof(TextCaretMove), decision.MoveDelta))
                    _sessions.MoveCaret((TextCaretMove)decision.MoveDelta, decision.Extend);
                return;

            // Open/Save (FilePicker) sessions only: Delete edits the query
            // text like a text box (there is no file to delete from a picker).
            // An Explorer session routes plain Delete to DeleteSelected below
            // (FR-011b).
            case KeyIntent.DeleteChar:
                _ = _sessions.DeleteCharAsync();
                return;

            // Exact Ctrl+A while active: select the query text (the hook
            // swallows it so Explorer cannot mass-select files underneath).
            // Idle Ctrl+A routes to Ignore (native select-all preserved).
            case KeyIntent.SelectQuery:
                _sessions.SelectQuery();
                return;

            // Unmodified Left/Right while active: collapse an active
            // query selection, else silent no-op (the hook swallows them so
            // Explorer's native focus/selection cannot fight the popup).
            // Delete is NOT here: it deletes the highlighted FILE
            // (DeleteSelected below) — never query text.
            case KeyIntent.ClearQuerySelection:
                _sessions.ClearQuerySelection();
                return;

            // Unmodified Delete (Shift+Delete = permanent) in an Explorer
            // session: native-equivalent Shell delete of the popup's
            // highlighted file or folder (the hook swallows it for timing
            // control so the ~80ms mirror lag can never steer it onto the
            // wrong file). The session closes FIRST so the Shell confirm
            // dialog takes focus. A picker session routes to DeleteChar
            // instead; the kind guard below stays as belt-and-braces for a
            // destructive action. Ctrl+Delete is NOT here: native no-op.
            case KeyIntent.DeleteSelected:
                if (_sessions.SessionKind == SearchSessionKind.FilePicker)
                    return;
                _ = _sessions.DeleteSelectedAsync(decision.Permanent);
                return;

            // Exact Ctrl+Backspace while active: word-wise backward query
            // deletion (the hook swallows it). Ctrl+Delete is NOT owned.
            case KeyIntent.DeleteWord:
                _ = _sessions.DeleteWordAsync(decision.MoveDelta);
                return;

            case KeyIntent.AppendQuery:
                _ = _sessions.AppendQueryAsync(decision.Character);
                return;
        }
    }

    private void ActivateResult(SearchResult result)
    {
        // ENTER = open immediately (ENTER-001 fixed). Folders navigate the
        // existing session window (TDD §13); files open via ShellExecute;
        // explorer.exe /select is strictly the last resort. Stale results
        // (path vanished) never launch anything. The session always ends.
        // Diagnostics carry the session ID (no paths/names — bools + enums).
        // Only the popup's CURRENT contents can reach here: stale lists are
        // never delivered to the popup (orchestrator guards), so Enter can
        // only ever activate the latest rendered results.
        var sessionId = _sessions.ActiveSessionId;
        var hwnd = _sessions.SessionHwnd;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        bool placeFinishesTheSession = false;
        try
        {
            bool exists = result.IsFolder
                ? Directory.Exists(result.FullPath)
                : File.Exists(result.FullPath);
            var primary = ActivationPolicy.Primary(
                result.IsFolder, hwnd != IntPtr.Zero, _sessions.SessionKind);
            if (primary == ActivationAction.PlaceInDialog)
            {
                // Keep the session until the write finishes so Quick Switch
                // does not steer this dialog out from under the choice.
                placeFinishesTheSession = BeginPlace(sessionId, hwnd, result, exists);
                return;
            }
            AppLogger.ActivationDecision(sessionId, primary.ToString(), result.IsFolder, exists);
            if (!exists)
                return;

            if (primary == ActivationAction.NavigateInExistingWindow
                && ExplorerSelectionService.TryNavigateExistingWindow(hwnd, result.FullPath))
            {
                AppLogger.ActivationSuccess(sessionId, primary.ToString(), sw.ElapsedMilliseconds);
                return;
            }

            string actionTaken = ActivationAction.OpenWithShell.ToString();
            try
            {
                ExplorerSelectionService.OpenPath(result.FullPath);
                AppLogger.ActivationSuccess(sessionId, actionTaken, sw.ElapsedMilliseconds);
                return;
            }
            catch (Exception ex)
            {
                // Fall through to the policy's last resort.
                actionTaken = ActivationPolicy.Fallback().ToString();
                AppLogger.ActivationFallback(sessionId, actionTaken, AppLogger.ErrorCategory(ex));
            }

            if (ActivationPolicy.Fallback() == ActivationAction.RevealWithSelect)
            {
                try
                {
                    ExplorerSelectionService.SelectInExplorer(hwnd, result.FullPath);
                    AppLogger.ActivationSuccess(sessionId, actionTaken, sw.ElapsedMilliseconds);
                }
                catch (Exception ex)
                {
                    // Last resort refused too (file vanished after the
                    // exists check, Explorer busy/closed). Fail soft: the
                    // failure is fully logged with its error category, and
                    // the finally below still ends the session. Rethrowing
                    // here would escape to the dispatcher and kill the tray
                    // app on one keystroke (Store policy 10.4.2).
                    AppLogger.ActivationFailed(sessionId, actionTaken, AppLogger.ErrorCategory(ex));
                }
            }
        }
        finally
        {
            if (!placeFinishesTheSession)
                _sessions.CancelSession(SessionEndReasons.Activated);
        }
    }

    /// <summary>
    /// File-picker Enter. True when a background write will end the session
    /// after it finishes. False ends the session immediately and writes nothing.
    /// Never calls <see cref="ExplorerSelectionService.OpenPath"/>.
    /// </summary>
    private bool BeginPlace(long sessionId, IntPtr hwnd, SearchResult result, bool exists)
    {
        string action = ActivationAction.PlaceInDialog.ToString();
        AppLogger.ActivationDecision(sessionId, action, result.IsFolder, exists);
        if (!exists || hwnd == IntPtr.Zero)
        {
            AppLogger.ActivationFailed(sessionId, action, "missing");
            return false;
        }
        if (!_dialogNavigator.TryReserve(hwnd))
        {
            AppLogger.ActivationFailed(sessionId, action, "busy");
            return false;
        }
        string path = result.FullPath;
        bool folder = result.IsFolder;
        try
        {
            _ = Task.Run(() =>
            {
                var placeSw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    bool ok = _dialogNavigator.TryPlaceReserved(hwnd, path, folder);
                    if (ok)
                        AppLogger.ActivationSuccess(sessionId, action, placeSw.ElapsedMilliseconds);
                    else
                        AppLogger.ActivationFailed(sessionId, action, "refused");
                }
                catch (Exception ex)
                {
                    try { _dialogNavigator.ReleasePlace(hwnd); } catch { }
                    AppLogger.ActivationFailed(sessionId, action, AppLogger.ErrorCategory(ex));
                }
                finally
                {
                    try
                    {
                        _dispatcher.BeginInvoke(() =>
                        {
                            // Only the search that pressed Enter. A newer
                            // search on this same dialog must stay open.
                            if (_sessions.IsSessionActive
                                && _sessions.ActiveSessionId == sessionId
                                && _sessions.SessionHwnd == hwnd)
                                _sessions.CancelSession(SessionEndReasons.PickerEnter);
                        });
                    }
                    catch { }
                }
            });
            return true;
        }
        catch
        {
            _dialogNavigator.ReleasePlace(hwnd);
            AppLogger.ActivationFailed(sessionId, action, "refused");
            return false;
        }
    }

    /// <summary>
    /// The drop-down selection lands after this click. One short wait, then
    /// re-read the box. A second click restarts the wait.
    /// </summary>
    private void ScheduleFileTypeRefresh()
    {
        if (_fileTypeTimer is null)
        {
            _fileTypeTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(280),
            };
            _fileTypeTimer.Tick += (_, _) =>
            {
                _fileTypeTimer.Stop();
                try
                {
                    _ = _sessions.RefreshFileTypeAsync();
                }
                catch (Exception ex)
                {
                    AppLogger.Unexpected("file-type", AppLogger.ErrorCategory(ex));
                }
            };
        }
        _fileTypeTimer.Stop();
        _fileTypeTimer.Start();
    }

    public void Dispose()
    {
        try { _fileTypeTimer?.Stop(); } catch { }
        try { _folderPanel?.SetEnabled(false); } catch { }
        foreach (IDisposable owned in _extraDisposables)
        {
            try { owned.Dispose(); } catch { }
        }
        _sessions.Dispose();
        _power.Dispose();
        try { _listener?.Dispose(); } catch { }
        _keyboard.Dispose();
        _mouse.Dispose();
        _foreground.Dispose();
        AppLogger.HookRemoved();
        _popup.Close();
        _tray.Visible = false;
        _tray.Dispose();
        if (_ownsTrayIcon)
        {
            try { _trayIcon.Dispose(); } catch { }
        }
    }
}
