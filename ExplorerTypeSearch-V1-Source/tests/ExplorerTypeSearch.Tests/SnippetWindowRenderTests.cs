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
            Assert.Equal(2, list.Children.Count);
            List<Border> rows = list.Children.OfType<Border>().ToList();
            Assert.Equal("@gm@", AutomationProperties.GetName(rows[0]));
            Assert.Equal("sig", AutomationProperties.GetName(rows[1]));

            Assert.Equal("ON", ((TextBlock)window.FindName("EnabledPillText")!).Text);
            Assert.Equal("Type a trigger anywhere.", ((TextBlock)window.FindName("StatusLine")!).Text);

            Assert.Contains(
                Descendants<TextBlock>(rows[1]),
                t => t.Text == "Best regards, Mayan");
            Border chip = Descendants<Border>(rows[1]).Single(
                b => AutomationProperties.GetAutomationId(b) == "ExplorerTypeSearch.SnippetRowToggle");
            Assert.Contains(Descendants<TextBlock>(chip), t => t.Text == "PAUSED");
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

            var list = (StackPanel)window.FindName("SnippetList")!;
            var row = (Border)list.Children[0];
            var actions = (StackPanel)((Grid)row.Child).Children[1];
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
