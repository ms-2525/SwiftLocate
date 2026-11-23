using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
// UseWindowsForms is on for the tray icon, which exposes WinForms' Brush,
// Brushes, Cursors, Orientation and KeyEventArgs to this file. This window is
// pure WPF: pin every WPF type it draws with.
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Path = System.Windows.Shapes.Path;
using TextBox = System.Windows.Controls.TextBox;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Global Search window (owner-approved prototype 2026-11-11): a
/// centred Raycast-style list over any app. Renders state and dispatches
/// intents only — filtering, selection, the quiet wait and persistence live in
/// <see cref="GlobalSearchController"/>; placement math in
/// <see cref="PopupPlacement"/>. Never throws out of a handed event.
/// </summary>
public partial class GlobalSearchWindow : Window, IGlobalSearchView
{
    // Long enough to outlast the open handover's deactivate blip (a live log
    // showed 0.4 ms), short enough that a real click-away still closes
    // promptly.
    private const int DeactivateSettleMs = 200;

    // Timer intervals, not motion: the icon-apply tick batches finished shell
    // lookups, and the foreground watchdog polls for a missed deactivate.
    private const double IconApplyTickMs = 20;
    private const double FocusWatchMs = 250;

    // Row/header glyphs parsed once (per-keystroke Geometry.Parse showed up
    // as typing lag in the folder panel — same fix here).
    private static readonly Geometry FolderGeometry =
        Freeze("M2,5.2c0-1 .8-1.8 1.8-1.8h4.4l1.9,2h7.9c1,0 1.8,.8 1.8,1.8v7.6c0,1 -.8,1.8 -1.8,1.8H3.8c-1,0 -1.8,-.8 -1.8,-1.8V5.2Z");
    private static readonly Geometry FileGeometry =
        Freeze("M3,1h6l4,4v10.5c0,.3-.2,.5-.5,.5h-9c-.3,0-.5-.2-.5-.5V1.5c0-.3,.2-.5,.5-.5Z");
    private static readonly Geometry UpGeometry = Freeze("M1,6.5 L5,2.5 L9,6.5");
    private static readonly Geometry DownGeometry = Freeze("M1,1.5 L5,5.5 L9,1.5");
    private static readonly Geometry RemoveGeometry = Freeze("M1.5,1.5 L8.5,8.5 M8.5,1.5 L1.5,8.5");
    // The hidden-row mark: a CLOSED eye — the almond outline with a slash
    // through it (owner request 2026-11-23). An open eye reads as "visible",
    // which is the opposite of what the row is, and a bare text label would
    // compete with the name. Drawn in MutedText at the icon column's size so
    // it sits as metadata, not an alert.
    private static readonly Geometry ClosedEyeGeometry = Freeze(
        "M1.6,8c1.6-2.5 3.8-3.9 6.4-3.9s4.8 1.4 6.4 3.9c-1.6 2.5-3.8 3.9-6.4 3.9S3.2 10.5 1.6 8Z "
        + "M3.4,12.6 L12.6,3.4");
    // Reset = an open circular arrow, swept clockwise with the arrowhead on
    // the open end at the top right (the usual refresh/reset read). The
    // previous 9px arc closed almost to a full ring and its arrowhead
    // collapsed into the stroke at that size, so it read as a plain circle
    // with a nick (owner 2026-11-14). The ~70-degree gap and a head that
    // stands clear of the ring are the two features that carry the meaning;
    // both need the 12px box, so the call site passes glyphSize: 12.
    private static readonly Geometry ResetGeometry = Freeze(
        "M10.09,7.33 A4.3,4.3 0 1 1 8.15,2.28 M7.33,0.24 L8.15,2.28 L5.97,2.58");
    // The gear button's own outline, reused by the command row so a typed
    // command word reads as "opens a setting, not a folder"
    // (docs/Search-Commands-Logic.md rule 4).
    private static readonly Geometry GearGeometry = Freeze(
        "M 12.2,5.5 A 5.8,5.8 0 0,1 12.2,7.5 L 10.9,7.3 A 4.5,4.5 0 0,1 10.2,9.1 "
        + "L 11.3,9.8 A 5.8,5.8 0 0,1 9.8,11.3 L 9.1,10.2 A 4.5,4.5 0 0,1 7.3,10.9 "
        + "L 7.5,12.2 A 5.8,5.8 0 0,1 5.5,12.2 L 5.7,10.9 A 4.5,4.5 0 0,1 3.9,10.2 "
        + "L 3.2,11.3 A 5.8,5.8 0 0,1 1.7,9.8 L 2.8,9.1 A 4.5,4.5 0 0,1 2.1,7.3 "
        + "L 0.8,7.5 A 5.8,5.8 0 0,1 0.8,5.5 L 2.1,5.7 A 4.5,4.5 0 0,1 2.8,3.9 "
        + "L 1.7,3.2 A 5.8,5.8 0 0,1 3.2,1.7 L 3.9,2.8 A 4.5,4.5 0 0,1 5.7,2.1 "
        + "L 5.5,0.8 A 5.8,5.8 0 0,1 7.5,0.8 L 7.3,2.1 A 4.5,4.5 0 0,1 9.1,2.8 "
        + "L 9.8,1.7 A 5.8,5.8 0 0,1 11.3,3.2 L 10.2,3.9 A 4.5,4.5 0 0,1 10.9,5.7 "
        + "L 12.2,5.5 Z M 4.6,6.5 A 1.9,1.9 0 1,0 8.4,6.5 A 1.9,1.9 0 1,0 4.6,6.5 Z");

    private bool _visible;
    private bool _prepared;
    private bool _settingsOpen;
    private bool _recorderOpen;
    private bool _favouritesPageOpen;
    private bool _exclusionsPageOpen;
    private bool _aliasesPageOpen;
    private bool _listsPageOpen;
    private bool _listItemsPageOpen;
    private string _listItemsAlias = string.Empty;
    private string? _renamingList;
    private string? _renamingFolderAlias;
    // The settings page is rebuilt on every paint, so the alias-rules card's
    // open state must survive the rebuild.
    private bool _aliasRulesOpen;
    // Last settings values drawn, so the "i" toggle can repaint the page
    // itself without asking the controller (nothing else changed).
    private bool _enabled;
    private string _shortcutLabel = string.Empty;
    private bool _globalShowHistory;
    private string _folderKeyword = string.Empty;
    private string _fileKeyword = string.Empty;
    private string? _keywordError;
    // True while the Recent store holds at least one path: the settings page's
    // Clear recent button is enabled only then.
    private bool _hasRecentItems;
    // Live list sizes as last drawn, so the settings titles can be rebuilt by
    // the "i" toggle without asking the controller again.
    private int _exclusionCount;
    private int _aliasCount;
    private int _listCount;
    // Whole-disk row limit as last drawn, so the slider can repaint this page
    // on its own and the pill can never disagree with the saved value.
    private int _maxResults = GlobalSearchSettings.DefaultMaxResults;
    // The two whole-disk presentation choices (owner requirement 2026-11-22).
    private bool _showHidden;
    private GlobalSearchOrder _order = GlobalSearchOrder.Relevance;
    // True while the Max results slider is moved programmatically: its
    // ValueChanged must not echo back as an owner pick.
    private bool _suppressMaxResultsEcho;
    private bool _suppressQuery;
    // True while the row action menu is open (Esc closes it first — rule 14).
    private bool _rowMenuOpen;
    private double _monitorScale = 1.0;
    private readonly WindowPlacementPin _pin = new();
    // Row icons land after the text, exactly like the Explorer popup: the
    // shared IconReveal owns the pause, the batch size and the gap, so a long
    // Search results list can never hold its own paint behind shell lookups
    // and both surfaces behave identically (owner request 2026-11-15).
    private readonly IconReveal _iconReveal;
    // Slots waiting for their icon in the current render, in row order.
    private readonly List<IconSlot> _iconSlots = new();
    // Icons resolved on the shared worker. They are applied in ONE dispatcher
    // tick, not one layout pass per icon: 85 separate child changes after the
    // final paint queued the owner's keys for 1.3 s (live log 2026-11-17).
    private readonly ConcurrentQueue<(IconSlot Slot, ImageSource? Source)> _iconReady = new();
    private readonly System.Windows.Threading.DispatcherTimer _iconApplyTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(IconApplyTickMs),
    };
    // Foreground watchdog: WPF's Deactivated is the fast path, but tool /
    // topmost windows can miss it, leaving an unfocused Global Search on screen.
    private readonly System.Windows.Threading.DispatcherTimer _focusWatch = new()
    {
        Interval = TimeSpan.FromMilliseconds(FocusWatchMs),
    };
    // Focus handover is not one step: Show(), the forced activation and
    // WPF's own activation pass can each produce a deactivate → activate
    // blip while another app owns the foreground. Closing on that blip is
    // the owner's "it flashes for a millisecond then disappears" report
    // (2026-11-14). Deactivated therefore only starts this one-shot settle;
    // the window closes only if it is STILL not the foreground once the
    // handover has finished.
    private readonly System.Windows.Threading.DispatcherTimer _deactivateSettle = new()
    {
        Interval = TimeSpan.FromMilliseconds(DeactivateSettleMs),
    };
    // Foreground owner at the moment Global Search was shown. Hiding a
    // foreground window does not hand keyboard focus back — the hidden HWND
    // can stay "foreground", so keys go nowhere (a console never recovers
    // until it is clicked). Restoring this handle on hide is what returns
    // the caret to the app the owner was using.
    private IntPtr _previousForeground;
    // Cleared by the controller when the close follows opening a row: the
    // file/folder is the window that must end up in front.
    private bool _restoreFocusOnHide = true;
    private bool _everForeground;
    private int _foregroundRetries;
    private long _shownMs;

    // Recorder capture state (keys never leave this window).
    private readonly HashSet<string> _recDown = new(StringComparer.OrdinalIgnoreCase);
    private ShortcutGesture? _recTapGesture;
    private long _recLastTapTicks;

    // Window-local double-tap dismissal. The window has keyboard focus while
    // it is open, so this is the reliable second-press close even when the
    // global low-level hook chain is bypassed by another hook.
    private DoubleTapDetector? _dismissTap;

    public GlobalSearchWindow()
    {
        InitializeComponent();
        KeyCapLabel.Fill(HintKeyEnterIcon, "Enter");
        KeyCapLabel.Fill(HintKeyEscIcon, "Esc");
        _iconReveal = new IconReveal(Dispatcher);
        PanelDepth.Attach((Grid)Content, RootBorder);
        _iconApplyTimer.Tick += (_, _) => DrainReadyIcons();
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewKeyUp += OnPreviewKeyUp;
        // Focus loss is a dismissal for the whole window — clicking
        // anywhere outside it (including while the settings page is open)
        // must close it. Leaving it visible but inactive left the owner
        // with a caret in a dead search box and an Esc that went to the
        // window behind. The settle timer makes that rule survive the
        // activation handover's own deactivate blip.
        Deactivated += (_, _) => BeginDeactivateSettle();
        _deactivateSettle.Tick += (_, _) => SettleDeactivation();
        _focusWatch.Tick += (_, _) => WatchForeground();
        Activated += (_, _) =>
        {
            _deactivateSettle.Stop();
            // A real WPF text box shows its caret only while it has
            // keyboard focus: keep the search box focused whenever the
            // Global Search is the active window (but never behind the
            // recorder/settings overlays, which own the keyboard).
            if (_listItemsPageOpen)
                FocusListItemPath();
            else if (_listsPageOpen)
                FocusListName();
            else if (_aliasesPageOpen)
                FocusAliasName();
            else if (_exclusionsPageOpen)
                FocusExcludedPath();
            else if (_favouritesPageOpen)
                FocusFavouritePath();
            else if (!_recorderOpen && !_settingsOpen)
                FocusSearchInternal();
        };
        _suppressQuery = false;
        QueryBox.Focusable = true;
    }

    private static Geometry Freeze(string data)
    {
        try
        {
            Geometry geometry = Geometry.Parse(data);
            geometry.Freeze();
            return geometry;
        }
        catch
        {
            return Geometry.Empty;
        }
    }

    // ================= view contract =================

    bool IGlobalSearchView.IsVisible => _visible;

    bool IGlobalSearchView.IsForeground => IsForegroundNow();

    bool IGlobalSearchView.RestoreFocusOnHide
    {
        get => _restoreFocusOnHide;
        set => _restoreFocusOnHide = value;
    }

    IntPtr IGlobalSearchView.Handle
    {
        get
        {
            try { return new WindowInteropHelper(this).Handle; }
            catch { return IntPtr.Zero; }
        }
    }

    void IGlobalSearchView.ShowAt(
        double left, double top, double width, double height, double monitorScale)
    {
        try
        {
            _deactivateSettle.Stop();
            _monitorScale = double.IsFinite(monitorScale) && monitorScale > 0 ? monitorScale : 1.0;
            double dipW = PopupPlacement.FitDip(1352, _monitorScale, width);
            double dipH = PopupPlacement.FitDip(858, _monitorScale, height);
            if (double.IsFinite(dipW) && dipW > 0 && Math.Abs(Width - dipW) > 0.5)
                Width = dipW;
            if (double.IsFinite(dipH) && dipH > 0 && Math.Abs(Height - dipH) > 0.5)
                Height = dipH;
            int leftPx = (int)Math.Round(left);
            int topPx = (int)Math.Round(top);
            int widthPx = Math.Max(1, (int)Math.Round(width));
            int heightPx = Math.Max(1, (int)Math.Round(height));
            // Park the HWND BEFORE the first Show (owner report 2026-11-12:
            // the window "sometimes flashes" when triggered). A lazily
            // created window is shown at WPF's default cascade position and
            // the move below only lands afterwards, so one frame can reach
            // the screen at the wrong spot. EnsureHandle creates the handle
            // without showing it, and the active pin coerces WPF's own first
            // position pass back onto the same rect.
            _pin.Pin(leftPx, topPx, widthPx, heightPx);
            WindowPlacementPin.MovePhysical(this, leftPx, topPx, widthPx, heightPx);
            _shownMs = Environment.TickCount64;
            long showStartedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!_visible)
            {
                CapturePreviousForeground();
                Show();
                Motion.Intro(this);
                _visible = true;
            }
            long showMs = (long)System.Diagnostics.Stopwatch
                .GetElapsedTime(showStartedAt).TotalMilliseconds;
            // Activate() alone is refused when Global Search is opened from the
            // global shortcut while Explorer owns the foreground (Windows'
            // foreground lock): the window appeared but stayed inactive, so
            // Esc went to Explorer and no caret showed in the search box.
            long activateStartedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            BringToForeground();
            long activateMs = (long)System.Diagnostics.Stopwatch
                .GetElapsedTime(activateStartedAt).TotalMilliseconds;
            AppLogger.GlobalSearchShown(showMs, activateMs);
            // The first show can still lose the race with WPF's own
            // activation/layout pass. Re-assert once the dispatcher is idle:
            // by then the window exists, so this is the call that sticks.
            try
            {
                Dispatcher.BeginInvoke(
                    System.Windows.Threading.DispatcherPriority.Input,
                    new Action(BringToForeground));
            }
            catch { }
            _everForeground = false;
            _foregroundRetries = 0;
            _focusWatch.Start();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Makes this window the foreground window from a global-shortcut
    /// callback. AttachThreadInput borrows the current foreground thread's
    /// input queue, which is what lets SetForegroundWindow/SetFocus succeed
    /// under the foreground lock; the queues are detached immediately after.
    /// Never throws.
    /// </summary>
    private void BringToForeground()
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
            {
                Activate();
                return;
            }
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            // Already foreground: the follow-up passes (queued re-assert,
            // FocusSearch) must not run the attach/set-focus dance again.
            // Every extra pass is another chance for Windows to report the
            // synthetic deactivate that used to close the window.
            if (foreground == hwnd)
            {
                Activate();
                return;
            }
            uint foregroundThread = foreground == IntPtr.Zero
                ? 0
                : NativeMethods.GetWindowThreadProcessId(foreground, out _);
            uint thisThread = NativeMethods.GetCurrentThreadId();
            bool attached = foregroundThread != 0 && foregroundThread != thisThread
                && NativeMethods.AttachThreadInput(thisThread, foregroundThread, true);
            try
            {
                NativeMethods.SetForegroundWindow(hwnd);
                NativeMethods.SetFocus(hwnd);
                Activate();
            }
            finally
            {
                if (attached)
                    NativeMethods.AttachThreadInput(thisThread, foregroundThread, false);
            }
            // The lock can still refuse the handover after the attach
            // (live 2026-11-14: the same shortcut that worked a minute
            // earlier left the terminal in front). SwitchToThisWindow is
            // the shell's own activation path, so it works without the
            // foreground lock and without touching any input queue.
            if (NativeMethods.GetForegroundWindow() != hwnd)
            {
                NativeMethods.SwitchToThisWindow(hwnd, true);
                Activate();
            }
        }
        catch { }
    }

    /// <summary>
    /// A Deactivated is not proof that the owner moved on: the foreground
    /// handover that opens Global Search can report a deactivate and then an
    /// activate a few milliseconds later (a live log showed the pair 0.4 ms
    /// apart with a console in front). Close only after the handover has
    /// settled, and only if this window is still not the foreground.
    /// Never throws.
    /// </summary>
    private void BeginDeactivateSettle()
    {
        try
        {
            if (!_visible)
                return;
            _deactivateSettle.Stop();
            _deactivateSettle.Start();
        }
        catch { }
    }

    /// <summary>
    /// True while the owner is anywhere in settings: the settings page, the
    /// shortcut recorder, or any management page (Favourites, Excluded
    /// folders, Folder aliases, My lists, list items). Configuring is working
    /// in the app, never attention loss — our own file picker (Browse) takes
    /// the foreground while it is open, and any other focus move while a page
    /// is up must not close the window. Esc still closes. Never throws.
    /// </summary>
    private bool Configuring()
    {
        try
        {
            return _settingsOpen || _recorderOpen || _favouritesPageOpen
                || _exclusionsPageOpen || _aliasesPageOpen || _listsPageOpen
                || _listItemsPageOpen;
        }
        catch { return false; }
    }

    private void SettleDeactivation()
    {
        try
        {
            _deactivateSettle.Stop();
            // Configuring is working in the app, never attention loss: our
            // own file picker (Browse) steals the foreground while open, and
            // any other focus move while settings is up must not close it.
            // Esc still closes (owner decision 2026-11-12).
            if (!_visible || Configuring() || IsForegroundNow())
                return;
            // Never foreground is the handover failing, not the owner
            // leaving for another app: give the forced activation one more
            // pass before closing a window they never got to use.
            if (TryRecoverActivation())
            {
                _deactivateSettle.Start();
                return;
            }
            DismissRequested?.Invoke(this, EventArgs.Empty);
        }
        catch { }
    }

    /// <summary>True when this window's HWND is the system foreground window. Never throws.</summary>
    private bool IsForegroundNow()
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            return hwnd != IntPtr.Zero && NativeMethods.GetForegroundWindow() == hwnd;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// One forced activation is allowed before a window that has NEVER held
    /// the foreground is treated as unusable. True = the retry ran; the caller
    /// must look again. The rule lives here so the settle timer and the
    /// watchdog cannot drift. Never throws.
    /// </summary>
    private bool TryRecoverActivation()
    {
        try
        {
            if (_everForeground || _foregroundRetries > 0)
                return false;
            _foregroundRetries++;
            BringToForeground();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Remembers which window owned the foreground before Global Search
    /// appeared, so a hide can hand it back. Never throws.
    /// </summary>
    private void CapturePreviousForeground()
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground != IntPtr.Zero && foreground != hwnd)
                _previousForeground = foreground;
        }
        catch { }
    }

    /// <summary>
    /// Hands the foreground back to the window that had it before Global
    /// Search appeared, so hiding a topmost window cannot strand keyboard
    /// focus on a hidden HWND. Never throws.
    /// </summary>
    private void RestoreForeground(IntPtr target)
    {
        try
        {
            if (!NativeMethods.IsWindow(target))
                return;
            if (NativeMethods.SetForegroundWindow(target))
                return;
            uint targetThread = NativeMethods.GetWindowThreadProcessId(target, out _);
            uint thisThread = NativeMethods.GetCurrentThreadId();
            bool attached = targetThread != 0 && targetThread != thisThread
                && NativeMethods.AttachThreadInput(thisThread, targetThread, true);
            try
            {
                NativeMethods.SetForegroundWindow(target);
            }
            finally
            {
                if (attached)
                    NativeMethods.AttachThreadInput(thisThread, targetThread, false);
            }
        }
        catch { }
    }

    /// <summary>
    /// Foreground watchdog — the authoritative "not in focus → close" rule
    /// (owner decision 2026-11-12). WPF's Deactivated handles the common
    /// case; this timer also catches the ones it misses and, if the window
    /// never becomes active at all, re-asserts activation once and then
    /// closes rather than leave an unusable Global Search on screen. Never throws.
    /// </summary>
    private void WatchForeground()
    {
        try
        {
            if (!_visible)
            {
                _focusWatch.Stop();
                return;
            }
            // Same configuring rule as the deactivate settle: settings,
            // pages, and the recorder hold the window open. Esc still closes.
            if (Configuring())
                return;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            if (NativeMethods.GetForegroundWindow() == hwnd)
            {
                _everForeground = true;
                return;
            }
            if (_everForeground)
            {
                _focusWatch.Stop();
                DismissRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            long elapsed = Environment.TickCount64 - _shownMs;
            if (elapsed < 1200)
                return;
            if (TryRecoverActivation())
                return;
            if (elapsed >= 2500)
            {
                _focusWatch.Stop();
                DismissRequested?.Invoke(this, EventArgs.Empty);
            }
        }
        catch { }
    }

    void IGlobalSearchView.Hide()
    {
        try
        {
            _focusWatch.Stop();
            _deactivateSettle.Stop();
            _everForeground = false;
            _visible = false;
            _settingsOpen = false;
            _recorderOpen = false;
            _favouritesPageOpen = false;
            _exclusionsPageOpen = false;
            _aliasesPageOpen = false;
            _listsPageOpen = false;
            _listItemsPageOpen = false;
            _listItemsAlias = string.Empty;
            _renamingList = null;
            _renamingFolderAlias = null;
            SettingsPage.Visibility = Visibility.Collapsed;
            RecorderOverlay.Visibility = Visibility.Collapsed;
            FavouritesPage.Visibility = Visibility.Collapsed;
            ExclusionsPage.Visibility = Visibility.Collapsed;
            AliasesPage.Visibility = Visibility.Collapsed;
            ListsPage.Visibility = Visibility.Collapsed;
            ListItemsPage.Visibility = Visibility.Collapsed;
            _renamingList = null;
            _renamingFolderAlias = null;
            try
            {
                ListsAddLabel.Text = "Add";
                AliasesAddLabel.Text = "Add";
                ListNameBox.Text = string.Empty;
                AliasNameBox.Text = string.Empty;
                AliasPathBox.Text = string.Empty;
                ListItemPathBox.Text = string.Empty;
            }
            catch { }
            _pin.Unpin();
            // A hidden window never resolves icons: the next render arms a
            // fresh run, and this generation can no longer fill a slot.
            _iconReveal.Cancel();
            _iconReady.Clear();
            _iconApplyTimer.Stop();
            _pendingRows.Clear();
            _rowBatchGeneration++;
            Hide();
            // Hiding the foreground window does not give the foreground to
            // the window behind it: the system can keep returning this
            // now-hidden HWND, so keys are delivered to nothing and the app
            // the owner was using (a console especially) stays dead until
            // clicked. Hand it back only when THIS window still owns the
            // foreground — a hide caused by clicking elsewhere must never
            // pull focus back.
            IntPtr target = _restoreFocusOnHide
                ? FocusRestorePolicy.Target(
                    new WindowInteropHelper(this).Handle,
                    NativeMethods.GetForegroundWindow(),
                    _previousForeground)
                : IntPtr.Zero;
            if (target != IntPtr.Zero)
            {
                RestoreForeground(target);
                _previousForeground = IntPtr.Zero;
            }
        }
        catch { }
    }

    void IGlobalSearchView.FocusSearch()
    {
        try
        {
            long focusStartedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            BringToForeground();
            long focusMs = (long)System.Diagnostics.Stopwatch
                .GetElapsedTime(focusStartedAt).TotalMilliseconds;
            AppLogger.GlobalSearchFocus(focusMs);
            QueryBox.Focus();
            Keyboard.Focus(QueryBox);
            QueryBox.CaretIndex = QueryBox.Text.Length;
        }
        catch { }
    }

    /// <summary>
    /// The one-time warm show: the window is moved off every screen, made
    /// fully transparent and shown without activation, then hidden again.
    /// That runs WPF's first-time layout and render setup while the owner
    /// sees nothing, so the first real shortcut opens without the ~500 ms
    /// first-show bill (measured 2026-11-20). Never visible, never focused.
    /// Never throws.
    /// </summary>
    void IGlobalSearchView.Prepare()
    {
        try
        {
            if (_prepared || _visible)
                return;
            _prepared = true;
            bool topmost = Topmost;
            bool activated = ShowActivated;
            Topmost = false;
            ShowActivated = false;
            Left = -32000;
            Top = -32000;
            Opacity = 0;
            Show();
            Hide();
            Opacity = 1;
            ShowActivated = activated;
            Topmost = topmost;
        }
        catch { }
    }

    void IGlobalSearchView.Render(
        IReadOnlyList<GlobalSearchSection> sections,
        int selectedIndex,
        string query,
        string? footer,
        string shortcutLabel,
        bool enabled,
        string? notice,
        // Explicit interface implementations cannot carry default arguments;
        // IGlobalSearchView.Render is the declaration callers bind to.
        string? emptyText,
        bool aliasScoped,
        int skeletonRows,
        bool completeFrame)
    {
        try
        {
            RenderHotkey(shortcutLabel);
            _suppressQuery = true;
            if (!string.Equals(QueryBox.Text, query ?? string.Empty, StringComparison.Ordinal))
            {
                QueryBox.Text = query ?? string.Empty;
                QueryBox.CaretIndex = QueryBox.Text.Length;
            }
            _suppressQuery = false;
            QueryPlaceholder.Visibility = string.IsNullOrEmpty(QueryBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            // A live alias scope draws the whole typed query green: the box is
            // one plain text field, so the colour is the scope indicator
            // (docs/Folder-Aliases-Logic.md rule 5).
            QueryBox.Foreground = AppTheme.Brush(
                aliasScoped ? "EngineStatusRunning" : "QueryTextForeground");

            SectionsHost.Children.Clear();
            _iconSlots.Clear();
            _pendingRows.Clear();
            _rowBatchGeneration++;
            IReadOnlyList<string> words = GlobalSearchQuery.Parse(query).Words;
            int flat = 0;
            Border? selectedRow = null;
            _visibleRows.Clear();
            // Only the first screenful (and the highlighted row) is laid out
            // now; the rest is queued below input priority. Laying out all 85
            // rows at once held the UI thread for 410-780 ms per paint, twice
            // per search, so keys typed meanwhile froze (measured 18/11/2026).
            // The OPEN is the exception: no keys are waiting yet, so it builds
            // the whole list before the window is shown and never fills in.
            int buildNow = completeFrame ? int.MaxValue : Math.Max(FirstPaintRows, selectedIndex + 1);
            foreach (GlobalSearchSection section in sections ?? Array.Empty<GlobalSearchSection>())
            {
                if (flat < buildNow)
                    SectionsHost.Children.Add(BuildHeader(section));
                else
                    _pendingRows.Enqueue(() => BuildHeader(section));
                for (int i = 0; i < (section.Rows?.Count ?? 0); i++)
                {
                    GlobalSearchRow row = section.Rows![i];
                    bool selected = flat == selectedIndex;
                    _visibleRows.Add(row);
                    int at = flat++;
                    if (at >= buildNow)
                    {
                        _pendingRows.Enqueue(() => BuildRow(row, selected, at, words));
                        continue;
                    }
                    Border border = BuildRow(row, selected, at, words);
                    SectionsHost.Children.Add(border);
                    if (selected)
                        selectedRow = border;
                }
            }
            _selectedIndex = flat == 0 ? 0 : Math.Clamp(selectedIndex, 0, flat - 1);

            // Grey placeholder rows mark a loading stage
            // (docs/Global-Search-Phased-Loading-Logic.md). They are appended
            // after the real sections and carry no bool Tag, so Up/Down,
            // Enter and click can never land on one.
            bool loading = skeletonRows > 0;
            for (int i = 0; i < Math.Max(0, skeletonRows); i++)
            {
                if (_pendingRows.Count == 0)
                    SectionsHost.Children.Add(BuildSkeletonRow());
                else
                    _pendingRows.Enqueue(BuildSkeletonRow);
            }

            // Rows and text are painted; the reserved icon slots fill from the
            // shared trailing schedule (pause, then small batches). A newer
            // render or a hide cancels this run through its generation. With
            // rows still queued, the last batch arms it instead.
            if (_pendingRows.Count == 0)
                _iconReveal.Arm(_iconSlots.Count, FillIconSlot);
            else
                ScheduleRowBatch();

            bool empty = flat == 0;
            // While a stage is loading the skeleton is the message; the empty
            // card would claim a verdict ("No files or folders match") before
            // the engine has answered.
            EmptyCard.Visibility = empty && !loading ? Visibility.Visible : Visibility.Collapsed;
            if (empty && !loading)
            {
                string q = (query ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(emptyText))
                {
                    // The scope's own sentence wins over the generic one.
                    EmptyText.Text = emptyText;
                }
                else
                {
                    EmptyText.Text = q.Length == 0
                        ? "No folders yet — click the sliders button to manage favourites."
                        : $"No files or folders match “{q}”\nTry fewer words, or check Everything is running.";
                }
            }

            string? sentence = footer ?? notice;
            if (!string.IsNullOrEmpty(sentence))
            {
                FooterText.Text = sentence;
                FooterText.Visibility = Visibility.Visible;
                CountText.Visibility = Visibility.Collapsed;
            }
            else
            {
                FooterText.Visibility = Visibility.Collapsed;
                CountText.Visibility = Visibility.Visible;
                string q = (query ?? string.Empty).Trim();
                string word = q.Length != 0
                    ? (flat == 1 ? " match" : " matches")
                    : (flat == 1 ? " folder" : " folders");
                CountText.Text = flat + word;
            }

            try { selectedRow?.BringIntoView(); } catch { }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    // Row width the path line can never use: row padding, the icon column,
    // the run-count badge and the Recent ×, rounded up.
    private const double PathLineReserve = 120;
    // Rows laid out inside Render itself: about one screenful.
    private const int FirstPaintRows = 10;
    // Rows per queued batch: ~15-20 ms of layout, so a key waits at most that.
    private const int RowBatchSize = 10;
    // Rows, headers and skeletons still to add for the current render, in order.
    private readonly Queue<Func<UIElement>> _pendingRows = new();
    // Bumped by every render and hide, so a superseded batch adds nothing.
    private int _rowBatchGeneration;

    /// <summary>
    /// Queues the next batch at Background priority, below Input: the
    /// dispatcher runs every pending key before it. Never throws.
    /// </summary>
    private void ScheduleRowBatch()
    {
        int generation = _rowBatchGeneration;
        try
        {
            Dispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => AppendRowBatch(generation)));
        }
        catch { }
    }

    private void AppendRowBatch(int generation)
    {
        try
        {
            if (generation != _rowBatchGeneration)
                return;
            for (int i = 0; i < RowBatchSize && _pendingRows.TryDequeue(out Func<UIElement>? build); i++)
                SectionsHost.Children.Add(build());
            if (_pendingRows.Count > 0)
                ScheduleRowBatch();
            else
                _iconReveal.Arm(_iconSlots.Count, FillIconSlot);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void RenderHotkey(string label)
    {
        try
        {
            HotkeyPill.Children.Clear();
            if (string.IsNullOrWhiteSpace(label))
                return;
            string[] parts = label.Split(new[] { " + ", " " }, StringSplitOptions.RemoveEmptyEntries);
            bool first = true;
            foreach (string part in parts)
            {
                if (!first)
                {
                    HotkeyPill.Children.Add(new TextBlock
                    {
                        Text = "+",
                        FontSize = AppTheme.FontSize("MetaFontSize", 10),
                        Foreground = AppTheme.Brush("HintText"),
                        Margin = new Thickness(2, 0, 2, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                    });
                }
                HotkeyPill.Children.Add(new Border
                {
                    MinWidth = 24,
                    Height = 19,
                    Padding = new Thickness(5, 0, 5, 0),
                    Background = AppTheme.Brush("KeyCapBackground"),
                    BorderBrush = AppTheme.Brush("KeyCapBorder"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = AppTheme.CornerRadius("KeyCapCornerRadius", 4),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = part,
                        FontSize = AppTheme.FontSize("KeyCapLabelSize", 9),
                        Foreground = AppTheme.Brush("KeyCapText"),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                });
                first = false;
            }
        }
        catch { }
    }

    private Border BuildHeader(GlobalSearchSection section)
    {
        var grid = new Grid { Margin = new Thickness(8, 10, 8, 3), Height = 20 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new Border { Height = 1, Background = AppTheme.Brush("QueryBarBorder"), VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock
        {
            Text = section.HeaderText.ToUpperInvariant(),
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            // One colour per list kind, on the header and its rows: the type is
            // readable before the first row (owner decision 2026-11-17).
            Foreground = KindBrush(section.Kind) ?? AppTheme.Brush("HintText"),
            Margin = new Thickness(10, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var right = new Border { Height = 1, Background = AppTheme.Brush("QueryBarBorder"), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(label, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(label);
        grid.Children.Add(right);

        if (section.Kind == GlobalSearchSectionKind.Favourites)
        {
            Border manage = BuildFavouritesManageButton();
            Grid.SetColumn(manage, 3);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(manage);
        }
        return new Border { Child = grid };
    }

    /// <summary>
    /// One reserved icon slot from the last render, with everything the shell
    /// lookup needs. A row is filled by index, so the reveal never has to walk
    /// the visual tree.
    /// </summary>
    private readonly record struct IconSlot(
        Border Slot, string Name, string Path, bool IsFolder, Geometry? Geometry, Brush? Brush);

    /// <summary>
    /// Fills one reserved icon slot (the <see cref="IconReveal"/> fill step).
    /// The shell lookup runs on the shared icon worker, so a slow cloud or
    /// network icon can never freeze typing; the frozen result is applied on
    /// the dispatcher only while that slot is still on screen (owner report
    /// 2026-11-17: keys queued up to 848 ms). Fail-soft: the presenter
    /// already degrades to the flat glyph. Never throws.
    /// </summary>
    private void FillIconSlot(int index)
    {
        if (index < 0 || index >= _iconSlots.Count)
            return;
        IconSlot slot = _iconSlots[index];
        SystemFileIcons.Request(slot.Name, slot.Path, slot.IsFolder, source =>
        {
            _iconReady.Enqueue((slot, source));
            try { Dispatcher.BeginInvoke(new Action(StartIconApply)); } catch { }
        });
    }

    /// <summary>Starts the one batched apply tick (UI thread). Never throws.</summary>
    private void StartIconApply()
    {
        try
        {
            if (!_iconApplyTimer.IsEnabled)
                _iconApplyTimer.Start();
        }
        catch { }
    }

    /// <summary>
    /// Applies every icon the worker has finished, in one UI tick, so a full
    /// list costs one layout pass instead of one per row. A slot from a
    /// superseded render is skipped. Never throws.
    /// </summary>
    private void DrainReadyIcons()
    {
        try
        {
            while (_iconReady.TryDequeue(out (IconSlot Slot, ImageSource? Source) ready))
            {
                if (!_iconSlots.Contains(ready.Slot))
                    continue;
                FileIconView.ApplySlot(
                    ready.Slot.Slot, ready.Source, ready.Slot.Geometry, ready.Slot.Brush);
            }
            if (_iconReady.IsEmpty)
                _iconApplyTimer.Stop();
        }
        catch { }
    }

    /// <summary>
    /// Fills every pending icon now. Tests only: the schedule itself is
    /// covered by <c>IconRevealTests</c> on the same fill step. Runs the
    /// lookup inline so a render test never waits on the icon worker.
    /// </summary>
    internal void FlushIconRevealForTests()
    {
        _iconReveal.Cancel();
        for (int i = 0; i < _iconSlots.Count; i++)
        {
            IconSlot slot = _iconSlots[i];
            FileIconView.FillSlot(
                slot.Slot, slot.Name, slot.Path, slot.IsFolder, slot.Geometry, slot.Brush);
        }
    }

    /// <summary>
    /// The one colour of a curated list kind (owner decision 2026-11-17):
    /// Favourites pink, History grey, Recent amber, My lists purple, Folder
    /// aliases green. The section header and the folder glyph both read this
    /// method, so a kind can never paint two colours. Null means "no curated
    /// colour": whole-disk Search results keep the neutral header and the real
    /// Explorer icon. Never throws.
    /// </summary>
    private static Brush? KindBrush(GlobalSearchSectionKind kind) => kind switch
    {
        GlobalSearchSectionKind.Favourites => AppTheme.Brush("FolderFavouriteForeground"),
        GlobalSearchSectionKind.History => AppTheme.Brush("FolderHistoryForeground"),
        GlobalSearchSectionKind.Recent => AppTheme.Brush("FolderRecentForeground"),
        GlobalSearchSectionKind.List => AppTheme.Brush("FolderListForeground"),
        GlobalSearchSectionKind.FolderAlias => AppTheme.Brush("FolderAliasForeground"),
        _ => null,
    };

    /// <summary>
    /// The closed-eye mark that flags a Hidden row (owner request 2026-11-23).
    /// Shown only while the <c>Show hidden</c> switch is ON — when it is OFF the
    /// row is not painted at all, so a mark would have nothing to mark.
    /// <para>
    /// It is deliberately quiet: <see cref="AppTheme.Brush"/>'s MutedText at the
    /// same 1.2 stroke the command row's gear uses, so it reads as metadata
    /// beside the name instead of an alert. The Automation name carries the
    /// meaning for a screen reader, which a glyph cannot.
    /// </para>
    /// </summary>
    private static Border BuildHiddenMark()
    {
        var mark = new Border
        {
            Child = new System.Windows.Shapes.Path
            {
                Data = ClosedEyeGeometry,
                Stroke = AppTheme.Brush("MutedText"),
                StrokeThickness = 1.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
            },
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Hidden in Explorer",
            IsHitTestVisible = false,
        };
        System.Windows.Automation.AutomationProperties.SetName(mark, "Hidden in Explorer");
        return mark;
    }

    /// <summary>
    /// One grey placeholder row for a loading stage
    /// (docs/Global-Search-Phased-Loading-Logic.md). Never a result: no bool
    /// Tag (the selection helpers only read those), no hit testing, no icon
    /// slot. Three of these make the waiting area visible without pretending
    /// to know how many rows will arrive.
    /// </summary>
    /// <summary>
    /// One placeholder row for the loading band. Same builder as the popup,
    /// so the shape the eye sees before results land is the shape it gets.
    /// Never a result: no bool Tag (the selection helpers only read those),
    /// no hit testing, no icon slot.
    /// </summary>
    private static Border BuildSkeletonRow() => SkeletonRow.Build(44);

    private Border BuildRow(
        GlobalSearchRow row, bool selected, int flatIndex,
        IReadOnlyList<string> words)
    {
        Brush iconBrush = KindBrush(row.Kind) ?? AppTheme.Brush("MatchHighlight");
        bool command = row.Kind == GlobalSearchSectionKind.Commands;

        // Owner policy (2026-11-14): the curated lists keep their defined
        // folder colours — Favourites pink, History and Recent grey — while
        // the whole-disk Search results section and every Recent FILE show
        // the REAL Explorer icon (registered type icon), same as the popup.
        // The shared presenter owns size/column either way; a failed lookup
        // degrades to the flat glyph.
        // Icons land after the text on every surface (IconReveal): the slot is
        // reserved here, so names paint instantly and the shell lookup runs in
        // small batches afterwards, exactly like the Explorer popup.
        bool curatedFolder = row.IsFolder && row.Kind != GlobalSearchSectionKind.Results;
        Border iconHost;
        if (command)
        {
            // A command opens a setting, not a folder: the gear button's own
            // outline in the neutral colour (docs/Search-Commands-Logic.md
            // rule 4). Same slot size and column as every other row icon.
            iconHost = FileIconView.CreateStrokeGlyphSlot(
                GearGeometry, AppTheme.Brush("MutedText"));
        }
        else if (curatedFolder)
        {
            iconHost = FileIconView.CreateGlyphSlot(FolderGeometry, iconBrush);
        }
        else
        {
            iconHost = FileIconView.CreateEmptySlot();
            string iconName = GlobalSearchFilter.NameOfPath(row.Path);
            Geometry fallback = row.IsFolder ? FolderGeometry : FileGeometry;
            // A cached icon (folder, a known type, a seen .exe) paints with the
            // text; only a miss waits for the shell worker. Every row of a type
            // shares one frozen bitmap, so this adds no shell call and no copy.
            if (SystemFileIcons.TryGetCached(iconName, row.Path, row.IsFolder) is { } cached)
                FileIconView.ApplySlot(iconHost, cached, fallback, iconBrush);
            else
                _iconSlots.Add(new IconSlot(iconHost, iconName, row.Path, row.IsFolder, fallback, iconBrush));
        }

        string displayName = row.Name ?? GlobalSearchFilter.NameOfPath(row.Path);
        var name = new TextBlock
        {
            FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
            Foreground = AppTheme.Brush("PrimaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        HighlightPartsBehavior.SetGapBrush(name, AppTheme.Brush("PrimaryText"));
        HighlightPartsBehavior.SetParts(
            name, MatchHighlighter.MultiSplit(displayName, words));
        // A dead pin is the row's OWN folder existence, never the component
        // master switch (docs/Favourites-Logic.md rule 5, parity with the
        // folder panel's list).
        bool dead = !row.Exists;
        var pathText = new TextBlock
        {
            FontSize = AppTheme.FontSize("SubPathFontSize", 12),
            FontStyle = dead ? FontStyles.Normal : AppTheme.EmphasisFontStyle(),
            Foreground = dead ? AppTheme.Brush("EngineStatusStopped") : AppTheme.Brush("SubPathForeground"),
            TextWrapping = TextWrapping.Wrap,
        };
        if (dead)
        {
            // A list alias can hold files: a missing file says so, a missing
            // folder keeps the shared sentence (docs/List-Aliases-Logic.md).
            pathText.Text = row.Kind == GlobalSearchSectionKind.List && !row.IsFolder
                ? "File not found"
                : "Folder not found";
        }
        else if (command)
        {
            // The second line tells what the page is for instead of a path.
            // Through the parts API, like every other line: attaching the brush
            // clears the rendered inlines (the Text value alone paints nothing),
            // so the sentence must be set after it.
            HighlightPartsBehavior.SetGapBrush(pathText, AppTheme.Brush("SubPathForeground"));
            HighlightPartsBehavior.SetParts(pathText, new[]
            {
                new MatchHighlighter.NamePart(row.Detail ?? string.Empty, false),
            });
        }
        else
        {
            HighlightPartsBehavior.SetGapBrush(pathText, AppTheme.Brush("SubPathForeground"));
            // Break points only where the path could overflow its line: a path
            // that fits looks the same without them and lays out ~3x faster.
            bool mayWrap = FolderPathText.MayWrap(
                row.Path, SectionsHost.ActualWidth - PathLineReserve, pathText.FontSize);
            IReadOnlyList<MatchHighlighter.NamePart> pathParts = MatchHighlighter
                .MultiSplit(row.Path, words)
                .Select(part => new MatchHighlighter.NamePart(
                    mayWrap ? FolderPathText.WithBreaks(part.Text) : part.Text, part.IsMatch))
                .ToList();
            HighlightPartsBehavior.SetParts(pathText, pathParts);
        }
        // A command row's line is a sentence, not a path: it must read the
        // same to a screen reader as it does on screen.
        System.Windows.Automation.AutomationProperties.SetName(
            pathText, command ? row.Detail ?? row.Path : row.Path);

        var text = new StackPanel();
        // The name line carries the hidden mark beside the name (owner request
        // 2026-11-23). A Grid, not a horizontal StackPanel: the name keeps its
        // own ellipsis and the mark keeps its slot.
        var nameLine = new Grid();
        nameLine.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        nameLine.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(name, 0);
        nameLine.Children.Add(name);
        if (row.IsHidden)
        {
            Border mark = BuildHiddenMark();
            Grid.SetColumn(mark, 1);
            nameLine.Children.Add(mark);
        }
        text.Children.Add(nameLine);
        text.Children.Add(pathText);

        string rowPath = row.Path;
        bool rowIsFolder = row.IsFolder;
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(iconHost, 0);
        Grid.SetColumn(text, 1);
        content.Children.Add(iconHost);
        content.Children.Add(text);
        int nextColumn = 2;
        // The run-count circle (docs/Run-Count-Badge-Logic.md): a live row with
        // at least one saved open carries it. A zero or a missing row adds no
        // column at all, so today's layout stays byte-identical.
        if (RunCountBadge.Shows(row.Opens, row.Exists))
        {
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border badge = BuildRunCountBadge(row.Opens);
            Grid.SetColumn(badge, nextColumn);
            content.Children.Add(badge);
            nextColumn++;
        }
        if (row.Kind == GlobalSearchSectionKind.Recent)
        {
            // Every @recent row carries its own × (owner request 2026-11-15):
            // one click forgets that path, like the management pages' ×.
            // The glyph button marks the click handled, so the row's own
            // open-on-click never fires for it.
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border remove = BuildGlyphButton(
                RemoveGeometry, false, "Remove from recent", null,
                () => RecentRemoveRequested?.Invoke(rowPath), danger: true);
            Grid.SetColumn(remove, nextColumn);
            content.Children.Add(remove);
        }

        var border = new Border
        {
            MinHeight = 44,
            Padding = AppTheme.Thickness("RowContentMargin", new Thickness(10, 5, 10, 5)),
            CornerRadius = AppTheme.CornerRadius("RowCornerRadius", 9),
            Background = Brushes.Transparent,
            SnapsToDevicePixels = true,
            Cursor = Cursors.Hand,
            ToolTip = command ? row.Detail : row.Path,
            Child = content,
            Tag = selected,
        };
        RowChrome.Wire(border);
        RowChrome.Apply(border, selected);
        RenderOptions.SetClearTypeHint(border, ClearTypeHint.Enabled);
        string path = rowPath;
        bool isFolder = rowIsFolder;
        if (command)
        {
            // A command row asks for its page; it is not a path, so it has no
            // action menu either (docs/Search-Commands-Logic.md rule 3).
            border.MouseLeftButtonDown += (_, _) => CommandRequested?.Invoke(path);
            return border;
        }
        if (row.Kind == GlobalSearchSectionKind.FolderAlias)
        {
            // A picker row types its alias into the box; it does not open the
            // folder (the alias scope's own Enter does that). docs/
            // Folder-Aliases-Logic.md rule 20.
            string alias = row.Name ?? string.Empty;
            border.MouseLeftButtonDown += (_, _) => PickAlias(alias);
        }
        else
        {
            border.MouseLeftButtonDown += (_, _) => RowActivated?.Invoke(path, isFolder);
        }
        border.MouseRightButtonDown += (_, e) =>
        {
            e.Handled = true;
            SelectVisibleRow(flatIndex);
            RowMenuRequested?.Invoke(path, isFolder);
        };
        return border;
    }

    /// <summary>
    /// The one painted run-count circle (docs/Run-Count-Badge-Logic.md): a
    /// fixed small circle holding <see cref="RunCountBadge.Text"/>, muted
    /// grey on the shared translucent pill fill. The caller asks
    /// <see cref="RunCountBadge.Shows"/> first; a zero or missing row never
    /// reaches here. No tooltip: the row already names the path.
    /// </summary>
    private static Border BuildRunCountBadge(int opens)
    {
        // Square by construction: the circle radius is half the badge size.
        const double size = 22;
        var number = new TextBlock
        {
            Text = RunCountBadge.Text(opens),
            FontSize = AppTheme.FontSize("PillFontSize", 11),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = AppTheme.Brush("SecondaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new Border
        {
            Width = size,
            Height = size,
            Margin = new Thickness(8, 0, 0, 0),
            CornerRadius = new CornerRadius(size / 2),
            Background = AppTheme.Brush("PillBorder"),
            Child = number,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true,
        };
        System.Windows.Automation.AutomationProperties.SetName(
            badge,
            opens == 1
                ? "Opened 1 time from Global Search"
                : $"Opened {opens} times from Global Search");
        return badge;
    }

    private Border BuildGlyphButton(
        Geometry geometry, bool filled, string tooltip, string? automationId,
        Action onClick, bool enabled = true, bool danger = false,
        double glyphSize = 9)
    {
        var glyph = new System.Windows.Shapes.Path
        {
            Data = geometry,
            Width = glyphSize,
            Height = glyphSize,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (filled)
            glyph.Fill = AppTheme.Brush("MutedText");
        else
        {
            glyph.Stroke = AppTheme.Brush(danger ? "CloseGlyph" : "MutedText");
            glyph.StrokeThickness = 1.5;
            glyph.StrokeStartLineCap = PenLineCap.Round;
            glyph.StrokeEndLineCap = PenLineCap.Round;
            glyph.StrokeLineJoin = PenLineJoin.Round;
        }

        var button = new Border
        {
            Width = filled ? 26 : 22,
            Height = 20,
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderBrush = filled ? AppTheme.Brush("PillBorder") : Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Child = glyph,
            ToolTip = tooltip,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
            Opacity = enabled ? 1.0 : 0.25,
        };
        if (automationId is not null)
            button.SetValue(System.Windows.Automation.AutomationProperties.AutomationIdProperty, automationId);
        if (!enabled)
        {
            // Stay hit-testable so the click cannot fall through to the row.
            button.MouseLeftButtonDown += (_, e) => e.Handled = true;
            return button;
        }
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        button.MouseEnter += (_, _) =>
        {
            button.Background = AppTheme.Brush("HoverBackground");
            if (danger && glyph.Stroke is not null)
                glyph.Stroke = AppTheme.Brush("CloseGlyphHover");
        };
        button.MouseLeave += (_, _) =>
        {
            button.Background = Brushes.Transparent;
            if (danger && glyph.Stroke is not null)
                glyph.Stroke = AppTheme.Brush("CloseGlyph");
        };
        return button;
    }

    // ================= row action menu =================

    void IGlobalSearchView.ShowRowMenu(IReadOnlyList<GlobalSearchMenuEntry> items)
    {
        try
        {
            if (items is null || items.Count == 0)
                return;
            if (_selectedIndex < 0 || _selectedIndex >= _visibleRows.Count)
                return;
            GlobalSearchRow row = _visibleRows[_selectedIndex];
            Border? target = SelectedBorder();
            var menu = new ContextMenu
            {
                PlacementTarget = target,
                Placement = target is null ? PlacementMode.MousePoint : PlacementMode.Right,
            };
            foreach (GlobalSearchMenuEntry entry in items)
            {
                var item = new MenuItem { Header = entry.Label };
                // One stable AutomationId per menu row (docs/Global-Search-Files-Logic.md §7).
                System.Windows.Automation.AutomationProperties.SetAutomationId(
                    item, "ExplorerTypeSearch.GlobalSearchMenu" + entry.Action);
                GlobalSearchAction action = entry.Action;
                item.Click += (_, _) =>
                {
                    try { menu.IsOpen = false; } catch { }
                    RowActionRequested?.Invoke(action, row.Path, row.IsFolder);
                };
                menu.Items.Add(item);
            }
            // Rule 14: the first Esc closes the menu only; a second Esc closes
            // Global Search. The flag is what makes that split possible — a
            // ContextMenu's own Esc is consumed by its popup, so the window
            // only ever sees the SECOND one.
            _rowMenuOpen = true;
            menu.Closed += (_, _) =>
            {
                try { _rowMenuOpen = false; } catch { }
            };
            menu.Opened += (_, _) => Motion.Pop(menu);
            menu.IsOpen = true;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private Border? SelectedBorder()
    {
        var rows = SectionsHost.Children.OfType<Border>()
            .Where(b => b.Tag is bool)
            .ToList();
        return _selectedIndex >= 0 && _selectedIndex < rows.Count ? rows[_selectedIndex] : null;
    }

    private void RequestRowMenu()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _visibleRows.Count)
            return;
        GlobalSearchRow row = _visibleRows[_selectedIndex];
        if (row.Kind == GlobalSearchSectionKind.Commands)
            return;
        RowMenuRequested?.Invoke(row.Path, row.IsFolder);
    }

    private void RaiseSelectedAction(GlobalSearchAction action)
    {
        if (_selectedIndex < 0 || _selectedIndex >= _visibleRows.Count)
            return;
        GlobalSearchRow row = _visibleRows[_selectedIndex];
        if (row.Kind == GlobalSearchSectionKind.Commands)
            return;
        RowActionRequested?.Invoke(action, row.Path, row.IsFolder);
    }

    // ================= settings page =================

    void IGlobalSearchView.ShowSettings(
        bool open, bool enabled, string shortcutLabel,
        bool showHistory,
        string folderKeyword, string fileKeyword, string? keywordError,
        int maxResults, bool hasRecentItems,
        int exclusionCount, int aliasCount, int listCount,
        bool showHidden, GlobalSearchOrder order)
    {
        try
        {
            bool changed = _settingsOpen != open;
            _settingsOpen = open;
            // Remember what was drawn so the "i" toggle can rebuild this page
            // on its own (no controller round-trip, no other state touched).
            _enabled = enabled;
            _shortcutLabel = shortcutLabel ?? string.Empty;
            _globalShowHistory = showHistory;
            _folderKeyword = folderKeyword ?? string.Empty;
            _fileKeyword = fileKeyword ?? string.Empty;
            _keywordError = keywordError;
            _hasRecentItems = hasRecentItems;
            _exclusionCount = Math.Max(0, exclusionCount);
            _aliasCount = Math.Max(0, aliasCount);
            _listCount = Math.Max(0, listCount);
            _maxResults = GlobalSearchSettings.ClampMaxResults(maxResults);
            _showHidden = showHidden;
            _order = order == GlobalSearchOrder.ShortestPath
                ? GlobalSearchOrder.ShortestPath
                : GlobalSearchOrder.Relevance;
            SettingsPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
                return;
            SettingsHost.Children.Clear();
            SettingsHost.Children.Add(SettingsGroup("Component"));
            SettingsHost.Children.Add(SettingsRow(
                "Global Search",
                enabled
                    ? "On · opens anywhere with " + _shortcutLabel
                    : "Off · no shortcut, no window, no search. The lists stay saved.",
                ToggleButton(enabled, on => EnabledChanged?.Invoke(on))));
            var shortcutActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            shortcutActions.Children.Add(ActionButton(
                "Change…", () => ShortcutRecordingRequested?.Invoke(this, EventArgs.Empty)));
            shortcutActions.Children.Add(BuildGlyphButton(
                ResetGeometry, false, "Reset shortcut to Ctrl Ctrl",
                "ExplorerTypeSearch.GlobalSearchShortcutReset",
                () => ShortcutResetRequested?.Invoke(this, EventArgs.Empty),
                glyphSize: 12));
            SettingsHost.Children.Add(SettingsRow(
                "Global shortcut",
                enabled ? _shortcutLabel : "Turn Global Search on to use a shortcut.",
                shortcutActions));

            SettingsHost.Children.Add(SettingsGroup("Show History in Global Search", "FolderHistoryForeground"));
            SettingsHost.Children.Add(SettingsRow(
                "History", "Grey folder rows, newest first, capped at 20. The Open/Save folder panel always shows History.",
                ToggleButton(showHistory, on => HistoryToggled?.Invoke(on))));

            SettingsHost.Children.Add(SettingsGroup("Recent", "FolderRecentForeground"));
            Border clearRecent = ActionButton(
                "Clear",
                () =>
                {
                    if (hasRecentItems)
                        ClearRecentRequested?.Invoke(this, EventArgs.Empty);
                });
            System.Windows.Automation.AutomationProperties.SetAutomationId(
                clearRecent, "ExplorerTypeSearch.GlobalSearchClearRecent");
            if (!hasRecentItems)
            {
                clearRecent.IsEnabled = false;
                clearRecent.Opacity = 0.4;
                clearRecent.Cursor = Cursors.Arrow;
            }
            SettingsHost.Children.Add(SettingsRow(
                "Clear recent",
                hasRecentItems
                    ? "Forget the files and folders remembered by @recent. History stays."
                    : "Nothing is remembered by @recent. History stays.",
                clearRecent));

            SettingsHost.Children.Add(SettingsGroup("Search keywords"));
            SettingsHost.Children.Add(BuildKeywordsEditor(_folderKeyword, _fileKeyword, _keywordError));

            SettingsHost.Children.Add(SettingsGroup("Search results"));
            SettingsHost.Children.Add(SettingsRow(
                "Max results",
                "Rows from the whole disk · "
                    + GlobalSearchSettings.MinMaxResults + " to "
                    + GlobalSearchSettings.MaxMaxResults
                    + ". Separate from the Explorer popup's own limit.",
                BuildMaxResultsControl()));
            SettingsHost.Children.Add(SettingsRow(
                "Order",
                _order == GlobalSearchOrder.ShortestPath
                    ? "Shortest path first — closest match and shallowest folder above deeper copies."
                    : "Best match first — name matches above folder-path matches, then A to Z.",
                BuildOrderControl()));
            SettingsHost.Children.Add(SettingsRow(
                "Show hidden files and folders",
                _showHidden
                    ? "Hidden items are listed — for example C:\\Users\\<you>\\AppData."
                    : "Windows hides AppData and similar from this list. Global Search only.",
                ToggleButton(_showHidden, on => ShowHiddenChanged?.Invoke(on))));

            SettingsHost.Children.Add(SettingsGroup("Excluded folders", "CloseGlyph", _exclusionCount));
            Border manageExclusions = ActionButton(
                "Manage…",
                () => ExclusionsManageRequested?.Invoke(this, EventArgs.Empty));
            System.Windows.Automation.AutomationProperties.SetAutomationId(
                manageExclusions, "ExplorerTypeSearch.GlobalSearchExclusionsSettingsManage");
            SettingsHost.Children.Add(SettingsRow(
                null,
                "Hidden from every search, with everything inside it. Favourites, History, and Recent are not affected.",
                manageExclusions));

            SettingsHost.Children.Add(SettingsGroup("Folder aliases", "FolderAliasForeground", _aliasCount));
            Border manageAliases = ActionButton(
                "Manage…",
                () => AliasesManageRequested?.Invoke(this, EventArgs.Empty));
            System.Windows.Automation.AutomationProperties.SetAutomationId(
                manageAliases, "ExplorerTypeSearch.GlobalSearchAliasesSettingsManage");
            var aliasActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            aliasActions.Children.Add(BuildAliasRulesButton());
            aliasActions.Children.Add(manageAliases);
            SettingsHost.Children.Add(SettingsRow(
                null,
                "Type @alias as the first word to search one folder. A matching alias turns the query green.",
                aliasActions));
            if (_aliasRulesOpen)
                SettingsHost.Children.Add(BuildAliasRulesTable());

            SettingsHost.Children.Add(SettingsGroup("My lists", "FolderListForeground", _listCount));
            Border manageLists = ActionButton(
                "Manage…",
                () => ListsManageRequested?.Invoke(this, EventArgs.Empty));
            System.Windows.Automation.AutomationProperties.SetAutomationId(
                manageLists, "ExplorerTypeSearch.GlobalSearchListsSettingsManage");
            SettingsHost.Children.Add(SettingsRow(
                null,
                "Type @name as the first word to see only your picked files and folders.",
                manageLists));

            var note = new TextBlock
            {
                Text = "Favourites are managed from the Favourites page — the sliders button on the "
                    + "Favourites header. Each favourite has its own PANEL and SEARCH switch. History "
                    + "is shared by both surfaces; Recent remembers what you opened from Global Search. "
                    + "Turning Global Search off removes its shortcut and window, while every list "
                    + "stays saved.",
                FontSize = AppTheme.FontSize("MetaFontSize", 10),
                Foreground = AppTheme.Brush("HintText"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 12, 2, 10),
            };
            SettingsHost.Children.Add(note);

            SettingsHost.Children.Add(SettingsGroup("Shortcuts"));
            SettingsHost.Children.Add(BuildShortcutReference());

            // Rule 10: the five command words are listed here because nothing
            // else on screen reveals them (docs/Search-Commands-Logic.md).
            SettingsHost.Children.Add(SettingsGroup("Type a word to open a page"));
            SettingsHost.Children.Add(BuildCommandReference());

            if (changed)
            {
                SettingsHost.Children.Add(new Border { Height = 2 });
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// Read-only reference of every key Global Search honours, rendered with
    /// the same key caps as the list footer. Nothing here is clickable.
    /// </summary>
    private UIElement BuildShortcutReference()
    {
        var rows = new StackPanel();
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Esc") },
            "Close Global Search — also from the settings and Favourites pages.", true));
        rows.Children.Add(ShortcutLine(
            new UIElement[] { ArrowKeyCap(UpGeometry), ArrowKeyCap(DownGeometry) },
            "Move the highlight."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Enter") },
            "Open the highlighted row."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Ctrl"), KeyCap("Enter") },
            "Open the containing folder."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Alt"), KeyCap("Enter") },
            "Properties of the highlighted item."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Ctrl"), KeyCap("K") },
            "Actions menu for the highlighted row."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Ctrl"), KeyCap("C") },
            "Copy the highlighted path (copies selected text when the query box has a selection)."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Ctrl"), KeyCap("Shift"), KeyCap("C") },
            "Copy the highlighted path in quotes."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Enter") },
            "Save both search keywords — in either keyword box."));
        rows.Children.Add(ShortcutLine(
            new[] { KeyCap("Enter"), KeyCap("Esc") },
            "Favourites and Excluded folders pages: Enter adds the typed path, Esc clears the box then goes back."));

        return ReferenceBox(rows);
    }

    /// <summary>
    /// The five command words and the page each opens, read-only. Reuses the
    /// shortcut reference's key caps and panel so the two references look the
    /// same (docs/Search-Commands-Logic.md rule 10).
    /// </summary>
    private UIElement BuildCommandReference()
    {
        var rows = new StackPanel();
        bool first = true;
        foreach (SearchCommand command in SearchCommands.All)
        {
            rows.Children.Add(ShortcutLine(
                new[] { KeyCap(command.Word) },
                "opens " + command.Title,
                first));
            first = false;
        }
        return ReferenceBox(rows);
    }

    /// <summary>One read-only reference panel (shortcuts, command words).</summary>
    private static UIElement ReferenceBox(UIElement child) => new Border
    {
        Padding = new Thickness(12, 10, 12, 10),
        Margin = new Thickness(0, 0, 0, 6),
        CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", 9),
        Background = AppTheme.Brush("QueryBarBackground"),
        BorderBrush = AppTheme.Brush("QueryBarBorder"),
        BorderThickness = new Thickness(1),
        Child = child,
    };

    private Grid ShortcutLine(IReadOnlyList<UIElement> keys, string description, bool first = false)
    {
        var keyHost = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 96,
            Margin = new Thickness(0, 0, 10, 0),
        };
        foreach (UIElement key in keys)
            keyHost.Children.Add(key);

        var text = new TextBlock
        {
            Text = description,
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush("HintText"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var grid = new Grid { Margin = new Thickness(0, first ? 0 : 6, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(text, 1);
        grid.Children.Add(keyHost);
        grid.Children.Add(text);
        return grid;
    }

    private Border KeyCap(string text) => KeyCapBorder(new TextBlock
    {
        Text = text,
        FontSize = AppTheme.FontSize("KeyCapLabelSize", 9),
        Foreground = AppTheme.Brush("KeyCapText"),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    });

    private Border ArrowKeyCap(Geometry geometry) => KeyCapBorder(new System.Windows.Shapes.Path
    {
        Data = geometry,
        Width = AppTheme.Double("KeyCapIconSize", 8),
        Height = AppTheme.Double("KeyCapIconSize", 8),
        Stretch = Stretch.Uniform,
        Stroke = AppTheme.Brush("KeyCapText"),
        StrokeThickness = AppTheme.Double("KeyCapIconStroke", 1.5),
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    });

    private Border KeyCapBorder(UIElement content) => new()
    {
        MinWidth = AppTheme.Double("KeyCapMinWidth", 22),
        Height = AppTheme.Double("KeyCapHeight", 16),
        Padding = AppTheme.Thickness("KeyCapPadding", new Thickness(6, 0, 6, 0)),
        Margin = new Thickness(0, 0, 4, 0),
        CornerRadius = AppTheme.CornerRadius("KeyCapCornerRadius", 4),
        Background = AppTheme.Brush("KeyCapBackground"),
        BorderBrush = AppTheme.Brush("KeyCapBorder"),
        BorderThickness = new Thickness(1),
        VerticalAlignment = VerticalAlignment.Center,
        Child = content,
    };

    /// <summary>
    /// The two editable keyword boxes. The colon is added by the controller;
    /// Enter in either box saves both. Never throws out of the handlers.
    /// </summary>
    private UIElement BuildKeywordsEditor(
        string folderKeyword, string fileKeyword, string? keywordError)
    {
        var host = new StackPanel { Margin = new Thickness(2, 0, 2, 0) };
        TextBox? folderBox = null;
        TextBox? fileBox = null;
        void Save() => KeywordsSubmitted?.Invoke(
            folderBox?.Text ?? string.Empty, fileBox?.Text ?? string.Empty);

        folderBox = KeywordBox(
            folderKeyword, "ExplorerTypeSearch.GlobalSearchFolderKeyword", "Folder keyword", Save);
        fileBox = KeywordBox(
            fileKeyword, "ExplorerTypeSearch.GlobalSearchFileKeyword", "File keyword", Save);
        host.Children.Add(KeywordRow("Folder keyword", folderBox));
        host.Children.Add(KeywordRow("File keyword", fileBox));
        host.Children.Add(new TextBlock
        {
            Text = "One word of letters or numbers. The : is added automatically; blank restores the default.",
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            Foreground = AppTheme.Brush("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 4, 2, 0),
        });
        if (!string.IsNullOrEmpty(keywordError))
        {
            host.Children.Add(new TextBlock
            {
                Text = keywordError,
                FontSize = AppTheme.FontSize("MetaFontSize", 10),
                Foreground = AppTheme.Brush("EngineStatusStopped"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 4, 2, 0),
            });
        }
        Border save = ActionButton("Save keywords", Save);
        save.Margin = new Thickness(2, 8, 0, 4);
        host.Children.Add(save);
        return host;
    }

    private TextBox KeywordBox(string text, string automationId, string name, Action save)
    {
        var box = new TextBox
        {
            Text = text ?? string.Empty,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = AppTheme.Brush("QueryTextForeground"),
            CaretBrush = AppTheme.Brush("MatchHighlight"),
            FontSize = AppTheme.FontSize("PathFontSize", 12),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            MaxLength = SearchKindWords.MaxWordLetters + 1,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, automationId);
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                save();
            }
        };
        return box;
    }

    private UIElement KeywordRow(string label, TextBox box)
    {
        var host = new Border
        {
            Height = 32,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(2, 0, 2, 6),
            Background = AppTheme.Brush("QueryBarBackground"),
            BorderBrush = AppTheme.Brush("QueryBarBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            Child = box,
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var name = new TextBlock
        {
            Text = label,
            FontSize = AppTheme.FontSize("PathFontSize", 12),
            Foreground = AppTheme.Brush("SecondaryText"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(host, 1);
        grid.Children.Add(name);
        grid.Children.Add(host);
        return grid;
    }

    /// <summary>
    /// The Max results control on the settings page: − pill + slider, the same
    /// shape the Explorer popup's lens menu uses, so one gesture language
    /// across both surfaces. Moving it raises <see cref="MaxResultsChanged"/>
    /// (the controller persists and re-runs the query); this page only paints.
    /// </summary>
    private UIElement BuildMaxResultsControl()
    {
        var pill = new TextBlock
        {
            Text = _maxResults.ToString(),
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = AppTheme.Brush("PrimaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MinWidth = 26,
            TextAlignment = TextAlignment.Center,
        };
        var slider = new Slider
        {
            Minimum = GlobalSearchSettings.MinMaxResults,
            Maximum = GlobalSearchSettings.MaxMaxResults,
            Value = _maxResults,
            TickFrequency = 5,
            IsSnapToTickEnabled = true,
            SmallChange = 5,
            LargeChange = 10,
            Width = 150,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0),
            Focusable = false,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(
            slider, "ExplorerTypeSearch.GlobalSearchMaxResultsSlider");
        System.Windows.Automation.AutomationProperties.SetName(slider, "Maximum results");

        Border Step(string glyph, int delta, string tip, string automationId)
        {
            Border button = BuildGlyphButton(
                Geometry.Empty, false, tip, automationId,
                () => Pick(GlobalSearchSettings.ClampMaxResults(_maxResults + delta)));
            // A glyph-less step button needs its own text: keep the popup's
            // −/+ affordance readably.
            button.Child = new TextBlock
            {
                Text = glyph,
                FontSize = AppTheme.FontSize("PathFontSize", 12),
                Foreground = AppTheme.Brush("SecondaryText"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            return button;
        }

        void Pick(int value)
        {
            int clamped = GlobalSearchSettings.ClampMaxResults(value);
            if (clamped == _maxResults)
                return;
            _maxResults = clamped;
            pill.Text = clamped.ToString();
            _suppressMaxResultsEcho = true;
            try { slider.Value = clamped; }
            finally { _suppressMaxResultsEcho = false; }
            MaxResultsChanged?.Invoke(clamped);
        }

        slider.ValueChanged += (_, e) =>
        {
            if (_suppressMaxResultsEcho)
                return;
            Pick((int)Math.Round(e.NewValue));
        };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(Step("−", -5, "Show fewer results",
            "ExplorerTypeSearch.GlobalSearchMaxResultsDecrease"));
        row.Children.Add(slider);
        row.Children.Add(Step("+", 5, "Show more results",
            "ExplorerTypeSearch.GlobalSearchMaxResultsIncrease"));
        row.Children.Add(new Border
        {
            Background = AppTheme.Brush("KeyCapBackground"),
            BorderBrush = AppTheme.Brush("KeyCapBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = AppTheme.CornerRadius("KeyCapCornerRadius", 4),
            Padding = new Thickness(8, 3, 8, 3),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = pill,
        });
        return row;
    }

    /// <summary>
    /// The Order control on the settings page: two pills, one per whole-disk
    /// order (owner requirement 2026-11-22). Picking one raises
    /// <see cref="OrderChanged"/> (the controller saves and re-runs the
    /// query); this page only paints, exactly like the Max results control.
    /// </summary>
    private UIElement BuildOrderControl()
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        row.Children.Add(OrderPill(
            "Best match", "ExplorerTypeSearch.GlobalSearchOrderRelevance",
            GlobalSearchOrder.Relevance));
        Border shortest = OrderPill(
            "Shortest path", "ExplorerTypeSearch.GlobalSearchOrderShortestPath",
            GlobalSearchOrder.ShortestPath);
        shortest.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(shortest);
        return row;
    }

    /// <summary>One selected/unselected pill of the Order control.</summary>
    private Border OrderPill(string text, string automationId, GlobalSearchOrder value)
    {
        bool on = _order == value;
        var pill = new Border
        {
            Height = 26,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = on ? AppTheme.Brush("BrandPillBackground") : AppTheme.Brush("QueryBarBackground"),
            BorderBrush = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("PillBorder"),
            Cursor = Cursors.Hand,
            Child = new TextBlock
            {
                Text = text,
                FontSize = AppTheme.FontSize("StatusFontSize", 11),
                FontWeight = AppTheme.PillFontWeight(),
                Foreground = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("SecondaryText"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(pill, automationId);
        System.Windows.Automation.AutomationProperties.SetName(pill, text);
        pill.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_order == value)
                return;
            // The controller saves the pick and repaints the page (both pills
            // and the row's sentence) in its own Paint, exactly like the
            // History switch; this view never re-enters ShowSettings itself.
            OrderChanged?.Invoke(value);
        };
        return pill;
    }

    /// <summary>
    /// One settings group heading. A group that owns a list kind carries the
    /// same colour as that list's section header and rows (owner decision
    /// 2026-11-17); neutral groups keep <c>HintText</c>. Never throws.
    /// </summary>
    /// <summary>
    /// A settings section title in its list colour. The optional count is
    /// drawn once, here, and never repeated as a row title inside the tile.
    /// </summary>
    private UIElement SettingsGroup(string title, string? brushToken = null, int? count = null)
    {
        var brush = AppTheme.Brush(brushToken ?? "HintText");
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(2, 14, 2, 6),
        };
        row.Children.Add(new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            Foreground = brush,
            VerticalAlignment = VerticalAlignment.Center,
        });
        if (count is int value)
        {
            row.Children.Add(new TextBlock
            {
                Text = "· " + value,
                FontFamily = AppTheme.MonoFontFamily(),
                FontSize = AppTheme.FontSize("MetaFontSize", 10),
                Foreground = brush,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        return row;
    }

    private Border SettingsRow(string? name, string description, UIElement action)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var text = new StackPanel();
        if (!string.IsNullOrWhiteSpace(name))
        {
            text.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = AppTheme.FontSize("PathFontSize", 12),
                Foreground = AppTheme.Brush("PrimaryText"),
            });
        }
        text.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush("HintText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0),
        });
        Grid.SetColumn(text, 0);
        grid.Children.Add(text);
        Grid.SetColumn(action, 1);
        action.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 0, 0, 0));
        action.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        grid.Children.Add(action);

        return new Border
        {
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 6),
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", 9),
            Background = AppTheme.Brush("QueryBarBackground"),
            BorderBrush = AppTheme.Brush("QueryBarBorder"),
            BorderThickness = new Thickness(1),
            Child = grid,
        };
    }

    /// <summary>
    /// The small "i" affordance on the Folder aliases settings row: shows or
    /// hides the alias-rules card. It is a toggle, not a page — the settings
    /// page stays where it is.
    /// </summary>
    private Border BuildAliasRulesButton()
    {
        var label = new TextBlock
        {
            Text = "i",
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = AppTheme.PillFontWeight(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = _aliasRulesOpen
                ? AppTheme.Brush("MatchHighlight")
                : AppTheme.Brush("SecondaryText"),
        };
        var button = new Border
        {
            MinWidth = 26,
            Height = 24,
            Padding = new Thickness(6, 0, 6, 0),
            Margin = new Thickness(0, 0, 6, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = _aliasRulesOpen
                ? AppTheme.Brush("BrandPillBackground")
                : AppTheme.Brush("QueryBarBackground"),
            BorderBrush = _aliasRulesOpen
                ? AppTheme.Brush("MatchHighlight")
                : AppTheme.Brush("PillBorder"),
            Child = label,
            Cursor = Cursors.Hand,
            ToolTip = _aliasRulesOpen ? "Hide the alias rules" : "What counts as an alias",
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(
            button, "ExplorerTypeSearch.GlobalSearchAliasesRules");
        System.Windows.Automation.AutomationProperties.SetName(
            button, "What counts as an alias");
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _aliasRulesOpen = !_aliasRulesOpen;
            try { ShowSettingsFromState(); } catch { }
        };
        button.MouseEnter += (_, _) => button.Background = AppTheme.Brush("HoverBackground");
        button.MouseLeave += (_, _) =>
            button.Background = _aliasRulesOpen
                ? AppTheme.Brush("BrandPillBackground")
                : AppTheme.Brush("QueryBarBackground");
        return button;
    }

    /// <summary>
    /// The alias-versus-snippet rules table (owner request 2026-11-13): what
    /// an alias may contain beside a snippet trigger, so the two never have to
    /// be guessed at. One row per rule, with the alias and snippet cells side
    /// by side and the exact wording kept to short phrases.
    /// </summary>
    private UIElement BuildAliasRulesTable()
    {
        var rows = new StackPanel();
        rows.Children.Add(new TextBlock
        {
            Text = "A word is a folder alias or a snippet trigger — never both.",
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush("SecondaryText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 2, 8),
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Header row.
        AddRuleCell(grid, 0, 0, "Rule", header: true);
        AddRuleCell(grid, 0, 1, "Folder alias", header: true);
        AddRuleCell(grid, 0, 2, "Snippet trigger", header: true);
        Grid.SetColumnSpan(grid.Children[^1], 3);

        string[][] rules =
        [
            ["Starts with @", "Yes, in the search box (not stored)", "No — anywhere in the word"],
            ["Allowed characters", "only a–z, 0–9, - and _", "anything except a space"],
            ["Length", "1–16 characters", "1–32 characters"],
            ["Case", "ignored — @OD is @od", "significant — @gm@ is not @GM@"],
            ["Extra @ inside", "not allowed", "allowed — @gm@"],
            ["Trailing ~", "@od~ = that folder only", "just part of the trigger"],
            ["Example", "@od, @OD, @od~, @c", "@gm@, sig, inv-2026"],
        ];
        for (int i = 0; i < rules.Length; i++)
        {
            AddRuleCell(grid, i + 1, 0, rules[i][0]);
            AddRuleCell(grid, i + 1, 1, rules[i][1]);
            AddRuleCell(grid, i + 1, 2, rules[i][2]);
            Grid.SetColumnSpan(grid.Children[^1], 3);
        }

        var card = new Border
        {
            Padding = new Thickness(12, 10, 12, 10),
            Margin = new Thickness(0, 0, 0, 6),
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", 9),
            Background = AppTheme.Brush("QueryBarBackground"),
            BorderBrush = AppTheme.Brush("QueryBarBorder"),
            BorderThickness = new Thickness(1),
            Child = grid,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(
            card, "ExplorerTypeSearch.GlobalSearchAliasesRulesCard");
        rows.Children.Add(card);
        return rows;
    }

    /// <summary>One table cell; the first column is the rule name, headers are caps.</summary>
    private void AddRuleCell(Grid grid, int row, int column, string text, bool header = false)
    {
        if (row >= grid.RowDefinitions.Count)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cell = new TextBlock
        {
            Text = header ? text.ToUpperInvariant() : text,
            FontSize = header
                ? AppTheme.FontSize("MetaFontSize", 10)
                : AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush(header ? "HintText" : "SecondaryText"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, row == 0 ? 0 : 5, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    /// <summary>Repaints the settings page from the state it was last given.</summary>
    private void ShowSettingsFromState()
    {
        ((IGlobalSearchView)this).ShowSettings(
            _settingsOpen,
            _enabled,
            _shortcutLabel,
            _globalShowHistory,
            _folderKeyword,
            _fileKeyword,
            _keywordError,
            _maxResults,
            _hasRecentItems,
            _exclusionCount,
            _aliasCount,
            _listCount,
            _showHidden,
            _order);
    }

    private Border ToggleButton(bool on, Action<bool> changed)
    {
        var label = new TextBlock
        {
            Text = on ? "ON" : "OFF",
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = AppTheme.PillFontWeight(),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("SecondaryText"),
        };
        var button = new Border
        {
            MinWidth = 52,
            Height = 24,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = on ? AppTheme.Brush("BrandPillBackground") : AppTheme.Brush("QueryBarBackground"),
            BorderBrush = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("PillBorder"),
            Child = label,
            Cursor = Cursors.Hand,
        };
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            changed(!on);
        };
        return button;
    }

    private Border ActionButton(string text, Action onClick)
    {
        var label = new TextBlock
        {
            Text = text,
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush("SecondaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new Border
        {
            Height = 28,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = AppTheme.Brush("QueryBarBackground"),
            BorderBrush = AppTheme.Brush("PillBorder"),
            Child = label,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        button.MouseEnter += (_, _) => button.Background = AppTheme.Brush("HoverBackground");
        button.MouseLeave += (_, _) => button.Background = AppTheme.Brush("QueryBarBackground");
        return button;
    }

    // ================= favourites page =================

    void IGlobalSearchView.ShowFavouritesPage(
        bool open, IReadOnlyList<FavouriteEntry> entries, string? error)
    {
        try
        {
            bool wasOpen = _favouritesPageOpen;
            _favouritesPageOpen = open;
            FavouritesPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
            {
                FavouritePathBox.Text = string.Empty;
                FavouritePathPlaceholder.Visibility = Visibility.Visible;
                FavouritePageError.Text = string.Empty;
                FavouritePageError.Visibility = Visibility.Collapsed;
                return;
            }
            IReadOnlyList<FavouriteEntry> list = entries ?? Array.Empty<FavouriteEntry>();
            FavouritesPageCount.Text = list.Count == 1 ? "1 favourite" : $"{list.Count} favourites";
            FavouritesEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FavouritesListHost.Children.Clear();
            for (int i = 0; i < list.Count; i++)
                FavouritesListHost.Children.Add(BuildFavouritesPageRow(list[i], i, list.Count));

            if (!string.IsNullOrEmpty(error))
            {
                FavouritePageError.Text = error;
                FavouritePageError.Visibility = Visibility.Visible;
            }
            else
            {
                FavouritePageError.Text = string.Empty;
                FavouritePageError.Visibility = Visibility.Collapsed;
            }

            if (!wasOpen)
            {
                FavouritePathBox.Text = string.Empty;
                FavouritePathPlaceholder.Visibility = Visibility.Visible;
                try
                {
                    Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Input,
                        new Action(FocusFavouritePath));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// The one management-row scaffold shared by the Favourites, Excluded
    /// folders, and Folder aliases pages: the defined folder colour glyph, a
    /// title line, a path line that reads <c>Folder not found</c> when the
    /// folder is gone, then whatever action buttons the page supplies. One
    /// owner, so the three pages can never drift apart in spacing, colour, or
    /// the dead-folder sentence (docs/Favourites-Logic.md,
    /// Excluded-Paths-Logic.md, Folder-Aliases-Logic.md). Never throws.
    /// </summary>
    private Border BuildPageRow(
        string title, string path, bool exists, FrameworkElement actions,
        string iconBrush = "FolderFavouriteForeground",
        Geometry? glyph = null,
        string missingText = "Folder not found")
    {
        Border iconHost = FileIconView.CreateGlyphSlot(
            glyph ?? FolderGeometry, AppTheme.Brush(iconBrush));
        var name = new TextBlock
        {
            Text = title,
            FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
            Foreground = AppTheme.Brush("PrimaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var pathText = new TextBlock
        {
            Text = exists ? FolderPathText.ForDisplay(path) : missingText,
            FontSize = AppTheme.FontSize("SubPathFontSize", 12),
            FontStyle = exists ? AppTheme.EmphasisFontStyle() : FontStyles.Normal,
            Foreground = exists
                ? AppTheme.Brush("SubPathForeground")
                : AppTheme.Brush("EngineStatusStopped"),
            TextWrapping = TextWrapping.Wrap,
        };
        System.Windows.Automation.AutomationProperties.SetName(pathText, path);
        var text = new StackPanel();
        text.Children.Add(name);
        text.Children.Add(pathText);

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(iconHost, 0);
        Grid.SetColumn(text, 1);
        Grid.SetColumn(actions, 2);
        content.Children.Add(iconHost);
        content.Children.Add(text);
        content.Children.Add(actions);

        var row = new Border
        {
            MinHeight = 46,
            Padding = AppTheme.Thickness("RowContentMargin", new Thickness(10, 5, 10, 5)),
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", 9),
            Background = Brushes.Transparent,
            Child = content,
            ToolTip = path,
            SnapsToDevicePixels = true,
            Margin = new Thickness(0, 0, 0, 2),
        };
        RenderOptions.SetClearTypeHint(row, ClearTypeHint.Enabled);
        return row;
    }

    /// <summary>Action strip for a management row (right-aligned, shared gap).</summary>
    private static StackPanel PageRowActions() => new()
    {
        Orientation = Orientation.Horizontal,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(8, 0, 0, 0),
    };

    private Border BuildFavouritesPageRow(FavouriteEntry entry, int index, int count)
    {
        string actionPath = entry.Path;
        StackPanel actions = PageRowActions();
        actions.Children.Add(BuildToggleChip(
            FavouriteChipText.PanelLabel,
            entry.ShowInPanel,
            FavouriteChipText.PanelTooltip(entry.ShowInPanel),
            () => FavouritePanelVisibilityRequested?.Invoke(actionPath)));
        actions.Children.Add(BuildToggleChip(
            FavouriteChipText.SearchLabel,
            entry.ShowInGlobalSearch,
            FavouriteChipText.SearchTooltip(entry.ShowInGlobalSearch),
            () => FavouriteGlobalVisibilityRequested?.Invoke(actionPath)));
        actions.Children.Add(BuildGlyphButton(
            UpGeometry, false, "Move up", null,
            () => FavouriteMoveUpRequested?.Invoke(actionPath), enabled: index > 0,
            glyphSize: 12));
        actions.Children.Add(BuildGlyphButton(
            DownGeometry, false, "Move down", null,
            () => FavouriteMoveDownRequested?.Invoke(actionPath), enabled: index < count - 1,
            glyphSize: 12));
        actions.Children.Add(BuildGlyphButton(
            RemoveGeometry, false, "Remove from favourites", null,
            () => FavouriteRemoveRequested?.Invoke(actionPath), danger: true));

        return BuildPageRow(
            GlobalSearchFilter.NameOfPath(entry.Path), entry.Path, exists: true, actions,
            iconBrush: "FolderFavouriteForeground");
    }

    // ================= excluded folders page =================

    void IGlobalSearchView.ShowExclusionsPage(
        bool open, IReadOnlyList<ExcludedPathEntry> entries, string? error)
    {
        try
        {
            bool wasOpen = _exclusionsPageOpen;
            _exclusionsPageOpen = open;
            ExclusionsPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
            {
                ExcludedPathBox.Text = string.Empty;
                ExcludedPathPlaceholder.Visibility = Visibility.Visible;
                ExcludedPageError.Text = string.Empty;
                ExcludedPageError.Visibility = Visibility.Collapsed;
                return;
            }
            IReadOnlyList<ExcludedPathEntry> list = entries ?? Array.Empty<ExcludedPathEntry>();
            ExclusionsPageCount.Text = list.Count == 1
                ? "1 excluded folder"
                : $"{list.Count} excluded folders";
            ExclusionsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ExclusionsListHost.Children.Clear();
            foreach (ExcludedPathEntry entry in list)
                ExclusionsListHost.Children.Add(BuildExcludedRow(entry));

            if (!string.IsNullOrEmpty(error))
            {
                ExcludedPageError.Text = error;
                ExcludedPageError.Visibility = Visibility.Visible;
            }
            else
            {
                ExcludedPageError.Text = string.Empty;
                ExcludedPageError.Visibility = Visibility.Collapsed;
            }

            if (!wasOpen)
            {
                ExcludedPathBox.Text = string.Empty;
                ExcludedPathPlaceholder.Visibility = Visibility.Visible;
                try
                {
                    Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Input,
                        new Action(FocusExcludedPath));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private Border BuildExcludedRow(ExcludedPathEntry entry)
    {
        string actionPath = entry.Path;
        StackPanel actions = PageRowActions();
        actions.Children.Add(BuildGlyphButton(
            RemoveGeometry, false, "Remove from excluded folders", null,
            () => ExcludedPathRemoveRequested?.Invoke(actionPath), danger: true));

        return BuildPageRow(
            GlobalSearchFilter.NameOfPath(entry.Path), entry.Path, entry.Exists, actions,
            iconBrush: entry.Exists ? "CloseGlyph" : "MutedText");
    }

    // ================= folder aliases page =================

    void IGlobalSearchView.ShowAliasesPage(
        bool open, IReadOnlyList<FolderAliasPageEntry> entries, string? error)
    {
        try
        {
            bool wasOpen = _aliasesPageOpen;
            _aliasesPageOpen = open;
            AliasesPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
            {
                AliasNameBox.Text = string.Empty;
                AliasNamePlaceholder.Visibility = Visibility.Visible;
                AliasPathBox.Text = string.Empty;
                AliasPathPlaceholder.Visibility = Visibility.Visible;
                AliasPageError.Text = string.Empty;
                AliasPageError.Visibility = Visibility.Collapsed;
                return;
            }
            IReadOnlyList<FolderAliasPageEntry> list =
                entries ?? Array.Empty<FolderAliasPageEntry>();
            AliasesPageCount.Text = list.Count == 1
                ? "1 alias"
                : $"{list.Count} aliases";
            AliasesEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            AliasesListHost.Children.Clear();
            foreach (FolderAliasPageEntry entry in list)
                AliasesListHost.Children.Add(BuildAliasRow(entry));

            if (!string.IsNullOrEmpty(error))
            {
                AliasPageError.Text = error;
                AliasPageError.Visibility = Visibility.Visible;
            }
            else
            {
                AliasPageError.Text = string.Empty;
                AliasPageError.Visibility = Visibility.Collapsed;
            }

            // A rename that no longer names a saved alias succeeded: leave the
            // mode and reset the boxes. A refusal keeps both for correction.
            if (_renamingFolderAlias is not null)
            {
                bool gone = true;
                foreach (FolderAliasPageEntry row in list)
                {
                    if (string.Equals(row.Alias, _renamingFolderAlias, StringComparison.OrdinalIgnoreCase))
                    {
                        gone = false;
                        break;
                    }
                }
                if (gone)
                {
                    CancelFolderAliasRename();
                    AliasNameBox.Text = string.Empty;
                    AliasNamePlaceholder.Visibility = Visibility.Visible;
                    AliasPathBox.Text = string.Empty;
                    AliasPathPlaceholder.Visibility = Visibility.Visible;
                }
            }

            if (!wasOpen)
            {
                AliasNameBox.Text = string.Empty;
                AliasNamePlaceholder.Visibility = Visibility.Visible;
                AliasPathBox.Text = string.Empty;
                AliasPathPlaceholder.Visibility = Visibility.Visible;
                try
                {
                    Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Input,
                        new Action(FocusAliasName));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// One saved alias: <c>@alias</c>, the full folder path and ×. A folder
    /// that is gone stays listed as <c>Folder not found</c> so × can remove it.
    /// </summary>
    private Border BuildAliasRow(FolderAliasPageEntry entry)
    {
        string actionAlias = entry.Alias;
        StackPanel actions = PageRowActions();
        actions.Children.Add(BuildTextButton(
            "Rename", "Rename this alias (the folder stays)",
            () => StartFolderAliasRename(entry)));
        actions.Children.Add(BuildGlyphButton(
            RemoveGeometry, false, "Remove folder alias", null,
            () => AliasRemoveRequested?.Invoke(actionAlias), danger: true));

        return BuildPageRow(
            "@" + entry.Alias, entry.Path, entry.Exists, actions,
            iconBrush: entry.Exists ? "FolderAliasForeground" : "MutedText");
    }

    /// <summary>
    /// Small neutral text button for management rows (Rename, Open), matching
    /// the Sort button's quiet chrome so rows stay scannable. Never throws.
    /// </summary>
    private Border BuildTextButton(string label, string tooltip, Action onClick)
    {
        var text = new TextBlock
        {
            Text = label,
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush("SecondaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = new Border
        {
            Height = 26,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            BorderBrush = AppTheme.Brush("PillBorder"),
            Child = text,
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            try { onClick(); } catch { }
        };
        chip.MouseEnter += (_, _) =>
        {
            try { chip.Background = AppTheme.Brush("HoverBackground"); } catch { }
        };
        chip.MouseLeave += (_, _) =>
        {
            try { chip.Background = Brushes.Transparent; } catch { }
        };
        return chip;
    }

    /// <summary>
    /// Starts a folder-alias rename: the add boxes show the old values and
    /// Add becomes Save. Esc clears, then cancels, then goes back. Never throws.
    /// </summary>
    private void StartFolderAliasRename(FolderAliasPageEntry entry)
    {
        try
        {
            _renamingFolderAlias = entry.Alias;
            AliasNameBox.Text = entry.Alias;
            AliasNamePlaceholder.Visibility = Visibility.Collapsed;
            AliasPathBox.Text = entry.Path;
            AliasPathPlaceholder.Visibility = string.IsNullOrEmpty(entry.Path)
                ? Visibility.Visible
                : Visibility.Collapsed;
            AliasesAddLabel.Text = "Save";
            FocusAliasName();
        }
        catch { }
    }

    private void CancelFolderAliasRename()
    {
        try
        {
            _renamingFolderAlias = null;
            AliasesAddLabel.Text = "Add";
        }
        catch { }
    }

    // ================= my lists page =================

    void IGlobalSearchView.ShowListsPage(
        bool open, IReadOnlyList<ListAliasPageEntry> entries, string? error)
    {
        try
        {
            bool wasOpen = _listsPageOpen;
            _listsPageOpen = open;
            ListsPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
            {
                ListNameBox.Text = string.Empty;
                ListNamePlaceholder.Visibility = Visibility.Visible;
                ListsPageError.Text = string.Empty;
                ListsPageError.Visibility = Visibility.Collapsed;
                _renamingList = null;
                ListsAddLabel.Text = "Add";
                return;
            }
            IReadOnlyList<ListAliasPageEntry> list =
                entries ?? Array.Empty<ListAliasPageEntry>();
            ListsPageCount.Text = list.Count == 1
                ? "1 list"
                : $"{list.Count} lists";
            ListsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ListsListHost.Children.Clear();
            foreach (ListAliasPageEntry entry in list)
                ListsListHost.Children.Add(BuildListRow(entry));

            // A rename that no longer names a saved list succeeded: leave the
            // mode and reset the boxes. A refusal keeps both for correction.
            if (_renamingList is not null)
            {
                bool gone = true;
                foreach (ListAliasPageEntry entry in list)
                {
                    if (string.Equals(entry.Alias, _renamingList, StringComparison.OrdinalIgnoreCase))
                    {
                        gone = false;
                        break;
                    }
                }
                if (gone)
                {
                    _renamingList = null;
                    ListsAddLabel.Text = "Add";
                    ListNameBox.Text = string.Empty;
                    ListNamePlaceholder.Visibility = Visibility.Visible;
                }
            }

            if (!string.IsNullOrEmpty(error))
            {
                ListsPageError.Text = error;
                ListsPageError.Visibility = Visibility.Visible;
            }
            else
            {
                ListsPageError.Text = string.Empty;
                ListsPageError.Visibility = Visibility.Collapsed;
            }

            if (!wasOpen)
            {
                ListNameBox.Text = string.Empty;
                ListNamePlaceholder.Visibility = Visibility.Visible;
                try
                {
                    Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Input,
                        new Action(FocusListName));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// One saved list: <c>@name</c>, its item count, Rename, Open and ×.
    /// </summary>
    private Border BuildListRow(ListAliasPageEntry entry)
    {
        string actionAlias = entry.Alias;
        StackPanel actions = PageRowActions();
        actions.Children.Add(BuildTextButton(
            "Rename", "Rename this list (its files and folders stay)",
            () => StartListRename(entry)));
        actions.Children.Add(BuildTextButton(
            "Open", "Show this list's files and folders",
            () => ListOpenRequested?.Invoke(actionAlias)));
        actions.Children.Add(BuildGlyphButton(
            RemoveGeometry, false, "Remove list", null,
            () => ListRemoveRequested?.Invoke(actionAlias), danger: true));

        string count = entry.Count == 1 ? "1 item" : $"{entry.Count} items";
        return BuildPageRow(
            "@" + entry.Alias, count, exists: true, actions,
            iconBrush: "FolderListForeground");
    }

    /// <summary>
    /// Starts a list rename: the name box shows the old name and Add becomes
    /// Save. Esc clears, then cancels, then goes back. Never throws.
    /// </summary>
    private void StartListRename(ListAliasPageEntry entry)
    {
        try
        {
            _renamingList = entry.Alias;
            ListNameBox.Text = entry.Alias;
            ListNamePlaceholder.Visibility = Visibility.Collapsed;
            ListsAddLabel.Text = "Save";
            FocusListName();
        }
        catch { }
    }

    // ================= list items page =================

    void IGlobalSearchView.ShowListItemsPage(
        bool open, string alias, IReadOnlyList<ListAliasItemEntry> entries, string? error)
    {
        try
        {
            bool wasOpen = _listItemsPageOpen;
            _listItemsPageOpen = open;
            if (open)
                _listItemsAlias = alias ?? string.Empty;
            ListItemsPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
            {
                ListItemPathBox.Text = string.Empty;
                ListItemPathPlaceholder.Visibility = Visibility.Visible;
                ListItemsPageError.Text = string.Empty;
                ListItemsPageError.Visibility = Visibility.Collapsed;
                return;
            }
            IReadOnlyList<ListAliasItemEntry> list =
                entries ?? Array.Empty<ListAliasItemEntry>();
            ListItemsTitle.Text = "@" + _listItemsAlias;
            ListItemsPageCount.Text = list.Count == 1
                ? "1 item"
                : $"{list.Count} items";
            ListItemsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ListItemsListHost.Children.Clear();
            for (int i = 0; i < list.Count; i++)
                ListItemsListHost.Children.Add(BuildListItemRow(_listItemsAlias, list[i], i, list.Count));

            if (!string.IsNullOrEmpty(error))
            {
                ListItemsPageError.Text = error;
                ListItemsPageError.Visibility = Visibility.Visible;
            }
            else
            {
                ListItemsPageError.Text = string.Empty;
                ListItemsPageError.Visibility = Visibility.Collapsed;
            }

            if (!wasOpen)
            {
                ListItemPathBox.Text = string.Empty;
                ListItemPathPlaceholder.Visibility = Visibility.Visible;
                try
                {
                    Dispatcher.BeginInvoke(
                        System.Windows.Threading.DispatcherPriority.Input,
                        new Action(FocusListItemPath));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    /// <summary>
    /// One picked file or folder: up, down and ×. A missing path stays
    /// greyed so × can remove it.
    /// </summary>
    private Border BuildListItemRow(string alias, ListAliasItemEntry entry, int index, int count)
    {
        string actionAlias = alias;
        string actionPath = entry.Path;
        StackPanel actions = PageRowActions();
        actions.Children.Add(BuildGlyphButton(
            UpGeometry, false, "Move up", null,
            () => ListItemMoveRequested?.Invoke(actionAlias, actionPath, -1), enabled: index > 0,
            glyphSize: 12));
        actions.Children.Add(BuildGlyphButton(
            DownGeometry, false, "Move down", null,
            () => ListItemMoveRequested?.Invoke(actionAlias, actionPath, 1), enabled: index < count - 1,
            glyphSize: 12));
        actions.Children.Add(BuildGlyphButton(
            RemoveGeometry, false, "Remove from list", null,
            () => ListItemRemoveRequested?.Invoke(actionAlias, actionPath), danger: true));

        string missing = entry.IsFolder ? "Folder not found" : "File not found";
        return BuildPageRow(
            GlobalSearchFilter.NameOfPath(entry.Path), entry.Path, entry.Exists, actions,
            iconBrush: entry.IsFolder ? "FolderListForeground" : "SecondaryText",
            glyph: entry.IsFolder ? FolderGeometry : FileGeometry,
            missingText: missing);
    }

    private Border BuildToggleChip(string label, bool on, string tooltip, Action onClick)
    {
        var text = new TextBlock
        {
            Text = label + (on ? " ON" : " OFF"),
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("SecondaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = new Border
        {
            Height = 21,
            Padding = new Thickness(7, 0, 7, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = on ? AppTheme.Brush("BrandPillBackground") : AppTheme.Brush("QueryBarBackground"),
            BorderBrush = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("PillBorder"),
            Child = text,
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        chip.MouseEnter += (_, _) => chip.Background = AppTheme.Brush("HoverBackground");
        chip.MouseLeave += (_, _) =>
            chip.Background = on
                ? AppTheme.Brush("BrandPillBackground")
                : AppTheme.Brush("QueryBarBackground");
        return chip;
    }

    /// <summary>Sliders button on the Favourites header: opens the management page.</summary>
    private Border BuildFavouritesManageButton()
    {
        var lines = new Path
        {
            Data = Freeze("M1,3.2 L12,3.2 M1,7 L12,7 M1,10.8 L12,10.8"),
            Stroke = AppTheme.Brush("MutedText"),
            StrokeThickness = 1.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        var knobs = new Path
        {
            Data = Freeze(
                "M4,1.9 A1.3,1.3 0 1,1 4,4.5 A1.3,1.3 0 1,1 4,1.9 Z "
                + "M8.5,5.7 A1.3,1.3 0 1,1 8.5,8.3 A1.3,1.3 0 1,1 8.5,5.7 Z "
                + "M5.5,9.5 A1.3,1.3 0 1,1 5.5,12.1 A1.3,1.3 0 1,1 5.5,9.5 Z"),
            Fill = AppTheme.Brush("MutedText"),
        };
        var glyph = new Grid { Width = 13, Height = 13 };
        glyph.Children.Add(lines);
        glyph.Children.Add(knobs);
        var button = new Border
        {
            Width = 26,
            Height = 20,
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderBrush = AppTheme.Brush("PillBorder"),
            BorderThickness = new Thickness(1),
            Background = Brushes.Transparent,
            Child = glyph,
            ToolTip = "Manage favourites",
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
        };
        button.SetValue(
            System.Windows.Automation.AutomationProperties.AutomationIdProperty,
            "ExplorerTypeSearch.GlobalSearchFavouritesManage");
        button.SetValue(
            System.Windows.Automation.AutomationProperties.NameProperty,
            "Manage favourites");
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            FavouritesManageRequested?.Invoke(this, EventArgs.Empty);
        };
        button.MouseEnter += (_, _) => button.Background = AppTheme.Brush("HoverBackground");
        button.MouseLeave += (_, _) => button.Background = Brushes.Transparent;
        return button;
    }

    private void GearButton_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    private void FocusSearchInternal()
    {
        try
        {
            QueryBox.Focus();
            Keyboard.Focus(QueryBox);
        }
        catch { }
    }

    private void FocusFavouritePath()
    {
        try
        {
            FavouritePathBox.Focus();
            Keyboard.Focus(FavouritePathBox);
            FavouritePathBox.CaretIndex = FavouritePathBox.Text.Length;
        }
        catch { }
    }

    private void FavouritesBack_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        FavouritesPageClosed?.Invoke(this, EventArgs.Empty);
    }

    private void FavouriteAdd_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SubmitFavouriteFromBox();
    }

    private void FavouritePathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            FavouritePathPlaceholder.Visibility =
                string.IsNullOrEmpty(FavouritePathBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
        catch { }
    }

    /// <summary>
    /// Reads the add box, refuses an empty line locally, clears the box, and
    /// hands the path to the controller. The controller paints any plain
    /// error (not found / duplicate). Never throws.
    /// </summary>
    private void SubmitFavouriteFromBox()
    {
        try
        {
            string typed = (FavouritePathBox.Text ?? string.Empty).Trim();
            if (typed.Length == 0)
            {
                FavouritePageError.Text = "Type a folder path.";
                FavouritePageError.Visibility = Visibility.Visible;
                return;
            }
            FavouritePathBox.Text = string.Empty;
            FavouritePageError.Text = string.Empty;
            FavouritePageError.Visibility = Visibility.Collapsed;
            FavouritePathSubmitted?.Invoke(typed);
        }
        catch { }
    }

    private void FocusExcludedPath()
    {
        try
        {
            ExcludedPathBox.Focus();
            Keyboard.Focus(ExcludedPathBox);
            ExcludedPathBox.CaretIndex = ExcludedPathBox.Text.Length;
        }
        catch { }
    }

    private void ExclusionsBack_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ExclusionsPageClosed?.Invoke(this, EventArgs.Empty);
    }

    private void ExcludedPathAdd_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SubmitExcludedFromBox();
    }

    private void ExcludedPathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            ExcludedPathPlaceholder.Visibility =
                string.IsNullOrEmpty(ExcludedPathBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
        catch { }
    }

    /// <summary>
    /// Reads the add box, refuses an empty line locally, clears the box, and
    /// hands the path to the controller. The controller paints any plain
    /// error (not found / duplicate). Never throws.
    /// </summary>
    private void SubmitExcludedFromBox()
    {
        try
        {
            string typed = (ExcludedPathBox.Text ?? string.Empty).Trim();
            if (typed.Length == 0)
            {
                ExcludedPageError.Text = "Type a folder path.";
                ExcludedPageError.Visibility = Visibility.Visible;
                return;
            }
            ExcludedPathBox.Text = string.Empty;
            ExcludedPageError.Text = string.Empty;
            ExcludedPageError.Visibility = Visibility.Collapsed;
            ExcludedPathSubmitted?.Invoke(typed);
        }
        catch { }
    }

    private void FocusAliasName()
    {
        try
        {
            AliasNameBox.Focus();
            Keyboard.Focus(AliasNameBox);
            AliasNameBox.CaretIndex = AliasNameBox.Text.Length;
        }
        catch { }
    }

    private void AliasesBack_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        AliasesPageClosed?.Invoke(this, EventArgs.Empty);
    }

    private void AliasAdd_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SubmitAliasFromBoxes();
    }

    private void AliasNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            AliasNamePlaceholder.Visibility =
                string.IsNullOrEmpty(AliasNameBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
        catch { }
    }

    private void AliasPathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            AliasPathPlaceholder.Visibility =
                string.IsNullOrEmpty(AliasPathBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
        catch { }
    }

    private void FocusListName()
    {
        try
        {
            ListNameBox.Focus();
            Keyboard.Focus(ListNameBox);
            ListNameBox.CaretIndex = ListNameBox.Text.Length;
        }
        catch { }
    }

    private void FocusListItemPath()
    {
        try
        {
            ListItemPathBox.Focus();
            Keyboard.Focus(ListItemPathBox);
            ListItemPathBox.CaretIndex = ListItemPathBox.Text.Length;
        }
        catch { }
    }

    private void ListsBack_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ListsPageClosed?.Invoke(this, EventArgs.Empty);
    }

    private void ListsAdd_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SubmitListFromBox();
    }

    private void ListNameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            ListNamePlaceholder.Visibility =
                string.IsNullOrEmpty(ListNameBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
        catch { }
    }

    /// <summary>
    /// Hands the name box to the controller, which owns every sentence. While
    /// renaming, Add is Save for the old name. The box is kept when the
    /// controller refuses, so the owner can correct it. Never throws.
    /// </summary>
    private void SubmitListFromBox()
    {
        try
        {
            string name = (ListNameBox.Text ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                ListsPageError.Text = _renamingList is null
                    ? "Type an alias name to start a list."
                    : "Type a new name first.";
                ListsPageError.Visibility = Visibility.Visible;
                return;
            }
            ListsPageError.Text = string.Empty;
            ListsPageError.Visibility = Visibility.Collapsed;
            if (_renamingList is not null)
                ListRenameRequested?.Invoke(_renamingList, name);
            else
                ListSubmitted?.Invoke(name);
            // A refusal paints its own sentence; a success leaves the mode
            // and clears the box (ShowListsPage detects the renamed-away name).
            if (string.IsNullOrEmpty(ListsPageError.Text))
            {
                if (_renamingList is null)
                {
                    ListNameBox.Text = string.Empty;
                    ListNamePlaceholder.Visibility = Visibility.Visible;
                    FocusListName();
                }
            }
        }
        catch { }
    }

    private void ListItemsBack_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ListItemsPageClosed?.Invoke(this, EventArgs.Empty);
    }

    private void ListItemsAdd_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SubmitListItemFromBox();
    }

    private void ListItemPathBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            ListItemPathPlaceholder.Visibility =
                string.IsNullOrEmpty(ListItemPathBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }
        catch { }
    }

    /// <summary>
    /// Hands the path box to the controller, which owns every sentence. The
    /// box is kept when the controller refuses. Never throws.
    /// </summary>
    private void SubmitListItemFromBox()
    {
        try
        {
            string path = (ListItemPathBox.Text ?? string.Empty).Trim();
            if (path.Length == 0)
            {
                ListItemsPageError.Text = "Type a file or folder path to add.";
                ListItemsPageError.Visibility = Visibility.Visible;
                return;
            }
            ListItemsPageError.Text = string.Empty;
            ListItemsPageError.Visibility = Visibility.Collapsed;
            ListItemSubmitted?.Invoke(_listItemsAlias, path);
            // A refusal paints its own sentence; a success clears the box.
            if (string.IsNullOrEmpty(ListItemsPageError.Text))
            {
                ListItemPathBox.Text = string.Empty;
                ListItemPathPlaceholder.Visibility = Visibility.Visible;
                FocusListItemPath();
            }
        }
        catch { }
    }

    /// <summary>
    /// Fills the path box from a file picker. A folder path can be typed or
    /// pasted into the dialog's file-name box; Add validates it. Never throws.
    /// </summary>
    private void ListItemsBrowse_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        try
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Pick a file, or type a folder path",
                Filter = "All files|*.*",
                CheckFileExists = false,
            };
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.FileName))
            {
                ListItemPathBox.Text = dialog.FileName;
                ListItemPathPlaceholder.Visibility = Visibility.Collapsed;
            }
            FocusListItemPath();
        }
        catch { }
    }

    private void ListItemsSort_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        try { ListSortRequested?.Invoke(_listItemsAlias); } catch { }
    }

    /// <summary>
    /// Hands both boxes to the controller, which owns every sentence (blank,
    /// bad shape, duplicate, missing folder). The boxes are kept when the
    /// controller refuses, so the owner can correct one field instead of
    /// retyping the path. Never throws.
    /// </summary>
    private void SubmitAliasFromBoxes()
    {
        try
        {
            string alias = (AliasNameBox.Text ?? string.Empty).Trim();
            string path = (AliasPathBox.Text ?? string.Empty).Trim();
            if (_renamingFolderAlias is not null)
            {
                // Rename keeps the folder: only the new name matters.
                if (alias.Length == 0)
                {
                    AliasPageError.Text = "Type a new name first.";
                    AliasPageError.Visibility = Visibility.Visible;
                    return;
                }
                AliasPageError.Text = string.Empty;
                AliasPageError.Visibility = Visibility.Collapsed;
                AliasRenameRequested?.Invoke(_renamingFolderAlias, alias);
                return;
            }
            if (alias.Length == 0 || path.Length == 0)
            {
                AliasPageError.Text = "Type an alias and a folder path.";
                AliasPageError.Visibility = Visibility.Visible;
                return;
            }
            AliasPageError.Text = string.Empty;
            AliasPageError.Visibility = Visibility.Collapsed;
            AliasSubmitted?.Invoke(alias, path);
            // A refusal paints its own sentence; a success clears both boxes.
            if (string.IsNullOrEmpty(AliasPageError.Text))
            {
                AliasNameBox.Text = string.Empty;
                AliasPathBox.Text = string.Empty;
                AliasNamePlaceholder.Visibility = Visibility.Visible;
                AliasPathPlaceholder.Visibility = Visibility.Visible;
                FocusAliasName();
            }
        }
        catch { }
    }

    private void SettingsBack_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SettingsClosed?.Invoke(this, EventArgs.Empty);
    }

    private void RecorderCancel_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        ShortcutRecordingCancelled?.Invoke(this, EventArgs.Empty);
    }

    // ================= recorder =================

    void IGlobalSearchView.SetRecorder(bool open, string? captureLabel, string? error)
    {
        try
        {
            _recorderOpen = open;
            RecorderOverlay.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
            {
                _recDown.Clear();
                _recTapGesture = null;
                _recLastTapTicks = 0;
                return;
            }
            RenderRecorderKeys(captureLabel);
            RecorderError.Text = error ?? string.Empty;
            Focus();
            Keyboard.Focus(this);
        }
        catch { }
    }

    void IGlobalSearchView.SetDismissGesture(ShortcutGesture gesture)
    {
        try
        {
            _dismissTap = gesture is not null && gesture.IsDoubleTap
                ? new DoubleTapDetector(gesture.DoubleTapModifier)
                : null;
        }
        catch { _dismissTap = null; }
    }

    /// <summary>
    /// Feeds one key to the local double-tap detector. A chord or any other
    /// key marks the tap dirty (same rules as the global detector), so
    /// Ctrl+C etc. can never close the window.
    /// </summary>
    private void ObserveDismissKey(KeyEventArgs e, bool down)
    {
        DoubleTapDetector? detector = _dismissTap;
        if (detector is null)
            return;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        int vk = ShortcutGesture.NormalizeModifierVirtualKey(KeyInterop.VirtualKeyFromKey(key));
        if (vk != detector.ModifierVirtualKey)
        {
            if (down)
                detector.OnOtherKeyPressed();
            return;
        }
        bool fired = detector.Observe(new ModifierEvent(
            vk, down, System.Diagnostics.Stopwatch.GetTimestamp()));
        if (fired)
        {
            e.Handled = true;
            DismissRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RenderRecorderKeys(string? label)
    {
        RecorderKeys.Children.Clear();
        IReadOnlyList<string> parts = string.IsNullOrWhiteSpace(label)
            ? Array.Empty<string>()
            : label.Split(" + ", StringSplitOptions.RemoveEmptyEntries);
        if (parts.Count == 0)
        {
            RecorderKeys.Children.Add(RecorderKey("?"));
            return;
        }
        for (int i = 0; i < parts.Count; i++)
        {
            if (i != 0)
            {
                RecorderKeys.Children.Add(new TextBlock
                {
                    Text = "+",
                    FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
                    Foreground = AppTheme.Brush("MutedText"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 8, 0),
                });
            }
            RecorderKeys.Children.Add(RecorderKey(parts[i]));
        }
    }

    private Border RecorderKey(string text) => new()
    {
        MinWidth = 52,
        Height = 46,
        Padding = new Thickness(14, 0, 14, 0),
        Background = AppTheme.Brush("QueryBarBackground"),
        BorderBrush = AppTheme.Brush("ScrollThumb"),
        BorderThickness = new Thickness(1, 1, 1, 3),
        CornerRadius = AppTheme.CornerRadius("RowCornerRadius", 9),
        Child = new TextBlock
        {
            Text = text,
            FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = AppTheme.Brush("PrimaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        },
    };

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        try
        {
            if (_recorderOpen)
            {
                CaptureRecorderDown(e);
                e.Handled = true;
                return;
            }
            // List items page: Esc clears the path box, else returns to My
            // lists; Enter adds. The page is exclusive with My lists.
            if (_listItemsPageOpen)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (ListItemPathBox.Text.Length > 0)
                        ListItemPathBox.Text = string.Empty;
                    else
                        ListItemsPageClosed?.Invoke(this, EventArgs.Empty);
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SubmitListItemFromBox();
                    return;
                }
                return;
            }
            // My lists page: Esc clears the name box, then cancels a rename,
            // then goes back; Enter adds (or saves a rename).
            if (_listsPageOpen)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (ListNameBox.Text.Length > 0)
                    {
                        ListNameBox.Text = string.Empty;
                    }
                    else if (_renamingList is not null)
                    {
                        _renamingList = null;
                        ListsAddLabel.Text = "Add";
                    }
                    else
                    {
                        ListsPageClosed?.Invoke(this, EventArgs.Empty);
                    }
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SubmitListFromBox();
                    return;
                }
                return;
            }
            // Folder aliases page: same key contract as the Excluded folders
            // page — Esc clears both boxes, then cancels a rename, else goes
            // back; Enter adds (or saves a rename).
            if (_aliasesPageOpen)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (AliasNameBox.Text.Length > 0 || AliasPathBox.Text.Length > 0)
                    {
                        AliasNameBox.Text = string.Empty;
                        AliasPathBox.Text = string.Empty;
                    }
                    else if (_renamingFolderAlias is not null)
                    {
                        CancelFolderAliasRename();
                    }
                    else
                    {
                        AliasesPageClosed?.Invoke(this, EventArgs.Empty);
                    }
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SubmitAliasFromBoxes();
                    return;
                }
                return;
            }
            // Excluded folders page: same key contract as the Favourites
            // page — Esc clears a non-empty add box, else goes back; Enter adds.
            if (_exclusionsPageOpen)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (ExcludedPathBox.Text.Length > 0)
                        ExcludedPathBox.Text = string.Empty;
                    else
                        ExclusionsPageClosed?.Invoke(this, EventArgs.Empty);
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SubmitExcludedFromBox();
                    return;
                }
                return;
            }
            // Favourites page: Esc clears a non-empty add box, else goes back;
            // Enter adds. Everything else types into the focused add box.
            if (_favouritesPageOpen)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (FavouritePathBox.Text.Length > 0)
                        FavouritePathBox.Text = string.Empty;
                    else
                        FavouritesPageClosed?.Invoke(this, EventArgs.Empty);
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    SubmitFavouriteFromBox();
                    return;
                }
                return;
            }
            // A second tap of the owner's gesture closes Global Search. This
            // is window-local on purpose: it works even when the global hook
            // chain is bypassed while our own window has focus.
            ObserveDismissKey(e, down: true);
            // Owner decision 2026-11-12: Esc always closes Global Search. It no
            // longer clears the typed text first, and it works on the
            // settings page too (closing the whole window, not just the page).
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                // Rule 14: with the action menu open, the first Esc closes only
                // the menu. (The ContextMenu normally swallows its own Esc; this
                // guard keeps the contract true on every WPF path.)
                if (_rowMenuOpen)
                {
                    _rowMenuOpen = false;
                    return;
                }
                DismissRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (_settingsOpen) return; // the settings page has no list-key handling
            // Row shortcuts act on the highlighted row only. Ctrl+C keeps the
            // TextBox's own copy whenever text is selected.
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            ModifierKeys mods = Keyboard.Modifiers;
            if (key == Key.K && mods == ModifierKeys.Control)
            {
                e.Handled = true;
                RequestRowMenu();
                return;
            }
            if (key == Key.C && mods == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                e.Handled = true;
                RaiseSelectedAction(GlobalSearchAction.CopyQuotedPath);
                return;
            }
            if (key == Key.C && mods == ModifierKeys.Control && QueryBox.SelectionLength == 0)
            {
                e.Handled = true;
                RaiseSelectedAction(GlobalSearchAction.CopyPath);
                return;
            }
            if (key == Key.Enter && mods == ModifierKeys.Control)
            {
                e.Handled = true;
                RaiseSelectedAction(GlobalSearchAction.OpenContainingFolder);
                return;
            }
            if (key == Key.Enter && mods == ModifierKeys.Alt)
            {
                e.Handled = true;
                RaiseSelectedAction(GlobalSearchAction.Properties);
                return;
            }
            if (e.Key == Key.Down || e.Key == Key.Up)
            {
                e.Handled = true;
                MoveSelection(e.Key == Key.Down ? 1 : -1);
                return;
            }
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                // A highlighted row is activated: a folder-alias picker row
                // fills the box with `@alias `, every other row opens. With no
                // row on screen the box may still be a live alias scope, whose
                // Enter opens the aliased folder (the controller decides).
                if (_selectedIndex >= 0 && _selectedIndex < _visibleRows.Count)
                    ActivateSelected();
                else
                    EmptyEnterPressed?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("globalsearch", AppLogger.ErrorCategory(ex));
        }
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        try
        {
            if (_recorderOpen)
            {
                CaptureRecorderUp(e);
                e.Handled = true;
                return;
            }
            if (_favouritesPageOpen || _exclusionsPageOpen || _aliasesPageOpen)
                return;
            ObserveDismissKey(e, down: false);
        }
        catch { }
    }

    private int _selectedIndex;
    private readonly List<GlobalSearchRow> _visibleRows = new();

    private void MoveSelection(int delta)
    {
        var rows = SectionsHost.Children.OfType<Border>()
            .Where(b => b.Tag is bool)
            .ToList();
        if (rows.Count == 0)
            return;
        SelectVisibleRow(Math.Clamp(_selectedIndex + delta, 0, rows.Count - 1));
        try { rows[_selectedIndex].BringIntoView(); } catch { }
    }

    /// <summary>Moves the highlight and repaints every row's selected state.</summary>
    private void SelectVisibleRow(int index)
    {
        var rows = SectionsHost.Children.OfType<Border>()
            .Where(b => b.Tag is bool)
            .ToList();
        if (rows.Count == 0)
            return;
        _selectedIndex = Math.Clamp(index, 0, rows.Count - 1);
        for (int i = 0; i < rows.Count; i++)
        {
            bool selected = i == _selectedIndex;
            rows[i].Tag = selected;
            RowChrome.Apply(rows[i], selected);
        }
        // The controller owns the highlight and passes it into Render, so it
        // must learn about a move the owner made here. Without this, the next
        // controller repaint (Ctrl+C's footer sentence included) would pass
        // the stale index and snap the cursor back to the first row.
        try { SelectionChanged?.Invoke(_selectedIndex); } catch { }
    }

    private void ActivateSelected()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _visibleRows.Count)
            return;
        GlobalSearchRow row = _visibleRows[_selectedIndex];
        if (row.Kind == GlobalSearchSectionKind.Commands)
        {
            CommandRequested?.Invoke(row.Path);
            return;
        }
        if (row.Kind == GlobalSearchSectionKind.FolderAlias)
        {
            PickAlias(row.Name);
            return;
        }
        RowActivated?.Invoke(row.Path, row.IsFolder);
    }

    /// <summary>
    /// Fills the box with a picked folder alias and its trailing space, then
    /// hands it to the ordinary query pipeline: the controller resolves the
    /// bare alias and paints its green scope. Picking never opens, records, or
    /// closes — Enter on the resulting scope still does that. Never throws.
    /// </summary>
    private void PickAlias(string? name)
    {
        try
        {
            string alias = (name ?? string.Empty).Trim();
            if (alias.Length == 0)
                return;
            QueryBox.Text = alias + " ";
            QueryBox.CaretIndex = QueryBox.Text.Length;
            QueryBox.Focus();
            Keyboard.Focus(QueryBox);
        }
        catch { }
    }

    /// <summary>Test seam: runs the window's Enter path for the highlighted row.</summary>
    internal void ActivateSelectedForTests() => ActivateSelected();

    /// <summary>Test seam: the box text after a pick or a rendered query.</summary>
    internal string QueryTextForTests => QueryBox.Text;

    private void CaptureRecorderDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ShortcutRecordingCancelled?.Invoke(this, EventArgs.Empty);
            return;
        }
        string? modifier = ModifierName(e.Key);
        if (modifier is not null)
        {
            _recDown.Add(modifier);
            RenderRecorderKeys(string.Join(" + ", _recDown.Select(Capitalize)));
            return;
        }
        int vk = KeyInterop.VirtualKeyFromKey(e.Key);
        ShortcutGesture? gesture = ShortcutGesture.FromCapture(_recDown.ToList(), vk);
        if (gesture is null)
        {
            RecorderError.Text = ShortcutGesture.IsModifier(ShortcutGesture.KeyWordOf(vk) ?? string.Empty) || _recDown.Count == 0
                ? "Add Ctrl, Alt, Shift or Win to that key."
                : "That shortcut is reserved by Windows — try another.";
            return;
        }
        _recDown.Clear();
        RecorderError.Text = "Saved: " + gesture.ToDisplay();
        ShortcutRecorded?.Invoke(gesture.ToSaved());
    }

    private void CaptureRecorderUp(KeyEventArgs e)
    {
        string? modifier = ModifierName(e.Key);
        if (modifier is null)
            return;
        _recDown.Remove(modifier);
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        long gap = ShortcutGesture.MaxTapGapMs * System.Diagnostics.Stopwatch.Frequency / 1000;
        ShortcutGesture? tap = modifier switch
        {
            "ctrl" => new ShortcutGesture(true, ShortcutGesture.VkControl, Array.Empty<string>()),
            "shift" => new ShortcutGesture(true, ShortcutGesture.VkShift, Array.Empty<string>()),
            "alt" => new ShortcutGesture(true, ShortcutGesture.VkMenu, Array.Empty<string>()),
            _ => null,
        };
        if (tap is not null && _recTapGesture is not null
            && _recTapGesture.DoubleTapModifier == tap.DoubleTapModifier
            && now - _recLastTapTicks <= gap)
        {
            _recTapGesture = null;
            RecorderError.Text = "Saved: " + tap.ToDisplay();
            ShortcutRecorded?.Invoke(tap.ToSaved());
            return;
        }
        _recTapGesture = tap;
        _recLastTapTicks = now;
        if (tap is not null)
            RenderRecorderKeys(tap.ToDisplay().Replace(" ", " + "));
    }

    private static string? ModifierName(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => "ctrl",
        Key.LeftShift or Key.RightShift => "shift",
        Key.LeftAlt or Key.RightAlt => "alt",
        _ => null,
    };

    private static string Capitalize(string key) =>
        key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..];

    // ================= query typing =================

    private void QueryBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            QueryPlaceholder.Visibility = string.IsNullOrEmpty(QueryBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (_suppressQuery)
                return;
            _selectedIndex = 0;
            QueryChanged?.Invoke(QueryBox.Text);
        }
        catch { }
    }

    private void QueryBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Handled by the window-level PreviewKeyDown (single key contract).
        _ = sender;
        _ = e;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
        }
        catch { }
        _pin.Attach(this);
    }

    // ================= view events =================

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

    bool IGlobalSearchView.ContainsPhysicalPoint(int x, int y)
    {
        if (!_visible)
            return false;
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(hwnd, out var rect))
                return false;
            return x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom;
        }
        catch
        {
            return false;
        }
    }
}
