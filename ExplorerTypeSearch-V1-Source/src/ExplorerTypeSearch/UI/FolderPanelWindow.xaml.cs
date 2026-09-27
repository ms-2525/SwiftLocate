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
    private double _basePanelHeight = 315;
    private bool _panelVisible;
    // Physical rect the visible panel must keep: a later WPF size pass must
    // not push a fitted panel outside the work area (same owner as the
    // search popup's pin).
    private readonly WindowPlacementPin _placementPin = new();

    public FolderPanelWindow()
    {
        InitializeComponent();
        _basePanelWidth = FindDoubleResource("FolderPanelWidth", 448);
        _basePanelHeight = FindDoubleResource("FolderPanelHeight", 315);
        SetPanelScale(_panelScale);
        // The window never activates (NOACTIVATE): the click still reaches
        // us, and it is the ONLY way the panel takes the keyboard — the
        // controller decides (acquire). The box itself stays unfocused and
        // read-only; text is rendered by the controller via SetQueryText.
        PanelSearchBar.PreviewMouseLeftButtonDown += (_, _) =>
        {
            try { SearchBoxClicked?.Invoke(this, EventArgs.Empty); } catch { }
        };
    }

    /// <summary>Currently applied panel scale (1.0 = 448×315).</summary>
    public double PanelScale => _panelScale;

    bool IFolderPanelView.IsVisible => _panelVisible;

    void IFolderPanelView.SetScale(double scale) => SetPanelScale(scale);

    /// <summary>
    /// Raised when the search bar is clicked (the only keyboard-acquire
    /// path). The controller decides.
    /// </summary>
    public event EventHandler? SearchBoxClicked;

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
            Background = TryFindBrush("QueryBarBorder"),
        };
        var label = new TextBlock
        {
            Text = section.HeaderText,
            FontSize = FindDoubleResource("StatusFontSize", 11),
            Foreground = TryFindBrush("HintText"),
            Margin = new Thickness(10, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var right = new Border
        {
            Height = 1,
            VerticalAlignment = VerticalAlignment.Center,
            Background = TryFindBrush("QueryBarBorder"),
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
                "M12,3 L14.5,8.8 L21,9.6 L16.4,14 L17.6,20.5 L12,17.4 L6.4,20.5 L7.6,14 L3,9.6 L9.5,8.8 Z",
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
        string geometry, bool filled, string tooltip, string automationId)
    {
        System.Windows.Shapes.Path glyph = new()
        {
            Data = Geometry.Parse(geometry),
            Width = 13,
            Height = 13,
            Stretch = System.Windows.Media.Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
        };
        if (filled)
            glyph.Fill = TryFindBrush("MutedText");
        else
            glyph.Stroke = TryFindBrush("MutedText");
        var button = new Border
        {
            Width = 26,
            Height = 20,
            CornerRadius = (CornerRadius)FindResourceSafe("SmallCornerRadius", new CornerRadius(9)),
            BorderBrush = TryFindBrush("PillBorder"),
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
            try { button.Background = TryFindBrush("HoverBackground"); } catch { }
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
            Data = Geometry.Parse("M2,6 L2,18 L20,18 L20,8 L11,8 L9,6 Z"),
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
            FontSize = FindDoubleResource("ResultNameFontSize", 14),
            Foreground = TryFindBrush("PrimaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var path = new TextBlock
        {
            Text = FolderPathText.ForDisplay(row.Path),
            FontSize = 12,
            FontStyle = FontStyles.Italic,
            Foreground = TryFindBrush("SubPathForeground"),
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
                "M1,6.5 L5,2.5 L9,6.5", "Move up", rowIndex > 0,
                () => FavouriteMoveUpRequested?.Invoke(actionPath)));
            actions.Children.Add(BuildRowButton(
                "M1,1.5 L5,5.5 L9,1.5", "Move down", rowIndex < rowCount - 1,
                () => FavouriteMoveDownRequested?.Invoke(actionPath)));
            Border remove = BuildRowButton(
                "M1.5,1.5 L8.5,8.5 M8.5,1.5 L1.5,8.5", "Remove from favourites", true,
                () => FavouriteRemoveRequested?.Invoke(actionPath));
            actions.Children.Add(remove);
            Grid.SetColumn(actions, 2);
            content.Children.Add(actions);
        }
        var rowBorder = new Border
        {
            MinHeight = 40,
            Padding = new Thickness(10, 3, 10, 3),
            CornerRadius = (CornerRadius)FindResourceSafe("SmallCornerRadius", new CornerRadius(9)),
            Background = selected ? TryFindBrush("SelectedBackground") : System.Windows.Media.Brushes.Transparent,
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
                if (!IsRowSelected(rowBorder))
                    rowBorder.Background = TryFindBrush("HoverBackground");
            }
            catch { }
        };
        rowBorder.MouseLeave += (_, _) =>
        {
            try
            {
                if (!IsRowSelected(rowBorder))
                    rowBorder.Background = System.Windows.Media.Brushes.Transparent;
            }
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

    /// <summary>Small row glyph button (▲/▼/×). Vector paths, never glyphs.</summary>
    private Border BuildRowButton(string geometry, string tooltip, bool enabled, Action onClick)
    {
        var glyph = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(geometry),
            Stroke = TryFindBrush("MutedText"),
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
            BorderBrush = TryFindBrush("PillBorder"),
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
                try { button.Background = TryFindBrush("HoverBackground"); } catch { }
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
    void IFolderPanelView.SetFavouriteEditor(bool open, string text, string? error)
    {
        try
        {
            for (int i = SectionsHost.Children.Count - 1; i >= 0; i--)
            {
                if (SectionsHost.Children[i] is Border child && child.Tag as string == "FavEditor")
                    SectionsHost.Children.RemoveAt(i);
            }
            if (!open)
                return;
            var editor = new Border
            {
                Tag = "FavEditor",
                Margin = new Thickness(10, 2, 10, 4),
                Padding = new Thickness(8, 2, 8, 6),
                Background = TryFindBrush("QueryBarBackground"),
                BorderBrush = TryFindBrush("QueryBarBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = (CornerRadius)FindResourceSafe("SmallCornerRadius", new CornerRadius(9)),
            };
            editor.SetValue(
                System.Windows.Automation.AutomationProperties.AutomationIdProperty,
                "ExplorerTypeSearch.FolderPanelFavouriteEditor");
            var box = new System.Windows.Controls.TextBox
            {
                Text = text ?? string.Empty,
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TryFindBrush("QueryTextForeground"),
                FontSize = 13,
                MinHeight = 32,
                VerticalContentAlignment = VerticalAlignment.Center,
                Focusable = false,
                IsReadOnly = true,
                IsTabStop = false,
            };
            var hint = new TextBlock
            {
                Text = string.IsNullOrEmpty(error) ? "Enter to add · Esc to cancel" : error,
                FontSize = FindDoubleResource("StatusFontSize", 11),
                Foreground = string.IsNullOrEmpty(error)
                    ? TryFindBrush("HintText")
                    : TryFindBrush("EngineStatusStopped"),
            };
            hint.SetValue(
                System.Windows.Automation.AutomationProperties.AutomationIdProperty,
                "ExplorerTypeSearch.FolderPanelFavouriteEditorHint");
            var stack = new StackPanel();
            stack.Children.Add(box);
            stack.Children.Add(hint);
            editor.Child = stack;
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
        }
        catch { }
    }

    private System.Windows.Media.Brush SectionBrush(FolderPanelSectionKind kind)
    {
        return kind switch
        {
            FolderPanelSectionKind.Open => TryFindBrush("FolderOpenForeground"),
            FolderPanelSectionKind.Favourites => TryFindBrush("FolderFavouriteForeground"),
            _ => TryFindBrush("FolderHistoryForeground"),
        };
    }

    private System.Windows.Media.Brush TryFindBrush(string key)
    {
        try
        {
            if (TryFindResource(key) is System.Windows.Media.Brush brush)
                return brush;
        }
        catch { }
        return System.Windows.Media.Brushes.Gray;
    }

    private object FindResourceSafe(string key, object fallback)
    {
        try
        {
            object? value = TryFindResource(key);
            if (value is not null)
                return value;
        }
        catch { }
        return fallback;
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
    /// (the sole callers are dispatched there). Never throws.
    /// </summary>
    void IFolderPanelView.SetQueryText(string query)
    {
        try { FolderPanelQuery.Text = query ?? string.Empty; }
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

    private double FindDoubleResource(string key, double fallback)
    {
        try
        {
            if (TryFindResource(key) is double value && value > 0)
                return value;
        }
        catch { } // Missing/mistyped theme token: geometry falls back, never zero.
        return fallback;
    }
}
