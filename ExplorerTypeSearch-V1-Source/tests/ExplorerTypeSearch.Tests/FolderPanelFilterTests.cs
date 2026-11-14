using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Panel filter rules: fixed section order, counts ("N" / "N of M" while
/// filtering), empty sections hide, case-insensitive contains over the full
/// path through the existing name matcher, no cross-section dedupe. Pure.
/// </summary>
public sealed class FolderPanelFilterTests
{
    private static readonly string[] Open = new[]
    {
        @"C:\Users\mayan\Documents\GST Returns 2026-27",
        @"D:\Clients\Acme Corp\Audit 2025-26",
    };

    private static readonly string[] History = new[]
    {
        @"C:\Users\mayan\Documents\GST Returns 2026-27",
        @"D:\Bank Statements 2026",
    };

    [Fact]
    public void Apply_EmptyQuery_ShowsAll_WithNCounts()
    {
        var result = FolderPanelFilter.Apply(Open, Array.Empty<string>(), History, "");

        // Open + History with rows; empty Favourites shows its header alone
        // so ★ stays reachable (no rows, not counted).
        Assert.Equal(3, result.Sections.Count);
        Assert.Equal(FolderPanelSectionKind.Open, result.Sections[0].Kind);
        Assert.Equal("Open · 2", result.Sections[0].HeaderText);
        Assert.Equal(FolderPanelSectionKind.Favourites, result.Sections[1].Kind);
        Assert.Equal("Favourites · 0", result.Sections[1].HeaderText);
        Assert.Empty(result.Sections[1].Rows);
        Assert.Equal(FolderPanelSectionKind.History, result.Sections[2].Kind);
        Assert.Equal("History · 2", result.Sections[2].HeaderText);
        Assert.Equal(4, result.VisibleCount);
        Assert.Equal(4, result.FlatRows.Count);
    }

    [Fact]
    public void Apply_Query_FiltersAllSections_WithNOfMCounts()
    {
        var result = FolderPanelFilter.Apply(Open, Array.Empty<string>(), History, "gst");

        // Empty Favourites hides while filtering (nothing can match it).
        Assert.Equal(2, result.Sections.Count);
        Assert.Equal("Open · 1 of 2", result.Sections[0].HeaderText);
        Assert.Single(result.Sections[0].Rows);
        Assert.Equal("History · 1 of 2", result.Sections[1].HeaderText);
    }

    [Fact]
    public void Apply_Match_IsCaseInsensitiveContainsOverFullPath()
    {
        // "ACME" is a directory segment, not the folder name: the full path
        // is searched, not just the name.
        var result = FolderPanelFilter.Apply(Open, Array.Empty<string>(), History, "ACME");
        Assert.Single(result.Sections);
        Assert.Equal(FolderPanelSectionKind.Open, result.Sections[0].Kind);

        // Case-insensitive.
        Assert.Equal(1, FolderPanelFilter.Apply(
            Open, Array.Empty<string>(), History, "bank").VisibleCount);
    }

    [Fact]
    public void Apply_NoMatch_HidesEverySection_AndShowsEmpty()
    {
        var result = FolderPanelFilter.Apply(Open, Array.Empty<string>(), History, "zzz-no-such-folder");

        Assert.Empty(result.Sections);
        Assert.Empty(result.FlatRows);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void Apply_EmptySections_Hide()
    {
        var result = FolderPanelFilter.Apply(
            Array.Empty<string>(), Array.Empty<string>(), History, "");

        // Open (empty) hides; History shows; empty Favourites keeps its
        // header alone so ★ stays reachable.
        Assert.Equal(2, result.Sections.Count);
        Assert.Equal(FolderPanelSectionKind.Favourites, result.Sections[0].Kind);
        Assert.Equal(FolderPanelSectionKind.History, result.Sections[1].Kind);
    }

    [Fact]
    public void Apply_SameFolder_InTwoSections_IsKeptInBoth()
    {
        // On purpose: sections stay predictable, no cross-section dedupe.
        var result = FolderPanelFilter.Apply(Open, new[] { @"C:\Other\Fav" }, History, "");

        Assert.Equal(2, result.FlatRows.Count(r =>
            r.Path.Equals(@"C:\Users\mayan\Documents\GST Returns 2026-27", StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void Apply_NullInputs_AreEmpty()
    {
        var result = FolderPanelFilter.Apply(null, null, null, null);

        Assert.Empty(result.Sections);
        Assert.Equal(0, result.VisibleCount);
    }

    [Fact]
    public void Apply_BlankQuery_MatchesEverything()
    {
        var result = FolderPanelFilter.Apply(Open, Array.Empty<string>(), History, "   ");
        Assert.Equal(4, result.VisibleCount);
    }

    [Fact]
    public void Apply_WildcardQuery_MatchesLikeTheNameMatcher()
    {
        // The existing matcher owns glob: a wildcard word matches (never a
        // literal star search). The panel reuses it, so it agrees here too.
        Assert.True(NameMatcher.Matches(@"C:\A", "*"));
        Assert.Equal(5, FolderPanelFilter.Apply(
            Open, new[] { @"C:\Other\Fav" }, History, "*").VisibleCount);
    }

    [Theory]
    [InlineData(@"C:\Users\mayan\Documents", "Documents")]
    [InlineData(@"C:\Users\mayan\Documents\", "Documents")]
    [InlineData(@"D:\Clients\Acme Corp\Audit 2025-26", "Audit 2025-26")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NameOfPath_LastSegment_OrRoot(string? path, string expected)
    {
        Assert.Equal(expected, FolderPanelFilter.NameOfPath(path));
    }

    [Fact]
    public void Rows_CarrySectionKind_AndFullPath()
    {
        var result = FolderPanelFilter.Apply(Open, Array.Empty<string>(), History, "gst");

        Assert.All(result.Sections[0].Rows, r =>
        {
            Assert.Equal(FolderPanelSectionKind.Open, r.Kind);
            Assert.False(string.IsNullOrWhiteSpace(r.Path));
        });
    }

    // ---- dead favourites (docs/Favourites-Logic.md §2: "A dead pin still
    //      shows Folder not found, Enter does nothing") ----

    [Fact]
    public void MissingFavourite_IsFlagged_ButStaysVisible()
    {
        var result = FolderPanelFilter.Apply(
            Array.Empty<string>(),
            new[] { @"D:\Gone\Folder", @"D:\Work\Clients" },
            Array.Empty<string>(),
            "",
            exists: path => !path.Contains("Gone", StringComparison.OrdinalIgnoreCase));

        FolderPanelSection favourites = result.Sections.Single(
            s => s.Kind == FolderPanelSectionKind.Favourites);
        Assert.Equal(2, favourites.Rows.Count);
        Assert.True(favourites.Rows[0].Missing);
        Assert.False(favourites.Rows[1].Missing);
        // Still listed, so the owner can remove it from the page.
        Assert.Equal("Favourites · 2", favourites.HeaderText);
    }

    [Fact]
    public void MissingHistoryFolder_IsHidden_NotFlagged()
    {
        // Owner decision 2026-11-14: a recent/History folder that no longer
        // exists is not shown. Open is live by definition, and a dead
        // Favourite still stays flagged so it can be managed.
        var result = FolderPanelFilter.Apply(
            new[] { @"D:\Open\Folder" },
            new[] { @"D:\Gone\Fav" },
            new[] { @"D:\Gone\Hist" },
            "",
            exists: _ => false);

        Assert.Single(result.Sections[0].Rows);
        Assert.All(result.Sections[0].Rows, r => Assert.False(r.Missing));
        Assert.All(result.Sections[1].Rows, r => Assert.True(r.Missing));
        Assert.DoesNotContain(
            result.Sections, s => s.Kind == FolderPanelSectionKind.History);
    }

    [Fact]
    public void History_KeepsTheLiveRows_AndCountsOnlyThem()
    {
        var result = FolderPanelFilter.Apply(
            Array.Empty<string>(),
            Array.Empty<string>(),
            new[] { @"D:\Gone\Hist", @"E:\Work\Hist" },
            "",
            exists: path => !path.Contains("Gone", StringComparison.OrdinalIgnoreCase));

        FolderPanelSection history = result.Sections.Single(
            s => s.Kind == FolderPanelSectionKind.History);
        FolderPanelRow row = Assert.Single(history.Rows);
        Assert.Equal(@"E:\Work\Hist", row.Path);
        Assert.False(row.Missing);
        Assert.Equal("History · 1", history.HeaderText);
    }

    [Fact]
    public void NoExistsPredicate_FlagsNothing()
    {
        var result = FolderPanelFilter.Apply(
            Array.Empty<string>(), new[] { @"D:\Work\Clients" }, Array.Empty<string>(), "");

        Assert.False(result.Sections[0].Rows[0].Missing);
    }

    [Fact]
    public void ThrowingExistsPredicate_FailsSoft_KeepsTheRowVisible()
    {
        var result = FolderPanelFilter.Apply(
            Array.Empty<string>(),
            new[] { @"D:\Work\Clients" },
            new[] { @"D:\Work\Recent" },
            "",
            exists: _ => throw new InvalidOperationException("disk"));

        Assert.Single(result.Sections[0].Rows);
        Assert.False(result.Sections[0].Rows[0].Missing);
        // The throw is not proof of absence: the History row stays too.
        FolderPanelSection history = result.Sections.Single(
            s => s.Kind == FolderPanelSectionKind.History);
        Assert.Single(history.Rows);
    }
}
