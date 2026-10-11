using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pure gate for a native Open or Save window. No live dialog. The file
/// list of a real picker with a folder is the only eligible row.
/// </summary>
public sealed class FilePickerEligibilityTests
{
    private static FilePickerFacts Facts(
        FileDialogKind kind, bool band, bool readable, int id, string cls, string parent, bool folder) =>
        new(kind, band, readable, id, cls, parent, folder);

    [Theory]
    [InlineData(FileDialogKind.Open, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, true)]
    [InlineData(FileDialogKind.Save, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, true)]
    [InlineData(FileDialogKind.FolderPicker, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, true)]
    [InlineData(FileDialogKind.Unknown, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, true)]
    [InlineData(FileDialogKind.Open, true, true, 1, "SysListView32", "SHELLDLL_DefView", true, true)]
    [InlineData(FileDialogKind.NotPicker, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.FolderPicker, false, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.Unknown, false, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.Open, false, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.Save, false, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.Open, true, false, 0, "DirectUIHWND", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", false, false)]
    [InlineData(FileDialogKind.Open, true, true, 1148, "Edit", "ComboBox", true, false)]
    [InlineData(FileDialogKind.Save, true, true, 1001, "Edit", "#32770", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 1136, "ComboBox", "#32770", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 1, "Button", "#32770", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 2, "Button", "#32770", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 41477, "Edit", "ComboBox", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 1001, "ToolbarWindow32", "Breadcrumb Parent", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 0, "DirectUIHWND", "DUIViewWndClassName", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 0, "", "SHELLDLL_DefView", true, false)]
    [InlineData(FileDialogKind.Open, true, true, 0, "DirectUIHWND", "", true, false)]
    public void Eligibility_IsTheFileListOfAPickerWithAFolder(
        FileDialogKind kind, bool band, bool readable, int id, string cls, string parent, bool folder, bool eligible)
    {
        Assert.Equal(eligible, FilePickerEligibility.IsEligible(
            Facts(kind, band, readable, id, cls, parent, folder)));
    }

    [Fact]
    public void QuestionTitle_IsNotEligible_EvenOnTheFileList()
    {
        FileDialogKind kind = FileDialogPickerKind.Classify(
            "Save changes?", "Save", FileDialogPickerKind.English);
        Assert.Equal(FileDialogKind.NotPicker, kind);
        Assert.False(FilePickerEligibility.IsEligible(
            Facts(kind, true, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true)));
    }

    [Fact]
    public void PropertiesTitle_WithoutAnAddressBand_IsNotEligible()
    {
        FileDialogKind kind = FileDialogPickerKind.Classify(
            "invoice Properties", "", FileDialogPickerKind.English);
        Assert.Equal(FileDialogKind.Unknown, kind);
        Assert.False(FilePickerEligibility.IsEligible(
            Facts(kind, false, true, 0, "DirectUIHWND", "SHELLDLL_DefView", true)));
    }

    [Theory]
    [InlineData(FileDialogKind.Open, false, true, true)]
    [InlineData(FileDialogKind.Save, false, true, true)]
    [InlineData(FileDialogKind.Unknown, false, true, true)]
    [InlineData(FileDialogKind.NotPicker, false, true, false)]
    [InlineData(FileDialogKind.Open, true, true, false)]
    [InlineData(FileDialogKind.Save, true, true, false)]
    [InlineData(FileDialogKind.Open, false, false, false)]
    [InlineData(FileDialogKind.Unknown, true, false, false)]
    public void MayStillBecomePicker_WaitsOnlyForAnUnfinishedDialog(
        FileDialogKind kind, bool band, bool dialog, bool wait)
    {
        Assert.Equal(wait, FilePickerEligibility.MayStillBecomePicker(kind, band, dialog));
    }

    [Fact]
    public void NullFocusNames_AreNotTheFileList()
    {
        Assert.False(FilePickerEligibility.IsFileListFocus(0, null, null));
        Assert.False(FilePickerEligibility.IsEligible(default));
    }
}
