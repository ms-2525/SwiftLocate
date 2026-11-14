using System.Windows.Automation;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the pure <see cref="ExplorerContextClassifier"/> mapping, including
/// precedence (rename-inside-items-view, dialog-over-everything) and the
/// fail-closed Unknown default. Snapshots mirror live Win11 26200 probes.
/// </summary>
public sealed class ExplorerContextClassifierTests
{
    private const string Edit = "ControlType.Edit";
    private const string List = "ControlType.List";
    private const string ListItem = "ControlType.ListItem";
    private const string Group = "ControlType.Group";
    private const string Pane = "ControlType.Pane";
    private const string Header = "ControlType.Header";
    private const string SplitButton = "ControlType.SplitButton";
    private const string TabItem = "ControlType.TabItem";
    private const string Document = "ControlType.Document";
    private const string Window = "ControlType.Window";

    private static FocusNode N(string type, string cls, string aid = "", string name = "") =>
        new(type, cls, aid, name);

    private static FocusNode ItemsView() => N(List, "UIItemsView", "", "Items View");
    private static FocusNode ShellView() => N(Pane, "DUIListView", "listview", "Shell Folder View");
    private static FocusNode LayoutPane() => N(Pane, "Element", "FolderLayoutContainer", "Folder Layout Pane");
    private static FocusNode ExplorerPane() => N(Pane, "HWNDView", "main", "Explorer Pane");
    private static FocusNode ExplorerWindow() => N(Window, "CabinetWClass", "", "C:\\ExplorerTypeSearch-Test - File Explorer");

    private static ExplorerFocusSnapshot Snap(
        string root, FocusNode? focused, params FocusNode[] ancestors) =>
        new(root, root, focused, ancestors);

    private static ExplorerFocusSnapshot FileListSnap(FocusNode focused) =>
        focused.ControlType == List
            ? Snap("CabinetWClass", focused, ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow())
            : Snap("CabinetWClass", focused, ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

    [Fact]
    public void FileList_ListItemFocused_IsFileList()
    {
        var s = Snap("CabinetWClass", N(ListItem, "UIItem", "0", "Empty Folder"),
            N(Group, "UIGroupItem"), ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.FileList, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void FileList_ListContainerFocused_IsFileList()
    {
        Assert.Equal(ExplorerContextKind.FileList,
            ExplorerContextClassifier.Classify(FileListSnap(ItemsView())));
    }

    [Fact]
    public void FileList_GroupFocused_IsFileList()
    {
        var s = Snap("CabinetWClass", N(Group, "UIGroupItem", "0", "File folder"),
            ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.FileList, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void FileList_ExploreWClassRoot_IsFileList()
    {
        var s = new ExplorerFocusSnapshot("ExploreWClass", "ExploreWClass",
            N(ListItem, "UIItem", "0", "doc.txt"),
            new[] { N(Group, "UIGroupItem"), ItemsView(), ShellView() });

        Assert.Equal(ExplorerContextKind.FileList, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void AddressBar_EditUnderAutoSuggestBox_IsAddressBar()
    {
        var s = Snap("CabinetWClass", N(Edit, "TextBox", "TextBox", "Address Bar"),
            N(Group, "AutoSuggestBox", "PART_AutoSuggestBox"),
            N(Pane, "InputSiteWindowClass"), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.AddressBar, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void SearchBox_EditUnderFileExplorerSearchBox_IsSearchBox()
    {
        var s = Snap("CabinetWClass", N(Edit, "TextBox", "TextBox", " Search ExplorerTypeSearch-Test"),
            N(Group, "AutoSuggestBox", "FileExplorerSearchBox"),
            N(Pane, "InputSiteWindowClass"), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.SearchBox, ExplorerContextClassifier.Classify(s));
    }

    // --- Stale-UIA rescue (live 2026-11-14) ---------------------------------
    // Win11 keeps reporting the island's edit after real focus returned to the
    // file list; every keystroke then failed closed and the popup never showed
    // until a restart. A live Win32 focus read on the file list is the only
    // evidence allowed to overrule that verdict.

    private static ExplorerFocusSnapshot StaleAddressBar(bool realFocusIsFileList) =>
        new("CabinetWClass", "CabinetWClass",
            N(Edit, "TextBox", "TextBox", "Address Bar"),
            new[]
            {
                N(Group, "AutoSuggestBox", "PART_AutoSuggestBox"),
                N(Pane, "InputSiteWindowClass"),
                ExplorerWindow(),
            },
            realFocusIsFileList);

    [Fact]
    public void AddressBar_StaleUiaButRealFocusIsFileList_IsFileList()
    {
        // The reported bug: typing "publish" in a file list, UIA still naming
        // the address bar. The popup must open, not fail closed.
        Assert.Equal(ExplorerContextKind.FileList,
            ExplorerContextClassifier.Classify(StaleAddressBar(realFocusIsFileList: true)));
    }

    [Fact]
    public void AddressBar_RealFocusStillOnTextSurface_StaysAddressBar()
    {
        // The rescue must never hijack a genuine address-bar keystroke.
        Assert.Equal(ExplorerContextKind.AddressBar,
            ExplorerContextClassifier.Classify(StaleAddressBar(realFocusIsFileList: false)));
    }

    [Fact]
    public void SearchBox_StaleUiaButRealFocusIsFileList_IsFileList()
    {
        var s = new ExplorerFocusSnapshot("CabinetWClass", "CabinetWClass",
            N(Edit, "TextBox", "TextBox", " Search ExplorerTypeSearch-Test"),
            new[]
            {
                N(Group, "AutoSuggestBox", "FileExplorerSearchBox"),
                N(Pane, "InputSiteWindowClass"),
                ExplorerWindow(),
            },
            RealFocusIsFileList: true);

        Assert.Equal(ExplorerContextKind.FileList, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void Rename_RealFocusOnFileList_IsNotRescuedIntoFileList()
    {
        // Rename is decided by UIA class BEFORE any text-entry branch, so the
        // rescue must not touch it — a rename field lives in the same
        // DirectUIHWND the rescue keys on.
        var s = new ExplorerFocusSnapshot("CabinetWClass", "CabinetWClass",
            N(Pane, "UIRenameTextElement", "", "Empty Folder"),
            new[] { ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow() },
            RealFocusIsFileList: true);

        Assert.Equal(ExplorerContextKind.Rename, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void Rename_UIRenameTextElement_PrecedesItemsViewAncestry()
    {
        // The rename element lives INSIDE the items view: without precedence
        // this would misclassify as FileList.
        var s = Snap("CabinetWClass", N(Pane, "UIRenameTextElement", "", "Empty Folder"),
            ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.Rename, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void Rename_EditInsideItemsView_IsRenameFallback()
    {
        var s = Snap("CabinetWClass", N(Edit, "Edit", "", "Empty Folder"),
            ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.Rename, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void UnknownEdit_OutsideKnownSurfaces_IsUnknown()
    {
        var s = Snap("CabinetWClass", N(Edit, "UIProperty", "", "Tags"),
            N(Group, "Element"), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.Unknown, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void Dialog_Foreground32770_WinsOverAnyFocus()
    {
        var s = Snap("#32770", N(ListItem, "UIItem", "0", "Empty Folder"),
            N(Group, "UIGroupItem"), ItemsView(), ShellView());

        Assert.Equal(ExplorerContextKind.Dialog, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void NavigationPane_SysTreeView32_IsNavigationPane()
    {
        var s = Snap("CabinetWClass", N(Pane, "SysTreeView32", "100", "Navigation Pane"),
            N(Pane, "ProperTreeHost", "ProperTreeHost"),
            LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.NavigationPane, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void ColumnHeader_UnderItemsView_IsUnknown_StrictFailClosed()
    {
        // Column headers sit inside the items view but are NOT the eligible
        // item area: fail closed by documented decision.
        var s = Snap("CabinetWClass", N(SplitButton, "UIColumnHeader", "System.ItemTypeText", "Type"),
            N(Header, "UIViewHeader"), ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.Unknown, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void TabStrip_TabItem_IsUnknown()
    {
        var s = Snap("CabinetWClass", N(TabItem, "ListViewItem", "", "C:\\ExplorerTypeSearch-Test"),
            N(List, "ListView", "TabListView"), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.Unknown, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void NonExplorer_OtherAppWindow_IsNonExplorer()
    {
        var s = Snap("Notepad", N(Document, "RichEditD2DPT", "", "Text editor"),
            N(Pane, "NotepadTextBox"), N(Window, "Notepad", "", "Untitled - Notepad"));

        Assert.Equal(ExplorerContextKind.NonExplorer, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void Desktop_ProgmanRoot_IsUnknown()
    {
        var s = Snap("Progman", N(List, "SysListView32", "1", "FolderView"),
            N(Pane, "#32769"));

        Assert.Equal(ExplorerContextKind.Unknown, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void Desktop_WorkerWRoot_IsUnknown()
    {
        var s = Snap("WorkerW", N(List, "SysListView32", "1", "FolderView"),
            N(Pane, "#32769"));

        Assert.Equal(ExplorerContextKind.Unknown, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void EmptyForegroundRoot_IsUnknown()
    {
        Assert.Equal(ExplorerContextKind.Unknown,
            ExplorerContextClassifier.Classify(Snap("", null)));
    }

    [Fact]
    public void NullFocusedElement_InExplorer_IsUnknown()
    {
        Assert.Equal(ExplorerContextKind.Unknown,
            ExplorerContextClassifier.Classify(Snap("CabinetWClass", null)));
    }

    [Fact]
    public void NullSnapshot_IsUnknown()
    {
        Assert.Equal(ExplorerContextKind.Unknown,
            ExplorerContextClassifier.Classify(null!));
    }
    [Fact]
    public void DirectUIChildForeground_ResolvesViaRootClass()
    {
        // Win11 quirk (probed): GetForegroundWindow can return a DirectUIHWND
        // child; the provider resolves GA_ROOT before classifying, so the
        // snapshot carries the CabinetWClass root and still classifies.
        var s = new ExplorerFocusSnapshot("CabinetWClass", "DirectUIHWND",
            N(ListItem, "UIItem", "0", "Empty Folder"),
            new[] { N(Group, "UIGroupItem"), ItemsView(), ShellView() });

        Assert.Equal("DirectUIHWND", s.ForegroundClass);
        Assert.Equal(ExplorerContextKind.FileList, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void OtherControl_UnderItemsView_IsUnknown_StrictEligibility()
    {
        // A non-list control (e.g. toolbar button) inside the items-view
        // ancestry is NOT the item area: fail closed.
        var s = Snap("CabinetWClass", N("ControlType.Button", "UIButton", "", "View"),
            ItemsView(), ShellView(), LayoutPane(), ExplorerPane(), ExplorerWindow());

        Assert.Equal(ExplorerContextKind.Unknown, ExplorerContextClassifier.Classify(s));
    }

    [Fact]
    public void IsExplorerRootClass_CabinetAndExploreOnly()
    {
        Assert.True(ExplorerContextClassifier.IsExplorerRootClass("CabinetWClass"));
        Assert.True(ExplorerContextClassifier.IsExplorerRootClass("ExploreWClass"));
        Assert.False(ExplorerContextClassifier.IsExplorerRootClass("Shell_TrayWnd"));
        Assert.False(ExplorerContextClassifier.IsExplorerRootClass("#32770"));
        Assert.False(ExplorerContextClassifier.IsExplorerRootClass(""));
    }
}
