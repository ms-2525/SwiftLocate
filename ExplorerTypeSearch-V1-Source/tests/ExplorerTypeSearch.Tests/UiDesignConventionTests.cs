using System.Text.RegularExpressions;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The design-convention guard: a colour, radius, font size, duration or
/// shadow may exist only as a token in <c>UI/Design/Tokens.xaml</c> (or in
/// <c>Motion.cs</c> for time). The pure checkers are proven against synthetic
/// violations below, then run over the real design folder.
/// <para>
/// Scoped to <c>UI/Design/**</c> until ticket 09 widens it to all of
/// <c>UI/**</c>; the scope is <see cref="ScanRoot"/> and nothing else.
/// </para>
/// </summary>
public sealed class UiDesignConventionTests
{
    /// <summary>
    /// Still scoped to the design folder: the per-window migration is a later
    /// ticket, so scanning all of <c>UI/**</c> now would fail on work that is
    /// not built yet. Widening this one line is the last step of the sweep.
    /// </summary>
    private const string ScanRoot = "src/ExplorerTypeSearch/UI/Design";

    private const string TokenFile = "src/ExplorerTypeSearch/UI/Design/Tokens.xaml";
    private const string MotionFile = "src/ExplorerTypeSearch/UI/Motion.cs";
    private const string DepthFile = "src/ExplorerTypeSearch/UI/PanelDepth.cs";

    // ---- pure checkers ----

    internal static IReadOnlyList<string> FindViolations(
        IEnumerable<(string Path, string Text)> files)
    {
        var found = new List<string>();
        foreach ((string path, string text) in files)
        {
            if (IsDesignOwner(path))
                continue;

            foreach (Match m in Regex.Matches(text, "\"#[0-9A-Fa-f]{3,8}\""))
                found.Add($"{path}: hex colour {m.Value} — use a token from {TokenFile}");

            foreach (Match m in Regex.Matches(text, @"CornerRadius\s*=\s*""\s*\d"))
                found.Add($"{path}: numeric CornerRadius {m.Value} — use ChipCornerRadius / ControlCornerRadius / RowCornerRadius / PanelCornerRadius");

            foreach (Match m in Regex.Matches(text, @"new\s+CornerRadius\s*\(\s*\d"))
                found.Add($"{path}: numeric CornerRadius {m.Value} — use a radius token");

            foreach (Match m in Regex.Matches(text, @"FontSize\s*=\s*""\s*\d|FontSize\s*=\s*\d"))
                found.Add($"{path}: numeric FontSize {m.Value} — use Meta/Status/Path/Body/Name/Query");

            foreach (Match m in Regex.Matches(text, @"FromMilliseconds\s*\(\s*\d"))
                found.Add($"{path}: duration literal {m.Value} — use UI/Motion.cs ({MotionFile})");

            if (text.Contains("DropShadowEffect", StringComparison.Ordinal))
                found.Add($"{path}: DropShadowEffect — use UI/PanelDepth.cs ({DepthFile})");
        }
        return found;
    }

    private static bool IsDesignOwner(string path) =>
        path.Replace('\\', '/') is TokenFile || path.EndsWith("/Motion.cs", StringComparison.Ordinal)
        || path.EndsWith("/PanelDepth.cs", StringComparison.Ordinal);

    // ---- synthetic inputs: prove the checker can catch a violation ----

    [Fact]
    public void ConventionChecker_FlagsEveryLiteralKind_AndSkipsTheOwners()
    {
        var files = new (string Path, string Text)[]
        {
            ("src/ExplorerTypeSearch/UI/Design/Tokens.xaml", "<SolidColorBrush x:Key=\"X\" Color=\"#FF0000\"/>"),
            ("src/ExplorerTypeSearch/UI/Motion.cs", "var d = TimeSpan.FromMilliseconds(160);"),
            ("src/ExplorerTypeSearch/UI/PanelDepth.cs", "new DropShadowEffect();"),
            ("src/ExplorerTypeSearch/UI/Good.xaml.cs", "var b = AppTheme.Brush(\"PopupBorder\");"),
            ("src/ExplorerTypeSearch/UI/Bad.xaml", "<Border Background=\"#FF0000\" CornerRadius=\"7\"/>"),
            ("src/ExplorerTypeSearch/UI/Bad.cs", "new Border { CornerRadius = new CornerRadius(2), FontSize = 14 };"),
            ("src/ExplorerTypeSearch/UI/Slow.cs", "var a = new DoubleAnimation { Duration = TimeSpan.FromMilliseconds(280) };"),
        };

        var found = FindViolations(files);

        Assert.Equal(5, found.Count);
        Assert.Contains(found, line => line.Contains("Bad.xaml") && line.Contains("hex colour"));
        Assert.Contains(found, line => line.Contains("Bad.xaml") && line.Contains("CornerRadius"));
        Assert.Contains(found, line => line.Contains("Bad.cs") && line.Contains("CornerRadius"));
        Assert.Contains(found, line => line.Contains("Bad.cs") && line.Contains("FontSize"));
        Assert.Contains(found, line => line.Contains("Slow.cs") && line.Contains("FromMilliseconds"));
    }

    // ---- integration: the real tree must obey the convention ----

    [Fact]
    public void DesignFiles_DeclareNoLiteralsOutsideTheirOwners()
    {
        string root = RepositoryConventionsTests.FindRepoRoot();
        var files = Directory
            .EnumerateFiles(Path.Combine(root, ScanRoot.Replace('/', Path.DirectorySeparatorChar)),
                "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .Select(path => (
                Path: Path.GetRelativePath(root, path).Replace('\\', '/'),
                Text: File.ReadAllText(path)))
            .ToList();

        Assert.NotEmpty(files);
        Assert.Empty(FindViolations(files));
    }

    /// <summary>The resource root is a merge list, in the documented order.</summary>
    [Fact]
    public void AppResourceRoot_MergesTheFourDesignDictionariesInOrder()
    {
        string root = RepositoryConventionsTests.FindRepoRoot();
        string app = File.ReadAllText(Path.Combine(root, "src", "ExplorerTypeSearch", "App.xaml"));

        var sources = Regex.Matches(app, @"<ResourceDictionary\s+Source=""([^""]+)""")
            .Select(m => m.Groups[1].Value.Replace('\\', '/'))
            .ToList();

        Assert.Equal(
            new[]
            {
                "UI/Design/Tokens.xaml",
                "UI/Design/Base.xaml",
                "UI/Design/Controls.xaml",
                "UI/Design/Surfaces.xaml",
            },
            sources);

        // No token or style may live directly in the merge root.
        Assert.DoesNotContain("x:Key=", app);
    }
}
