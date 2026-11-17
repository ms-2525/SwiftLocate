using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using ExplorerTypeSearch;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

public sealed partial class SearchPopupRenderTests
{
    /// <summary>
    /// Popup-size lens row: same two-line + pill + slider chrome as the
    /// max-results sibling. Default is 100% (today's exact tree: 640x450,
    /// identity transforms); slider range bound to the single
    /// settings-owned 65–100 range; paint scales window + content + menu;
    /// −/+/slider/pill-preset all raise exactly one change (no echo, no
    /// event when already at the floor/ceiling); paint never raises. The
    /// pill jumps presets 100 → 90 → 80 → 75 → 100; a custom slider value
    /// resets to 100% on pill click. Stable AutomationIds.
    /// </summary>
    [Fact]
    public void PopupSize_Row_PaintsScale_AndSliderChanges()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();

                var row = (MenuItem)popup.FindName("PopupSizeItem")!;
                var pill = (TextBlock)popup.FindName("PopupSizePillText")!;
                var pillButton = (Button)popup.FindName("PopupSizePillButton")!;
                var subtitle = (TextBlock)popup.FindName("PopupSizeSubtitle")!;
                var slider = (Slider)popup.FindName("PopupSizeSlider")!;
                var decrease = (Button)popup.FindName("PopupSizeDecrease")!;
                var increase = (Button)popup.FindName("PopupSizeIncrease")!;
                var chrome = (Border)popup.FindName("RootScaleHost")!;
                var button = (Button)popup.FindName("ModeButton")!;
                string rowId = AutomationProperties.GetAutomationId(row);
                string sliderId = AutomationProperties.GetAutomationId(slider);
                string decId = AutomationProperties.GetAutomationId(decrease);
                string incId = AutomationProperties.GetAutomationId(increase);
                string pillId = AutomationProperties.GetAutomationId(pillButton);
                diag = $"ids={rowId},{sliderId},{decId},{incId},{pillId}";
                if (rowId != "ExplorerTypeSearch.PopupSize"
                    || sliderId != "ExplorerTypeSearch.PopupSizeSlider"
                    || decId != "ExplorerTypeSearch.PopupSizeDecrease"
                    || incId != "ExplorerTypeSearch.PopupSizeIncrease"
                    || pillId != "ExplorerTypeSearch.PopupSizePreset")
                    throw new InvalidOperationException(diag);
                if (row.IsCheckable)
                    throw new InvalidOperationException("Popup-size row must not be a toggle");
                if (!row.StaysOpenOnClick)
                    throw new InvalidOperationException("Popup-size row must stay open while dragging");

                // Default 100%: today's exact tree.
                diag = $"default pill={pill.Text} sub={subtitle.Text} scale={popup.PopupScale} " +
                       $"w={popup.Width} h={popup.Height} slider={slider.Value}";
                if (pill.Text != "100%" || popup.PopupScale != 1.0
                    || popup.Width != 640 || popup.Height != 450)
                    throw new InvalidOperationException(diag);
                if (!subtitle.Text.Contains("100%"))
                    throw new InvalidOperationException(diag);
                if (slider.Minimum != SearchSettings.MinPopupScalePercent
                    || slider.Maximum != SearchSettings.MaxPopupScalePercent
                    || slider.Value != SearchSettings.MaxPopupScalePercent)
                    throw new InvalidOperationException(diag);
                if (!chrome.LayoutTransform.Value.IsIdentity
                    || !button.ContextMenu.LayoutTransform.Value.IsIdentity)
                    throw new InvalidOperationException("default must be identity: " + diag);

                // Paint path (controller-driven, never raises).
                int raises = 0;
                popup.PopupSizeChanged += (_, _) => raises++;
                popup.SetPopupScale(0.8);
                diag = $"paint pill={pill.Text} sub={subtitle.Text} w={popup.Width} " +
                       $"h={popup.Height} slider={slider.Value} raises={raises}";
                if (pill.Text != "80%" || popup.Width != 512 || popup.Height != 360
                    || popup.MinHeight != 88 || popup.MaxHeight != 448)
                    throw new InvalidOperationException(diag);
                if (slider.Value != 80 || !subtitle.Text.Contains("80%"))
                    throw new InvalidOperationException(diag);
                if (raises != 0)
                    throw new InvalidOperationException("SetPopupScale must not raise");
                var contentScale = chrome.LayoutTransform as ScaleTransform;
                var menuScale = button.ContextMenu.LayoutTransform as ScaleTransform;
                if (contentScale is null || contentScale.ScaleX != 0.8 || contentScale.ScaleY != 0.8
                    || menuScale is null || menuScale.ScaleX != 0.8 || menuScale.ScaleY != 0.8)
                    throw new InvalidOperationException("content AND menu must scale: " + diag);

                // Clamp path: 60% means the 65% floor, 700% means 100%.
                popup.SetPopupScale(0.6);
                diag = $"clamp pill={pill.Text} scale={popup.PopupScale} slider={slider.Value}";
                if (pill.Text != "65%" || popup.PopupScale != 0.65 || slider.Value != 65)
                    throw new InvalidOperationException(diag);
                popup.SetPopupScale(7.0);
                if (pill.Text != "100%" || popup.PopupScale != 1.0 || slider.Value != 100)
                    throw new InvalidOperationException(diag);

                // Arbitrary value in range paints exactly (slider parity).
                popup.SetPopupScale(0.73);
                diag = $"arbitrary pill={pill.Text} scale={popup.PopupScale} slider={slider.Value}";
                if (pill.Text != "73%" || popup.PopupScale != 0.73 || slider.Value != 73)
                    throw new InvalidOperationException(diag);

                // Stepper path: one raise per real change.
                popup.SetPopupScale(0.8);
                var seen = new List<double>();
                popup.PopupSizeChanged += (_, v) => seen.Add(v);
                increase.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                decrease.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag = $"steps pill={pill.Text} seen=[{string.Join(",", seen)}]";
                if (pill.Text != "80%" || seen.Count != 2 || seen[0] != 0.81 || seen[1] != 0.8)
                    throw new InvalidOperationException(diag);

                // Floor: stepping down at 65% changes nothing and raises nothing.
                popup.SetPopupScale(0.65);
                seen.Clear();
                decrease.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag = $"floor pill={pill.Text} seen={seen.Count}";
                if (pill.Text != "65%" || seen.Count != 0)
                    throw new InvalidOperationException(diag);

                // Slider path (user drag moves Value, same as setting it).
                slider.Value = 73;
                diag = $"slider pill={pill.Text} seen=[{string.Join(",", seen)}]";
                if (pill.Text != "73%" || seen.Count != 1 || seen[0] != 0.73)
                    throw new InvalidOperationException(diag);

                // Pill preset path: 100 → 90 → 80 → 75 → 100, one raise each.
                popup.SetPopupScale(1.0);
                seen.Clear();
                pillButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                pillButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                pillButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                pillButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag = $"presets pill={pill.Text} slider={slider.Value} seen=[{string.Join(",", seen)}]";
                if (seen.Count != 4 || seen[0] != 0.9 || seen[1] != 0.8 || seen[2] != 0.75 || seen[3] != 1.0)
                    throw new InvalidOperationException(diag);
                if (pill.Text != "100%" || slider.Value != 100)
                    throw new InvalidOperationException(diag);

                // Pill from a custom slider value resets to 100%.
                popup.SetPopupScale(0.73);
                seen.Clear();
                pillButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                diag = $"preset-reset pill={pill.Text} seen=[{string.Join(",", seen)}]";
                if (pill.Text != "100%" || seen.Count != 1 || seen[0] != 1.0)
                    throw new InvalidOperationException(diag);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// Mid-session scale change keeps the Explorer-anchored right/bottom
    /// edges fixed: only the top-left absorbs the resize (owner request).
    /// Outside a session SetPopupScale is paint-only and moves nothing.
    /// </summary>
    [Fact]
    public void PopupSize_MidSessionChange_KeepsAnchoredEdges()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();

                // No session: paint-only, applies scale without anchoring.
                popup.SetPopupScale(0.8);
                if (popup.PopupScale != 0.8)
                    throw new InvalidOperationException("paint must apply");

                popup.ShowFor(IntPtr.Zero, "C:\\");
                IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(popup).EnsureHandle();
                if (hwnd == IntPtr.Zero)
                    throw new InvalidOperationException("no HWND");
                if (!ExplorerTypeSearch.Interop.NativeMethods.GetWindowRect(hwnd, out var before))
                    throw new InvalidOperationException("GetWindowRect failed");

                popup.SetPopupScale(1.0);
                if (!ExplorerTypeSearch.Interop.NativeMethods.GetWindowRect(hwnd, out var afterGrow))
                    throw new InvalidOperationException("GetWindowRect failed");
                diag = $"before=({before.Right},{before.Bottom}) after=({afterGrow.Right},{afterGrow.Bottom})";
                if (before.Right != afterGrow.Right || before.Bottom != afterGrow.Bottom)
                    throw new InvalidOperationException("anchored edges moved: " + diag);

                popup.SetPopupScale(0.9);
                if (!ExplorerTypeSearch.Interop.NativeMethods.GetWindowRect(hwnd, out var afterShrink))
                    throw new InvalidOperationException("GetWindowRect failed");
                diag = $"grow=({afterGrow.Right},{afterGrow.Bottom}) shrink=({afterShrink.Right},{afterShrink.Bottom})";
                if (afterGrow.Right != afterShrink.Right || afterGrow.Bottom != afterShrink.Bottom)
                    throw new InvalidOperationException("anchored edges moved: " + diag);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>
    /// A dead or zero anchor handle (no live Open/Save or Explorer window)
    /// parks the popup entirely off-screen instead of flashing at the primary
    /// work-area corner — the rule that keeps automated runs off the owner's
    /// desktop. The corner math itself is pinned by
    /// <see cref="PopupPlacementTests"/>; this test pins the real window's
    /// behaviour for a handle that is not a window, including a size change
    /// and a later Explorer search.
    /// </summary>
    [Fact]
    public void FilePicker_DeadAnchor_ParksOffScreen_NeverPaintsTheDesktop()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                popup.ShowForFilePicker(IntPtr.Zero, "C:\\");
                IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(popup).EnsureHandle();
                if (hwnd == IntPtr.Zero)
                    throw new InvalidOperationException("no HWND");
                double virtualLeft = SystemParameters.VirtualScreenLeft;
                double virtualTop = SystemParameters.VirtualScreenTop;
                if (!ExplorerTypeSearch.Interop.NativeMethods.GetWindowRect(hwnd, out var placed))
                    throw new InvalidOperationException("GetWindowRect failed");
                diag = $"picker=({placed.Left},{placed.Top},{placed.Right},{placed.Bottom}) virtual=({virtualLeft},{virtualTop})";
                if (placed.Right > virtualLeft || placed.Bottom > virtualTop)
                    throw new InvalidOperationException("picker painted on the desktop: " + diag);

                popup.SetPopupScale(0.9);
                if (!ExplorerTypeSearch.Interop.NativeMethods.GetWindowRect(hwnd, out var scaled))
                    throw new InvalidOperationException("GetWindowRect failed");
                diag = $"scaled=({scaled.Left},{scaled.Top},{scaled.Right},{scaled.Bottom}) virtual=({virtualLeft},{virtualTop})";
                if (scaled.Right > virtualLeft || scaled.Bottom > virtualTop)
                    throw new InvalidOperationException("size change painted the popup: " + diag);

                popup.Hide();
                popup.ShowFor(IntPtr.Zero, "C:\\");
                if (!ExplorerTypeSearch.Interop.NativeMethods.GetWindowRect(hwnd, out var explorer))
                    throw new InvalidOperationException("GetWindowRect failed");
                diag = $"explorer=({explorer.Left},{explorer.Top},{explorer.Right},{explorer.Bottom}) virtual=({virtualLeft},{virtualTop})";
                if (explorer.Right > virtualLeft || explorer.Bottom > virtualTop)
                    throw new InvalidOperationException("Explorer search painted the popup: " + diag);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    /// <summary>Features readme lens row (owner request): same two-line +
    /// pill chrome as its siblings, clickable (no hover tooltip anymore) —
    /// one click opens the scrollable FeaturesWindow pop carrying the
    /// current-folder rule, the file-dialog follow, the Everything install
    /// note (service, not Lite) and the first-tab note.
    /// The readme counts as own chrome (no session dismissal). Also pins the
    /// readme header Close button (owner request 2026-09-13): danger red with
    /// a white label, right-docked at its natural width — the header
    /// DockPanel must not stretch it across the title row. Finally pins
    /// session containment: the card fits inside a 65%-scaled popup and
    /// closes when the popup hides (it must never float alone).</summary>
    [Fact]
    public void FeaturesRow_OpensScrollableReadme()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            FeaturesWindow? readme = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                // Prod path: the lens menu is only reachable while the popup
                // is shown (ShowFor), which also gives the readme an owner.
                popup.ShowFor(IntPtr.Zero, "C:\\");
                Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);

                var item = (MenuItem)popup.FindName("FeaturesItem")!;
                var subtitle = (TextBlock)popup.FindName("FeaturesSubtitle")!;
                var pill = (TextBlock)popup.FindName("FeaturesPillText")!;
                string id = AutomationProperties.GetAutomationId(item);
                string name = AutomationProperties.GetName(item);
                diag = $"id={id};name={name};sub={subtitle.Text};pill={pill.Text}";
                if (id != "ExplorerTypeSearch.Features")
                    throw new InvalidOperationException(diag);
                if (item.IsCheckable)
                    throw new InvalidOperationException("Features row must not be a toggle");
                if (subtitle.Text != "What SwiftLocate does — click to read")
                    throw new InvalidOperationException(diag);
                if (pill.Text != "i")
                    throw new InvalidOperationException(diag);
                if (item.ToolTip is not null)
                    throw new InvalidOperationException("Features row must not have a hover tooltip");

                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                readme = popup.ActiveFeaturesWindow;
                diag = $"readmeNull={readme is null}";
                if (readme is null)
                    throw new InvalidOperationException(diag);

                string windowId = AutomationProperties.GetAutomationId(readme);
                var body1 = (TextBlock)readme.FindName("FeaturesBody1")!;
                var body2 = (TextBlock)readme.FindName("FeaturesBody2")!;
                var body3 = (TextBlock)readme.FindName("FeaturesBody3")!;
                var body4 = (TextBlock)readme.FindName("FeaturesBody4")!;
                var body5 = (TextBlock)readme.FindName("FeaturesBody5")!;
                var body6 = (TextBlock)readme.FindName("FeaturesBody6")!;
                var note = (TextBlock)readme.FindName("FeaturesNote")!;
                var scrollerState = (readme.FindName("FeaturesScroller")
                    as ScrollViewer)?.VerticalScrollBarVisibility;
                var close = (System.Windows.Controls.Button)readme.FindName("CloseButton")!;
                diag = $"windowId={windowId};scrollerNull={scrollerState is null}";
                if (windowId != "ExplorerTypeSearch.FeaturesWindow")
                    throw new InvalidOperationException(diag);
                if (!body1.Text.Contains("subfolders", StringComparison.Ordinal)
                    || !body1.Text.Contains("Inv*", StringComparison.Ordinal)
                    || !body1.Text.Contains("?", StringComparison.Ordinal)
                    || !body1.Text.Contains("folder:", StringComparison.Ordinal)
                    || !body1.Text.Contains("file:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body1=[{body1.Text}]");
                if (!body2.Text.Contains("dialog", StringComparison.OrdinalIgnoreCase)
                    || !body2.Text.Contains("return", StringComparison.OrdinalIgnoreCase)
                    || !body2.Text.Contains("folder:", StringComparison.Ordinal)
                    || !body2.Text.Contains("file:", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body2=[{body2.Text}]");
                if (!body3.Text.Contains("Lite", StringComparison.Ordinal)
                    || !body3.Text.Contains("Service", StringComparison.Ordinal)
                    || !body3.Text.Contains("x64", StringComparison.Ordinal)
                    || body3.Text.Contains("1.4", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body3=[{body3.Text}]");
                if (!note.Text.Contains("first tab", StringComparison.Ordinal))
                    throw new InvalidOperationException($"note=[{note.Text}]");
                // Bucket 3 (guide only) for Global Search: the owner's own words
                // for the shortcut, both row kinds, and every row shortcut.
                if (!body4.Text.Contains("Ctrl twice", StringComparison.Ordinal)
                    || !body4.Text.Contains("folder:", StringComparison.Ordinal)
                    || !body4.Text.Contains("file:", StringComparison.Ordinal)
                    || !body4.Text.Contains("Ctrl+K", StringComparison.Ordinal)
                    || !body4.Text.Contains("Ctrl+Enter", StringComparison.Ordinal)
                    || !body4.Text.Contains("Alt+Enter", StringComparison.Ordinal)
                    || !body4.Text.Contains("~", StringComparison.Ordinal)
                    // Recent Bucket 3: first word, starts empty, Clear has no undo.
                    || !body4.Text.Contains("@recent", StringComparison.Ordinal)
                    || !body4.Text.Contains("first word", StringComparison.Ordinal)
                    || !body4.Text.Contains("starts empty", StringComparison.Ordinal)
                    || !body4.Text.Contains("no undo", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body4=[{body4.Text}]");
                // Bucket 3 for the folder panel: the owner's off-by-default
                // rule, both kinds of folder lists, and the two safety promises
                // (never presses Open/Save, dead favourite does nothing).
                if (!body5.Text.Contains("lens menu", StringComparison.Ordinal)
                    || !body5.Text.Contains("Favourites", StringComparison.Ordinal)
                    || !body5.Text.Contains("PANEL", StringComparison.Ordinal)
                    || !body5.Text.Contains("SEARCH", StringComparison.Ordinal)
                    || !body5.Text.Contains("never presses Open or Save", StringComparison.Ordinal)
                    || !body5.Text.Contains("Folder not found", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body5=[{body5.Text}]");
                // Bucket 3 (guide only) for Snippets: the instant-expansion
                // consequence, the trigger rules, and the "not for passwords /
                // not every app accepts injected keys" promises.
                if (!body6.Text.Contains("tray", StringComparison.Ordinal)
                    || !body6.Text.Contains("last character", StringComparison.Ordinal)
                    || !body6.Text.Contains("case-sensitive", StringComparison.Ordinal)
                    || !body6.Text.Contains("passwords", StringComparison.Ordinal)
                    || !body6.Text.Contains("elevated", StringComparison.Ordinal)
                    || !body6.Text.Contains("IME", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body6=[{body6.Text}]");
                if (scrollerState is null)
                    throw new InvalidOperationException("missing FeaturesScroller");
                if (scrollerState != ScrollBarVisibility.Auto)
                    throw new InvalidOperationException("Readme text must scroll when it outgrows the pop");

                readme.UpdateLayout();
                var header = (DockPanel)close.Parent!;
                var resources = System.Windows.Application.Current!.Resources;
                var danger = (SolidColorBrush)resources["DangerButtonBackground"];
                var dangerText = (SolidColorBrush)resources["DangerButtonForeground"];
                double closeRight = close.TransformToVisual(header)
                    .Transform(new Point(close.ActualWidth, 0)).X;
                bool closeSized = close.ActualWidth > 0 && close.ActualWidth < 200;
                bool closeDocked = Math.Abs(closeRight - header.ActualWidth) <= 0.5;
                bool closeRed = BrushIs(close.Background, danger);
                bool closeWhite = BrushIs(close.Foreground, dangerText);
                diag += $";closeW={close.ActualWidth:0.0};headerW={header.ActualWidth:0.0}" +
                        $";closeRight={closeRight:0.0};red={closeRed};white={closeWhite}";
                if (!closeSized || !closeDocked)
                    throw new InvalidOperationException($"Close width/dock wrong: {diag}");
                if (!closeRed)
                    throw new InvalidOperationException("Close must be danger red");
                if (!closeWhite)
                    throw new InvalidOperationException("Close label must be white on red");

                IntPtr readmeHwnd =
                    new System.Windows.Interop.WindowInteropHelper(readme).Handle;
                diag += $";readmeHwnd={readmeHwnd:X};popupHwnd={popup.WindowHandle:X};active={popup.ActiveFeaturesWindow is not null};visible={readme.IsVisible}";
                if (!popup.IsOwnWindow(readmeHwnd))
                    throw new InvalidOperationException("Readme must count as own chrome");

                close.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                readme = null;
                diag += ";closed-ok";

                // Session containment (owner request 2026-09-13): at a
                // scaled-down popup (65% = 416x292.5 DIP) the notes card must
                // still fit inside the popup, and hiding the popup — the sole
                // session-end path — must close the card so it can never
                // float alone.
                popup.SetPopupScale(0.65);
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                FeaturesWindow? reopened = popup.ActiveFeaturesWindow
                    ?? throw new InvalidOperationException("Features must reopen after Close");
                reopened.UpdateLayout();
                // Intended popup DIP = theme base × scale, never the post-move
                // Window.Width/Height: physical-pixel placement syncs those on
                // high-DPI hosts and the test has no Explorer HWND to supply
                // the monitor scale.
                double expectedW = (double)resources["PopupWidth"] * 0.65;
                double expectedH = (double)resources["PopupHeight"] * 0.65;
                double inset = (double)resources["FeaturesCardInset"] * 2;
                bool capped = Math.Abs(reopened.MaxWidth - (expectedW - inset)) <= 0.5
                    && Math.Abs(reopened.MaxHeight - (expectedH - inset)) <= 0.5;
                bool fits = reopened.ActualWidth > 0
                    && reopened.ActualHeight > 0
                    && reopened.ActualWidth <= reopened.MaxWidth + 0.5
                    && reopened.ActualHeight <= reopened.MaxHeight + 0.5
                    && reopened.MaxWidth <= expectedW + 0.5
                    && reopened.MaxHeight <= expectedH + 0.5;
                diag += $";scaledCard={reopened.ActualWidth:0.0}x{reopened.ActualHeight:0.0}" +
                        $";cap={reopened.MaxWidth:0.0}x{reopened.MaxHeight:0.0}" +
                        $";intended={expectedW:0.0}x{expectedH:0.0};capped={capped};fits={fits}";
                if (!capped || !fits)
                    throw new InvalidOperationException(
                        "Notes card must stay inside a scaled-down popup");

                popup.Hide();
                if (popup.ActiveFeaturesWindow is not null)
                    throw new InvalidOperationException("Hiding the popup must close the notes card");
                diag += ";session-close-ok";
            }
            catch (Exception ex)
            {
                error = ex;
                diag += $" threw={ex.GetType().Name}:{ex.Message}";
            }
            finally
            {
                try { readme?.Close(); } catch { }
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
        Assert.DoesNotContain("FAIL", diag, StringComparison.Ordinal);
    }

    /// <summary>
    /// Everything row engine feedback (owner decisions 2026-09-15/16): while
    /// the controller starts or restarts the engine it paints ONE transient
    /// sentence — in the footer and, only while the list is empty, on the
    /// idle/no-match card. Rows are never touched (an engine action must not
    /// wipe results), and the post-action refresh repaints the footer.
    /// Never throws.
    /// </summary>
    [Fact]
    public void EverythingEngineFeedback_PaintsFooterAndCard_OnlyWhenEmpty()
    {
        Exception? error = null;
        string diag = string.Empty;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                var status = (TextBlock)popup.FindName("StatusText")!;
                var cardHost = (Border)popup.FindName("EmptyStateHost")!;
                var cardText = (TextBlock)popup.FindName("EmptyStateText")!;
                var list = (System.Windows.Controls.ListBox)popup.FindName("ResultsList")!;
                const string sentence = "Restarting Everything…";
                const string startSentence = "Starting Everything…";

                // Empty list (parked idle): footer AND card repeat the sentence.
                popup.ShowEmptyQuery();
                popup.ShowEngineRestarting();
                diag = $"idle status=[{status.Text}] cardVis={cardHost.Visibility} card=[{cardText.Text}]";
                if (status.Text != sentence || cardText.Text != sentence
                    || cardHost.Visibility != Visibility.Visible)
                    throw new InvalidOperationException(diag);

                // Same paint shape for the stopped-click start sentence.
                popup.ShowEngineStarting();
                diag = $"idle-start status=[{status.Text}] cardVis={cardHost.Visibility} card=[{cardText.Text}]";
                if (status.Text != startSentence || cardText.Text != startSentence
                    || cardHost.Visibility != Visibility.Visible)
                    throw new InvalidOperationException(diag);

                // Rows present: footer only; the list survives untouched.
                popup.SetResults(
                    new[] { new SearchResult("alpha.txt", "C:\\docs\\alpha.txt", false) },
                    "a");
                int rowsBefore = list.Items.Count;
                popup.ShowEngineRestarting();
                int rowsAfter = list.Items.Count;
                diag += $";rows={rowsBefore}->{rowsAfter};cardVis={cardHost.Visibility}";
                if (rowsBefore != 1 || rowsAfter != 1)
                    throw new InvalidOperationException("Restart feedback must not touch rows: " + diag);
                if (status.Text != sentence || cardHost.Visibility != Visibility.Collapsed)
                    throw new InvalidOperationException(diag);
                popup.SetEverythingStatus(EverythingHostStatus.Running);
                diag += $";restored=[{status.Text}]";
                if (status.Text == sentence)
                    throw new InvalidOperationException("A finished restart must leave the sentence: " + diag);

                // Transient by contract: the next search render repaints.
                popup.SetResults(Array.Empty<SearchResult>(), "a");
                diag += $";next=[{status.Text}]";
                if (status.Text != "No match found")
                    throw new InvalidOperationException("Next search must repaint the footer: " + diag);
            }
            catch (Exception ex)
            {
                error = ex;
                diag += $" threw={ex.GetType().Name}:{ex.Message}";
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, $"diag=[{diag}] error=[{error}]");
    }

    [Fact]
    public void FeaturesCard_ShrinksInsideASmallPopup()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                EnsureTestApplication();
                popup = new SearchPopup();
                popup.ShowFor(IntPtr.Zero, "C:\\");
                typeof(SearchPopup).GetField("_fittedWidthDip", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(popup, 300d);
                typeof(SearchPopup).GetField("_fittedHeightDip", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(popup, 180d);
                var item = (MenuItem)popup.FindName("FeaturesItem")!;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                var card = (Window)typeof(SearchPopup).GetProperty(
                    "ActiveFeaturesWindow", BindingFlags.Instance | BindingFlags.Public)!
                    .GetValue(popup)!;
                if (card.MaxWidth > 300 || card.MaxHeight > 180 || card.Width > card.MaxWidth || card.Height > card.MaxHeight)
                    throw new InvalidOperationException(
                        $"card {card.Width:0}x{card.Height:0} max {card.MaxWidth:0}x{card.MaxHeight:0}");
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { popup?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.Null(error);
    }

}
