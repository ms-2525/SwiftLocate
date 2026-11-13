using System.Text.Json;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Excluded-folders rules (docs/Excluded-Paths-Logic.md Section 6):
/// existing folders only, slash/quote normalisation, case-insensitive
/// duplicates, path-boundary subtree matching, ordered load, and the root
/// <c>excludedPaths</c> settings key. Existence is injected; pure otherwise.
/// </summary>
public sealed class ExcludedPathsTests
{
    private static readonly Func<string, bool> Exists = path =>
        path.Equals(@"D:\Work", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"D:\Work\node_modules", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"D:\Work\node_modules_backup", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"D:\Work\src", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"D:\Workshop", StringComparison.OrdinalIgnoreCase)
        || path.Equals(@"C:\", StringComparison.OrdinalIgnoreCase);

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    // ---- loading ----

    [Fact]
    public void Empty_StartsEmpty()
    {
        var exclusions = new ExcludedPaths();
        Assert.Empty(exclusions.Entries);
        Assert.Empty(exclusions.ToSaved());
        Assert.Equal(0, exclusions.Count);
    }

    [Fact]
    public void Load_SavedEntries_Cleaned_InOrder()
    {
        var exclusions = new ExcludedPaths(new[]
        {
            @"D:\Work\node_modules", "", "  ", null, @"D:\Work\node_modules",
            "D:/Work/Src/", @"D:\Workshop",
        });

        Assert.Equal(
            new[] { @"D:\Work\node_modules", @"D:\Work\Src", @"D:\Workshop" },
            exclusions.Entries);
    }

    // ---- adding ----

    [Fact]
    public void TryAdd_ExistingFolder_Appends()
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Added,
            exclusions.TryAdd(@"D:\Work\node_modules", Exists));
        Assert.Equal(ExcludedPaths.AddResult.Added,
            exclusions.TryAdd(@"D:\Workshop", Exists));

        Assert.Equal(new[] { @"D:\Work\node_modules", @"D:\Workshop" }, exclusions.Entries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"D:\Nope")]
    [InlineData("relative\\path")]
    public void TryAdd_WrongOrEmptyPath_IsInvalid(string? raw)
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Invalid, exclusions.TryAdd(raw, Exists));
        Assert.Empty(exclusions.Entries);
    }

    [Fact]
    public void TryAdd_ThrowingExists_IsInvalid()
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Invalid,
            exclusions.TryAdd(@"D:\Work\node_modules",
                _ => throw new InvalidOperationException("disk down")));
        Assert.Empty(exclusions.Entries);
    }

    [Fact]
    public void TryAdd_ForwardSlashesAndTrailingSeparator_Normalised()
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Added,
            exclusions.TryAdd("  D:/Work/node_modules/  ", Exists));
        Assert.Equal(new[] { @"D:\Work\node_modules" }, exclusions.Entries);
    }

    [Fact]
    public void TryAdd_QuotedPath_StoresTheFolder()
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Added,
            exclusions.TryAdd("\"D:\\Work\\node_modules\"", Exists));
        Assert.Equal(new[] { @"D:\Work\node_modules" }, exclusions.Entries);
    }

    [Fact]
    public void TryAdd_DriveRoot_KeepsSeparator()
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Added, exclusions.TryAdd(@"C:\", Exists));
        Assert.Equal(new[] { @"C:\" }, exclusions.Entries);
    }

    [Theory]
    [InlineData(@"D:\Work\node_modules")]
    [InlineData("d:\\work\\NODE_MODULES")]
    [InlineData("D:/Work/node_modules/")]
    [InlineData("\"D:\\Work\\node_modules\"")]
    public void TryAdd_Duplicate_Refused_CaseInsensitive(string raw)
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules" });

        Assert.Equal(ExcludedPaths.AddResult.Duplicate, exclusions.TryAdd(raw, Exists));
        Assert.Equal(new[] { @"D:\Work\node_modules" }, exclusions.Entries);
    }

    [Fact]
    public void TryAdd_NestedPath_IsAllowed_ExactlyAsTyped()
    {
        var exclusions = new ExcludedPaths();

        Assert.Equal(ExcludedPaths.AddResult.Added, exclusions.TryAdd(@"D:\Work", Exists));
        Assert.Equal(ExcludedPaths.AddResult.Added,
            exclusions.TryAdd(@"D:\Work\node_modules", Exists));
        Assert.Equal(new[] { @"D:\Work", @"D:\Work\node_modules" }, exclusions.Entries);
    }

    // ---- removing ----

    [Fact]
    public void Remove_Deletes_MissingIsNoOp()
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules", @"D:\Workshop" });

        Assert.False(exclusions.Remove(@"D:\Missing"));
        Assert.True(exclusions.Remove("d:\\work\\NODE_MODULES"));
        Assert.Equal(new[] { @"D:\Workshop" }, exclusions.Entries);
    }

    [Fact]
    public void Entries_AreASnapshot()
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules" });
        exclusions.Entries.ToList().Add(@"D:\HACK");

        Assert.Equal(new[] { @"D:\Work\node_modules" }, exclusions.Entries);
    }

    // ---- the matching rule ----

    [Theory]
    [InlineData(@"D:\Work\node_modules")]
    [InlineData(@"D:\Work\node_modules\app.js")]
    [InlineData(@"D:\Work\node_modules\pkg\index.js")]
    [InlineData(@"D:\WORK\NODE_MODULES\DEEP\file.txt")]
    [InlineData(@"D:\Work\node_modules\")]
    public void IsExcluded_MatchesTheFolderAndEverythingInside(string candidate)
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules" });

        Assert.True(exclusions.IsExcluded(candidate));
    }

    [Theory]
    [InlineData(@"D:\Work\node_modules_backup")]
    [InlineData(@"D:\Work\node_modules_backup\delta-app.ts")]
    [InlineData(@"D:\Work")]
    [InlineData(@"D:\Workshop")]
    [InlineData(@"D:\Work\src")]
    [InlineData(@"D:\Work\node_modules2")]
    [InlineData("")]
    [InlineData(null)]
    public void IsExcluded_RespectsThePathBoundary(string? candidate)
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules" });

        Assert.False(exclusions.IsExcluded(candidate));
    }

    [Fact]
    public void IsExcluded_DriveRoot_HidesTheWholeDrive()
    {
        var exclusions = new ExcludedPaths(new[] { @"C:\" });

        Assert.True(exclusions.IsExcluded(@"C:\"));
        Assert.True(exclusions.IsExcluded(@"C:\Windows\notepad.exe"));
        Assert.False(exclusions.IsExcluded(@"D:\Work\app.log"));
    }

    [Fact]
    public void IsExcluded_EmptyList_NeverMatches()
    {
        var exclusions = new ExcludedPaths();

        Assert.False(exclusions.IsExcluded(@"D:\Work\node_modules\app.js"));
    }

    // ---- row filtering ----

    [Fact]
    public void Keep_DropsExcludedRows_PreservesOrder()
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules" });
        var rows = new[]
        {
            new SearchResult("app.js", @"D:\Work\node_modules\app.js", IsFolder: false),
            new SearchResult("app.log", @"D:\Work\app.log", IsFolder: false),
            new SearchResult("delta-app.ts", @"D:\Work\node_modules_backup\delta-app.ts", IsFolder: false),
            new SearchResult("gamma-app.ts", @"D:\Work\src\gamma-app.ts", IsFolder: false),
            new SearchResult("beta-app.txt", @"D:\Workshop\beta-app.txt", IsFolder: false),
        };

        IReadOnlyList<SearchResult> kept = exclusions.Keep(rows);

        Assert.Equal(
            new[] { "app.log", "delta-app.ts", "gamma-app.ts", "beta-app.txt" },
            kept.Select(row => row.Name));
    }

    [Fact]
    public void Keep_ReturnsEmptyForNull()
    {
        var exclusions = new ExcludedPaths(new[] { @"D:\Work\node_modules" });

        Assert.Empty(exclusions.Keep(null));
    }

    [Fact]
    public void Keep_WithoutExclusions_ReturnsEveryRow()
    {
        var exclusions = new ExcludedPaths();
        var rows = new[]
        {
            new SearchResult("app.js", @"D:\Work\node_modules\app.js", IsFolder: false),
            new SearchResult("app.log", @"D:\Work\app.log", IsFolder: false),
        };

        Assert.Equal(2, exclusions.Keep(rows).Count);
    }

    // ---- settings key ----

    [Fact]
    public void MergeSavedJson_EmptyList_IsUnchanged()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";

        Assert.Equal(original, ExcludedPaths.MergeSavedJson(original, Array.Empty<string>()));
        Assert.Equal(original, ExcludedPaths.MergeSavedJson(original, null));
    }

    [Fact]
    public void MergeSavedJson_AppendsTheRootArray_Normalised()
    {
        const string original = """{"matchMode":"and","maxResults":20,"popupScale":1}""";
        string merged = ExcludedPaths.MergeSavedJson(original,
            new[] { @"D:\Work\node_modules", "D:/Work/node_modules/", @"D:\Workshop" });

        using var doc = JsonDocument.Parse(merged);
        JsonElement list = doc.RootElement.GetProperty("excludedPaths");
        Assert.Equal(2, list.GetArrayLength());
        Assert.Equal(@"D:\Work\node_modules", list[0].GetString());
        Assert.Equal(@"D:\Workshop", list[1].GetString());
        Assert.Equal("and", doc.RootElement.GetProperty("matchMode").GetString());
    }

    [Fact]
    public void MergeSavedJson_WrongShape_IsUnchanged()
    {
        Assert.Equal("[]", ExcludedPaths.MergeSavedJson("[]", new[] { @"D:\Work\node_modules" }));
        Assert.Equal(string.Empty, ExcludedPaths.MergeSavedJson(string.Empty, new[] { @"D:\Work\node_modules" }));
    }

    [Fact]
    public void SearchSettings_SaveAndLoad_RoundTripsTheList()
    {
        string path = Path.Combine(
            Path.GetTempPath(), "Excluded-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var settings = new SearchSettings { Exclusions = { @"D:\Work\node_modules" } };
            settings.Save(path);
            SearchSettings loaded = SearchSettings.Load(path);

            Assert.Equal(new[] { @"D:\Work\node_modules" }, loaded.Exclusions);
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
            Path.GetTempPath(), "Excluded-settings-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            new SearchSettings().Save(path);
            Assert.DoesNotContain("excludedPaths", File.ReadAllText(path));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    [Fact]
    public void SearchSettings_OldFileWithoutKey_ReadsAnEmptyList()
    {
        SearchSettings loaded = SearchSettings.Load(
            Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid().ToString("N") + ".json"));

        Assert.Empty(loaded.Exclusions);
    }
}
