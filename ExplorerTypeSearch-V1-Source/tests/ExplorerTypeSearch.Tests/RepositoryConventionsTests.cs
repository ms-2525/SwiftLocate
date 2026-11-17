using System.Text.RegularExpressions;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Executable repository conventions (the ledger's Enforcement map):
/// boundary rules that were previously "review only" now fail a test when
/// broken, and the AI_LEDGER's named paths and required sections must stay
/// real. The pure checkers are unit-tested with synthetic violations so a
/// broken checker cannot pass silently; the integration tests then run them
/// over the real tree. No product code is loaded, no desktop is touched.
/// </summary>
public sealed class RepositoryConventionsTests
{
    // ---- pure checkers (each has a synthetic fail-first test below) ----

    /// <summary>Services/ may not use UI types; the composition root and UI may.</summary>
    private static IReadOnlyList<string> FindServicesUsingUi(
        IEnumerable<(string Path, string Text)> files) =>
        files.Where(f => f.Path.Contains("/Services/", StringComparison.Ordinal)
                      && f.Text.Contains("ExplorerTypeSearch.UI", StringComparison.Ordinal))
             .Select(f => f.Path)
             .ToList();

    /// <summary>UI/ may not call Everything's P/Invoke surface.</summary>
    private static IReadOnlyList<string> FindUiUsingEverythingInterop(
        IEnumerable<(string Path, string Text)> files) =>
        files.Where(f => f.Path.Contains("/UI/", StringComparison.Ordinal)
                      && f.Text.Contains("Everything_", StringComparison.Ordinal))
             .Select(f => f.Path)
             .ToList();

    /// <summary>
    /// Only the two Everything64 owners declare an Everything64 DllImport
    /// (a mere mention in a comment, like StartupShortcutService's, is fine).
    /// </summary>
    private static IReadOnlyList<string> FindForeignEverythingDllImports(
        IEnumerable<(string Path, string Text)> files, IReadOnlySet<string> owners) =>
        files.Where(f => f.Text.Contains("[DllImport", StringComparison.Ordinal)
                      && f.Text.Contains("Everything64.dll", StringComparison.Ordinal)
                      && !owners.Contains(f.Path))
             .Select(f => f.Path)
             .ToList();

    private static HashSet<string> EverythingDllOwners() => new(StringComparer.OrdinalIgnoreCase)
    {
        "src/ExplorerTypeSearch/Services/EverythingSearchService.cs",
        "src/ExplorerTypeSearch/Services/EverythingHostService.cs",
    };

    /// <summary>
    /// Every path-shaped backtick token in the ledger must resolve — the
    /// same rule the skill states: "a path the ledger names does not
    /// exist" must fail a check. Tokens without a folder prefix or without
    /// a file extension (for example `Everything64.dll`) are not paths; a
    /// glob family (`Services/Subfolder*.cs`) must match at least one file.
    /// </summary>
    internal static IReadOnlyList<string> FindMissingLedgerPaths(string repoRoot, string ledgerText)
    {
        var missing = new List<string>();
        foreach (Match match in Regex.Matches(ledgerText, "`([^`]+)`"))
        {
            string token = match.Groups[1].Value.Replace("(.cs)", string.Empty);
            foreach (string part in token.Split(',', ';'))
            {
                string candidate = part.Trim();
                if (!Regex.IsMatch(candidate, @"\.(cs|xaml|ps1|md|json)$"))
                    continue;
                string? relative = null;
                if (Regex.IsMatch(candidate, "^(Services|UI|Interop)/"))
                    relative = "src/ExplorerTypeSearch/" + candidate;
                else if (Regex.IsMatch(candidate, "^(tests|scripts|docs)/") || candidate.StartsWith("src/", StringComparison.Ordinal))
                    relative = candidate;
                if (relative is null)
                    continue;
                string full = Path.Combine(repoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                bool exists;
                if (relative.IndexOfAny(new[] { '*', '?' }) >= 0)
                {
                    string directory = Path.GetDirectoryName(full) ?? repoRoot;
                    string pattern = Path.GetFileName(full);
                    exists = Directory.Exists(directory)
                        && Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly).Any();
                }
                else
                {
                    exists = File.Exists(full);
                }
                if (!exists && !missing.Contains(candidate))
                    missing.Add(candidate);
            }
        }
        return missing;
    }

    /// <summary>The section contract the ledger must keep (skill Phase 7).</summary>
    private static readonly string[] RequiredLedgerSections =
    {
        "## Stack",
        "## Architecture",
        "## One home for every step",
        "## Shared/Reusable modules",
        "## Rule map",
        "## Gold-standard examples",
        "## Do not build on",
        "## Data",
        "## State ownership",
        "## Known conventions",
        "## Traps",
        "## Enforcement map",
        "## Active tech debt",
        "## Last verified:",
    };

    internal static IReadOnlyList<string> FindMissingLedgerSections(string ledgerText)
    {
        var present = ledgerText
            .Split('\n')
            .Select(line => line.TrimEnd('\r').Trim())
            .ToList();
        return RequiredLedgerSections
            .Where(section => !present.Any(line => line.StartsWith(section, StringComparison.Ordinal)))
            .ToList();
    }

    /// <summary>
    /// The settings-write rule (a factory-default section must leave the file
    /// byte-identical) has ONE owner: `SettingsJson.Append`. A new
    /// `MergeSavedJson` that hand-rolls the splice is a silent-failure fork —
    /// it compiles, it usually works, and it drifts. This fails the gate
    /// instead.
    /// </summary>
    private static IReadOnlyList<string> FindHandRolledSettingsSplices(
        IEnumerable<(string Path, string Text)> files) =>
        files.Where(f => f.Path.EndsWith("SettingsJson.cs", StringComparison.OrdinalIgnoreCase) == false
                      // Variable-name agnostic: the second shape once lived in
                      // SearchSettings.Save under the name "json", invisible
                      // to the old settingsJson-literal match.
                      && (f.Text.Contains("[^1] != '}'", StringComparison.Ordinal)
                          || (f.Text.Contains(".AsSpan(0, ", StringComparison.Ordinal)
                              && f.Text.Contains("Length - 1)", StringComparison.Ordinal))))
             .Select(f => f.Path)
             .ToList();

    // ---- synthetic inputs: prove each checker can catch a violation ----

    [Fact]
    public void SettingsSpliceChecker_FlagsAHandRolledCopy_AndPassesTheOwner()
    {
        var files = new (string Path, string Text)[]
        {
            ("src/ExplorerTypeSearch/Services/SettingsJson.cs",
                "return string.Concat(settingsJson[..^1], value);"),
            ("src/ExplorerTypeSearch/Services/Bad.cs",
                "if (string.IsNullOrEmpty(settingsJson) || settingsJson[^1] != '}') return settingsJson;"),
            ("src/ExplorerTypeSearch/Services/Renamed.cs",
                "json = string.Concat(json.AsSpan(0, json.Length - 1), \",\" + key + \":\" + value + \"}\");"),
        };
        Assert.Equal(
            new[] { "src/ExplorerTypeSearch/Services/Bad.cs", "src/ExplorerTypeSearch/Services/Renamed.cs" },
            FindHandRolledSettingsSplices(files));
    }

    [Fact]
    public void SettingsSplices_LiveOnlyInTheirOneOwner() =>
        Assert.Empty(FindHandRolledSettingsSplices(ReadSources(FindRepoRoot())));

    [Fact]
    public void ServicesUiChecker_FlagsAViolatingFile_AndPassesACleanOne()
    {
        var files = new (string Path, string Text)[]
        {
            ("src/ExplorerTypeSearch/Services/Good.cs", "namespace X; internal sealed class Good { }"),
            ("src/ExplorerTypeSearch/Services/Bad.cs", "using ExplorerTypeSearch.UI; internal sealed class Bad { }"),
        };
        Assert.Equal(new[] { "src/ExplorerTypeSearch/Services/Bad.cs" }, FindServicesUsingUi(files));
    }

    [Fact]
    public void UiInteropChecker_FlagsAViolatingFile_AndPassesACleanOne()
    {
        var files = new (string Path, string Text)[]
        {
            ("src/ExplorerTypeSearch/UI/Good.xaml.cs", "internal sealed class Good { }"),
            ("src/ExplorerTypeSearch/UI/Bad.xaml.cs", "Native.Everything_SetSearchW(\"x\");"),
        };
        Assert.Equal(new[] { "src/ExplorerTypeSearch/UI/Bad.xaml.cs" }, FindUiUsingEverythingInterop(files));
    }

    [Fact]
    public void EverythingDllChecker_FlagsAForeignImport_ButAllowsAMereMention()
    {
        var files = new (string Path, string Text)[]
        {
            ("src/ExplorerTypeSearch/Services/EverythingSearchService.cs", "[DllImport(Dll)] const string Dll = \"Everything64.dll\";"),
            ("src/ExplorerTypeSearch/Services/MentionOnly.cs", "/// <c>Everything64.dll</c> next to the binary."),
            ("src/ExplorerTypeSearch/Services/Foreign.cs", "[DllImport(\"Everything64.dll\")] static extern void X();"),
        };
        Assert.Equal(
            new[] { "src/ExplorerTypeSearch/Services/Foreign.cs" },
            FindForeignEverythingDllImports(files, EverythingDllOwners()));
    }

    [Fact]
    public void LedgerPathChecker_FlagsAMissingPath_AndKeepsANonPathTokenQuiet()
    {
        string root = FindRepoRoot();
        var missing = FindMissingLedgerPaths(
            root,
            "see `Services/NoSuchFile.cs` and `Everything64.dll` and `UI/SearchPopup.xaml(.cs)` and `Services/NoSuch*.cs`");
        Assert.Equal(new[] { "Services/NoSuchFile.cs", "Services/NoSuch*.cs" }, missing);
    }

    // ---- integration: the real tree must satisfy every convention ----

    [Fact]
    public void Services_DoNotUseTheUiNamespace() =>
        Assert.Empty(FindServicesUsingUi(ReadSources(FindRepoRoot())));

    [Fact]
    public void Ui_DoesNotCallEverythingInterop() =>
        Assert.Empty(FindUiUsingEverythingInterop(ReadSources(FindRepoRoot())));

    [Fact]
    public void EverythingDllImport_LivesOnlyInItsTwoOwnerFiles() =>
        Assert.Empty(FindForeignEverythingDllImports(ReadSources(FindRepoRoot()), EverythingDllOwners()));

    [Fact]
    public void Ledger_NamesOnlyExistingPaths()
    {
        string root = FindRepoRoot();
        string ledger = File.ReadAllText(Path.Combine(root, "AI_LEDGER.md"));
        Assert.Empty(FindMissingLedgerPaths(root, ledger));
    }

    [Fact]
    public void Ledger_HasEveryRequiredSection()
    {
        string root = FindRepoRoot();
        string ledger = File.ReadAllText(Path.Combine(root, "AI_LEDGER.md"));
        Assert.Empty(FindMissingLedgerSections(ledger));
    }

    // ---- helpers ----

    /// <summary>
    /// Project root = the folder holding the solution and the ledger
    /// (the test binary sits several levels below it).
    /// </summary>
    internal static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 12 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ExplorerTypeSearch.sln"))
                && File.Exists(Path.Combine(dir.FullName, "AI_LEDGER.md")))
                return dir.FullName;
        }
        throw new InvalidOperationException(
            "Project root (ExplorerTypeSearch.sln + AI_LEDGER.md) not found above " + AppContext.BaseDirectory);
    }

    private static IEnumerable<(string Path, string Text)> ReadSources(string repoRoot)
    {
        string src = Path.Combine(repoRoot, "src");
        foreach (string full in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            if (full.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase)
                || full.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase))
                continue;
            string relative = Path.GetRelativePath(repoRoot, full).Replace('\\', '/');
            yield return (relative, File.ReadAllText(full));
        }
    }
}
