using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// A damaged settings.json must never be silently overwritten with defaults
/// (milestone audit 17/11/2026, H8): its bytes are copied aside first, and a
/// file that cannot even be read is left alone by every later save. Also pins
/// the atomic save (no .tmp left behind). All files live in a per-test folder.
/// </summary>
[Collection("LoggerSerial")]
public sealed class SearchSettingsRecoveryTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ets-recovery-" + Guid.NewGuid().ToString("N"));

    public SearchSettingsRecoveryTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private string Settings => Path.Combine(_directory, "settings.json");

    private string[] Quarantined() =>
        Directory.GetFiles(_directory, "settings.corrupt-*.json");

    [Theory]
    [InlineData("{\"matchMode\":\"or\",")]   // truncated mid-write
    [InlineData("[1,2,3]")]                  // valid JSON, wrong shape
    [InlineData("")]                         // empty after a power cut
    public void DamagedFile_IsCopiedAside_BeforeDefaultsAreReturned(string damaged)
    {
        File.WriteAllText(Settings, damaged);

        SearchSettings loaded = SearchSettings.Load(Settings);

        Assert.Equal(SearchMatchMode.And, loaded.MatchMode);
        string copy = Assert.Single(Quarantined());
        Assert.Equal(damaged, File.ReadAllText(copy));
        Assert.Equal(damaged, File.ReadAllText(Settings)); // Load never rewrites the file
        Assert.False(loaded.SaveBlocked);
    }

    [Fact]
    public void SaveAfterQuarantine_WritesTheFile_AndKeepsTheCopy()
    {
        File.WriteAllText(Settings, "{ not json");
        SearchSettings loaded = SearchSettings.Load(Settings);

        loaded.MatchMode = SearchMatchMode.Or;
        loaded.Save(Settings);

        Assert.Equal(SearchMatchMode.Or, SearchSettings.Load(Settings).MatchMode);
        Assert.Equal("{ not json", File.ReadAllText(Assert.Single(Quarantined())));
    }

    [Fact]
    public void UnreadableFile_IsNeverOverwrittenBySave()
    {
        File.WriteAllText(Settings, "{\"matchMode\":\"or\"}");
        SearchSettings loaded;
        using (new FileStream(Settings, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            loaded = SearchSettings.Load(Settings);
        }

        Assert.True(loaded.SaveBlocked);
        Assert.Empty(Quarantined());
        loaded.Save(Settings);
        Assert.Equal("{\"matchMode\":\"or\"}", File.ReadAllText(Settings));
    }

    [Fact]
    public void MissingFile_CreatesNoCopy_AndSavesNormally()
    {
        SearchSettings loaded = SearchSettings.Load(Settings);

        Assert.False(loaded.SaveBlocked);
        loaded.Save(Settings);
        Assert.True(File.Exists(Settings));
        Assert.Empty(Quarantined());
    }

    [Fact]
    public void Save_IsAtomic_NoStagingFileLeftBehind()
    {
        new SearchSettings().Save(Settings);
        new SearchSettings { MatchMode = SearchMatchMode.Or }.Save(Settings);

        Assert.False(File.Exists(Settings + ".tmp"));
        Assert.Equal(new[] { Settings }, Directory.GetFiles(_directory));
    }
}
