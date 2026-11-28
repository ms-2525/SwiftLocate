using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ShapePath = System.Windows.Shapes.Path;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Render contract for the Snippets page (docs/Snippets-Logic.md § 7): the
/// master pill and status sentence, one row per snippet with its pause chip,
/// the empty sentence, and the exact error/warning lines.
/// </summary>
[Collection("LoggerSerial")]
public sealed class SnippetWindowRenderTests : IDisposable
{
    public void Dispose() => TestTeardown.DrainLogger();

    private static void RunOnSta(Action<SnippetWindow> action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SnippetWindow? window = null;
            try
            {
                TestApplication.Ensure();
                window = new SnippetWindow();
                action(window);
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                try { window?.Close(); } catch { }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Render thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;
            foreach (T nested in Descendants<T>(child))
                yield return nested;
        }
    }

    /// <summary>The snippet rows, in the order the page shows them.</summary>
    private static List<Border> Rows(Window window) =>
        ((StackPanel)window.FindName("SnippetList")!).Children
            .OfType<Border>()
            .Where(row => AutomationProperties.GetAutomationId(row) == "ExplorerTypeSearch.SnippetRow")
            .ToList();

    private static List<(string Id, string Name)> ListParts(Window window) =>
        ((StackPanel)window.FindName("SnippetList")!).Children
            .OfType<Border>()
            .Select(row => (
                AutomationProperties.GetAutomationId(row),
                AutomationProperties.GetName(row)))
            .ToList();

    private static double GlyphOpacity(Border row, string suffix)
    {
        var actions = ((Grid)row.Child).Children.OfType<StackPanel>().Single(
            p => AutomationProperties.GetAutomationId(p) == "ExplorerTypeSearch.SnippetRowActions");
        return actions.Children.OfType<Border>().Single(
            b => AutomationProperties.GetAutomationId(b) == "ExplorerTypeSearch.SnippetRow" + suffix)
            .Opacity;
    }

    private static Border ActionPart(Border row, string automationId) =>
        ((Grid)row.Child).Children.OfType<StackPanel>().Single(
            p => AutomationProperties.GetAutomationId(p) == "ExplorerTypeSearch.SnippetRowActions")
        .Children.OfType<Border>().Single(
            b => AutomationProperties.GetAutomationId(b) == automationId);

    private static void ClickLeft(UIElement element) =>
        element.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonDownEvent,
        });

    [Fact]
    public void Delete_AsksOnTheRowBeforeRemoving()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                true,
                [new SnippetItem("@gm@", "gmail.com", true)],
                null,
                null,
                null,
                false));
            string? removed = null;
            window.RemoveRequested += trigger => removed = trigger;

            ClickLeft(ActionPart(
                Rows(window)[0], "ExplorerTypeSearch.SnippetRowRemove"));
            // A stray × never removes anything: the row asks first.
            Assert.Null(removed);
            Assert.DoesNotContain(
                Descendants<Border>(Rows(window)[0]),
                b => AutomationProperties.GetAutomationId(b) ==
                    "ExplorerTypeSearch.SnippetRowToggle");

            // Keep puts the row back exactly as it was.
            ClickLeft(ActionPart(
                Rows(window)[0], "ExplorerTypeSearch.SnippetRowConfirmKeep"));
            Assert.NotNull(ActionPart(
                Rows(window)[0], "ExplorerTypeSearch.SnippetRowRemove"));
            Assert.Null(removed);

            // The second step is the one that removes.
            ClickLeft(ActionPart(
                Rows(window)[0], "ExplorerTypeSearch.SnippetRowRemove"));
            ClickLeft(ActionPart(
                Rows(window)[0], "ExplorerTypeSearch.SnippetRowConfirmDelete"));
            Assert.Equal("@gm@", removed);
        });
    }

    /// <summary>
    /// The whole body scrolls as one (the open card plus the list exceed the
    /// fixed window height), so the inner list scroller stays disabled and can
    /// never collapse the rows to nothing. Never throws.
    /// </summary>
    [Fact]
    public void Body_ScrollsAsOne_AndTheInnerListNeverScrolls()
    {
        RunOnSta(window =>
        {
            var body = (ScrollViewer)window.FindName("BodyScroller")!;
            Assert.Equal(ScrollBarVisibility.Auto, body.VerticalScrollBarVisibility);
            var list = (ScrollViewer)window.FindName("ListScroller")!;
            Assert.Equal(ScrollBarVisibility.Disabled, list.VerticalScrollBarVisibility);
        });
    }

    [Fact]
    public void Render_DrawsEverySnippetAndTheMasterState()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                true,
                [
                    new SnippetItem("@gm@", "gmail.com", true),
                    new SnippetItem("sig", "Best regards,\nMayan", false),
                ],
                null,
                null,
                null,
                false));

            var list = (StackPanel)window.FindName("SnippetList")!;
            Assert.Equal(4, list.Children.Count);
            List<Border> rows = Rows(window);
            Assert.Equal(2, rows.Count);
            Assert.Equal("@gm@", AutomationProperties.GetName(rows[0]));
            Assert.Equal("sig", AutomationProperties.GetName(rows[1]));

            Assert.Equal("ON", ((TextBlock)window.FindName("EnabledPillText")!).Text);
            Assert.Equal("Type a trigger anywhere.", ((TextBlock)window.FindName("StatusLine")!).Text);

            Assert.Contains(
                Descendants<TextBlock>(rows[1]),
                t => t.Text == "Best regards, Mayan");
            Border chip = Descendants<Border>(rows[1]).Single(
                b => AutomationProperties.GetAutomationId(b) == "ExplorerTypeSearch.SnippetRowToggle");
            Assert.Contains(Descendants<TextBlock>(chip), t => t.Text == "PAUSE");
        });
    }

    /// <summary>
    /// The list is one table split into ON and PAUSED (owner decision
    /// 2026-11-19): each group appears once, keeps the saved order inside it,
    /// carries its count, and its rows never offer a move that crosses the
    /// group edge.
    /// </summary>
    [Fact]
    public void Render_GroupsOnThenPaused_AndStopsArrowsAtGroupEdges()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                true,
                [
                    new SnippetItem("a-on", "one", true),
                    new SnippetItem("b-paused", "two", false),
                    new SnippetItem("c-on", "three", true),
                ],
                null,
                null,
                null,
                false));

            Assert.Equal(
                new[]
                {
                    "ExplorerTypeSearch.SnippetGroup:On, 2",
                    "ExplorerTypeSearch.SnippetRow:a-on",
                    "ExplorerTypeSearch.SnippetRow:c-on",
                    "ExplorerTypeSearch.SnippetGroup:Paused, 1",
                    "ExplorerTypeSearch.SnippetRow:b-paused",
                },
                ListParts(window).Select(part => $"{part.Id}:{part.Name}").ToArray());

            List<Border> rows = Rows(window);
            // First ON row: no ▲, ▼ allowed. Last ON row: the mirror.
            Assert.Equal(0.25, GlyphOpacity(rows[0], "Up"));
            Assert.Equal(1.0, GlyphOpacity(rows[0], "Down"));
            Assert.Equal(1.0, GlyphOpacity(rows[1], "Up"));
            Assert.Equal(0.25, GlyphOpacity(rows[1], "Down"));
            // The only PAUSED row has no move at all.
            Assert.Equal(0.25, GlyphOpacity(rows[2], "Up"));
            Assert.Equal(0.25, GlyphOpacity(rows[2], "Down"));
        });
    }

    [Fact]
    public void Render_EmptyList_ShowsTheEmptySentence()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                false, Array.Empty<SnippetItem>(), null, null, null, false));

            var empty = (TextBlock)window.FindName("EmptyText")!;
            Assert.Equal(Visibility.Visible, empty.Visibility);
            Assert.Equal(
                "No snippets yet. Use + Add snippet to create one.",
                empty.Text);
            Assert.Equal("OFF", ((TextBlock)window.FindName("EnabledPillText")!).Text);
            Assert.Equal(
                "Snippets are off. Nothing expands.",
                ((TextBlock)window.FindName("StatusLine")!).Text);
        });
    }

    [Fact]
    public void Render_Editing_ShowsSaveAndCancel()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                true,
                [new SnippetItem("@gm@", "gmail.com", true)],
                "@gm@",
                null,
                null,
                true));

            Assert.Equal("Editing @gm@", ((TextBlock)window.FindName("FormTitle")!).Text);
            Assert.Equal("Save", ((TextBlock)window.FindName("SubmitLabel")!).Text);
            Assert.Equal(
                Visibility.Visible,
                ((Border)window.FindName("CancelButton")!).Visibility);
            Assert.Equal(
                Visibility.Visible,
                ((Border)window.FindName("AddCard")!).Visibility);
        });
    }

    [Fact]
    public void SetDraft_PutsBothValuesInTheBoxesAndHidesPlaceholders()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.SetDraft("@gm@", "gmail.com");

            Assert.Equal("@gm@", ((TextBox)window.FindName("TriggerBox")!).Text);
            Assert.Equal("gmail.com", ((TextBox)window.FindName("ExpansionBox")!).Text);
            Assert.Equal(
                Visibility.Collapsed,
                ((TextBlock)window.FindName("TriggerPlaceholder")!).Visibility);
            Assert.Equal(
                Visibility.Collapsed,
                ((TextBlock)window.FindName("ExpansionPlaceholder")!).Visibility);
        });
    }

    [Fact]
    public void AddForm_StaysHiddenUntilRequested()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            var card = (Border)window.FindName("AddCard")!;

            view.Render(new SnippetPageState(
                true, Array.Empty<SnippetItem>(), null, null, null, false));
            Assert.Equal(Visibility.Collapsed, card.Visibility);
            Assert.Equal(
                Visibility.Collapsed,
                ((Border)window.FindName("CancelButton")!).Visibility);

            view.Render(new SnippetPageState(
                true, Array.Empty<SnippetItem>(), null, null, null, true));
            Assert.Equal(Visibility.Visible, card.Visibility);
            Assert.Equal(
                "New snippet",
                ((TextBlock)window.FindName("FormTitle")!).Text);
            Assert.Equal("Add", ((TextBlock)window.FindName("SubmitLabel")!).Text);
            // A brand-new snippet gets Cancel too, so the form can be closed.
            Assert.Equal(
                Visibility.Visible,
                ((Border)window.FindName("CancelButton")!).Visibility);
        });
    }

    [Fact]
    public void DuplicateTrigger_IsRefusedBeforeAdd_ButItsOwnTriggerIsEditable()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            var items = new[] { new SnippetItem("@gm@", "gmail.com", true) };
            var error = (TextBlock)window.FindName("ErrorText")!;
            var submit = (Border)window.FindName("SubmitButton")!;

            view.Render(new SnippetPageState(true, items, null, null, null, true));
            view.SetDraft("@GM@", "other");

            Assert.Equal("That trigger is already used.", error.Text);
            Assert.Equal(Visibility.Visible, error.Visibility);
            Assert.False(submit.IsHitTestVisible);
            Assert.Equal(0.5, submit.Opacity);

            view.Render(new SnippetPageState(true, items, "@gm@", null, null, true));
            view.SetDraft("@gm@", "Gmail");

            Assert.Equal(Visibility.Collapsed, error.Visibility);
            Assert.True(submit.IsHitTestVisible);
            Assert.Equal(1.0, submit.Opacity);
        });
    }

    [Fact]
    public void AWordAFolderAliasOwns_IsRefusedBeforeAdd_ButTheSnippetShapeStaysFree()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            var items = Array.Empty<SnippetItem>();
            var error = (TextBlock)window.FindName("ErrorText")!;
            var submit = (Border)window.FindName("SubmitButton")!;
            var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);

            view.Render(new SnippetPageState(
                true, items, null, null, null, true, aliases.Has));
            view.SetDraft("@od", "OneDrive");

            Assert.Equal(
                "That word is a folder alias — pick a different trigger.", error.Text);
            Assert.Equal(Visibility.Visible, error.Visibility);
            Assert.False(submit.IsHitTestVisible);
            Assert.Equal(0.5, submit.Opacity);

            // The documented snippet shape can never be an alias.
            view.SetDraft("@gm@", "gmail.com");

            Assert.Equal(Visibility.Collapsed, error.Visibility);
            Assert.True(submit.IsHitTestVisible);
            Assert.Equal(1.0, submit.Opacity);
        });
    }

    [Fact]
    public void EveryCrossGlyph_IsRed()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                true,
                [new SnippetItem("@gm@", "gmail.com", true)],
                null,
                null,
                null,
                false));
            var red = ((SolidColorBrush)window.FindResource("CloseGlyph")).Color;

            var close = (ShapePath)window.FindName("CloseGlyphIcon")!;
            Assert.Equal(red, ((SolidColorBrush)close.Stroke).Color);

            var row = Rows(window)[0];
            var actions = ((Grid)row.Child).Children.OfType<StackPanel>().Single(
                p => AutomationProperties.GetAutomationId(p) == "ExplorerTypeSearch.SnippetRowActions");
            var deleteGlyph = (ShapePath)((Border)actions.Children[^1]).Child;
            Assert.Equal(red, ((SolidColorBrush)deleteGlyph.Stroke).Color);
        });
    }

    [Fact]
    public void Render_ShowsTheExactErrorAndWarningLines()
    {
        RunOnSta(window =>
        {
            var view = (ISnippetView)window;
            view.Render(new SnippetPageState(
                true,
                Array.Empty<SnippetItem>(),
                null,
                "That trigger is already used.",
                SnippetStore.MidWordWarning,
                true));

            var error = (TextBlock)window.FindName("ErrorText")!;
            var warning = (TextBlock)window.FindName("WarningText")!;
            Assert.Equal("That trigger is already used.", error.Text);
            Assert.Equal(Visibility.Visible, error.Visibility);
            Assert.Equal(SnippetStore.MidWordWarning, warning.Text);
            Assert.Equal(Visibility.Visible, warning.Visibility);
        });
    }
}
