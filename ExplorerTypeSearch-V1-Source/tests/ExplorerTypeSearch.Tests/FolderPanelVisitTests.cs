using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the shared LocationURL→path rule the panel's Explorer enumeration
/// reuses (single owner in <c>ExplorerContextService</c>), plus the visit
/// notification contract: exactly one event per recorded visit, nothing for
/// re-reads or rejected input, and a throwing subscriber never breaks the
/// visit itself.
/// </summary>
public sealed class FolderPanelVisitTests
{
    [Theory]
    [InlineData("file:///C:/Users/mayan/Documents", @"C:\Users\mayan\Documents")]
    [InlineData("file:///D:/Clients/Acme%20Corp", @"D:\Clients\Acme Corp")]
    [InlineData("file:///C:/", @"C:\")]
    public void FileUrlToPath_SharedRule(string url, string expected)
    {
        Assert.Equal(expected, ExplorerContextService.FileUrlToPath(url));
    }

    [Fact]
    public void FileUrlToPath_NonFileUrl_PassesThrough()
    {
        Assert.Equal("shell:::{GUID}", ExplorerContextService.FileUrlToPath("shell:::{GUID}"));
        Assert.Equal(string.Empty, ExplorerContextService.FileUrlToPath(string.Empty));
    }

    [Fact]
    public void NoteExplorerFolder_RaisesOneVisit_WithNormalizedPath()
    {
        using var temp = new TempFolder();
        var service = new DialogFolderSyncService();
        var visits = new List<string>();
        service.ExplorerVisitRecorded += visits.Add;

        Assert.True(service.NoteExplorerFolder(temp.Path));

        var visit = Assert.Single(visits);
        Assert.Equal(temp.Normalized, visit);
    }

    [Fact]
    public void NoteExplorerFolder_SameFolderClick_StillNotifies()
    {
        // Same-folder clicks count as a return (Quick Switch); history sees
        // them too — loop prevention lives in MarkSynced, not here.
        using var temp = new TempFolder();
        var service = new DialogFolderSyncService();
        int calls = 0;
        service.ExplorerVisitRecorded += _ => calls++;

        Assert.True(service.NoteExplorerFolder(temp.Path));
        Assert.True(service.NoteExplorerFolder(temp.Path));

        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\definitely-not-a-real-folder-9f8e7d6c")]
    public void NoteExplorerFolder_RejectedInput_RaisesNothing(string? folder)
    {
        var service = new DialogFolderSyncService();
        int calls = 0;
        service.ExplorerVisitRecorded += _ => calls++;

        Assert.False(service.NoteExplorerFolder(folder));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void NoteExplorerFolder_ThrowingSubscriber_VisitStillRecorded()
    {
        using var temp = new TempFolder();
        var service = new DialogFolderSyncService();
        service.ExplorerVisitRecorded += _ => throw new InvalidOperationException("subscriber down");

        Assert.True(service.NoteExplorerFolder(temp.Path));
        Assert.Equal(temp.Normalized, service.LastExplorerFolder);
    }

    [Fact]
    public void RefreshExplorerFolder_RaisesNoVisit()
    {
        using var first = new TempFolder();
        using var second = new TempFolder();
        var service = new DialogFolderSyncService();
        int calls = 0;
        service.ExplorerVisitRecorded += _ => calls++;
        service.NoteExplorerFolder(first.Path);
        Assert.Equal(1, calls);

        // A live re-read is not a visit (must not impersonate a return).
        service.RefreshExplorerFolder(second.Path);
        Assert.Equal(1, calls);
    }
}
