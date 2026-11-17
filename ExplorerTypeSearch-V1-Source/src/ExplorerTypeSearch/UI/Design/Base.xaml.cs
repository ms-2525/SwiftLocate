using System.Windows;
using System.Windows.Input;
using ExplorerTypeSearch.Services;

namespace ExplorerTypeSearch.UI.Design;

/// <summary>
/// Code-behind for <c>Base.xaml</c>, needed only because an
/// <c>EventSetter</c> resolves its handler against the dictionary's own
/// class. Keeps the app-wide wheel handler out of <c>App.xaml</c> so the
/// resource root stays a merge list. See <see cref="WheelScroll"/>.
/// </summary>
public partial class BaseResources : ResourceDictionary
{
    public BaseResources()
    {
        InitializeComponent();
    }

    private void OnScrollViewerPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is System.Windows.Controls.ScrollViewer scroller
            && WheelScroll.Handle(scroller, e.Delta, e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
        }
    }
}
