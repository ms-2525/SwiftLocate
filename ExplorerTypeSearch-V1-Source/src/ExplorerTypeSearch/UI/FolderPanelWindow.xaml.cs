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
    private static readonly Geometry StarGlyphGeometry = FreezeGeom("M12,3 L14.5,8.8 L21,9.6 L16.4,14 L17.6,20.5 L12,17.4 L6.4,20.5 L7.6,14 L3,9.6 L9.5,8.8 Z");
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

    private InsertionCaret? FindEditorCaret()
    {
        try
        {
            foreach (object child in SectionsHost.Children)
            {
                if (child is Border editor && editor.Tag as string == "FavEditor")
                {
                    return FindDescendantCaret(editor);
                }
            }
        }
        catch { }
        return null;
    }

    private static InsertionCaret? FindDescendantCaret(DependencyObject root)
    {
        try
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is InsertionCaret caret)
                    return caret;
                InsertionCaret? nested = FindDescendantCaret(child);
                if (nested is not null)
                    return nested;
            }
            if (root is Border border && border.Child is DependencyObject single)
            {
                if (single is InsertionCaret direct)
                    return direct;
                return FindDescendantCaret(single);
            }
        }
        catch { }
        return null;
    }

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

    /// <summary>Raised when the ★ in the Favourites header is clicked.</summary>
    public event EventHandler? FavouriteAddRequested;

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

            try { selectedRow?.BringIntoView(); } catch { }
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
        // The ★ asks for a favourite path (the only add path). It lives on
        // the Favourites header so an empty list still shows it (the section
        // renders header-only then, never rows).
        if (section.Kind == FolderPanelSectionKind.Favourites)
        {
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Border star = BuildHeaderButton(
                StarGlyphGeometry,
                true,
                "Add a favourite folder",
                "ExplorerTypeSearch.FolderPanelFavouriteAdd");
            star.MouseLeftButtonDown += (_, _) =>
            {
                try { FavouriteAddRequested?.Invoke(this, EventArgs.Empty); } catch { }
            };
            Grid.SetColumn(star, 3);
            header.Children.Add(star);
        }
        var wrapper = new Border { Child = header };
        wrapper.Tag = "Header:" + section.Kind;
        return wrapper;
    }

    /// <summary>Small header glyph button (★). Vector path, never a glyph.</summary>
    private Border BuildHeaderButton(
        Geometry geometry, bool filled, string tooltip, string automationId)
    {
        System.Windows.Shapes.Path glyph = new()
        {
            Data = geometry,
            Width = 13,
            Height = 13,
            Stretch = System.Windows.Media.Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };
        if (filled)
            glyph.Fill = AppTheme.Brush("MutedText");
        else
            glyph.Stroke = AppTheme.Brush("MutedText");
        var button = new Border
        {
            Width = 26,
            Height = 20,
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", new CornerRadius(9)),
            BorderBrush = AppTheme.Brush("PillBorder"),
            BorderThickness = new Thickness(1),
            Background = System.Windows.Media.Brushes.Transparent,
            Child = glyph,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = tooltip,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.SetValue(System.Windows.Automation.AutomationProperties.AutomationIdProperty, automationId);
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
        System.Windows.Media.Brush iconBrush = SectionBrush(row.Kind);
        var icon = new System.Windows.Shapes.Path
        {
            // Folder glyph (same silhouette as the prototype's folder icon).
            Data = FolderGlyphGeometry,
            Fill = iconBrush,
            Width = 24,
            Height = 24,
            Stretch = System.Windows.Media.Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };
        var iconHost = new Border
        {
            Width = 36,
            Child = icon,
        };
        var name = new TextBlock
        {
            Text = FolderPanelFilter.NameOfPath(row.Path),
            FontSize = AppTheme.FontSize("ResultNameFontSize", 14),
            Foreground = AppTheme.Brush("PrimaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var path = new TextBlock
        {
            Text = FolderPathText.ForDisplay(row.Path),
            FontSize = AppTheme.FontSize("SubPathFontSize", 12),
            FontStyle = AppTheme.EmphasisFontStyle(),
            Foreground = AppTheme.Brush("SubPathForeground"),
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
        // Favourite rows manage the list in place: ▲/▼ reorder (disabled at
        // the visible ends), × removes. Other sections have no actions.
        if (row.Kind == FolderPanelSectionKind.Favourites)
        {
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var actions = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
            };
            string actionPath = row.Path;
            actions.Children.Add(BuildRowButton(
                MoveUpGlyphGeometry, "Move up", rowIndex > 0,
                () => FavouriteMoveUpRequested?.Invoke(actionPath)));
            actions.Children.Add(BuildRowButton(
                MoveDownGlyphGeometry, "Move down", rowIndex < rowCount - 1,
                () => FavouriteMoveDownRequested?.Invoke(actionPath)));
            Border remove = BuildRowButton(
                RemoveGlyphGeometry, "Remove from favourites", true,
                () => FavouriteRemoveRequested?.Invoke(actionPath));
            actions.Children.Add(remove);
            Grid.SetColumn(actions, 2);
            content.Children.Add(actions);
        }
        var rowBorder = new Border
        {
            MinHeight = 40,
            Padding = AppTheme.Thickness("RowContentMargin", new Thickness(10, 3, 10, 3)),
            CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", new CornerRadius(9)),
            Background = RowBackground(selected),
            SnapsToDevicePixels = true,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = row.Path,
            Child = content,
        };
        System.Windows.Media.RenderOptions.SetClearTypeHint(
            rowBorder, System.Windows.Media.ClearTypeHint.Enabled);
        string rowPath = row.Path;
        rowBorder.MouseLeftButtonDown += (_, _) =>
        {
            try { FolderRowActivated?.Invoke(rowPath); } catch { }
        };
        rowBorder.MouseEnter += (_, _) =>
        {
            try
            {
                if (!IsActiveSelection(rowBorder))
                    rowBorder.Background = AppTheme.Brush("HoverBackground");
            }
            catch { }
        };
        rowBorder.MouseLeave += (_, _) =>
        {
            try { rowBorder.Background = RowBackground(IsRowSelected(rowBorder)); }
            catch { }
        };
        rowBorder.Tag = selected;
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
                    row.Background = RowBackground(selected);
            }
        }
        catch { }
    }

    /// <summary>Small row glyph button (▲/▼/×). Vector paths, never glyphs.</summary>
    private Border BuildRowButton(Geometry geometry, string tooltip, bool enabled, Action onClick)
    {
        var glyph = new System.Windows.Shapes.Path
        {
            Data = geometry,
            Stroke = AppTheme.Brush("MutedText"),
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
            CornerRadius = new CornerRadius(6),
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
                try { button.Background = AppTheme.Brush("HoverBackground"); } catch { }
            };
            button.MouseLeave += (_, _) =>
            {
                try { button.Background = System.Windows.Media.Brushes.Transparent; } catch { }
            };
        }
        return button;
    }

    /// <summary>
    /// Shows, updates or hides the add-favourite prompt under the Favourites
    /// header (inserted after it; removed when closed). Never throws.
    /// </summary>
    void IFolderPanelView.SetFavouriteEditor(
        bool open, string text, string? error, int caretIndex, int selectionStart, int selectionLength)
    {
        try
        {
            for (int i = SectionsHost.Children.Count - 1; i >= 0; i--)
            {
                if (SectionsHost.Children[i] is Border child && child.Tag as string == "FavEditor")
                    SectionsHost.Children.RemoveAt(i);
            }
            // Typing goes to one box. The filter caret paints only while the
            // filter owns the keyboard and the prompt is closed; the prompt's
            // own caret paints only while it owns the keyboard and is open.
            _editorOpenView = open;
            _editorCaretView = null;
            UpdateCaretVisibility();
            if (!open)
                return;
            var editor = new Border
            {
                Tag = "FavEditor",
                Margin = new Thickness(10, 2, 10, 4),
                // Horizontal 8 matches the query-bar rhythm (QueryBarPadding);
                // vertical 6/6 keeps the single-line text + hint from hugging
                // the top edge (was 2, which clipped the line against the
                // border and left the end caret with no breathing room).
                Padding = new Thickness(8, 6, 8, 6),
                Background = AppTheme.Brush("QueryBarBackground"),
                BorderBrush = AppTheme.Brush("QueryBarBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = AppTheme.CornerRadius("SmallCornerRadius", new CornerRadius(9)),
            };
            editor.SetValue(
                System.Windows.Automation.AutomationProperties.AutomationIdProperty,
                "ExplorerTypeSearch.FolderPanelFavouriteEditor");
            double font = AppTheme.FontSize("QueryFontSize", 16);
            // Standard read-only box like the filter line above (same chrome,
            // same HugText sizing): the drawn caret below is then positioned
            // from real layout, exactly like a normal field.
            var typed = new System.Windows.Controls.TextBox
            {
                Text = text ?? string.Empty,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = AppTheme.Brush("QueryTextForeground"),
                FontSize = font,
                VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                MinWidth = 0,
                Width = 0,
                Padding = new Thickness(0),
                Focusable = false,
                IsReadOnly = true,
                IsReadOnlyCaretVisible = false,
                IsTabStop = false,
            };
            typed.SetValue(
                System.Windows.Automation.AutomationProperties.AutomationIdProperty,
                "ExplorerTypeSearch.FolderPanelFavouriteEditorText");
            var mark = new Border
            {
                Height = font,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = AppTheme.Brush("MatchHighlight"),
                Opacity = 0.35,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
            };
            var caret = new InsertionCaret
            {
                Fill = AppTheme.Brush("MatchHighlight"),
                Height = font,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                IsActive = _filterActive,
                Visibility = _filterActive ? Visibility.Visible : Visibility.Collapsed,
            };
            caret.SetValue(
                System.Windows.Automation.AutomationProperties.AutomationIdProperty,
                "ExplorerTypeSearch.FolderPanelFavouriteCaret");
            var hint = new TextBlock
            {
                Text = string.IsNullOrEmpty(error) ? "Enter to add · Esc to cancel" : error,
                FontSize = AppTheme.FontSize("StatusFontSize", 11),
                Foreground = string.IsNullOrEmpty(error)
                    ? AppTheme.Brush("HintText")
                    : AppTheme.Brush("EngineStatusStopped"),
            };
            hint.SetValue(
                System.Windows.Automation.AutomationProperties.AutomationIdProperty,
                "ExplorerTypeSearch.FolderPanelFavouriteEditorHint");
            var stack = new StackPanel();
            var line = CaretLine(typed, mark, caret);
            if (caretIndex < 0)
                caretIndex = (text ?? string.Empty).Length;
            stack.Children.Add(line);
            stack.Children.Add(hint);
            editor.Child = stack;
            editor.Cursor = System.Windows.Input.Cursors.IBeam;
            int at = SectionsHost.Children.Count;
            for (int i = 0; i < SectionsHost.Children.Count; i++)
            {
                if (SectionsHost.Children[i] is Border child
                    && child.Tag as string == "Header:Favourites")
                {
                    at = i + 1;
                    break;
                }
            }
            SectionsHost.Children.Insert(Math.Min(at, SectionsHost.Children.Count), editor);
            // In-tree before measuring: the caret X below is read from real
            // layout (GetRectFromCharacterIndex), which needs a laid-out box.
            TextBoxFit.HugText(typed);
            CaretPlacement.Place(caret, mark, typed, caretIndex, selectionStart, selectionLength);
            _editorCaretView = caret;
            UpdateEditorCaretVisibility();
        }
        catch { }
    }

    /// <summary>
    /// Horizontal line that keeps <paramref name="caret"/> immediately
    /// after <paramref name="text"/> and scrolls so the caret stays visible.
    /// </summary>
    private static ScrollViewer CaretLine(FrameworkElement text, FrameworkElement mark, InsertionCaret caret)
    {
        var row = new Grid { VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(mark);
        row.Children.Add(text);
        row.Children.Add(caret);
        return new ScrollViewer
        {
            Content = row,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            IsTabStop = false,
            MinHeight = 32,
            VerticalAlignment = VerticalAlignment.Center,
            // Right inset so a long line scrolled to the end never parks the
            // drawn caret flush against the viewport edge (it stayed 1px wide
            // at the very edge, easy to miss). Left stays 0: the outer editor
            // Border already gives the 8px left gap.
            Padding = new Thickness(0, 0, 8, 0),
        };
    }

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
                _panelVisible = true;
            }
            _placementPin.Pin(left, top, width, height);
            WindowPlacementPin.MovePhysical(
                this,
                (int)Math.Round(left), (int)Math.Round(top),
                Math.Max(1, (int)Math.Round(width)), Math.Max(1, (int)Math.Round(height)));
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
