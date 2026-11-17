using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Include-subfolders row and the list the owner sees. State of the
/// popup, not an OS-level UI driver.
/// </summary>
[Collection("LoggerSerial")]
public sealed class SubfolderSearchPopupTests
{
    [Fact]
    public void Switch_DefaultsOff_AndAClickFlipsThePaint()
    {
        Run(popup =>
        {
            var item = (MenuItem)popup.FindName("SubfoldersItem")!;
            var subtitle = (TextBlock)popup.FindName("SubfoldersSubtitle")!;
            var pill = (TextBlock)popup.FindName("SubfoldersPillText")!;
            if (AutomationProperties.GetAutomationId(item) != "ExplorerTypeSearch.Subfolders")
                throw new InvalidOperationException(AutomationProperties.GetAutomationId(item));
            if (AutomationProperties.GetAutomationId(pill) != "ExplorerTypeSearch.SubfoldersToggle")
                throw new InvalidOperationException("pill id");
            if (pill.Text != "OFF" || subtitle.Text != "OFF · Click to turn on")
                throw new InvalidOperationException(pill.Text + " / " + subtitle.Text);

            int clicks = 0;
            popup.SubfoldersToggled += (_, _) => clicks++;
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (clicks != 1)
                throw new InvalidOperationException("click did not raise");

            popup.SetIncludeSubfolders(true, 0.5);
            if (pill.Text != "ON" || subtitle.Text != "ON · Click to turn off")
                throw new InvalidOperationException(pill.Text + " / " + subtitle.Text);

            var menu = ((Button)popup.FindName("ModeButton")!).ContextMenu!;
            int maxAt = IndexOfId(menu, "ExplorerTypeSearch.MaxResults");
            int subAt = IndexOfId(menu, "ExplorerTypeSearch.Subfolders");
            if (subAt != maxAt + 1)
                throw new InvalidOperationException($"max={maxAt} sub={subAt}");
        });
    }

    [Fact]
    public void BothGroups_ShowDividerPathAndCombinedStatus_AndSkipTheDivider()
    {
        Run(popup =>
        {
            popup.ShowFor(IntPtr.Zero, @"C:\pdfs");
            popup.SetIncludeSubfolders(true, 0.5);
            popup.SetMaxResults(20);
            var direct = new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false);
            var deeper = new SearchResult("finder.pdf", @"C:\pdfs\recent\new\finder.pdf", false)
            {
                RelativeDir = @"recent\new\",
            };
            popup.SetResults(new[] { direct, deeper }, "recent finder");
            Pump(popup);

            var list = (ListBox)popup.FindName("ResultsList")!;
            if (list.Items.Count != 3)
                throw new InvalidOperationException("items=" + list.Items.Count);
            if (SelectedName(list) != "a.pdf")
                throw new InvalidOperationException("selected=" + SelectedName(list));

            string status = StatusString(popup);
            if (status != "Showing 1+1=2")
                throw new InvalidOperationException("status=" + status);
            if (!DeeperCountIsUpright(popup))
                throw new InvalidOperationException("deeper count is not upright");

            var divider = FindText(popup, "Subfolders · 1 of 20");
            if (divider is null)
                throw new InvalidOperationException("divider missing");
            if (AutomationProperties.GetAutomationId(divider) != "ExplorerTypeSearch.SubfolderDivider")
                throw new InvalidOperationException("divider id");

            var path = FindText(popup, @"recent\new\");
            if (path is null)
                throw new InvalidOperationException("path missing");
            if (AutomationProperties.GetAutomationId(path) != "ExplorerTypeSearch.SubPath")
                throw new InvalidOperationException("path id");
            var expected = (Brush)popup.FindResource("SubPathForeground");
            if (!ReferenceEquals(path.Foreground, expected) && path.Foreground.ToString() != expected.ToString())
                throw new InvalidOperationException("path brush " + path.Foreground);
            if (path.FontStyle != FontStyles.Normal)
                throw new InvalidOperationException("path is not upright");
            if (!PathHasMatch(popup, path))
                throw new InvalidOperationException("recent should be highlighted in the path");

            popup.MoveSelection(1);
            if (SelectedName(list) != "finder.pdf")
                throw new InvalidOperationException("down landed on " + SelectedName(list));
            popup.MoveSelection(-1);
            if (SelectedName(list) != "a.pdf")
                throw new InvalidOperationException("up landed on " + SelectedName(list));
            popup.SelectLast();
            if (SelectedName(list) != "finder.pdf")
                throw new InvalidOperationException("end landed on " + SelectedName(list));
            popup.SelectFirst();
            if (SelectedName(list) != "a.pdf")
                throw new InvalidOperationException("home landed on " + SelectedName(list));

            SearchResult? opened = null;
            popup.ResultActivated += (_, result) => opened = result;
            popup.MoveSelection(1);
            popup.ActivateSelected();
            if (opened?.Name != "finder.pdf")
                throw new InvalidOperationException("enter opened " + opened?.Name);

            var host = (FrameworkElement)popup.FindName("RootScaleHost")!;
            popup.SetPopupScale(0.8);
            if (host.LayoutTransform is not ScaleTransform scale || Math.Abs(scale.ScaleX - 0.8) > 0.001)
                throw new InvalidOperationException("scale");
            if (!IsDescendant(host, list))
                throw new InvalidOperationException("list is outside the scale host");
        });
    }

    [Fact]
    public void DirectOnly_HasNoDivider_AndTodaysStatus()
    {
        Run(popup =>
        {
            popup.ShowFor(IntPtr.Zero, @"C:\pdfs");
            popup.SetIncludeSubfolders(false, 0.5);
            popup.SetResults(
                new[] { new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false) },
                "a");
            Pump(popup);
            if (FindText(popup, "Subfolders") is not null)
                throw new InvalidOperationException("divider showed for direct only");
            if (StatusString(popup) != "1 result")
                throw new InvalidOperationException("status=" + StatusString(popup));
        });
    }

    [Fact]
    public void NoHits_ShowsTheExistingEmptyCard()
    {
        Run(popup =>
        {
            popup.ShowFor(IntPtr.Zero, @"C:\pdfs");
            popup.SetIncludeSubfolders(true, 0.5);
            popup.SetResults(Array.Empty<SearchResult>(), "zzz");
            Pump(popup);
            var empty = (TextBlock)popup.FindName("EmptyStateText")!;
            if (empty.Text != "No match found")
                throw new InvalidOperationException(empty.Text);
            if (FindText(popup, "Subfolders") is not null)
                throw new InvalidOperationException("divider on empty");
        });
    }

    [Fact]
    public void DeeperFailure_KeepsDirectHitsWithoutADivider()
    {
        Run(popup =>
        {
            popup.ShowFor(IntPtr.Zero, @"C:\pdfs");
            popup.SetIncludeSubfolders(true, 0.5);
            popup.SetResults(
                new[] { new SearchResult("a.pdf", @"C:\pdfs\a.pdf", false) },
                "a");
            Pump(popup);
            var list = (ListBox)popup.FindName("ResultsList")!;
            if (list.Items.Count != 1 || SelectedName(list) != "a.pdf")
                throw new InvalidOperationException("direct hit missing");
            if (FindText(popup, "Subfolders") is not null)
                throw new InvalidOperationException("divider after a deeper failure");
        });
    }

    private static bool PathHasMatch(SearchPopup popup, TextBlock path)
    {
        var match = ((Brush)popup.FindResource("MatchHighlight")).ToString();
        foreach (var inline in path.Inlines)
        {
            if (inline is Run run
                && run.Text.Contains("recent", StringComparison.OrdinalIgnoreCase)
                && run.Foreground.ToString() == match)
                return true;
        }
        return false;
    }

    private static bool DeeperCountIsUpright(SearchPopup popup)
    {
        var status = (TextBlock)popup.FindName("StatusText")!;
        foreach (var inline in status.Inlines)
        {
            if (inline is Run run && run.Text == "1" && run.FontStyle == FontStyles.Normal)
                return true;
        }
        return false;
    }

    private static string StatusString(SearchPopup popup)
    {
        var status = (TextBlock)popup.FindName("StatusText")!;
        var text = new System.Text.StringBuilder();
        foreach (var inline in status.Inlines)
        {
            if (inline is Run run)
                text.Append(run.Text);
        }
        if (text.Length == 0)
            text.Append(status.Text);
        return text.ToString();
    }

    private static string? SelectedName(ListBox list) =>
        list.SelectedItem?.GetType().GetProperty("Name")?.GetValue(list.SelectedItem) as string;

    private static int IndexOfId(ContextMenu menu, string id)
    {
        int i = 0;
        foreach (var obj in menu.Items)
        {
            if (obj is MenuItem item && AutomationProperties.GetAutomationId(item) == id)
                return i;
            i++;
        }
        return -1;
    }

    private static TextBlock? FindText(DependencyObject root, string text)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock block && BlockText(block).Contains(text, StringComparison.Ordinal))
                return block;
            var nested = FindText(child, text);
            if (nested is not null)
                return nested;
        }
        return null;
    }

    private static string BlockText(TextBlock block)
    {
        if (block.Inlines.Count == 0)
            return block.Text ?? string.Empty;
        var text = new System.Text.StringBuilder();
        foreach (var inline in block.Inlines)
        {
            if (inline is Run run)
                text.Append(run.Text);
        }
        return text.ToString();
    }

    private static bool IsDescendant(DependencyObject ancestor, DependencyObject child)
    {
        var current = child;
        while (current is not null)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private static void Pump(SearchPopup popup)
    {
        Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Loaded);
        popup.UpdateLayout();
    }

    private static void Run(Action<SearchPopup> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                TestApplication.Ensure();
                popup = new SearchPopup();
                body(popup);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Popup thread hung.");
        Assert.True(error is null, error?.ToString());
    }
}
