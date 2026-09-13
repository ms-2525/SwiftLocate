using System.Diagnostics;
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
    /// Popup-size lens row: same two-line + pill chrome as its siblings.
    /// Default is 100% (today's exact tree: 640x450, identity transforms);
    /// paint scales window + content + menu; clicks cycle 100 → 90 → 80 →
    /// 100 raising exactly one change each; paint never raises. Stable
    /// AutomationId.
    /// </summary>
    [Fact]
    public void PopupSize_Row_PaintsScale_AndCyclesChanges()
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
                var subtitle = (TextBlock)popup.FindName("PopupSizeSubtitle")!;
                var chrome = (Border)popup.FindName("RootScaleHost")!;
                var button = (Button)popup.FindName("ModeButton")!;
                string rowId = AutomationProperties.GetAutomationId(row);
                diag = $"ids={rowId}";
                if (rowId != "ExplorerTypeSearch.PopupSize")
                    throw new InvalidOperationException(diag);

                // Default 100%: today's exact tree.
                diag = $"default pill={pill.Text} scale={popup.PopupScale} " +
                       $"w={popup.Width} h={popup.Height}";
                if (pill.Text != "100%" || popup.PopupScale != 1.0
                    || popup.Width != 640 || popup.Height != 450)
                    throw new InvalidOperationException(diag);
                if (!chrome.LayoutTransform.Value.IsIdentity
                    || !button.ContextMenu.LayoutTransform.Value.IsIdentity)
                    throw new InvalidOperationException("default must be identity: " + diag);

                // Paint path (controller-driven, never raises).
                int raises = 0;
                popup.PopupSizeChanged += (_, _) => raises++;
                popup.SetPopupScale(0.8);
                diag = $"paint pill={pill.Text} sub={subtitle.Text} w={popup.Width} " +
                       $"h={popup.Height} raises={raises}";
                if (pill.Text != "80%" || popup.Width != 512 || popup.Height != 360
                    || popup.MinHeight != 88 || popup.MaxHeight != 448)
                    throw new InvalidOperationException(diag);
                if (raises != 0)
                    throw new InvalidOperationException("SetPopupScale must not raise");
                var contentScale = chrome.LayoutTransform as ScaleTransform;
                var menuScale = button.ContextMenu.LayoutTransform as ScaleTransform;
                if (contentScale is null || contentScale.ScaleX != 0.8 || contentScale.ScaleY != 0.8
                    || menuScale is null || menuScale.ScaleX != 0.8 || menuScale.ScaleY != 0.8)
                    throw new InvalidOperationException("content AND menu must scale: " + diag);

                // Snap path: unknown values resolve to the nearest allowed.
                popup.SetPopupScale(0.6);
                diag = $"snap pill={pill.Text} scale={popup.PopupScale}";
                if (pill.Text != "80%" || popup.PopupScale != 0.8)
                    throw new InvalidOperationException(diag);

                // Click cycle from 80%: 80 → 100 → 90 → 80, one raise each.
                var seen = new List<double>();
                popup.PopupSizeChanged += (_, v) => seen.Add(v);
                row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                row.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                diag = $"cycle pill={pill.Text} seen=[{string.Join(",", seen)}]";
                if (seen.Count != 3 || seen[0] != 1.0 || seen[1] != 0.9 || seen[2] != 0.8)
                    throw new InvalidOperationException(diag);
                if (pill.Text != "80%" || popup.Width != 512)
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

    /// <summary>Features readme lens row (owner request): same two-line +
    /// pill chrome as its siblings, clickable (no hover tooltip anymore) —
    /// one click opens the scrollable FeaturesWindow pop carrying the
    /// current-folder rule, the file-dialog follow and the first-tab note.
    /// The readme counts as own chrome (no session dismissal).</summary>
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
                var note = (TextBlock)readme.FindName("FeaturesNote")!;
                var scrollerState = (readme.FindName("FeaturesScroller")
                    as ScrollViewer)?.VerticalScrollBarVisibility;
                var close = (System.Windows.Controls.Button)readme.FindName("CloseButton")!;
                diag = $"windowId={windowId};scrollerNull={scrollerState is null}";
                if (windowId != "ExplorerTypeSearch.FeaturesWindow")
                    throw new InvalidOperationException(diag);
                if (!body1.Text.Contains("subfolders", StringComparison.Ordinal))
                    throw new InvalidOperationException($"body1=[{body1.Text}]");
                if (!body2.Text.Contains("dialog", StringComparison.OrdinalIgnoreCase)
                    || !body2.Text.Contains("return", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"body2=[{body2.Text}]");
                if (!note.Text.Contains("first tab", StringComparison.Ordinal))
                    throw new InvalidOperationException($"note=[{note.Text}]");
                if (scrollerState is null)
                    throw new InvalidOperationException("missing FeaturesScroller");
                if (scrollerState != ScrollBarVisibility.Auto)
                    throw new InvalidOperationException("Readme text must scroll when it outgrows the pop");

                IntPtr readmeHwnd =
                    new System.Windows.Interop.WindowInteropHelper(readme).Handle;
                diag += $";readmeHwnd={readmeHwnd:X};popupHwnd={popup.WindowHandle:X};active={popup.ActiveFeaturesWindow is not null};visible={readme.IsVisible}";
                if (!popup.IsOwnWindow(readmeHwnd))
                    throw new InvalidOperationException("Readme must count as own chrome");

                close.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                readme = null;
                diag += ";closed-ok";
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

}
