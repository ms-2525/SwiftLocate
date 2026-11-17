using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the Recent store contract from docs/Recent-Logic.md §2.1: one path per
/// entry ignoring case, one count per successful open, count-first ordering
/// with deterministic ties, the 50-entry cap with lowest-ranked eviction,
/// Clear, and the fail-soft saved shape. No disk is touched.
/// </summary>
public sealed class GlobalSearchRecentTests
{
    private const long BaseMs = 1_763_100_000_000;

    private static RecentItem Item(
        string path, bool isFolder, int opens, long lastOpenedMs) =>
        new(path, isFolder, opens, lastOpenedMs);

    [Fact]
    public void NewStore_IsEmpty()
    {
        var store = new GlobalSearchRecent();

        Assert.Equal(0, store.Count);
        Assert.Empty(store.Entries);
        Assert.Empty(store.ToSaved());
    }

    [Fact]
    public void Record_AddsOneCount_AndTheKind()
    {
        var store = new GlobalSearchRecent();

        Assert.True(store.Record(@"C:\Work\GST\Notice.pdf", isFolder: false, BaseMs));

        RecentItem item = Assert.Single(store.Entries);
        Assert.Equal(@"C:\Work\GST\Notice.pdf", item.Path);
        Assert.False(item.IsFolder);
        Assert.Equal(1, item.Opens);
        Assert.Equal(BaseMs, item.LastOpenedMs);
    }

    [Fact]
    public void OpensOf_ReturnsTheSavedCount_IgnoringCase_AndZeroWhenUnknown()
    {
        var store = new GlobalSearchRecent();
        store.Record(@"C:\Tools\MonitorManager.exe", isFolder: false, BaseMs);
        store.Record(@"C:\Tools\MonitorManager.exe", isFolder: false, BaseMs + 1000);
        store.Record(@"D:\Work\GST", isFolder: true, BaseMs);

        Assert.Equal(2, store.OpensOf(@"c:\tools\monitormanager.exe"));
        Assert.Equal(1, store.OpensOf(@"d:\work\gst"));
        Assert.Equal(0, store.OpensOf(@"C:\Never\Opened.txt"));
        Assert.Equal(0, store.OpensOf(""));
        Assert.Equal(0, store.OpensOf(null));
    }

    [Fact]
    public void Record_OnePathIgnoringCase_AddsOne_AndKeepsTheFirstSpelling()
    {
        var store = new GlobalSearchRecent();

        store.Record(@"C:\Work\GST", isFolder: true, BaseMs);
        store.Record(@"c:\work\gst", isFolder: true, BaseMs + 1000);

        RecentItem item = Assert.Single(store.Entries);
        Assert.Equal(@"C:\Work\GST", item.Path);
        Assert.Equal(2, item.Opens);
        Assert.Equal(BaseMs + 1000, item.LastOpenedMs);
    }

    [Fact]
    public void Reopen_UpdatesTheKind_ButNeverTheStoredSpelling()
    {
        var store = new GlobalSearchRecent();
        store.Record(@"C:\Work\GST", isFolder: true, BaseMs);

        store.Record(@"C:\Work\GST", isFolder: false, BaseMs + 1);

        RecentItem item = Assert.Single(store.Entries);
        Assert.Equal(@"C:\Work\GST", item.Path);
        Assert.False(item.IsFolder);
        Assert.Equal(2, item.Opens);
    }

    [Fact]
    public void Record_TrimsAndNormalisesThePath()
    {
        var store = new GlobalSearchRecent();

        store.Record("  C:/Work/GST/  ", isFolder: true, BaseMs);

        RecentItem item = Assert.Single(store.Entries);
        Assert.Equal(@"C:\Work\GST", item.Path);
    }

    [Fact]
    public void BlankPath_IsNeverStored()
    {
        var store = new GlobalSearchRecent();

        Assert.False(store.Record(null, isFolder: false, BaseMs));
        Assert.False(store.Record("   ", isFolder: false, BaseMs));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void Order_IsCountThenNewestThenPathAToZ()
    {
        var store = new GlobalSearchRecent(
        [
            Item(@"D:\OneDrive\GST", isFolder: true, 3, BaseMs + 10),
            Item(@"C:\Work\GST\Notice.pdf", isFolder: false, 3, BaseMs + 20),
            Item(@"C:\Work\Returns", isFolder: true, 1, BaseMs + 99),
            Item(@"C:\Work\GST", isFolder: true, 2, BaseMs + 5),
            Item(@"B:\Same\Time", isFolder: true, 2, BaseMs + 5),
        ]);

        Assert.Equal(
        [
            @"C:\Work\GST\Notice.pdf",
            @"D:\OneDrive\GST",
            @"B:\Same\Time",
            @"C:\Work\GST",
            @"C:\Work\Returns",
        ],
        store.Entries.Select(item => item.Path).ToArray());
    }

    [Fact]
    public void EqualTimes_BreakByPathAToZ_IgnoringCase()
    {
        var store = new GlobalSearchRecent(
        [
            Item(@"C:\b", isFolder: true, 1, BaseMs),
            Item(@"C:\A", isFolder: true, 1, BaseMs),
        ]);

        Assert.Equal(
            [@"C:\A", @"C:\b"],
            store.Entries.Select(item => item.Path).ToArray());
    }

    [Fact]
    public void Cap50_NewOpenEnters_AndTheLowestRankedOldEntryLeaves()
    {
        var saved = new List<RecentItem>();
        for (int i = 0; i < 49; i++)
        {
            saved.Add(Item($@"E:\Kept\{i:00}", isFolder: true, 2 + i % 9, BaseMs + i));
        }
        saved.Add(Item(@"F:\Old", isFolder: true, 1, 1_700_000_000_000));
        var store = new GlobalSearchRecent(saved);
        Assert.Equal(GlobalSearchRecent.MaxEntries, store.Count);

        store.Record(@"E:\New\File.txt", isFolder: false, BaseMs + 10_000);

        Assert.Equal(GlobalSearchRecent.MaxEntries, store.Count);
        Assert.Contains(store.Entries, item => item.Path == @"E:\New\File.txt");
        Assert.DoesNotContain(store.Entries, item => item.Path == @"F:\Old");
        Assert.Equal(
            @"E:\New\File.txt",
            store.Entries[^1].Path);
    }

    [Fact]
    public void Cap50_EqualCountAndTime_NeverDropsTheJustRecordedEntry()
    {
        var saved = new List<RecentItem>();
        for (int i = 0; i < 50; i++)
            saved.Add(Item($@"Z:\Same\{i:00}", isFolder: true, 1, BaseMs));
        var store = new GlobalSearchRecent(saved);

        store.Record(@"Z:\Same\BrandNew", isFolder: true, BaseMs);

        Assert.Equal(GlobalSearchRecent.MaxEntries, store.Count);
        Assert.Contains(store.Entries, item => item.Path == @"Z:\Same\BrandNew");
    }

    [Fact]
    public void Cap50_EqualCountAndTime_EvictsThePathZToA()
    {
        // docs/Recent-Logic.md rule 12: the last tie-break is path Z→A. With
        // 50 entries identical in count and time, the greatest path is the
        // lowest-ranked one and must be the entry that leaves.
        var saved = new List<RecentItem>();
        for (int i = 0; i < 50; i++)
            saved.Add(Item($@"Z:\Same\{i:00}", isFolder: true, 1, BaseMs));
        var store = new GlobalSearchRecent(saved);

        store.Record(@"Z:\Same\BrandNew", isFolder: true, BaseMs);

        Assert.Equal(GlobalSearchRecent.MaxEntries, store.Count);
        Assert.DoesNotContain(store.Entries, item => item.Path == @"Z:\Same\49");
        Assert.Contains(store.Entries, item => item.Path == @"Z:\Same\00");
    }

    [Fact]
    public void Cap50_EqualCount_EvictsTheOldestLastOpen()
    {
        // docs/Recent-Logic.md rule 12: equal counts fall to the oldest
        // last-open before the path tie-break is consulted.
        var saved = new List<RecentItem>();
        for (int i = 0; i < 50; i++)
            saved.Add(Item($@"E:\Kept\{i:00}", isFolder: true, 1, BaseMs + i));
        var store = new GlobalSearchRecent(saved);

        store.Record(@"E:\New\File.txt", isFolder: false, BaseMs + 1000);

        Assert.Equal(GlobalSearchRecent.MaxEntries, store.Count);
        Assert.DoesNotContain(store.Entries, item => item.Path == @"E:\Kept\00");
        Assert.Contains(store.Entries, item => item.Path == @"E:\Kept\01");
    }

    [Fact]
    public void OpeningAnExistingPath_NeverExceedsTheCap()
    {
        var saved = new List<RecentItem>();
        for (int i = 0; i < 50; i++)
            saved.Add(Item($@"E:\Kept\{i:00}", isFolder: true, 1, BaseMs + i));
        var store = new GlobalSearchRecent(saved);

        store.Record(@"E:\Kept\00", isFolder: true, BaseMs + 500);

        Assert.Equal(GlobalSearchRecent.MaxEntries, store.Count);
        Assert.Equal(
            2, store.Entries.Single(item => item.Path == @"E:\Kept\00").Opens);
    }

    [Fact]
    public void Clear_ForgetsEveryEntryAndCount()
    {
        var store = new GlobalSearchRecent(
        [
            Item(@"C:\Work\GST", isFolder: true, 3, BaseMs),
            Item(@"D:\OneDrive\GST", isFolder: true, 3, BaseMs + 1),
        ]);

        store.Clear();

        Assert.Equal(0, store.Count);
        Assert.Empty(store.Entries);
        Assert.Empty(store.ToSaved());
    }

    [Fact]
    public void Remove_ForgetsOnlyThatPath_IgnoringCase()
    {
        var store = new GlobalSearchRecent(
        [
            Item(@"C:\Work\GST", isFolder: true, 3, BaseMs),
            Item(@"D:\OneDrive\GST", isFolder: true, 3, BaseMs + 1),
        ]);

        Assert.True(store.Remove(@"c:\work\gst"));

        Assert.Equal(1, store.Count);
        Assert.Equal(@"D:\OneDrive\GST", Assert.Single(store.Entries).Path);
    }

    [Fact]
    public void Remove_UnknownOrBlankPath_ChangesNothing()
    {
        var store = new GlobalSearchRecent(
        [
            Item(@"C:\Work\GST", isFolder: true, 3, BaseMs),
        ]);

        Assert.False(store.Remove(@"C:\Work\Other"));
        Assert.False(store.Remove(null));
        Assert.False(store.Remove("   "));

        Assert.Equal(1, store.Count);
    }

    // ---- saved shape ----

    [Fact]
    public void MergeSavedJson_WritesTheExactBytes()
    {
        string merged = GlobalSearchRecent.MergeSavedJson(
            """{"matchMode":"and"}""",
            [Item(@"C:\Work\GST", isFolder: true, opens: 3, lastOpenedMs: 1_763_100_000_000)]);

        Assert.Equal(
            """{"matchMode":"and","globalSearchRecent":[{"path":"C:\\Work\\GST","isFolder":true,"opens":3,"lastOpenedMs":1763100000000}]}""",
            merged);
    }

    [Fact]
    public void MergeSavedJson_EmptyList_LeavesTheFileUntouched()
    {
        const string json = """{"matchMode":"and"}""";

        Assert.Equal(
            json,
            GlobalSearchRecent.MergeSavedJson(json, Array.Empty<RecentItem>()));
    }

    [Fact]
    public void Read_RoundTripsTheSavedShape()
    {
        using JsonDocument doc = JsonDocument.Parse(
            """{"globalSearchRecent":[{"path":"C:\\Work\\GST","isFolder":true,"opens":3,"lastOpenedMs":1763100000000}]}""");

        RecentItem item = Assert.Single(GlobalSearchRecent.Read(doc.RootElement));
        Assert.Equal(@"C:\Work\GST", item.Path);
        Assert.True(item.IsFolder);
        Assert.Equal(3, item.Opens);
        Assert.Equal(1_763_100_000_000, item.LastOpenedMs);
    }

    [Fact]
    public void Read_MissingOrUnreadableList_IsEmpty()
    {
        using JsonDocument missing = JsonDocument.Parse("""{"matchMode":"and"}""");
        using JsonDocument wrong = JsonDocument.Parse("""{"globalSearchRecent":"nope"}""");

        Assert.Empty(GlobalSearchRecent.Read(missing.RootElement));
        Assert.Empty(GlobalSearchRecent.Read(wrong.RootElement));
    }

    [Fact]
    public void Read_SkipsBadEntries_DedupesAndCaps()
    {
        using JsonDocument doc = JsonDocument.Parse(
            """
            {"globalSearchRecent":[
              {"path":"C:\\Work\\GST","isFolder":true,"opens":3,"lastOpenedMs":10},
              {"path":"c:\\work\\gst","isFolder":true,"opens":9,"lastOpenedMs":99},
              {"path":"","opens":1},
              "not an object",
              {"path":"D:\\OneDrive\\GST","isFolder":true,"opens":0,"lastOpenedMs":-4}
            ]}
            """);

        var items = GlobalSearchRecent.Read(doc.RootElement);

        Assert.Equal(2, items.Count);
        Assert.Equal(@"C:\Work\GST", items[0].Path);
        Assert.Equal(3, items[0].Opens);
        Assert.Equal(1, items[1].Opens);
        Assert.Equal(0, items[1].LastOpenedMs);
    }

    [Fact]
    public void RoundTrip_ThroughMergeAndRead_PreservesTheRankedList()
    {
        var store = new GlobalSearchRecent(
        [
            Item(@"D:\OneDrive\GST", isFolder: true, 3, BaseMs + 10),
            Item(@"C:\Work\GST\Notice.pdf", isFolder: false, 3, BaseMs + 20),
            Item(@"C:\Work\Returns", isFolder: true, 1, BaseMs + 99),
            Item(@"C:\Work\GST", isFolder: true, 2, BaseMs + 5),
        ]);

        string json = GlobalSearchRecent.MergeSavedJson("""{"matchMode":"and"}""", store.ToSaved());
        using JsonDocument doc = JsonDocument.Parse(json);
        var reloaded = new GlobalSearchRecent(GlobalSearchRecent.Read(doc.RootElement));

        Assert.Equal(
            store.Entries.Select(item => (item.Path, item.IsFolder, item.Opens, item.LastOpenedMs)),
            reloaded.Entries.Select(item => (item.Path, item.IsFolder, item.Opens, item.LastOpenedMs)));
    }
}
