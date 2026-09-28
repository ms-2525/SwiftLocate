using System.IO;
using System.Text;
using ExplorerTypeSearch.Interop;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Navigator fail-closed contract (see <see cref="FileDialogNavigator"/>):
/// bogus handles, missing folders, and non-dialog windows never navigate and
/// never throw. These run headless (no live dialog needed — validation and
/// child-lookup misses fail before any steering).
/// <para/>
/// The former live steering tests (real Open/Save dialogs raised to the
/// foreground) were removed on 2026-09-28: they stole desktop foreground
/// while the automated suite ran. Real-dialog steering is proven by the
/// owner's isolated E2E (TEST-PLAN §9), never by the automated suite; the
/// safety rules those dialogs exercised stay pinned headlessly by
/// <see cref="AddressBarOwnsFocus_OnlyExpandedAddressBand"/>,
/// <see cref="IsUnsafeCommitControl_FilenameAndSaveOnly"/> and
/// <see cref="DialogPlacePolicyTests"/>.
/// </summary>
public sealed class FileDialogNavigatorTests
{
    private readonly FileDialogNavigator _navigator = new();

    [Fact]
    public void SendMessageText_ZeroHwnd_ReturnsZero_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(0, NativeMethods.SendMessageText(
                IntPtr.Zero, NativeMethods.WM_GETTEXT, (IntPtr)16, new StringBuilder(16))));
        Assert.Null(exception);
    }

    [Fact]
    public void ZeroHwnd_NeverNavigates_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(IntPtr.Zero, Path.GetTempPath())));
        Assert.Null(exception);
    }

    [Fact]
    public void MissingFolder_NeverNavigates_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(
                new IntPtr(0x1),
                Path.Combine(Path.GetTempPath(), "ets-nav-missing-" + Guid.NewGuid().ToString("N")))));
        Assert.Null(exception);
    }

    [Fact]
    public void BogusHwnd_NeverNavigates_NeverThrows()
    {
        // No window owns this handle: child enumeration misses everything.
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(new IntPtr(0x7FFF0001), Path.GetTempPath())));
        Assert.Null(exception);
    }

    [Fact]
    public void ConsoleWindow_NeverNavigates_NeverThrows()
    {
        // A real window with no dialog controls: no address band. Testhost
        // often has no main window — desktop is a live HWND that is not a picker.
        IntPtr hwnd = NativeConsoleWindow();
        if (hwnd == IntPtr.Zero)
            hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            hwnd = new IntPtr(0x7FFF0001);
        var exception = Record.Exception(() =>
            Assert.False(_navigator.TryNavigate(hwnd, Path.GetTempPath())));
        Assert.Null(exception);
    }

    private static IntPtr NativeConsoleWindow()
    {
        try { return System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; }
        catch { return IntPtr.Zero; }
    }

    [Fact]
    public void HasAddressBand_ZeroHwnd_IsFalse_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.False(FileDialogNavigator.HasAddressBand(IntPtr.Zero)));
        Assert.Null(exception);
    }

    [Fact]
    public void ReadKind_ZeroHwnd_IsUnknown_NeverThrows()
    {
        var exception = Record.Exception(() =>
            Assert.Equal(FileDialogKind.Unknown, FileDialogNavigator.ReadKind(IntPtr.Zero)));
        Assert.Null(exception);
    }

    [Fact]
    public void ReadAddressFingerprint_UnknownDialog_ReturnsNone()
    {
        var navigator = new FileDialogNavigator();
        Assert.Equal("none", navigator.ReadAddressFingerprint(IntPtr.Zero));
        Assert.Equal("none", navigator.ReadAddressFingerprint(new IntPtr(0x7FFF0001)));
    }

    /// <summary>
    /// Cheap Enter gate (see <see cref="FileDialogNavigator.AddressBarOwnsFocus"/>):
    /// only the expanded address band (41477) may receive Enter. Filename
    /// and IDOK/Save never pass — that Enter would commit a file.
    /// </summary>
    [Theory]
    [InlineData(41477, "Edit", true)]
    [InlineData(41477, "ComboBox", true)]
    [InlineData(41477, "ComboBoxEx32", true)]
    [InlineData(1148, "Edit", false)]
    [InlineData(1148, "ComboBox", false)]
    [InlineData(1001, "Edit", false)]
    [InlineData(1001, "ToolbarWindow32", false)]
    [InlineData(1, "Button", false)]
    [InlineData(2, "Button", false)]
    [InlineData(41477, "Button", false)]
    [InlineData(41477, "", false)]
    [InlineData(0, "Edit", false)]
    public void AddressBarOwnsFocus_OnlyExpandedAddressBand(int id, string cls, bool allowed)
    {
        Assert.Equal(allowed, FileDialogNavigator.AddressBarOwnsFocus(id, cls));
    }

    [Fact]
    public void AddressBarOwnsFocus_NullClass_NeverAllows()
    {
        Assert.False(FileDialogNavigator.AddressBarOwnsFocus(41477, null));
    }

    /// <summary>
    /// Cheap denylist for SETTEXT / notify / Enter: filename and IDOK/Save
    /// are never programmable. Address 41477 is never in this list.
    /// </summary>
    [Theory]
    [InlineData(1148, "Edit", true)]
    [InlineData(1148, "ComboBox", true)]
    [InlineData(1001, "Edit", true)]
    [InlineData(1001, "ToolbarWindow32", false)]
    [InlineData(1, "Button", true)]
    [InlineData(2, "Button", false)]
    [InlineData(41477, "Edit", false)]
    [InlineData(41477, "ComboBox", false)]
    [InlineData(0, "Edit", false)]
    public void IsUnsafeCommitControl_FilenameAndSaveOnly(int id, string cls, bool unsafeCommit)
    {
        Assert.Equal(unsafeCommit, FileDialogNavigator.IsUnsafeCommitControl(id, cls));
    }
}
