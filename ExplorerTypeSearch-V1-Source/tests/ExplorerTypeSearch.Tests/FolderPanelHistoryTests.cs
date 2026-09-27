using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// History rules: cap 20, newest first, revisits move to the top, empty
/// input ignored, saved lists reload through the same rule. Pure.
/// </summary>
public sealed class FolderPanelHistoryTests
{
    [Fact]
    public void Empty_StartsEmpty()
    {
        var history = new FolderPanelHistory();
        Assert.Empty(history.Entries);
        Assert.Empty(history.ToSaved());
    }

    [Fact]
    public void RecordVisit_NewestFirst()
    {
        var history = new FolderPanelHistory();
        history.RecordVisit(@"C:\A");
        history.RecordVisit(@"C:\B");

        Assert.Equal(new[] { @"C:\B", @"C:\A" }, history.Entries);
    }

    [Fact]
    public void RecordVisit_Revisit_MovesToTop_WithoutRepeating()
    {
        var history = new FolderPanelHistory();
        history.RecordVisit(@"C:\A");
        history.RecordVisit(@"C:\B");

        Assert.True(history.RecordVisit(@"C:\A"));

        Assert.Equal(new[] { @"C:\A", @"C:\B" }, history.Entries);
    }

    [Fact]
    public void RecordVisit_SameTop_NoChange()
    {
        var history = new FolderPanelHistory();
        history.RecordVisit(@"C:\A");

        Assert.False(history.RecordVisit(@"C:\A"));
        Assert.Equal(new[] { @"C:\A" }, history.Entries);
    }

    [Fact]
    public void RecordVisit_Dedupe_IsCaseInsensitive_Trims()
    {
        var history = new FolderPanelHistory();
        history.RecordVisit(@"C:\Accounts");
        history.RecordVisit(@"C:\Bills");

        Assert.True(history.RecordVisit(@"  c:\accounts  "));
        Assert.Equal(new[] { @"c:\accounts", @"C:\Bills" }, history.Entries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RecordVisit_Empty_Ignored(string? folder)
    {
        var history = new FolderPanelHistory();
        Assert.False(history.RecordVisit(folder));
        Assert.Empty(history.Entries);
    }

    [Fact]
    public void RecordVisit_CapsAt20_DropsOldest()
    {
        var history = new FolderPanelHistory();
        for (int i = 0; i < 25; i++)
            history.RecordVisit(@"C:\F" + i);

        var entries = history.Entries;
        Assert.Equal(FolderPanelHistory.MaxEntries, entries.Count);
        Assert.Equal(@"C:\F24", entries[0]);
        Assert.Equal(@"C:\F5", entries[^1]);
        Assert.DoesNotContain(@"C:\F4", entries);
    }

    [Fact]
    public void Load_SavedEntries_ThroughTheSameRule()
    {
        var history = new FolderPanelHistory(new[]
        {
            @"C:\B", @"C:\A", @"C:\B", "", "  ", null, @"C:\C",
        });

        Assert.Equal(new[] { @"C:\B", @"C:\A", @"C:\C" }, history.Entries);
    }

    [Fact]
    public void Load_OverCap_Truncates()
    {
        var saved = Enumerable.Range(0, 30).Select(i => @"C:\F" + i).ToArray();
        var history = new FolderPanelHistory(saved);

        Assert.Equal(FolderPanelHistory.MaxEntries, history.Entries.Count);
        Assert.Equal(@"C:\F0", history.Entries[0]);
    }

    [Fact]
    public void Entries_AreASnapshot()
    {
        var history = new FolderPanelHistory();
        history.RecordVisit(@"C:\A");
        var snapshot = history.Entries.ToList();
        snapshot.Add(@"C:\HACK");

        Assert.Equal(new[] { @"C:\A" }, history.Entries);
    }
}
