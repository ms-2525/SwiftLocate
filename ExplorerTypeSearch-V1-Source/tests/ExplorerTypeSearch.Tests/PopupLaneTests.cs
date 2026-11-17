using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The Explorer popup lane: the finished surface consumes only the shared
/// owners — the skeleton, the panel depth and the chosen-row bar — and its
/// size, placement and no-activate contract are untouched.
/// </summary>
public sealed class PopupLaneTests : IDisposable
{
    public PopupLaneTests() => Motion.AnimationOverride = null;

    public void Dispose() => Motion.AnimationOverride = null;

    private static void WithPopup(Action<SearchPopup> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            SearchPopup? popup = null;
            try
            {
                TestApplication.Ensure();
                popup = new SearchPopup();
                popup.ShowFor(IntPtr.Zero, "C:\\");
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

    [Fact]
    public void FirstQuerySkeleton_HasThreeRealShapedRows() => WithPopup(popup =>
    {
        var host = (StackPanel)popup.FindName("SkeletonHost")!;
        Assert.Equal(3, host.Children.Count);

        double height = AppTheme.Double("ResultRowMinHeight", 32);
        foreach (Border row in host.Children.OfType<Border>())
        {
            Assert.Equal(height, row.MinHeight);
            Assert.Equal(new CornerRadius(9), row.CornerRadius);
            Assert.Equal(new Thickness(0), row.BorderThickness);
            var grid = Assert.IsType<Grid>(row.Child);
            Assert.Equal(2, grid.Children.Count); // icon square + text bones
        }
    });

    [Fact]
    public void PanelDepth_IsAttachedOnce() => WithPopup(popup =>
    {
        var host = (Grid)popup.FindName("RootHost")!;
        Assert.NotNull(PanelDepth.ShadowOf(host));
        Assert.NotNull(PanelDepth.SheenOf(host));
        Assert.Single(host.Children.OfType<Border>(),
            child => child.Name == PanelDepth.ShadowName);
    });

    [Fact]
    public void SelectedRow_HasTheTwoPixelBar_AndUnselectedDoesNot() => WithPopup(popup =>
    {
        var list = (ListBox)popup.FindName("ResultsList")!;
        popup.SetResults(
            new[]
            {
                new SearchResult("a.txt", "C:\\docs\\a.txt", false),
                new SearchResult("b.txt", "C:\\docs\\b.txt", false),
            },
            "t");
        list.SelectedIndex = 0;
        popup.UpdateLayout();

        var first = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0)!;
        var second = (ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1)!;
        first.ApplyTemplate();
        second.ApplyTemplate();

        var firstBar = (Border)first.Template.FindName("RowBar", first);
        var secondBar = (Border)second.Template.FindName("RowBar", second);
        Assert.Equal(Visibility.Visible, firstBar.Visibility);
        Assert.Equal(Visibility.Collapsed, secondBar.Visibility);
        Assert.Equal(2, firstBar.Width);
        Assert.Equal(20, firstBar.Height);
    });

    [Fact]
    public void ReducedMotion_LeavesTheFinalFrame() => WithPopup(popup =>
    {
        Motion.AnimationOverride = false;
        var host = (Border)popup.FindName("RootScaleHost")!;
        var rise = (TranslateTransform)popup.FindName("RootRiseTransform")!;

        popup.SetSearching(true);

        Assert.Equal(1.0, host.Opacity);
        Assert.Equal(0.0, rise.Y);
    });

    [Fact]
    public void PopupSize_IsNotTouchedByTheDepthInset() => Sta.Run(() =>
    {
        // The panel insets INSIDE the window; the window keeps its size.
        Assert.Equal(640, AppTheme.Double("PopupWidth", -1));
        Assert.Equal(450, AppTheme.Double("PopupHeight", -1));
        Assert.True(PanelDepth.Inset >= 4 && PanelDepth.Inset <= 8,
            "the inset must stay small enough for the 448-wide folder panel");
    });
}
