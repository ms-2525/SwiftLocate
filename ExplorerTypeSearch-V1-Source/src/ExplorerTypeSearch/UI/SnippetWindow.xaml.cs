using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ExplorerTypeSearch.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Path = System.Windows.Shapes.Path;
using TextBox = System.Windows.Controls.TextBox;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Snippets page (docs/Snippets-Logic.md § 7): master switch, add/edit form,
/// and the saved list with pause and ▲▼×. Renders state and dispatches
/// intents only — validation, ordering, and persistence live in
/// <see cref="SnippetsController"/>. Never throws out of a handed event.
/// </summary>
public partial class SnippetWindow : Window, ISnippetView
{
    private static readonly Geometry UpGeometry = Freeze("M1,6.5 L5,2.5 L9,6.5");
    private static readonly Geometry DownGeometry = Freeze("M1,1.5 L5,5.5 L9,1.5");
    private static readonly Geometry RemoveGeometry = Freeze("M1.5,1.5 L8.5,8.5 M8.5,1.5 L1.5,8.5");

    /// <summary>The exact refusal, reused for the live duplicate hint.</summary>
    private static readonly string DuplicateMessage =
        SnippetStore.Message(SnippetStore.SaveResult.Duplicate) ?? "That trigger is already used.";

    /// <summary>The exact refusal for a word a folder alias already owns.</summary>
    private static readonly string AliasReservedMessage =
        SnippetStore.Message(SnippetStore.SaveResult.ReservedByAlias)
            ?? "That word is a folder alias — pick a different trigger.";

    /// <summary>The exact refusal for a word a list alias already owns.</summary>
    private static readonly string ListReservedMessage =
        SnippetStore.Message(SnippetStore.SaveResult.ReservedByListAlias)
            ?? "That word is a list alias — pick a different trigger.";

    /// <summary>The exact refusal for the built-in <c>@recent</c> trigger.</summary>
    private static readonly string BuiltInReservedMessage =
        RecentScope.TriggerReservedSentence;

    private readonly WindowPlacementPin _pin = new();
    private IReadOnlyList<SnippetItem> _items = Array.Empty<SnippetItem>();
    private Func<string, bool>? _aliasOwner;
    private Func<string, bool>? _listOwner;
    private string? _editingTrigger;
    private bool _duplicateHint;
    // The mid-word note the form derives from the live trigger box (null when
    // the trigger does not end in a letter or digit).
    private string? _localWarning;
    // The controller's post-save note (shown while the form is closed).
    private string? _controllerWarning;
    // The snippet whose delete is armed on its own row; null when nothing is
    // armed. A render clears it (the list it pointed at is gone).
    private string? _deleteArmed;
    private bool _visible;
    private bool _enabled;

    public SnippetWindow()
    {
        InitializeComponent();
        PanelDepth.Attach((Grid)Content, RootBorder);
        TriggerBox.Focusable = true;
        TriggerBox.GotKeyboardFocus += (_, _) => PaintField(TriggerField, true);
        TriggerBox.LostKeyboardFocus += (_, _) => PaintField(TriggerField, false);
        ExpansionBox.GotKeyboardFocus += (_, _) => PaintField(ExpansionField, true);
        ExpansionBox.LostKeyboardFocus += (_, _) => PaintField(ExpansionField, false);
        AddButton.MouseEnter += (_, _) => PaintPrimary(AddButton, true);
        AddButton.MouseLeave += (_, _) => PaintPrimary(AddButton, false);
        SubmitButton.MouseEnter += (_, _) => PaintPrimary(SubmitButton, true);
        SubmitButton.MouseLeave += (_, _) => PaintPrimary(SubmitButton, false);
        CancelButton.MouseEnter += (_, _) => CancelButton.Background = AppTheme.Brush("ButtonSecondaryHover");
        CancelButton.MouseLeave += (_, _) => CancelButton.Background = AppTheme.Brush("ButtonSecondaryBackground");
    }

    private static void PaintField(Border field, bool focused)
    {
        try
        {
            if (field is null)
                return;
            field.BorderBrush = AppTheme.Brush(focused ? "MatchHighlight" : "QueryBarBorder");
        }
        catch { }
    }

    private static void PaintPrimary(Border button, bool hover)
    {
        try
        {
            if (button is null)
                return;
            button.Background = AppTheme.Brush(hover ? "ButtonPrimaryHover" : "ButtonPrimaryBackground");
            button.BorderBrush = AppTheme.Brush(hover ? "ButtonPrimaryHover" : "ButtonPrimaryBackground");
        }
        catch { }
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

    bool ISnippetView.IsVisible => _visible;

    void ISnippetView.ShowAt(
        double left, double top, double width, double height, double monitorScale)
    {
        try
        {
            double scale = double.IsFinite(monitorScale) && monitorScale > 0 ? monitorScale : 1.0;
            double dipW = PopupPlacement.FitDip(SnippetsController.BaseWidth, scale, width);
            double dipH = PopupPlacement.FitDip(SnippetsController.BaseHeight, scale, height);
            if (double.IsFinite(dipW) && dipW > 0 && Math.Abs(Width - dipW) > 0.5)
                Width = dipW;
            if (double.IsFinite(dipH) && dipH > 0 && Math.Abs(Height - dipH) > 0.5)
                Height = dipH;
            int leftPx = (int)Math.Round(left);
            int topPx = (int)Math.Round(top);
            int widthPx = (int)Math.Round(width);
            int heightPx = (int)Math.Round(height);
            _pin.Pin(leftPx, topPx, widthPx, heightPx);
            WindowPlacementPin.MovePhysical(this, leftPx, topPx, widthPx, heightPx);
            if (!_visible)
            {
                Show();
                Motion.Intro(this);
                _visible = true;
            }
            Activate();
        }
        catch { }
    }

    void ISnippetView.Hide()
    {
        try
        {
            _visible = false;
            _pin.Unpin();
            Hide();
        }
        catch { }
    }

    void ISnippetView.Render(SnippetPageState state)
    {
        try
        {
            _enabled = state.Enabled;
            _items = state.Items ?? Array.Empty<SnippetItem>();
            _editingTrigger = state.EditingTrigger;
            _aliasOwner = state.AliasOwner;
            _listOwner = state.ListOwner;
            _duplicateHint = false;
            // A controller render is a fresh page: an armed delete never
            // outlives the list it was armed on.
            _deleteArmed = null;
            PaintEnabledPill();
            HeaderCount.Text = _items.Count == 1
                ? "(1 snippet)"
                : $"({_items.Count} snippets)";
            StatusLine.Text = state.Enabled
                ? "Type a trigger anywhere."
                : "Snippets are off. Nothing expands.";
            // OFF is an attention state, so it takes the warm amber the app
            // already uses for warnings; ON stays a quiet secondary line.
            StatusLine.Foreground = AppTheme.Brush(state.Enabled ? "SecondaryText" : "FolderOpenForeground");

            bool editing = state.EditingTrigger is not null;
            FormTitle.Text = editing ? "Editing " + state.EditingTrigger : "New snippet";
            SubmitLabel.Text = editing ? "Save" : "Add";
            System.Windows.Automation.AutomationProperties.SetName(
                SubmitButton, editing ? "Save snippet" : "Add snippet");
            // Cancel belongs to the whole form: it closes a new snippet too.
            CancelButton.Visibility = state.AddFormOpen ? Visibility.Visible : Visibility.Collapsed;
            AddCard.Visibility = state.AddFormOpen ? Visibility.Visible : Visibility.Collapsed;
            // One primary at a time: the toolbar Add steps aside (its space is
            // kept, so the list does not jump) while the form is open.
            AddButton.Visibility = state.AddFormOpen ? Visibility.Hidden : Visibility.Visible;

            RepaintList();
            EmptyText.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            ErrorText.Text = state.Error ?? string.Empty;
            ErrorText.Visibility = string.IsNullOrEmpty(state.Error)
                ? Visibility.Collapsed
                : Visibility.Visible;
            // The mid-word note is derived, never stored: the box itself is the
            // source of truth while the form is open (docs/Snippets-Logic.md
            // §7), and the controller's post-save note covers the closed form.
            _controllerWarning = state.Warning;
            RefreshWarning(_controllerWarning);
            RefreshDatePreview();
        }
        catch { }
    }

    void ISnippetView.SetDraft(string trigger, string text)
    {
        try
        {
            TriggerBox.Text = trigger ?? string.Empty;
            ExpansionBox.Text = text ?? string.Empty;
            TriggerBox.CaretIndex = TriggerBox.Text.Length;
        }
        catch { }
    }

    void ISnippetView.FocusTrigger()
    {
        try
        {
            Activate();
            TriggerBox.Focus();
            Keyboard.Focus(TriggerBox);
            TriggerBox.CaretIndex = TriggerBox.Text.Length;
        }
        catch { }
    }

    // ================= painting =================

    private void PaintEnabledPill()
    {
        try
        {
            EnabledPillText.Text = _enabled ? "ON" : "OFF";
            // OFF used to sit on the header's own colour with a hairline
            // border, which read as a status badge rather than a switch
            // (critique 2026-11-19). It now wears the secondary-button
            // surface, so it is visibly the one control in this band.
            EnabledPill.Background = AppTheme.Brush(
                _enabled ? "BrandPillBackground" : "ButtonSecondaryBackground");
            EnabledPill.BorderBrush = AppTheme.Brush(
                _enabled ? "MatchHighlight" : "ButtonSecondaryBorder");
            EnabledPillText.Foreground = AppTheme.Brush(
                _enabled ? "MatchHighlight" : "SecondaryText");
            EnabledPill.ToolTip = _enabled
                ? "Snippets are on — click to turn off"
                : "Snippets are off — click to turn on";
        }
        catch { }
    }

    private void EnabledPill_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        try
        {
            if (_enabled)
            {
                EnabledPill.Background = AppTheme.Brush("ButtonSecondaryHover");
                return;
            }
            EnabledPill.Background = AppTheme.Brush("ButtonSecondaryHover");
            EnabledPillText.Foreground = AppTheme.Brush("PrimaryText");
        }
        catch { }
    }

    private void EnabledPill_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        try { PaintEnabledPill(); } catch { }
    }

    /// <summary>
    /// The three columns every table row shares. State is not a column: the
    /// group heading already names it, and the ON / PAUSE chip is one of the
    /// row's actions.
    /// </summary>
    private static readonly double TriggerColumnWidth = 260;
    private static readonly double ActionsColumnWidth = 196;

    private static void AddTableColumns(Grid grid)
    {
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TriggerColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ActionsColumnWidth) });
    }

    /// <summary>
    /// Paints the saved list as an ON group and a PAUSED group, each in saved
    /// order (owner decision 2026-11-19). A group that holds nothing is not
    /// drawn, so a one-state list keeps a single heading.
    /// </summary>
    private void PaintGroups()
    {
        AddGroup("On", "EngineStatusRunning");
        AddGroup("Paused", "MutedText");
    }

    /// <summary>Rebuilds the list in place (arming a delete repaints locally).</summary>
    private void RepaintList()
    {
        SnippetList.Children.Clear();
        PaintGroups();
    }

    private void AddGroup(string label, string brushToken)
    {
        List<SnippetItem> group = _items.Where(item => item.Enabled == (label == "On")).ToList();
        if (group.Count == 0)
            return;
        SnippetList.Children.Add(BuildGroupHeader(label, brushToken, group.Count));
        for (int i = 0; i < group.Count; i++)
        {
            // Reordering never crosses a group boundary: a row at the top of
            // its group takes a dimmed ▲, one at the bottom a dimmed ▼.
            SnippetList.Children.Add(BuildRow(
                group[i], canUp: i > 0, canDown: i < group.Count - 1, lastInGroup: i == group.Count - 1));
        }
    }

    /// <summary>
    /// One group caption: a status dot in the group's own colour, the name in
    /// secondary and the count muted. Aligned to the trigger column. No rules
    /// around it — the table already draws a rule above, and a second pair
    /// turned the top of the list into hatching.
    /// </summary>
    private static Border BuildGroupHeader(string label, string brushToken, int count)
    {
        var dot = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = AppTheme.CornerRadius("ChipCornerRadius", 4),
            Background = AppTheme.Brush(brushToken),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        var name = new TextBlock
        {
            Text = label,
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = FontWeights.SemiBold,
            Foreground = AppTheme.Brush("SecondaryText"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var tally = new TextBlock
        {
            Text = count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            Foreground = AppTheme.Brush("MutedText"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 0),
        };
        row.Children.Add(dot);
        // Gap between the dot and the label, then the label and its count.
        name.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(name);
        row.Children.Add(tally);
        var host = new Border
        {
            Margin = new Thickness(12, 18, 12, 6),
            Child = row,
        };
        System.Windows.Automation.AutomationProperties.SetName(host, $"{label}, {count}");
        System.Windows.Automation.AutomationProperties.SetAutomationId(
            host, "ExplorerTypeSearch.SnippetGroup");
        return host;
    }

    private Border BuildRow(SnippetItem item, bool canUp, bool canDown, bool lastInGroup)
    {
        var trigger = new TextBlock
        {
            Text = item.Trigger,
            FontSize = AppTheme.FontSize("BodyFontSize", 13),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = AppTheme.Brush("MatchHighlight"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            // 32 characters is the longest trigger; the gap keeps it off the preview.
            Margin = new Thickness(0, 0, 16, 0),
            ToolTip = item.Trigger,
        };
        var preview = new TextBlock
        {
            Text = PreviewOf(item.Text),
            FontSize = AppTheme.FontSize("PathFontSize", 12),
            Foreground = AppTheme.Brush("SecondaryText"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 1, 16, 0),
            ToolTip = PreviewOf(item.Text),
        };

        var state = BuildPauseChip(item);
        state.Margin = new Thickness(0, 0, 4, 0);

        bool armed = string.Equals(item.Trigger, _deleteArmed, StringComparison.Ordinal);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(
            actions, "ExplorerTypeSearch.SnippetRowActions");
        string actionTrigger = item.Trigger;
        if (armed)
        {
            // Two-step delete (critique 2026-11-19): the first × arms the
            // row, so nothing disappears on a stray click. The chip and the
            // move arrows step aside; Delete and Keep are the only choices.
            actions.Children.Add(BuildConfirmButton(
                "Delete", "Delete this snippet", danger: true,
                "ExplorerTypeSearch.SnippetRowConfirmDelete",
                () => RemoveRequested?.Invoke(actionTrigger)));
            actions.Children.Add(BuildConfirmButton(
                "Keep", "Keep this snippet", danger: false,
                "ExplorerTypeSearch.SnippetRowConfirmKeep",
                () => ArmDelete(null)));
        }
        else
        {
            actions.Children.Add(state);
            actions.Children.Add(BuildGlyphButton(
                UpGeometry, "Move up", "Up", enabled: canUp,
                () => MoveUpRequested?.Invoke(actionTrigger)));
            actions.Children.Add(BuildGlyphButton(
                DownGeometry, "Move down", "Down", enabled: canDown,
                () => MoveDownRequested?.Invoke(actionTrigger)));
            actions.Children.Add(BuildGlyphButton(
                RemoveGeometry, "Delete snippet", "Remove", enabled: true,
                () => ArmDelete(actionTrigger), danger: true));
        }

        var content = new Grid();
        AddTableColumns(content);
        Grid.SetColumn(trigger, 0);
        Grid.SetColumn(preview, 1);
        Grid.SetColumn(actions, 2);
        content.Children.Add(trigger);
        content.Children.Add(preview);
        content.Children.Add(actions);

        var row = new Border
        {
            MinHeight = 56,
            Padding = new Thickness(12, 8, 8, 8),
            CornerRadius = AppTheme.CornerRadius("RowCornerRadius", 9),
            Child = content,
            ToolTip = armed ? "Delete this snippet? Choose Delete or Keep." : "Click to edit " + item.Trigger,
            SnapsToDevicePixels = true,
            Cursor = Cursors.Hand,
        };
        if (armed)
        {
            // The armed row is the one thing that needs attention.
            row.BorderThickness = new Thickness(1);
            row.BorderBrush = AppTheme.Brush("ButtonDangerBorder");
        }
        // The whole row is the edit target; the chips and glyphs handle their
        // own clicks first, and every list in the app shares this chrome.
        RowChrome.Wire(row);
        row.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            // While armed, a click on the row means "never mind", not
            // "open the editor".
            if (armed)
            {
                ArmDelete(null);
                return;
            }
            EditRequested?.Invoke(actionTrigger);
        };
        System.Windows.Automation.AutomationProperties.SetName(row, item.Trigger);
        System.Windows.Automation.AutomationProperties.SetAutomationId(
            row, "ExplorerTypeSearch.SnippetRow");
        RenderOptions.SetClearTypeHint(row, ClearTypeHint.Enabled);
        return row;
    }

    private Border BuildPauseChip(SnippetItem item)
    {
        bool on = item.Enabled;
        var label = new TextBlock
        {
            Text = on ? "ON" : "PAUSE",
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = AppTheme.Brush(on ? "MatchHighlight" : "SecondaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var chip = new Border
        {
            Height = 24,
            MinWidth = 58,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = AppTheme.Brush(on ? "BrandPillBackground" : "ButtonSecondaryBackground"),
            BorderBrush = AppTheme.Brush(on ? "MatchHighlight" : "ButtonSecondaryBorder"),
            Child = label,
            Cursor = Cursors.Hand,
            ToolTip = on
                ? "Fires when its trigger is typed — click to pause"
                : "Paused — click to turn on",
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.SetValue(
            System.Windows.Automation.AutomationProperties.AutomationIdProperty,
            "ExplorerTypeSearch.SnippetRowToggle");
        chip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            ToggleRequested?.Invoke(item.Trigger);
        };
        chip.MouseEnter += (_, _) => chip.Background = AppTheme.Brush("HoverBackground");
        chip.MouseLeave += (_, _) => chip.Background = AppTheme.Brush(
            on ? "BrandPillBackground" : "QueryBarBackground");
        return chip;
    }

    private Border BuildGlyphButton(
        Geometry geometry, string tooltip, string idSuffix, bool enabled,
        Action onClick, bool danger = false)
    {
        var glyph = new Path
        {
            Data = geometry,
            Width = 10,
            Height = 10,
            Stretch = Stretch.Uniform,
            Stroke = AppTheme.Brush(danger ? "CloseGlyph" : "MutedText"),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            Child = glyph,
            ToolTip = tooltip,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
            Opacity = enabled ? 1.0 : 0.25,
        };
        button.SetValue(
            System.Windows.Automation.AutomationProperties.AutomationIdProperty,
            "ExplorerTypeSearch.SnippetRow" + idSuffix);
        if (!enabled)
        {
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
            if (danger)
                glyph.Stroke = AppTheme.Brush("CloseGlyphHover");
        };
        button.MouseLeave += (_, _) =>
        {
            button.Background = Brushes.Transparent;
            if (danger)
                glyph.Stroke = AppTheme.Brush("CloseGlyph");
        };
        return button;
    }

    /// <summary>
    /// Arms (or clears, with null) one row's delete. Nothing is removed here:
    /// the row asks Delete / Keep, so a stray click on the × cannot destroy a
    /// snippet (critique 2026-11-19). Never throws.
    /// </summary>
    private void ArmDelete(string? trigger)
    {
        try
        {
            _deleteArmed = trigger;
            RepaintList();
        }
        catch { }
    }

    /// <summary>
    /// One answer on an armed row: Delete (solid red) or Keep (secondary).
    /// Same height as the row's chip, so the swap does not resize the row.
    /// </summary>
    private static Border BuildConfirmButton(
        string label, string tooltip, bool danger, string automationId, Action onClick)
    {
        var text = new TextBlock
        {
            Text = label,
            FontSize = AppTheme.FontSize("MetaFontSize", 10),
            FontWeight = AppTheme.PillFontWeight(),
            Foreground = AppTheme.Brush(danger ? "DangerButtonForeground" : "SecondaryText"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new Border
        {
            Height = 28,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = AppTheme.CornerRadius("ControlCornerRadius", 6),
            BorderThickness = new Thickness(1),
            Background = AppTheme.Brush(danger ? "DangerButtonBackground" : "ButtonSecondaryBackground"),
            BorderBrush = AppTheme.Brush(danger ? "DangerButtonBackground" : "ButtonSecondaryBorder"),
            Child = text,
            ToolTip = tooltip,
            Cursor = Cursors.Hand,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, automationId);
        System.Windows.Automation.AutomationProperties.SetName(button, tooltip);
        button.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        button.MouseEnter += (_, _) =>
        {
            button.Background = AppTheme.Brush(
                danger ? "DangerButtonHover" : "ButtonSecondaryHover");
            if (!danger)
                text.Foreground = AppTheme.Brush("PrimaryText");
        };
        button.MouseLeave += (_, _) =>
        {
            button.Background = AppTheme.Brush(
                danger ? "DangerButtonBackground" : "ButtonSecondaryBackground");
            if (!danger)
                text.Foreground = AppTheme.Brush("SecondaryText");
        };
        return button;
    }

    private static string PreviewOf(string? text)
    {
        string value = text ?? string.Empty;
        if (value.Length == 0)
            return "(deletes the trigger)";
        return value
            .Replace("\r\n", " ⏎ ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Replace("\t", " ⇥ ", StringComparison.Ordinal);
    }

    // ================= events =================

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        try
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }
        catch { }
    }

    private void Close_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        DismissRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Shared × chrome (owner decision 2026-11-13): the header close brightens
    /// exactly like a row delete, so every × in the app behaves the same.
    /// </summary>
    private void CloseHotspot_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        try
        {
            CloseGlyphIcon.Stroke = AppTheme.Brush("CloseGlyphHover");
            CloseHotspot.Background = AppTheme.Brush("ButtonDangerHover");
        }
        catch { }
    }

    private void CloseHotspot_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        try
        {
            CloseGlyphIcon.Stroke = AppTheme.Brush("CloseGlyph");
            CloseHotspot.Background = System.Windows.Media.Brushes.Transparent;
        }
        catch { }
    }

    private void EnabledPill_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        EnabledChanged?.Invoke(!_enabled);
    }

    private void Add_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        AddRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Submit_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Submitted?.Invoke(TriggerBox.Text, ExpansionBox.Text);
    }

    private void CancelEdit_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        EditCancelled?.Invoke(this, EventArgs.Empty);
    }

    private void Box_TextChanged(object sender, TextChangedEventArgs e)
    {
        try
        {
            TriggerPlaceholder.Visibility = string.IsNullOrEmpty(TriggerBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            ExpansionPlaceholder.Visibility = string.IsNullOrEmpty(ExpansionBox.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
            RefreshDraftState();
            RefreshDatePreview();
        }
        catch { }
    }

    /// <summary>
    /// Refuses a trigger that is already saved BEFORE Add is pressed: the
    /// exact sentence is shown and the button is dimmed. The same applies to a
    /// word a folder alias already owns (an alias and a snippet can never be
    /// the same word). Editing a snippet with its own trigger is never a
    /// duplicate (owner rule).
    /// </summary>
    private void RefreshDraftState()
    {
        try
        {
            string typed = (TriggerBox.Text ?? string.Empty).Trim();
            bool duplicate = typed.Length > 0
                && !string.Equals(typed, _editingTrigger, StringComparison.OrdinalIgnoreCase)
                && _items.Any(item =>
                    string.Equals(item.Trigger, typed, StringComparison.OrdinalIgnoreCase));
            bool sameAsBefore = string.Equals(typed, _editingTrigger, StringComparison.OrdinalIgnoreCase);
            bool builtIn = !duplicate && !sameAsBefore && RecentScope.IsReservedTrigger(typed);
            bool reserved = !duplicate && !builtIn && !sameAsBefore
                && SnippetStore.IsReservedByAlias(typed, _aliasOwner);
            bool listReserved = !duplicate && !builtIn && !reserved && !sameAsBefore
                && SnippetStore.IsReservedByListAlias(typed, _listOwner);
            bool blocked = duplicate || reserved || listReserved || builtIn;
            SubmitButton.IsHitTestVisible = !blocked;
            SubmitButton.Opacity = blocked ? 0.5 : 1.0;
            if (blocked)
            {
                _duplicateHint = true;
                ErrorText.Text = duplicate
                    ? DuplicateMessage
                    : builtIn
                        ? BuiltInReservedMessage
                        : reserved
                            ? AliasReservedMessage
                            : ListReservedMessage;
                ErrorText.Visibility = Visibility.Visible;
            }
            else if (_duplicateHint)
            {
                _duplicateHint = false;
                ErrorText.Text = string.Empty;
                ErrorText.Visibility = Visibility.Collapsed;
            }
            RefreshWarning(_controllerWarning);
        }
        catch { }
    }

    /// <summary>
    /// Paints the yellow mid-word note. While the add/edit form is open the
    /// live trigger box decides first (docs/Snippets-Logic.md §7 — the note
    /// appears as it is typed); otherwise the controller's note is shown, so a
    /// supplied sentence is never hidden. Never throws.
    /// </summary>
    private void RefreshWarning(string? controllerWarning)
    {
        try
        {
            bool formOpen = AddCard.Visibility == Visibility.Visible;
            _localWarning = formOpen && SnippetStore.EndsMidWord(TriggerBox.Text)
                ? SnippetStore.MidWordWarning
                : null;
            string text = _localWarning ?? controllerWarning ?? string.Empty;
            WarningText.Text = text;
            WarningText.Visibility = string.IsNullOrEmpty(text)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
        catch { }
    }

    /// <summary>
    /// Live date/time preview (docs/Snippets-Logic.md rule 15): while the
    /// expansion holds a {date}/{time} variable, the line under the box shows
    /// what typing it right now would produce. View-local, like the duplicate
    /// hint — the controller never sees it. Never throws.
    /// </summary>
    private void RefreshDatePreview()
    {
        try
        {
            if (DatePreview is null || DateHelpCard is null)
                return;
            if (AddCard.Visibility != Visibility.Visible)
            {
                DatePreview.Visibility = Visibility.Collapsed;
                DateHelpCard.Visibility = Visibility.Collapsed;
                return;
            }
            string text = ExpansionBox.Text ?? string.Empty;
            if (!SnippetDateTime.HasVariable(text))
            {
                DatePreview.Visibility = Visibility.Collapsed;
                return;
            }
            string resolved;
            try
            {
                resolved = SnippetDateTime.Resolve(text, DateTime.Now);
            }
            catch
            {
                resolved = text;
            }
            DatePreview.Text = "Will type: " + PreviewOf(resolved);
            DatePreview.Visibility = Visibility.Visible;
        }
        catch { }
    }

    private void Info_Click(object sender, MouseButtonEventArgs e)
    {
        try
        {
            e.Handled = true;
            DateHelpCard.Visibility = DateHelpCard.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
        catch { }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        try
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                // Innermost first: an armed delete, the format help, then the
                // form, then the page.
                if (_deleteArmed is not null)
                    ArmDelete(null);
                else if (DateHelpCard.Visibility == Visibility.Visible)
                    DateHelpCard.Visibility = Visibility.Collapsed;
                else if (AddCard.Visibility == Visibility.Visible)
                    EditCancelled?.Invoke(this, EventArgs.Empty);
                else
                    DismissRequested?.Invoke(this, EventArgs.Empty);
                return;
            }
            bool submit = e.Key == Key.Enter
                && AddCard.Visibility == Visibility.Visible
                && (Keyboard.Modifiers == ModifierKeys.Control || TriggerBox.IsKeyboardFocusWithin);
            if (submit)
            {
                e.Handled = true;
                Submitted?.Invoke(TriggerBox.Text, ExpansionBox.Text);
            }
        }
        catch { }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try { _pin.Attach(this); } catch { }
    }

    // ================= view events =================

    public event Action<string, string>? Submitted;
    public event EventHandler? AddRequested;
    public event EventHandler? EditCancelled;
    public event Action<string>? EditRequested;
    public event Action<string>? RemoveRequested;
    public event Action<string>? MoveUpRequested;
    public event Action<string>? MoveDownRequested;
    public event Action<string>? ToggleRequested;
    public event Action<bool>? EnabledChanged;
    public event EventHandler? DismissRequested;
}
