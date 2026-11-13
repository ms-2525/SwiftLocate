using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Pins the folder-alias store (docs/Folder-Aliases-Logic.md §6): the name
/// shape (1–16 letters, numbers, <c>-</c> or <c>_</c>, stored lower-case, a
/// leading <c>@</c> stripped), one alias per folder but several aliases for
/// one folder, existing folders only, the favourites path normalisation, and
/// the root <c>folderAliases</c> key that is omitted while the list is empty.
/// Existence is injected, so no test touches the disk.
/// </summary>
public sealed class FolderAliasesTests
{
    private const string OneDrive = @"D:\OneDrive";
    private const string Work = @"D:\Work";

    /// <summary>The Section 6 fixture: <c>od</c> → OneDrive, <c>wk</c> → Work.</summary>
    private static FolderAliases Fixture() => new(
    [
        new FolderAliasEntry("od", OneDrive),
        new FolderAliasEntry("wk", Work),
    ]);

    private static Func<string, bool> Only(params string[] folders) =>
        path => folders.Contains(path, StringComparer.OrdinalIgnoreCase);

    // ---- loading / shape ----

    [Fact]
    public void Saved_KeepsAddOrder_AndTheExactNames()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(2, aliases.Count);
        Assert.Equal(["od", "wk"], aliases.Entries.Select(e => e.Alias));
        Assert.Equal([OneDrive, Work], aliases.Entries.Select(e => e.Path));
    }

    [Fact]
    public void TypedAlias_StripsOneLeadingAtSign_LowerCases_AndTrims()
    {
        Assert.Equal("od", FolderAliases.NormalizeAlias("@od"));
        Assert.Equal("od", FolderAliases.NormalizeAlias("  @OD  "));
        Assert.Equal("od", FolderAliases.NormalizeAlias("Od"));
        Assert.Equal("o d", FolderAliases.NormalizeAlias("o d"));
        Assert.Equal(string.Empty, FolderAliases.NormalizeAlias(null));
        Assert.Equal(string.Empty, FolderAliases.NormalizeAlias("  "));
        // Only one sign is stripped: "@@od" is not a valid name afterwards.
        Assert.Equal("@od", FolderAliases.NormalizeAlias("@@od"));
    }

    [Theory]
    [InlineData("od", true)]
    [InlineData("a", true)]
    [InlineData("0", true)]
    [InlineData("od-1", true)]
    [InlineData("od_1", true)]
    [InlineData("abcdefghijklmnop", true)]     // 16 characters: the ceiling
    [InlineData("abcdefghijklmnopq", false)]   // 17: one over
    [InlineData("", false)]
    [InlineData("o d", false)]
    [InlineData("o.d", false)]
    [InlineData("o@d", false)]
    [InlineData("*", false)]
    [InlineData("a\"b", false)]
    public void IsAliasNameValid_PinsTheShape(string alias, bool expected)
    {
        Assert.Equal(expected, FolderAliases.IsAliasNameValid(alias));
    }

    [Fact]
    public void NormalizePath_MatchesTheFavouritesRule()
    {
        Assert.Equal(@"D:\Work", FolderAliases.NormalizePath(@"D:\Work\"));
        Assert.Equal(@"E:\My Documents", FolderAliases.NormalizePath("E:/My Documents/"));
        Assert.Equal(@"D:\Work", FolderAliases.NormalizePath("  \"D:\\Work\"  "));
        // A drive root keeps its separator; anything longer drops it.
        Assert.Equal(@"C:\", FolderAliases.NormalizePath(@"C:\"));
        Assert.Equal(@"C:\", FolderAliases.NormalizePath(@"C:/"));
        Assert.Equal(string.Empty, FolderAliases.NormalizePath(null));
    }

    [Fact]
    public void Saved_RoundTripsThroughNormalisation_DropsInvalidAndDuplicateNames()
    {
        var aliases = new FolderAliases(
        [
            new FolderAliasEntry("@OD", OneDrive),
            new FolderAliasEntry("o d", Work),          // invalid shape: dropped
            new FolderAliasEntry("wk", "  "),           // empty path: dropped
            new FolderAliasEntry("od", Work),           // duplicate name: dropped
            new FolderAliasEntry("wk", @"D:\Work\"),    // normalised, kept
        ]);

        Assert.Equal(2, aliases.Count);
        Assert.Equal(["od", "wk"], aliases.Entries.Select(e => e.Alias));
        Assert.Equal([OneDrive, Work], aliases.Entries.Select(e => e.Path));
    }

    // ---- add ----

    [Fact]
    public void TryAdd_AppendsAtTheEnd_WithTheTypedSignStripped()
    {
        FolderAliases aliases = Fixture();

        FolderAliases.AddResult outcome = aliases.TryAdd(
            "@docs", "E:/My Documents/", Only(OneDrive, Work, @"E:\My Documents"));

        Assert.Equal(FolderAliases.AddResult.Added, outcome);
        Assert.Equal(3, aliases.Count);
        Assert.Equal(
            ["od", "wk", "docs"], aliases.Entries.Select(e => e.Alias));
        Assert.Equal(@"E:\My Documents", aliases.Find("docs")!.Path);
    }

    [Fact]
    public void TryAdd_DuplicateName_IsRefusedIgnoringCase_AndTheCountStaysTwo()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.Duplicate,
            aliases.TryAdd("@OD", Work, Only(OneDrive, Work)));
        Assert.Equal(2, aliases.Count);
        // The saved target is untouched: the original row still points at OneDrive.
        Assert.Equal(OneDrive, aliases.Find("od")!.Path);
    }

    [Fact]
    public void TryAdd_InvalidName_IsRefused_ForSpacesDotsAndOverlongNames()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.InvalidAlias,
            aliases.TryAdd("o d", Work, Only(Work)));
        Assert.Equal(
            FolderAliases.AddResult.InvalidAlias,
            aliases.TryAdd("o.d", Work, Only(Work)));
        Assert.Equal(
            FolderAliases.AddResult.InvalidAlias,
            aliases.TryAdd("abcdefghijklmnopq", Work, Only(Work)));
        Assert.Equal(2, aliases.Count);
    }

    [Fact]
    public void TryAdd_BlankName_IsRefused()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.InvalidAlias,
            aliases.TryAdd("   ", Work, Only(Work)));
        Assert.Equal(
            FolderAliases.AddResult.InvalidAlias,
            aliases.TryAdd(null, Work, Only(Work)));
        Assert.Equal(2, aliases.Count);
    }

    [Fact]
    public void TryAdd_BlankPath_IsRefused()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.InvalidPath,
            aliases.TryAdd("docs", "   ", Only(Work)));
        Assert.Equal(2, aliases.Count);
    }

    [Fact]
    public void TryAdd_MissingFolder_IsRefused_AndNothingIsAdded()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.InvalidPath,
            aliases.TryAdd("docs", @"D:\Nope", Only(OneDrive, Work)));
        Assert.Equal(2, aliases.Count);
        Assert.Null(aliases.Find("docs"));
    }

    [Fact]
    public void TryAdd_ExistingFolderCheckThrows_IsRefusedNotAnError()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.InvalidPath,
            aliases.TryAdd("docs", Work, _ => throw new IOException("boom")));
        Assert.Equal(2, aliases.Count);
    }

    [Fact]
    public void TryAdd_SameFolderTwiceWithTwoNames_IsAllowed()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.Added,
            aliases.TryAdd("one", OneDrive, Only(OneDrive, Work)));

        Assert.Equal(3, aliases.Count);
        Assert.Equal(OneDrive, aliases.Find("od")!.Path);
        Assert.Equal(OneDrive, aliases.Find("one")!.Path);
    }

    [Fact]
    public void TryAdd_DriveRoot_IsAllowed()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(
            FolderAliases.AddResult.Added,
            aliases.TryAdd("c", @"C:\", Only(@"C:\")));
        Assert.Equal(@"C:\", aliases.Find("c")!.Path);
    }

    // ---- find / remove ----

    [Fact]
    public void Find_IsCaseInsensitive_AndReturnsNullForAnUnknownName()
    {
        FolderAliases aliases = Fixture();

        Assert.Equal(OneDrive, aliases.Find("OD")!.Path);
        Assert.Equal(OneDrive, aliases.Find("@od")!.Path);
        Assert.Null(aliases.Find("nope"));
        Assert.Null(aliases.Find(null));
    }

    [Fact]
    public void Remove_DropsOnlyThatAlias_AndLeavesTheFolderOnDisk()
    {
        FolderAliases aliases = Fixture();

        Assert.True(aliases.Remove("@OD"));
        Assert.Equal(1, aliases.Count);
        Assert.Null(aliases.Find("od"));
        Assert.Equal(Work, aliases.Find("wk")!.Path);
        Assert.False(aliases.Remove("od"));
    }

    [Fact]
    public void Entries_IsASnapshot_TheCallerCannotMutate()
    {
        FolderAliases aliases = Fixture();

        IReadOnlyList<FolderAliasEntry> snapshot = aliases.Entries;
        Assert.True(aliases.Remove("od"));

        Assert.Equal(2, snapshot.Count);
        Assert.Single(aliases.Entries);
    }

    [Fact]
    public void ToSaved_IsASnapshotInOrder()
    {
        FolderAliases aliases = Fixture();

        FolderAliasEntry[] saved = aliases.ToSaved();
        Assert.Equal(["od", "wk"], saved.Select(e => e.Alias));

        aliases.Remove("od");
        Assert.Equal(2, saved.Length);
    }

    // ---- settings JSON ----

    [Fact]
    public void MergeSavedJson_EmptyOrNull_LeavesTheFileUnchanged()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";

        Assert.Equal(original, FolderAliases.MergeSavedJson(original, Array.Empty<FolderAliasEntry>()));
        Assert.Equal(original, FolderAliases.MergeSavedJson(original, null));
        // Erased rows never produce a key either.
        Assert.Equal(
            original,
            FolderAliases.MergeSavedJson(original, [new FolderAliasEntry("o d", Work)]));
    }

    [Fact]
    public void MergeSavedJson_AppendsTheRootArray_NormalisedAndDeduped()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";

        string merged = FolderAliases.MergeSavedJson(original,
        [
            new FolderAliasEntry("@OD", OneDrive),
            new FolderAliasEntry("wk", @"D:\Work\"),
            new FolderAliasEntry("od", Work),
        ]);

        using var doc = JsonDocument.Parse(merged);
        JsonElement list = doc.RootElement.GetProperty("folderAliases");
        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal("od", list[0].GetProperty("alias").GetString());
        Assert.Equal(@"D:\OneDrive", list[0].GetProperty("path").GetString());
        Assert.Equal("wk", list[1].GetProperty("alias").GetString());
        Assert.Equal(@"D:\Work", list[1].GetProperty("path").GetString());
        Assert.Equal("and", doc.RootElement.GetProperty("matchMode").GetString());
    }

    [Fact]
    public void MergeSavedJson_WrongShape_IsUnchanged()
    {
        FolderAliasEntry[] entries = [new("od", OneDrive)];

        Assert.Equal("[]", FolderAliases.MergeSavedJson("[]", entries));
        Assert.Equal(string.Empty, FolderAliases.MergeSavedJson(string.Empty, entries));
    }

    [Fact]
    public void SearchSettings_SaveAndLoad_RoundTripsTheList()
    {
        string path = Path.Combine(
            Path.GetTempPath(), "Aliases-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var settings = new SearchSettings
            {
                Aliases =
                [
                    new FolderAliasEntry("od", OneDrive),
                    new FolderAliasEntry("wk", Work),
                ],
            };
            settings.Save(path);
            SearchSettings loaded = SearchSettings.Load(path);

            Assert.Equal(["od", "wk"], loaded.Aliases.Select(e => e.Alias));
            Assert.Equal([OneDrive, Work], loaded.Aliases.Select(e => e.Path));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void SearchSettings_EmptyList_WritesNoKey()
    {
        string path = Path.Combine(
            Path.GetTempPath(), "Aliases-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new SearchSettings().Save(path);
            Assert.DoesNotContain("folderAliases", File.ReadAllText(path));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void SearchSettings_OldFileWithoutKey_ReadsAnEmptyList()
    {
        string path = Path.Combine(
            Path.GetTempPath(), "Aliases-old-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """{"matchMode":"or","maxResults":30,"popupScale":0.9}""");

            SearchSettings loaded = SearchSettings.Load(path);

            Assert.Empty(loaded.Aliases);
            // Every other setting is untouched by the missing key.
            Assert.Equal(SearchMatchMode.Or, loaded.MatchMode);
            Assert.Equal(30, loaded.MaxResults);
            Assert.Equal(0.9, loaded.PopupScale);
            // Loading writes nothing: the file is byte-identical afterwards.
            Assert.Equal(
                """{"matchMode":"or","maxResults":30,"popupScale":0.9}""",
                File.ReadAllText(path));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void SearchSettings_BadAliasRows_AreSkippedOnLoad()
    {
        string path = Path.Combine(
            Path.GetTempPath(), "Aliases-bad-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path,
                """
                {"folderAliases":[
                  {"alias":"od","path":"D:\\OneDrive"},
                  {"alias":42,"path":"D:\\Work"},
                  {"alias":"o d","path":"D:\\Work"},
                  {"alias":"wk"},
                  "not-an-object"
                ]}
                """);

            SearchSettings loaded = SearchSettings.Load(path);
            var aliases = new FolderAliases(loaded.Aliases);

            // The reader keeps the rows; the store owns the shape rules, so
            // every surface that hydrates from settings sees the same list:
            // a numeric name, an invalid name, a missing path, and a
            // non-object row all fall away, leaving the one good alias.
            Assert.Single(aliases.Entries);
            Assert.Equal("od", aliases.Entries[0].Alias);
            Assert.Equal(OneDrive, aliases.Entries[0].Path);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }
}
