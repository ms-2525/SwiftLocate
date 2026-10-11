using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Open/Save title+button gate (see <see cref="FileDialogPickerKind"/>):
/// confirmation boxes never count as pickers; IDOK caption wins over title;
/// custom titles (live-test GUIDs, Excel export) stay Unknown so the
/// navigator can still use the address bar. Pure: no live dialog.
/// </summary>
public sealed class FileDialogPickerKindTests
{
    private static readonly FileDialogKindTokens En = FileDialogPickerKind.English;

    private static FileDialogKind Of(string? title, string? button) =>
        FileDialogPickerKind.Classify(title, button, En);

    [Fact]
    public void SaveAsTitle_IsSave()
    {
        Assert.Equal(FileDialogKind.Save, Of("Save As", null));
        Assert.Equal(FileDialogKind.Save, Of("Save as", "&Save"));
    }

    [Fact]
    public void OpenTitle_IsOpen()
    {
        Assert.Equal(FileDialogKind.Open, Of("Open", null));
        Assert.Equal(FileDialogKind.Open, Of("Open", "&Open"));
    }

    [Fact]
    public void ButtonWinsOverTitle()
    {
        // Office sometimes puts the document name in the title; IDOK is
        // the reliable Open/Save tell.
        Assert.Equal(FileDialogKind.Save, Of("Book1.xlsx", "&Save"));
        Assert.Equal(FileDialogKind.Open, Of("Book1.xlsx", "&Open"));
    }

    [Fact]
    public void ImportExport_FollowButtonOrTitle()
    {
        Assert.Equal(FileDialogKind.Save, Of("Export", null));
        Assert.Equal(FileDialogKind.Open, Of("Import", null));
        Assert.Equal(FileDialogKind.Save, Of("Custom", "Export"));
        Assert.Equal(FileDialogKind.Open, Of("Custom", "Import"));
    }

    [Fact]
    public void SelectFolderButton_IsAFolderPicker()
    {
        // Live: this dialog family titles itself ("Select Project Root"),
        // so the IDOK caption (comdlg32 -439) is the tell, like Open/Save.
        Assert.Equal(FileDialogKind.FolderPicker, Of("Select Project Root", "Select Folder"));
        Assert.Equal(FileDialogKind.FolderPicker, Of("Select Project Root", "&Select Fold&er"));
        Assert.Equal(FileDialogKind.FolderPicker, Of("Select Folder", null));
    }

    [Fact]
    public void FolderButton_WinsOverAnOpenOrSaveTitle()
    {
        Assert.Equal(FileDialogKind.FolderPicker, Of("Open", "Select Folder"));
        Assert.Equal(FileDialogKind.FolderPicker, Of("Save As", "Select Folder"));
    }

    [Fact]
    public void FolderPicker_DoesNotSwallowOpenAndSave()
    {
        Assert.Equal(FileDialogKind.Open, Of("Open", "&Open"));
        Assert.Equal(FileDialogKind.Save, Of("Save As", "&Save"));
        Assert.Equal(FileDialogKind.Unknown, Of("Choose a destination", "OK"));
    }

    [Fact]
    public void ConfirmationQuestion_IsNotAPicker()
    {
        Assert.Equal(FileDialogKind.NotPicker, Of("Save changes?", "&Save"));
        Assert.Equal(FileDialogKind.NotPicker, Of("Do you want to save Untitled?", "Save"));
        Assert.Equal(FileDialogKind.NotPicker, Of("Replace this file?", "&Yes"));
    }

    [Fact]
    public void CustomTitleWithoutButton_IsUnknownPicker()
    {
        // Live tests stamp a GUID title; production Excel "Save Print Output
        // As" may not contain the English word Save. Unknown still steers
        // through the address bar (never IDOK).
        Assert.Equal(FileDialogKind.Unknown, Of("ETS-NAV-TEST-deadbeef", null));
        Assert.Equal(FileDialogKind.Save, Of("ETS-NAV-SAVE-deadbeef", null));
        Assert.Equal(FileDialogKind.Open, Of("ETS-NAV-OPEN-deadbeef", null));
    }

    [Fact]
    public void Empty_IsUnknown()
    {
        Assert.Equal(FileDialogKind.Unknown, Of(null, null));
        Assert.Equal(FileDialogKind.Unknown, Of(string.Empty, string.Empty));
    }

    [Fact]
    public void AmpersandOnButton_IsStripped()
    {
        Assert.Equal(FileDialogKind.Save, Of("x", "&Save"));
        Assert.Equal(FileDialogKind.Open, Of("x", "&Open"));
    }

    [Fact]
    public void Classify_DefaultTokens_NeverThrows()
    {
        // Live SystemTokens overlay is locale-specific: only the never-throws
        // contract is asserted here. English classification is pinned by Of().
        var exception = Record.Exception(() =>
            FileDialogPickerKind.Classify("Open", "&Open"));
        Assert.Null(exception);
    }

    [Fact]
    public void SaveTitle_WithoutAs_IsSave()
    {
        Assert.Equal(FileDialogKind.Save, Of("Save", null));
    }

    [Fact]
    public void ButtonOpen_WinsOverSaveAsTitle()
    {
        Assert.Equal(FileDialogKind.Open, Of("Save As", "&Open"));
    }

    [Fact]
    public void HeadingOpenAndSave_PrefersOpen_BecauseOpenCheckedFirst()
    {
        Assert.Equal(FileDialogKind.Open, Of("Open and Save", null));
    }

    [Fact]
    public void WhitespaceOnly_IsUnknown()
    {
        Assert.Equal(FileDialogKind.Unknown, Of("   ", "   "));
    }
}
