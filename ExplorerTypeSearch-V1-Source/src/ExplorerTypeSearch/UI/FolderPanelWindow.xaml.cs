using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Folder-panel shell (Open/Save folder switcher, bottom-left of the
/// picker's monitor). Dark chrome from the shared theme tokens, NOACTIVATE +
/// topmost like the search popup. Renders state and dispatches intents only:
/// placement math lives in <see cref="PopupPlacement"/>, filtering and
/// selection in <see cref="FolderPanelFilter"/> plus the panel controller.
/// </summary>
public partial class FolderPanelWindow : Window, IFolderPanelView
{
    private double _panelScale = SearchSettings.DefaultPopupScale;
    private double _basePanelWidth = 448;
    private double _basePanelHeight = 473;
    private bool _panelVisible;
    private double _lastMonitorScale = 1.0;
    // Set on a hidden→shown transition and consumed by the FIRST render that
    // follows, so the freshly shown list starts at the very top. Doing the
    // reset after the children are (re)built is what makes it stick: the
    // scroller holds the offset from the previous session, and a later
    // rebuild can leave the queued reset pointing at stale content.
    private bool _resetScrollOnNextRender;
    // Shared top-border resize (same owner as the search popup's grip):
    // rubber-band ghost while dragging, one real resize on release.
    private readonly TopBorderResizer _resizer;
    // True while the filter line owns the keyboard (set by the controller
    // via SetFilterActive; only a search-bar click acquires it). The drawn
    // caret paints solely in that state — an inactive panel never blinks.
    private bool _filterActive;
    // True while the add-favourite prompt is open (set by
    // SetFavouriteEditor). While open the filter caret stays hidden and the
    // prompt's own caret follows _filterActive.
    private bool _editorOpenView;
    private InsertionCaret? _editorCaretView;
    // Physical rect the visible panel must keep: a later WPF size pass must
    // not push a fitted panel outside the work area (same owner as the
    // search popup's pin).
    private readonly WindowPlacementPin _placementPin = new();

    // Row/header glyphs parsed once: BuildRow/BuildRowButton ran
    // Geometry.Parse per icon per row on every RenderSections (every
    // keystroke), which showed up as typing lag. Frozen shareables.
    private static readonly Geometry FolderGlyphGeometry = FreezeGeom("M2,6 L2,18 L20,18 L20,8 L11,8 L9,6 Z");
    private static readonly Geometry MoveUpGlyphGeometry = FreezeGeom("M1,6.5 L5,2.5 L9,6.5");
    private static readonly Geometry MoveDownGlyphGeometry = FreezeGeom("M1,1.5 L5,5.5 L9,1.5");
    private static readonly Geometry RemoveGlyphGeometry = FreezeGeom("M1.5,1.5 L8.5,8.5 M8.5,1.5 L1.5,8.5");

    private static Geometry FreezeGeom(string data)
    {
        try
        {
            Geometry geom = Geometry.Parse(data);
            try { geom.Freeze(); } catch { }
            return geom;
        }
        catch { return Geometry.Empty; }
    }

    public FolderPanelWindow()
    {
        InitializeComponent();
        PanelDepth.Attach((Grid)Content, RootScaleHost);
        _basePanelWidth = AppTheme.FontSize("FolderPanelWidth", 448);
        _basePanelHeight = AppTheme.FontSize("FolderPanelHeight", 473);
        SetPanelScale(_panelScale);
        // The window never activates (NOACTIVATE): the click still reaches
        // us, and it is the ONLY way the panel takes the keyboard — the
        // controller decides (acquire). The box itself stays unfocused and
        // read-only; text is rendered by the controller via SetQueryText.
        // The lens button is menu-only: its clicks never acquire the
        // keyboard (checked via the click origin below).
        PanelSearchBar.PreviewMouseLeftButtonDown += OnSearchBarPreviewDown;
        // Top-border drag through the shared resizer (same owner as the
        // search popup): ghost + pointer math live there; this window only
        // commits (base height + bottom-anchored pin + persist event).
        _resizer = new TopBorderResizer(this, TopResizeGrip, _placementPin);
        _resizer.IsVisible = () => _panelVisible;
        _resizer.GetMinHeightDip = () => FolderPanelSettings.MinPanelHeightDip * _panelScale;
        _resizer.GetMaxHeightDip = () => FolderPanelSettings.MaxPanelHeightDip * _panelScale;
        _resizer.GetMonitorScale = () => _lastMonitorScale;
        _resizer.Committed += OnResizeCommitted;
        _resizer.Attach();
    }

    /// <summary>Currently applied panel scale (1.0 = 448×473).</summary>
    public double PanelScale => _panelScale;

    bool IFolderPanelView.IsVisible => _panelVisible;

    void IFolderPanelView.SetScale(double scale) => SetPanelScale(scale);

    /// <summary>Raised when the user finishes a top-border drag (base height DIPs at 100%).</summary>
    public event Action<double>? PanelHeightChanged;

    void IFolderPanelView.SetBaseHeight(double baseHeightDip)
    {
        try
        {
            double? normalized = FolderPanelSettings.NormalizePanelHeight(baseHeightDip);
            if (normalized is null)
                return;
            double bottom = Top + Height;
            _basePanelHeight = normalized.Value;
            if (_panelVisible)
            {
                Height = _basePanelHeight * _panelScale;
                Top = bottom - Height;
            }
            else
            {
                Height = _basePanelHeight * _panelScale;
            }
        }
        catch { }
    }

    /// <summary>
    /// Top-border drag commit from the shared <see cref="TopBorderResizer"/>
    /// (final height in host DIPs, already clamped): single bottom-anchored
    /// resize on the taskbar, then re-pin and report the normalized base
    /// height once via <see cref="PanelHeightChanged"/> so the controller
    /// persists a single save, never per-pixel. Never throws.
    /// </summary>
    private void OnResizeCommitted(double finalHeightDip)
    {
        try
        {
            if (!_panelVisible)
                return;
            double bottom = Top + Height;
            Height = finalHeightDip;
            Top = bottom - Height;
            double scale = _panelScale > 0 ? _panelScale : 1.0;
            double? normalized = FolderPanelSettings.NormalizePanelHeight(Height / scale);
            if (normalized is not null)
            {
                _basePanelHeight = normalized.Value;
                Height = _basePanelHeight * scale;
                Top = bottom - Height;
            }
            double monitorScale = _lastMonitorScale > 0 ? _lastMonitorScale : 1.0;
            _placementPin.Pin(Left * monitorScale, Top * monitorScale, Width * monitorScale, Height * monitorScale);
            WindowPlacementPin.MovePhysical(
                this,
                (int)Math.Round(Left * monitorScale), (int)Math.Round(Top * monitorScale),
                Math.Max(1, (int)Math.Round(Width * monitorScale)), Math.Max(1, (int)Math.Round(Height * monitorScale)));
            try { PanelHeightChanged?.Invoke(_basePanelHeight); } catch { }
        }
        catch { }
    }

    /// <summary>
    /// Tells the view whether the filter line currently owns the keyboard.
    /// The drawn caret paints only while active and the favourite prompt is
    /// closed; the prompt's own caret paints only while active and open. The
    /// selected-row tint follows the same rule, so an idle panel paints every
    /// row plain. Never throws.
    /// </summary>
    void IFolderPanelView.SetFilterActive(bool active)
    {
        try
        {
            _filterActive = active;
            UpdateCaretVisibility();
            ApplyRowHighlights();
        }
        catch { }
    }

    private void UpdateCaretVisibility()
    {
        try
        {
            bool filterCaret = _filterActive && !_editorOpenView;
            FolderPanelQueryCaret.IsActive = filterCaret;
            FolderPanelQueryCaret.Visibility = filterCaret ? Visibility.Visible : Visibility.Collapsed;
            if (filterCaret)
                FolderPanelQueryCaret.Reveal();
            UpdateEditorCaretVisibility();
        }
        catch { }
    }

    private void UpdateEditorCaretVisibility()
    {
        try
        {
            InsertionCaret? caret = _editorCaretView ?? FindEditorCaret();
            if (caret is null)
                return;
            bool editorCaret = _filterActive && _editorOpenView;
            caret.IsActive = editorCaret;
            caret.Visibility = editorCaret ? Visibility.Visible : Visibility.Collapsed;
            if (editorCaret)
                caret.Reveal();
        }
        catch { }
    }

    private InsertionCaret? FindEditorCaret() => FavouriteAddCaret;

    /// <summary>
    /// Raised when the search bar is clicked (the only keyboard-acquire
    /// path). The controller decides.
    /// </summary>
    public event EventHandler? SearchBoxClicked;

    /// <summary>
    /// Raised when the lens options button is clicked. Menu-only: never
    /// acquires the keyboard. The controller forwards to the shared lens
    /// menu owned by the search popup.
    /// </summary>
    public event EventHandler? OptionsClicked;

    /// <summary>
    /// Search-bar click (tunneling): the ONLY keyboard-acquire path. Clicks
    /// originating inside the lens button are menu-only and never acquire.
    /// Never throws.
    /// </summary>
    private void OnSearchBarPreviewDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            if (IsInsideOptionsButton(e.OriginalSource as DependencyObject))
                return;
            SearchBoxClicked?.Invoke(this, EventArgs.Empty);
        }
        catch { }
    }

    private bool IsInsideOptionsButton(DependencyObject? node)
    {
        try
        {
            DependencyObject? current = node;
            while (current is not null)
            {
                if (ReferenceEquals(current, PanelOptionsButton))
                    return true;
                current = VisualTreeHelper.GetParent(current);
            }
        }
        catch { }
        return false;
    }

    private void PanelOptionsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            e.Handled = true;
            OptionsClicked?.Invoke(this, EventArgs.Empty);
        }
        catch { }
    }

    /// <inheritdoc />
    void IFolderPanelView.SetOptionsStatus(EverythingHostStatus status)
    {
        try
        {
            bool running = EverythingHostService.IsRunning(status);
            System.Windows.Media.Brush brush = AppTheme.Brush(
                running ? "EngineStatusRunning" : "EngineStatusStopped",
                AppTheme.Brush("MutedText"));
            if (brush is not null && PanelOptionsIcon is not null)
                PanelOptionsIcon.Stroke = brush;
        }
        catch { }
    }

    /// <summary>
    /// Raised when a folder row is clicked. Carries the row's full path;
    /// the controller jumps the dialog. Never raised for headers.
    /// </summary>
    public event Action<string>? FolderRowActivated;

    /// <summary>Raised when the Favourites header's manage button is clicked.</summary>
    public event EventHandler? FavouritesManageRequested;

    /// <summary>Raised by the page's Back button.</summary>
    public event EventHandler? FavouritesPageClosed;

    /// <summary>Raised by the page's Add button (Enter is the keyboard path).</summary>
    public event EventHandler? FavouriteSubmitRequested;

    /// <summary>Raised by a page row's PANEL switch. Carries the row path.</summary>
    public event Action<string>? FavouritePanelVisibilityRequested;

    /// <summary>Raised by a page row's SEARCH switch. Carries the row path.</summary>
    public event Action<string>? FavouriteGlobalVisibilityRequested;

    /// <summary>Raised by a favourite row's ▲ button. Carries the row path.</summary>
    public event Action<string>? FavouriteMoveUpRequested;

    /// <summary>Raised by a favourite row's ▼ button. Carries the row path.</summary>
    public event Action<string>? FavouriteMoveDownRequested;

    /// <summary>Raised by a favourite row's × button. Carries the row path.</summary>
    public event Action<string>? FavouriteRemoveRequested;

    /// <summary>
    /// Renders the filtered sections (controller owns filtering, selection
    /// and counts; this method only builds chrome from the given state).
    /// Headers carry the controller-formatted counts; rows show the folder
    /// name plus the full path (wrapped at separators via
    /// <see cref="FolderPathText"/>, full text on hover); the flat
    /// highlight paints the selected row. Must run on the UI thread.
    /// Never throws.
    /// </summary>
    void IFolderPanelView.RenderSections(
        IReadOnlyList<FolderPanelSection> sections,
        int selectedFlatIndex,
        string? footerMessage,
        string query,
        int visibleCount)
    {
        try
        {
            // A plain re-render rebuilds every row, so remember where the
            // owner had scrolled and put it back afterwards. Without this a
            // history reorder or an Explorer visit that repaints while the
            // owner sits mid-list left them somewhere else (owner report
            // 2026-11-23: "it jumps again as an item gets updated"). A fresh
            // show is the one exception — it starts at the top instead.
            bool keepOwnerScroll = !_resetScrollOnNextRender;
            double keepOffset = 0;
            if (keepOwnerScroll)
            {
                try { keepOffset = FolderScroller.VerticalOffset; } catch { keepOffset = 0; }
            }
            SectionsHost.Children.Clear();
            int flat = 0;
            Border? selectedRow = null;
            foreach (FolderPanelSection section in sections ?? Array.Empty<FolderPanelSection>())
            {
                SectionsHost.Children.Add(BuildSectionHeader(section));
                for (int i = 0; i < (section.Rows?.Count ?? 0); i++)
                {
                    FolderPanelRow row = section.Rows![i];
                    bool selected = flat == selectedFlatIndex;
                    Border rowBorder = BuildRow(row, selected, i, section.Rows.Count);
                    SectionsHost.Children.Add(rowBorder);
                    if (selected)
                        selectedRow = rowBorder;
                    flat++;
                }
            }

            bool empty = flat == 0;
            PanelEmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (empty)
            {
                string q = (query ?? string.Empty).Trim();
                PanelEmptyText.Text = q.Length != 0 ? $"No folders match \u201C{q}\u201D" : "No folders yet";
            }

            if (!string.IsNullOrEmpty(footerMessage))
            {
                PanelFooterMessage.Text = footerMessage;
                PanelFooterMessage.Visibility = Visibility.Visible;
                PanelCountText.Visibility = Visibility.Collapsed;
            }
            else
            {
                PanelFooterMessage.Visibility = Visibility.Collapsed;
                PanelCountText.Visibility = Visibility.Visible;
                PanelStatusCount.Text = visibleCount.ToString();
                string q = (query ?? string.Empty).Trim();
                PanelStatusWord.Text = q.Length != 0
                    ? (visibleCount == 1 ? " match" : " matches")
                    : (visibleCount == 1 ? " folder" : " folders");
            }

            // A freshly shown panel starts at the TOP of the list. The window
            // is hidden, never destroyed, so the scroller kept the offset of
            // the previous session and the panel opened part-way down. Reset
            // here — after the children are rebuilt — on the first render that
            // follows a hidden→shown transition, never on a plain re-render
            // (typing, a jump, a history refresh) which must leave the owner's
            // scroll position untouched (owner report 2026-11-23). Rebuilding
            // the children first is what makes the queued reset land on the
            // fresh content instead of a half-torn-down list.
            if (!keepOwnerScroll)
            {
                _resetScrollOnNextRender = false;
                try
                {
                    FolderScroller.ScrollToVerticalOffset(0);
                    FolderScroller.ScrollToHorizontalOffset(0);
                }
                catch { }
            }
            // Reveal the highlight ONLY while the panel owns the keyboard (the
            // owner is arrowing through rows and must see where they are).
            // Every other render — a jump's history reorder, an Explorer visit,
            // a background refresh — must leave the owner's scroll position
            // exactly where it was; revealing on those scrolled the list away
            // from under the pointer (owner report 2026-11-23).
            else if (_filterActive)
            {
                try { selectedRow?.BringIntoView(); } catch { }
            }
            else if (keepOffset > 0)
            {
                // Plain re-render: put the owner back exactly where they were.
                try { FolderScroller.ScrollToVerticalOffset(keepOffset); } catch { }
            }
        }
        catch { }
    }

    private Border BuildSectionHeader(FolderPanelSection section)
    {
        var header = new Grid { Margin = new Thickness(6, 8, 6, 2) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Background = AppTheme.Brush("QueryBarBorder"),
        };
        var label = new TextBlock
        {
            Text = section.HeaderText,
            FontSize = AppTheme.FontSize("StatusFontSize", 11),
            Foreground = AppTheme.Brush("HintText"),
            Margin = new Thickness(10, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var right = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Background = AppTheme.Brush("QueryBarBorder"),
        };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(label, 1);
        Grid.SetColumn(right, 2);
        header.Children.Add(left);
        header.Children.Add(label);
        header.Children.Add(right);
        // The manage button opens the Favourites page (add / sort / remove /
        // per-entry switches). It lives on the Favourites header so an empty
        // list still shows it (the section renders header-only then).
        if (section.Kind == FolderPanelSectionKind.Favourites)
        {
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border manage = BuildManageButton();
            manage.MouseLeftButtonDown += (_, e) =>
            {
                try
                {
                    e.Handled = true;
                    FavouritesManageRequested?.Invoke(this, EventArgs.Empty);
                }
                catch { }
            };
            Grid.SetColumn(manage, 3);
            header.Children.Add(manage);
        }
        var wrapper = new Border { Child = header };
        wrapper.Tag = "Header:" + section.Kind;
        return wrapper;
    }

    /// <summary>
    /// Sliders "Manage favourites" header button. Vector paths, never a
    /// glyph; same 26×20 chrome as the old star so the header rhythm holds.
    /// </summary>
    private Border BuildManageButton()
    {
        var lines = new System.Windows.Shapes.Path
        {
            Data = FreezeGeom("M1,3.2 L12,3.2 M1,7 L12,7 M1,10.8 L12,10.8"),
            Stroke = AppTheme.Brush("MutedText"),
            StrokeThickness = 1.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        var knobs = new System.Windows.Shapes.Path
        {
            Data = FreezeGeom(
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
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", 9),
            BorderBrush = AppTheme.Brush("PillBorder"),
            BorderThickness = new Thickness(1),
            Background = System.Windows.Media.Brushes.Transparent,
            Child = glyph,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = "Manage favourites",
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.SetValue(
            System.Windows.Automation.AutomationProperties.AutomationIdProperty,
            "ExplorerTypeSearch.FolderPanelFavouritesManage");
        button.SetValue(
            System.Windows.Automation.AutomationProperties.NameProperty,
            "Manage favourites");
        button.MouseEnter += (_, _) =>
        {
            try { button.Background = AppTheme.Brush("HoverBackground"); } catch { }
        };
        button.MouseLeave += (_, _) =>
        {
            try { button.Background = System.Windows.Media.Brushes.Transparent; } catch { }
        };
        return button;
    }

    private Border BuildRow(FolderPanelRow row, bool selected, int rowIndex, int rowCount)
    {
        // The defined section colour: Open yellow, Favourites pink, History
        // grey (owner decision 2026-11-14 — curated folder lists keep their
        // colour; only whole-disk search rows show the real Explorer icon).
        // The shared presenter owns the size and column.
        Border iconHost = FileIconView.CreateGlyphSlot(
            FolderGlyphGeometry, SectionBrush(row.Kind));
        var name = new TextBlock
        {
            Text = FolderPanelFilter.NameOfPath(row.Path),
            FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
            Foreground = AppTheme.Brush("PrimaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var path = new TextBlock
        {
            Text = row.Missing ? "Folder not found" : FolderPathText.ForDisplay(row.Path),
            FontSize = AppTheme.FontSize("SubPathFontSize", 12),
            FontStyle = row.Missing ? System.Windows.FontStyles.Normal : AppTheme.EmphasisFontStyle(),
            Foreground = row.Missing
                ? AppTheme.Brush("EngineStatusStopped")
                : AppTheme.Brush("SubPathForeground"),
            TextWrapping = TextWrapping.Wrap,
        };
        // The display text carries zero-width break opportunities after each
        // separator; the raw path stays the accessible name (same as the
        // file-picker FolderPath).
        System.Windows.Automation.AutomationProperties.SetName(path, row.Path);
        var text = new StackPanel();
        text.Children.Add(name);
        text.Children.Add(path);
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(iconHost, 0);
        Grid.SetColumn(text, 1);
        content.Children.Add(iconHost);
        content.Children.Add(text);
        var rowBorder = new Border
        {
            MinHeight = 40,
            Padding = AppTheme.Thickness("RowContentMargin", new Thickness(10, 3, 10, 3)),
            CornerRadius = AppTheme.CornerRadius("RowCornerRadius", 9),
            SnapsToDevicePixels = true,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = row.Path,
            Child = content,
            Tag = selected,
        };
        RowChrome.Wire(rowBorder);
        RowChrome.Apply(rowBorder, selected && _filterActive);
        System.Windows.Media.RenderOptions.SetClearTypeHint(
            rowBorder, System.Windows.Media.ClearTypeHint.Enabled);
        string rowPath = row.Path;
        rowBorder.MouseLeftButtonDown += (_, _) =>
        {
            try { FolderRowActivated?.Invoke(rowPath); } catch { }
        };
        return rowBorder;
    }

    private static bool IsRowSelected(Border row)
    {
        try { return row.Tag is true; }
        catch { return false; }
    }

    /// <summary>
    /// Row tint. The selected row shows the activated colour only while the
    /// panel owns the keyboard — the same active-only rule the drawn caret
    /// follows — so an idle panel paints every row plain and only hover (or
    /// an active selection) tints a row. Never throws.
    /// </summary>
    private System.Windows.Media.Brush RowBackground(bool selected)
    {
        try
        {
            return selected && _filterActive
                ? AppTheme.Brush("SelectedBackground")
                : System.Windows.Media.Brushes.Transparent;
        }
        catch
        {
            return System.Windows.Media.Brushes.Transparent;
        }
    }

    private bool IsActiveSelection(Border row) => _filterActive && IsRowSelected(row);

    /// <summary>
    /// Re-applies the row tint after keyboard ownership changes; the rows are
    /// not rebuilt on that path. Never throws.
    /// </summary>
    private void ApplyRowHighlights()
    {
        try
        {
            foreach (object child in SectionsHost.Children)
            {
                if (child is Border row && row.Tag is bool selected)
                    RowChrome.Apply(row, selected && _filterActive);
            }
        }
        catch { }
    }

    /// <summary>Small row glyph button (▲/▼/×). Vector paths, never glyphs.</summary>
    private Border BuildRowButton(
        Geometry geometry, string tooltip, bool enabled, Action onClick, bool danger = false)
    {
        var glyph = new System.Windows.Shapes.Path
        {
            Data = geometry,
            Stroke = AppTheme.Brush(danger ? "CloseGlyph" : "MutedText"),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = System.Windows.Media.Brushes.Transparent,
            Width = 9,
            Height = 9,
            Stretch = System.Windows.Media.Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };
        var button = new Border
        {
            Width = 22,
            Height = 20,
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderBrush = AppTheme.Brush("PillBorder"),
            BorderThickness = new Thickness(1),
            Background = System.Windows.Media.Brushes.Transparent,
            Child = glyph,
            Cursor = enabled
                ? System.Windows.Input.Cursors.Hand
                : System.Windows.Input.Cursors.Arrow,
            ToolTip = tooltip,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = enabled ? 1.0 : 0.25,
        };
        if (!enabled)
        {
            // Stay hit-testable so the click does not fall through to the
            // row and jump to that folder. A greyed arrow does nothing.
            button.MouseLeftButtonDown += (_, e) => { e.Handled = true; };
        }
        else
        {
            button.MouseLeftButtonDown += (_, e) =>
            {
                try
                {
                    e.Handled = true;
                    onClick();
                }
                catch { }
            };
            button.MouseEnter += (_, _) =>
            {
                try
                {
                    button.Background = AppTheme.Brush("HoverBackground");
                    if (danger)
                        glyph.Stroke = AppTheme.Brush("CloseGlyphHover");
                }
                catch { }
            };
            button.MouseLeave += (_, _) =>
            {
                try
                {
                    button.Background = System.Windows.Media.Brushes.Transparent;
                    if (danger)
                        glyph.Stroke = AppTheme.Brush("CloseGlyph");
                }
                catch { }
            };
        }
        return button;
    }

    // ================= favourites page =================

    void IFolderPanelView.SetFavouritesPage(bool open, IReadOnlyList<FavouriteEntry> entries)
    {
        try
        {
            FavouritesPage.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (!open)
                return;
            FavouritesPageList.Children.Clear();
            IReadOnlyList<FavouriteEntry> list = entries ?? Array.Empty<FavouriteEntry>();
            FavouritesPageCount.Text = list.Count == 1 ? "1 favourite" : $"{list.Count} favourites";
            FavouritesPageEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < list.Count; i++)
                FavouritesPageList.Children.Add(BuildFavouritesPageRow(list[i], i, list.Count));
        }
        catch { }
    }

    /// <summary>
    /// One management row: folder, name/path, PANEL and SEARCH switches,
    /// then ▲/▼/×. The row itself does not open the folder — the page is for
    /// management. Never throws.
    /// </summary>
    private Border BuildFavouritesPageRow(FavouriteEntry entry, int index, int count)
    {
        Border iconHost = FileIconView.CreateGlyphSlot(
            FolderGlyphGeometry, AppTheme.Brush("FolderFavouriteForeground"));
        var name = new TextBlock
        {
            Text = FolderPanelFilter.NameOfPath(entry.Path),
            FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
            Foreground = AppTheme.Brush("PrimaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var path = new TextBlock
        {
            Text = FolderPathText.ForDisplay(entry.Path),
            FontSize = AppTheme.FontSize("SubPathFontSize", 12),
            FontStyle = AppTheme.EmphasisFontStyle(),
            Foreground = AppTheme.Brush("SubPathForeground"),
            TextWrapping = TextWrapping.Wrap,
        };
        System.Windows.Automation.AutomationProperties.SetName(path, entry.Path);
        var text = new StackPanel();
        text.Children.Add(name);
        text.Children.Add(path);

        string actionPath = entry.Path;
        var actions = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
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
        actions.Children.Add(BuildRowButton(
            MoveUpGlyphGeometry, "Move up", index > 0,
            () => FavouriteMoveUpRequested?.Invoke(actionPath)));
        actions.Children.Add(BuildRowButton(
            MoveDownGlyphGeometry, "Move down", index < count - 1,
            () => FavouriteMoveDownRequested?.Invoke(actionPath)));
        actions.Children.Add(BuildRowButton(
            RemoveGlyphGeometry, "Remove from favourites", true,
            () => FavouriteRemoveRequested?.Invoke(actionPath), danger: true));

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
            MinHeight = 42,
            Padding = AppTheme.Thickness("RowContentMargin", new Thickness(10, 4, 10, 4)),
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", 9),
            Background = System.Windows.Media.Brushes.Transparent,
            Child = content,
            ToolTip = entry.Path,
            SnapsToDevicePixels = true,
        };
        System.Windows.Media.RenderOptions.SetClearTypeHint(
            row, System.Windows.Media.ClearTypeHint.Enabled);
        return row;
    }

    /// <summary>
    /// Compact ON/OFF chip for one entry's surface flag. The chip stays
    /// hit-testable and never falls through to a row action. Never throws.
    /// </summary>
    private Border BuildToggleChip(string label, bool on, string tooltip, Action onClick)
    {
        var text = new TextBlock
        {
            Text = label + (on ? " ON" : " OFF"),
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("SecondaryText"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = new Border
        {
            Height = 20,
            Padding = new Thickness(6, 0, 6, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = on ? AppTheme.Brush("BrandPillBackground") : AppTheme.Brush("QueryBarBackground"),
            BorderBrush = on ? AppTheme.Brush("MatchHighlight") : AppTheme.Brush("PillBorder"),
            Child = text,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = tooltip,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.MouseLeftButtonDown += (_, e) =>
        {
            try
            {
                e.Handled = true;
                onClick();
            }
            catch { }
        };
        chip.MouseEnter += (_, _) =>
        {
            try { chip.Background = AppTheme.Brush("HoverBackground"); } catch { }
        };
        chip.MouseLeave += (_, _) =>
        {
            try
            {
                chip.Background = on
                    ? AppTheme.Brush("BrandPillBackground")
                    : AppTheme.Brush("QueryBarBackground");
            }
            catch { }
        };
        return chip;
    }

    /// <summary>
    /// Renders the page's add line. The page itself is built by
    /// <see cref="IFolderPanelView.SetFavouritesPage"/>. Never throws.
    /// </summary>
    void IFolderPanelView.SetFavouriteEditor(
        bool open, string text, string? error, int caretIndex, int selectionStart, int selectionLength)
    {
        try
        {
            _editorOpenView = open;
            _editorCaretView = FavouriteAddCaret;
            string value = text ?? string.Empty;
            FavouriteAddText.Text = value;
            TextBoxFit.HugText(FavouriteAddText);
            if (caretIndex < 0)
                caretIndex = value.Length;
            CaretPlacement.Place(
                FavouriteAddCaret, FavouriteAddSelection, FavouriteAddText,
                caretIndex, selectionStart, selectionLength);
            FavouriteAddPlaceholder.Visibility =
                value.Length == 0 && string.IsNullOrEmpty(error)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            FavouriteAddHint.Text = string.IsNullOrEmpty(error)
                ? "Enter to add · Esc goes back"
                : error;
            FavouriteAddHint.Foreground = string.IsNullOrEmpty(error)
                ? AppTheme.Brush("HintText")
                : AppTheme.Brush("EngineStatusStopped");
            UpdateCaretVisibility();
        }
        catch { }
    }

    private void FavouritesBack_Click(
        object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            e.Handled = true;
            FavouritesPageClosed?.Invoke(this, EventArgs.Empty);
        }
        catch { }
    }

    private void FavouriteAdd_Click(
        object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try
        {
            e.Handled = true;
            FavouriteSubmitRequested?.Invoke(this, EventArgs.Empty);
        }
        catch { }
    }

    private void FavouriteAddArea_Click(
        object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try { SearchBoxClicked?.Invoke(this, EventArgs.Empty); } catch { }
    }

    /// <summary>
    /// The defined folder colour per curated list — Open yellow, Favourites
    /// pink, History grey (owner decision 2026-11-14; whole-disk results use
    /// the real Explorer icon instead). Never throws.
    /// </summary>
    private System.Windows.Media.Brush SectionBrush(FolderPanelSectionKind kind)
    {
        return kind switch
        {
            FolderPanelSectionKind.Open => AppTheme.Brush("FolderOpenForeground"),
            FolderPanelSectionKind.Favourites => AppTheme.Brush("FolderFavouriteForeground"),
            _ => AppTheme.Brush("FolderHistoryForeground"),
        };
    }

    IntPtr IFolderPanelView.Handle
    {
        get
        {
            try { return new WindowInteropHelper(this).Handle; }
            catch { return IntPtr.Zero; }
        }
    }

    /// <summary>
    /// Renders the controller-owned query text. Must run on the UI thread
    /// (the sole callers are dispatched there). The caret still follows the
    /// text while inactive but stays hidden until the filter owns the
    /// keyboard. Never throws.
    /// </summary>
    void IFolderPanelView.SetQueryText(string query)
    {
        try
        {
            FolderPanelQuery.Text = query ?? string.Empty;
            TextBoxFit.HugText(FolderPanelQuery);
            int end = FolderPanelQuery.Text.Length;
            CaretPlacement.Place(FolderPanelQueryCaret, FolderPanelQuerySelection, FolderPanelQuery, end, end, 0);
            UpdateCaretVisibility();
        }
        catch { }
    }

    void IFolderPanelView.SetQueryCaret(int caret, int selectionStart, int selectionLength)
    {
        try
        {
            CaretPlacement.Place(
                FolderPanelQueryCaret, FolderPanelQuerySelection, FolderPanelQuery,
                caret, selectionStart, selectionLength);
            UpdateCaretVisibility();
        }
        catch { }
    }

    /// <summary>
    /// Physical-pixel hit test for the outside-click release rule (same
    /// Win32-rect shape as the search popup: no DIP conversion). False
    /// while hidden; unresolvable geometry reads outside (fail-safe toward
    /// release). Must run on the UI thread. Never throws.
    /// </summary>
    bool IFolderPanelView.ContainsPhysicalPoint(int x, int y)
    {
        if (!_panelVisible)
            return false;
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return false;
            if (!NativeMethods.GetWindowRect(hwnd, out var rect))
                return false;
            return x >= rect.Left && x < rect.Right
                && y >= rect.Top && y < rect.Bottom;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Applies the shared popup-size scale (see
    /// <see cref="SearchSettings"/>): the whole panel scales via
    /// <c>LayoutTransform</c> and the window size follows from the panel
    /// geometry tokens. At 100% the transform is the shared identity.
    /// Never throws: a transform miss only leaves the size unpainted.
    /// </summary>
    public void SetPanelScale(double scale)
    {
        try
        {
            double normalized = SearchSettings.NormalizePopupScale(scale);
            _panelScale = normalized;
            Transform transform = Math.Abs(normalized - 1.0) < 0.0001
                ? Transform.Identity
                : new ScaleTransform(normalized, normalized);
            try { transform.Freeze(); } catch { }
            RootScaleHost.LayoutTransform = transform;
            Width = _basePanelWidth * normalized;
            Height = _basePanelHeight * normalized;
        }
        catch { }
    }

    void IFolderPanelView.ShowAt(double left, double top, double width, double height, double monitorScale)
    {
        try
        {
            _lastMonitorScale = double.IsFinite(monitorScale) && monitorScale > 0 ? monitorScale : 1.0;
            // Fit the CONTENT to the rect (PopupPlacement.FitDip, same owner
            // as the search popup): an unclamped rect keeps the configured
            // DIP size; a rect clamped by a small work area reflows instead
            // of clipping. A broken read falls back to the configured size.
            double configuredW = _basePanelWidth * _panelScale;
            double configuredH = _basePanelHeight * _panelScale;
            double fitW = PopupPlacement.FitDip(configuredW, monitorScale, width);
            double fitH = PopupPlacement.FitDip(configuredH, monitorScale, height);
            if (!double.IsFinite(fitW) || fitW <= 0)
                fitW = configuredW;
            if (!double.IsFinite(fitH) || fitH <= 0)
                fitH = configuredH;
            if (Width != fitW)
                Width = fitW;
            if (Height != fitH)
                Height = fitH;
            if (!_panelVisible)
            {
                try { Show(); } catch { return; }
                Motion.Intro(this);
                _panelVisible = true;
                // A fresh show starts at the TOP of the list. The window is
                // hidden, never destroyed, so the scroller keeps the offset
                // the owner last scrolled to in the previous session — the
                // panel then opened part-way down with the first rows off
                // screen (owner report 2026-11-23). The flag is consumed by
                // the first render that follows (see RenderSections), which
                // runs AFTER the children are rebuilt: scrolling here, before
                // layout, would be clobbered by the very next rebuild.
                _resetScrollOnNextRender = true;
            }
            _placementPin.Pin(left, top, width, height);
            WindowPlacementPin.MovePhysical(
                this,
                (int)Math.Round(left), (int)Math.Round(top),
                Math.Max(1, (int)Math.Round(width)), Math.Max(1, (int)Math.Round(height)));
            // Global Search is topmost too. The move above is NOZORDER, so
            // this panel keeps whatever depth it had and could sit BEHIND
            // Global Search when that window was raised after it (owner
            // report 2026-11-16: the panel appeared behind the Global Search
            // window while the Browse picker was open). Assert the top band
            // on every show: the panel is above our own settings window, and
            // the picker is then raised above the panel by DialogBesidePanel.
            WindowPlacementPin.RaiseToTopBand(this);
        }
        catch { }
    }

    void IFolderPanelView.Hide()
    {
        try
        {
            _panelVisible = false;
            try { _resizer.Abandon(); } catch { }
            _placementPin.Unpin();
            try { Hide(); } catch { }
        }
        catch { }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyNoActivate();
        _placementPin.Attach(this);
    }

    private void ApplyNoActivate()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero)
                return;
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
        }
        catch { }
    }
}
