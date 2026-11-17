using System.Windows;
using System.Windows.Controls;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The Open/Save search panel shows the folder path above the search box.
/// Explorer search does not.
/// </summary>
[Collection("LoggerSerial")]
public sealed class FilePickerFolderPathTests
{
    [Fact]
    public void FilePicker_ShowsTheFullPathInItalicsAboveTheSearchBox_AndWraps()
    {
        Exception? error = null;
        string shown = string.Empty;
        string accessible = string.Empty;
        FontStyle style = default;
        TextWrapping wrapping = default;
        TextTrimming trimming = default;
        Visibility visibility = default;
        int pathRow = -1;
        int queryRow = -1;
        double height = 0;
        double oneLine = 0;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                var popup = new SearchPopup();
                try
                {
                    var parts = new string[30];
                    for (int i = 0; i < parts.Length; i++)
                        parts[i] = "TaxReturnFolder" + i.ToString("00");
                    string path = @"C:\Clients\" + string.Join(@"\", parts);
                    popup.ShowForFilePicker(new IntPtr(1), path);
                    popup.UpdateLayout();
                    var block = (TextBlock)popup.FindName("FolderPath")!;
                    var query = (TextBox)popup.FindName("QueryText")!;
                    shown = block.Text;
                    accessible = System.Windows.Automation.AutomationProperties.GetName(block);
                    style = block.FontStyle;
                    wrapping = block.TextWrapping;
                    trimming = block.TextTrimming;
                    visibility = block.Visibility;
                    pathRow = Grid.GetRow(block);
                    queryRow = RowOf(query);
                    height = block.ActualHeight;
                    oneLine = block.FontSize * 1.6;
                }
                finally
                {
                    try { popup.Close(); } catch { }
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Popup thread hung.");
        Assert.True(error is null, error?.ToString());
        Assert.Equal(Visibility.Visible, visibility);
        Assert.Equal(FontStyles.Normal, style);
        Assert.Equal(TextWrapping.Wrap, wrapping);
        Assert.Equal(TextTrimming.None, trimming);
        Assert.Equal(1, pathRow);
        Assert.True(queryRow > pathRow, "The path must sit above the search box.");
        Assert.Contains(@"C:\Clients\", accessible, StringComparison.Ordinal);
        Assert.DoesNotContain("\u200B", accessible, StringComparison.Ordinal);
        Assert.Equal(FolderPathText.ForDisplay(accessible), shown);
        Assert.True(height > oneLine, "A long path must wrap onto another line. height=" + height);
    }

    [Fact]
    public void Explorer_HidesThePath_AndHideClearsAPickerPath()
    {
        Exception? error = null;
        Visibility afterExplorer = Visibility.Visible;
        Visibility afterHide = Visibility.Visible;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                var popup = new SearchPopup();
                try
                {
                    popup.ShowForFilePicker(new IntPtr(1), @"C:\Work");
                    popup.ShowFor(new IntPtr(2), @"C:\Work");
                    afterExplorer = ((TextBlock)popup.FindName("FolderPath")!).Visibility;
                    popup.ShowForFilePicker(new IntPtr(1), @"C:\Work\Tax");
                    popup.Hide();
                    afterHide = ((TextBlock)popup.FindName("FolderPath")!).Visibility;
                }
                finally
                {
                    try { popup.Close(); } catch { }
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "Popup thread hung.");
        Assert.True(error is null, error?.ToString());
        Assert.Equal(Visibility.Collapsed, afterExplorer);
        Assert.Equal(Visibility.Collapsed, afterHide);
    }

    private static int RowOf(DependencyObject start)
    {
        // Start above the element itself: an element whose direct parent is
        // a Grid would otherwise report its own default row 0 (the query
        // line lives in the caret-overlay Grid, row 0, inside the row-2 bar).
        DependencyObject? node = LogicalTreeHelper.GetParent(start);
        while (node is not null)
        {
            if (node is FrameworkElement element && element.Parent is Grid)
                return Grid.GetRow(element);
            node = LogicalTreeHelper.GetParent(node);
        }
        return -1;
    }
}
