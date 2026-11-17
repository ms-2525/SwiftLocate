using System.Windows;
using System.Windows.Controls;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Readme pop (owner request): scrollable "Features &amp; notes" window
/// opened from the lens-menu row. Pure view — the text lives in the XAML
/// (add TextBlocks and the ScrollViewer scrolls, no code change). Owned by
/// the search popup at show time so it centers on it and counts as own
/// chrome for session dismissal. Never throws.
/// </summary>
public partial class FeaturesWindow : Window
{
    public FeaturesWindow()
    {
        InitializeComponent();
        if (Content is Border panel && panel.Parent is null)
        {
            var host = new Grid();
            Content = null;
            host.Children.Add(panel);
            Content = host;
            PanelDepth.Attach(host, panel);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        try { Close(); }
        catch { }
    }
}
