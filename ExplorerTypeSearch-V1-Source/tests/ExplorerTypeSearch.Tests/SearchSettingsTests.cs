using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the settings persistence contract: missing/corrupt/unknown files
/// degrade to defaults (AND) without throwing, and round-trips preserve
/// the mode. All files live under a per-run temp directory.
/// </summary>
public sealed class SearchSettingsTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "ets-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    private string FilePath(string name = "settings.json") => Path.Combine(_directory, name);

    [Fact]
    public void MissingFile_LoadsAndDefault()
    {
        var settings = SearchSettings.Load(FilePath("does-not-exist.json"));

        Assert.Equal(SearchMatchMode.And, settings.MatchMode);
    }

    [Fact]
    public void RoundTrip_PreservesMode()
    {
        string file = FilePath();

        new SearchSettings { MatchMode = SearchMatchMode.Or }.Save(file);
        Assert.Equal(SearchMatchMode.Or, SearchSettings.Load(file).MatchMode);

        new SearchSettings { MatchMode = SearchMatchMode.And }.Save(file);
        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(file).MatchMode);
    }

    [Fact]
    public void CorruptOrUnknownFile_LoadsDefault_NeverThrows()
    {
        string corrupt = FilePath("corrupt.json");
        Directory.CreateDirectory(_directory);
        File.WriteAllText(corrupt, "not json at all {{{");

        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(corrupt).MatchMode);

        string unknown = FilePath("unknown.json");
        File.WriteAllText(unknown, "{\"matchMode\":\"xor\"}");

        Assert.Equal(SearchMatchMode.And, SearchSettings.Load(unknown).MatchMode);
    }

    [Fact]
    public void Save_NeverThrows()
    {
        var settings = new SearchSettings { MatchMode = SearchMatchMode.Or };

        var exception = Record.Exception(() =>
            settings.Save(Path.Combine(_directory, "sub", "settings.json")));
        Assert.Null(exception);

        // Unwritable location degrades silently instead of breaking search.
        char bad = Path.GetInvalidFileNameChars()[0];
        exception = Record.Exception(() =>
            settings.Save(Path.Combine(_directory, $"bad{bad}.json")));
        Assert.Null(exception);
    }
}
