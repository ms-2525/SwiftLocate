using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Wheel scrolling follows the delta, not the number of wheel MESSAGES:
/// stock WPF moves a fixed step (48px or three items) per message, so a
/// precision trackpad — a burst of messages with small deltas — races. One
/// notch (120) must still move the Windows distance (three lines / three
/// rows). These are render tests: each runs on its own STA thread with the
/// shared app resources, shows a window parked off-screen, and closes it.
/// </summary>
[Collection("LoggerSerial")]
public sealed class WheelScrollTests
{
    [Theory]
    [InlineData(120, 16.0, 48.0)]
    [InlineData(40, 16.0, 16.0)]
    [InlineData(-40, 16.0, -16.0)]
    [InlineData(60, 20.0, 30.0)]
    [InlineData(0, 16.0, 0.0)]
    public void PixelsForDelta_FollowsTheNotch(int delta, double lineHeight, double expected)
    {
        Assert.Equal(expected, WheelScroll.PixelsForDelta(delta, lineHeight), 6);
    }

    [Fact]
    public void PanelWheel_MovesProportionally_AndClamps()
    {
        RunUi(() => BuildRows(40, 20), (window, root) =>
        {
            var scroller = Assert.IsType<ScrollViewer>(root);
            Assert.True(scroller.ScrollableHeight > 400, $"no scroll room: {scroller.ScrollableHeight}");

            // A trackpad burst downwards: three small messages move what one
            // notch means, not three full fixed steps.
            Assert.True(WheelScroll.Handle(scroller, -40, scroller));
            Assert.True(WheelScroll.Handle(scroller, -40, scroller));
            Assert.True(WheelScroll.Handle(scroller, -40, scroller));
            Settle(window);
            Assert.Equal(48, scroller.VerticalOffset, 3);

            // A notched wheel keeps WPF's own 48px step.
            Assert.True(WheelScroll.Handle(scroller, -120, scroller));
            Settle(window);
            Assert.Equal(96, scroller.VerticalOffset, 3);

            // Above the top: the move is clamped and still consumed, so a
            // wheel up can never scroll an unrelated outer surface.
            scroller.ScrollToVerticalOffset(10);
            Settle(window);
            Assert.True(WheelScroll.Handle(scroller, 120, scroller));
            Settle(window);
            Assert.Equal(0, scroller.VerticalOffset, 3);
        });
    }

    [Fact]
    public void ResultsList_ScrollsByRows_InPixelUnits()
    {
        RunUi(
            () =>
            {
                var list = new ListBox
                {
                    ItemsSource = Enumerable.Range(0, 60).Select(i => "row " + i).ToList(),
                    ItemContainerStyle = new Style(typeof(ListBoxItem))
                    {
                        Setters = { new Setter(FrameworkElement.HeightProperty, 20.0) },
                    },
                };
                VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);
                return list;
            },
            (window, root) =>
            {
                var list = Assert.IsType<ListBox>(root);
                var scroller = FindScroller(list);
                Assert.Equal(ScrollUnit.Pixel, VirtualizingPanel.GetScrollUnit(list));
                Assert.Equal(20.0, WheelScroll.LineHeight(scroller), 3);
                Assert.True(scroller.ScrollableHeight > 300, $"no scroll room: {scroller.ScrollableHeight}");

                var row = Assert.IsType<ListBoxItem>(list.ItemContainerGenerator.ContainerFromIndex(0));
                Assert.True(row.ActualHeight > 0);

                // Three rows per notch: exactly the stock item step, now in pixels.
                Assert.True(WheelScroll.Handle(scroller, -120, row));
                Settle(window);
                Assert.Equal(60, scroller.VerticalOffset, 3);

                // The app-wide style must reach the ScrollViewer inside the
                // ListBox template: a real preview wheel event moves the list.
                var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -40)
                {
                    RoutedEvent = UIElement.PreviewMouseWheelEvent,
                };
                row.RaiseEvent(args);
                Settle(window);
                Assert.True(args.Handled);
                Assert.Equal(80, scroller.VerticalOffset, 3);
            });
    }

    [Fact]
    public void InnerScroller_KeepsTheWheel_AndAnEmptyOneDeclines()
    {
        RunUi(
            () =>
            {
                var inner = BuildRows(30, 20);
                inner.Height = 60;
                var outerContent = new StackPanel();
                outerContent.Children.Add(inner);
                for (int i = 0; i < 40; i++)
                    outerContent.Children.Add(new Border { Height = 20, Background = Brushes.Transparent });
                return new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = outerContent,
                };
            },
            (window, root) =>
            {
                var outer = Assert.IsType<ScrollViewer>(root);
                var outerContent = Assert.IsType<StackPanel>(outer.Content);
                var inner = Assert.IsType<ScrollViewer>(outerContent.Children[0]);
                Assert.True(outer.ScrollableHeight > 200, $"outer has no room: {outer.ScrollableHeight}");
                Assert.True(inner.ScrollableHeight > 100, $"inner has no room: {inner.ScrollableHeight}");

                // The pointer is over the inner list: the outer surface must not
                // steal the wheel message, the inner one handles it.
                DependencyObject target = (DependencyObject)inner.Content;
                Assert.False(WheelScroll.Handle(outer, -120, target));
                Assert.True(WheelScroll.Handle(inner, -120, target));

                // No room to move: decline so an outer surface can still take it.
                var tight = new ScrollViewer { Content = new Border { Height = 20 } };
                outerContent.Children.Insert(0, tight);
                Settle(window);
                Assert.Equal(0.0, tight.ScrollableHeight, 3);
                Assert.False(WheelScroll.Handle(tight, 120, tight));
            });
    }

    private static ScrollViewer BuildRows(int count, double rowHeight)
    {
        var rows = new StackPanel();
        for (int i = 0; i < count; i++)
            rows.Children.Add(new Border { Height = rowHeight, Background = Brushes.Transparent });
        return new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = rows,
        };
    }

    private static ScrollViewer FindScroller(DependencyObject root)
    {
        ScrollViewer? found = null;
        Walk(root);
        return found ?? throw new InvalidOperationException("no ScrollViewer in the list template");

        void Walk(DependencyObject node)
        {
            if (found is not null)
                return;
            if (node is ScrollViewer scroller)
            {
                found = scroller;
                return;
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Walk(VisualTreeHelper.GetChild(node, i));
        }
    }

    /// <summary>Runs a queued scroll command: ScrollViewer applies offsets on LayoutUpdated.</summary>
    private static void Settle(Window window)
    {
        window.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }

    private static void RunUi(Func<FrameworkElement> build, Action<Window, FrameworkElement> body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            Window? window = null;
            try
            {
                TestApplication.Ensure();
                FrameworkElement root = build();
                window = new Window
                {
                    Left = -8000,
                    Top = -8000,
                    Width = 260,
                    Height = 160,
                    WindowStyle = WindowStyle.None,
                    ShowInTaskbar = false,
                    Content = root,
                };
                window.Show();
                window.UpdateLayout();
                body(window, root);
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Wheel scroll test thread hung.");
        Assert.True(error is null, error?.ToString());
    }
}
