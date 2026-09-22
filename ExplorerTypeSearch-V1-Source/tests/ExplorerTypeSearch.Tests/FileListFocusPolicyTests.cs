using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Post-delete file-list identification and steer decisions. Tree is the
/// live Win11 CabinetWClass probe (log.md 2026-09-13): first DirectUIHWND
/// is the DUIViewWndClassName host (0x280cc0 — failed refocus), the file
/// list is the DirectUIHWND under SHELLDLL_DefView (the HWND that
/// classified as FileList before Delete). Pure: no OS calls.
/// </summary>
public sealed class FileListFocusPolicyTests
{
    private static readonly IntPtr Frame = new(0x370d78);
    private static readonly IntPtr HostDui = new(0x280cc0);
    private static readonly IntPtr ListDui = new(0x660f0a);
    private static readonly IntPtr Tree = new(0x12807c0);
    private static readonly IntPtr Other = new(0x0E4);
    private static readonly IntPtr Edit = new(0x41477);

    private static FileListFocusPolicy.ChildWindow Node(
        IntPtr hwnd, string cls, string parent, bool visible = true) =>
        new(hwnd, cls, parent, visible);

    // ---- PickItemsView (log-proven tree) ----

    [Fact]
    public void PickItemsView_SkipsHostDirectUIHWND_PicksDefViewChild()
    {
        // EnumChildWindows order: host first (the previous FindFileList bug),
        // then the real list. Must pick the DefView child.
        var nodes = new[]
        {
            Node(HostDui, "DirectUIHWND", "DUIViewWndClassName"),
            Node(Tree, "SysTreeView32", "NamespaceTreeControl"),
            Node(new IntPtr(0xb10764), "SHELLDLL_DefView", "CtrlNotifySink"),
            Node(ListDui, "DirectUIHWND", "SHELLDLL_DefView"),
        };

        Assert.Equal(ListDui, FileListFocusPolicy.PickItemsView(nodes));
    }

    [Fact]
    public void PickItemsView_HostOnly_ReturnsZero()
    {
        var nodes = new[]
        {
            Node(HostDui, "DirectUIHWND", "DUIViewWndClassName"),
        };

        Assert.Equal(IntPtr.Zero, FileListFocusPolicy.PickItemsView(nodes));
    }

    [Fact]
    public void PickItemsView_HiddenDefViewChild_Skipped()
    {
        var nodes = new[]
        {
            Node(HostDui, "DirectUIHWND", "DUIViewWndClassName"),
            Node(ListDui, "DirectUIHWND", "SHELLDLL_DefView", visible: false),
        };

        Assert.Equal(IntPtr.Zero, FileListFocusPolicy.PickItemsView(nodes));
    }

    [Fact]
    public void PickItemsView_ClassicSysListView32_UnderDefView()
    {
        var classic = new IntPtr(0x1001);
        var nodes = new[]
        {
            Node(HostDui, "DirectUIHWND", "DUIViewWndClassName"),
            Node(classic, "SysListView32", "SHELLDLL_DefView"),
        };

        Assert.Equal(classic, FileListFocusPolicy.PickItemsView(nodes));
    }

    [Fact]
    public void PickItemsView_NullOrEmpty_ReturnsZero()
    {
        Assert.Equal(IntPtr.Zero, FileListFocusPolicy.PickItemsView(null!));
        Assert.Equal(IntPtr.Zero, FileListFocusPolicy.PickItemsView([]));
    }

    [Fact]
    public void IsItemsView_OnlyDefViewChildren()
    {
        Assert.True(FileListFocusPolicy.IsItemsView("SHELLDLL_DefView", "DirectUIHWND"));
        Assert.True(FileListFocusPolicy.IsItemsView("SHELLDLL_DefView", "SysListView32"));
        Assert.False(FileListFocusPolicy.IsItemsView("DUIViewWndClassName", "DirectUIHWND"));
        Assert.False(FileListFocusPolicy.IsItemsView("SHELLDLL_DefView", "SysTreeView32"));
        Assert.False(FileListFocusPolicy.IsItemsView("CtrlNotifySink", "SHELLDLL_DefView"));
    }

    // ---- Decide (log-proven post-dialog states) ----

    [Fact]
    public void Decide_AlreadyOnList_Done()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.Done,
            FileListFocusPolicy.Decide(Frame, Frame, ListDui, "DirectUIHWND", ListDui));
    }

    [Fact]
    public void Decide_WrongDirectUIHWND_Steers()
    {
        // The previous settle treated any DirectUIHWND as "user drove focus"
        // and aborted — leaving the host HWND focused (kind=Unknown).
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, HostDui, "DirectUIHWND", ListDui));
    }

    [Fact]
    public void Decide_FrameLimbo_Steers()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, Frame, "CabinetWClass", ListDui));
    }

    [Fact]
    public void Decide_NavPaneTree_Steers()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, Tree, "SysTreeView32", ListDui));
    }

    [Fact]
    public void Decide_Nowhere_Steers()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, IntPtr.Zero, "none", ListDui));
    }

    [Fact]
    public void Decide_AddressEdit_HandsOff()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.HandsOff,
            FileListFocusPolicy.Decide(Frame, Frame, Edit, "Edit", ListDui));
    }

    [Fact]
    public void Decide_Combo_HandsOff()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.HandsOff,
            FileListFocusPolicy.Decide(Frame, Frame, Edit, "ComboBox", ListDui));
    }

    [Fact]
    public void Decide_Dialog_HandsOff()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.HandsOff,
            FileListFocusPolicy.Decide(Frame, Frame, new IntPtr(0x32770), "#32770", ListDui));
    }

    [Fact]
    public void Decide_LeftWindow_HandsOff()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.HandsOff,
            FileListFocusPolicy.Decide(Frame, Other, ListDui, "DirectUIHWND", ListDui));
    }

    [Fact]
    public void Decide_ZeroExplorer_HandsOff()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.HandsOff,
            FileListFocusPolicy.Decide(IntPtr.Zero, IntPtr.Zero, ListDui, "DirectUIHWND", ListDui));
    }

    [Fact]
    public void Decide_ZeroTarget_NeverDone_Steers()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, ListDui, "DirectUIHWND", IntPtr.Zero));
    }

    [Fact]
    public void PickItemsView_ZeroHwnd_Skipped()
    {
        var nodes = new[]
        {
            Node(IntPtr.Zero, "DirectUIHWND", "SHELLDLL_DefView"),
            Node(ListDui, "DirectUIHWND", "SHELLDLL_DefView"),
        };

        Assert.Equal(ListDui, FileListFocusPolicy.PickItemsView(nodes));
    }

    [Fact]
    public void PickItemsView_FirstVisibleDefViewChild_Wins()
    {
        var first = new IntPtr(0x1);
        var second = new IntPtr(0x2);
        var nodes = new[]
        {
            Node(first, "DirectUIHWND", "SHELLDLL_DefView"),
            Node(second, "SysListView32", "SHELLDLL_DefView"),
        };

        Assert.Equal(first, FileListFocusPolicy.PickItemsView(nodes));
    }

    [Fact]
    public void Decide_EmptyFocusClass_Steers()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, Edit, "", ListDui));
        Assert.Equal(
            FileListFocusPolicy.Steer.Steer,
            FileListFocusPolicy.Decide(Frame, Frame, Edit, null!, ListDui));
    }

    [Fact]
    public void IsItemsView_IsOrdinalCaseSensitive()
    {
        Assert.False(FileListFocusPolicy.IsItemsView("shelldll_defview", "DirectUIHWND"));
        Assert.False(FileListFocusPolicy.IsItemsView("SHELLDLL_DefView", "directuihwnd"));
    }

    [Fact]
    public void Decide_RichEdit_HandsOff_ContainsEdit()
    {
        Assert.Equal(
            FileListFocusPolicy.Steer.HandsOff,
            FileListFocusPolicy.Decide(Frame, Frame, Edit, "RICHEDIT50W", ListDui));
    }
}
