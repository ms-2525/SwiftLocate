using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Snippet matching contract (docs/Snippets-Logic.md rules 2, 7, 9): exact
/// case-sensitive tail match, paused snippets never fire, and the longest
/// trigger wins. Literal expectations from Section 6 of the logic sheet.
/// </summary>
public sealed class SnippetMatcherTests
{
    private static readonly SnippetItem Gmail = new("@gm@", "gmail.com", true);

    [Fact]
    public void ExactTail_Fires()
    {
        SnippetItem? match = SnippetMatcher.Match("@gm@".AsSpan(), [Gmail]);

        Assert.NotNull(match);
        Assert.Equal("@gm@", match!.Trigger);
        Assert.Equal("gmail.com", match.Text);
    }

    [Fact]
    public void CaseDifference_DoesNotFire()
    {
        Assert.Null(SnippetMatcher.Match("@GM@".AsSpan(), [Gmail]));
    }

    [Fact]
    public void PausedSnippet_DoesNotFire()
    {
        SnippetItem paused = Gmail with { Enabled = false };
        Assert.Null(SnippetMatcher.Match("@gm@".AsSpan(), [paused]));
    }

    [Fact]
    public void LongestTriggerWins()
    {
        SnippetItem shortTrigger = new("@", "AT", true);
        SnippetItem longTrigger = new("gm@", "gmail.com", true);

        SnippetItem? match = SnippetMatcher.Match("gm@".AsSpan(), [shortTrigger, longTrigger]);

        Assert.NotNull(match);
        Assert.Equal("gm@", match!.Trigger);
        Assert.Equal("gmail.com", match.Text);
    }

    [Fact]
    public void PartialTail_DoesNotFire()
    {
        Assert.Null(SnippetMatcher.Match("@gm".AsSpan(), [Gmail]));
    }

    [Fact]
    public void EmptyInput_NeverFires()
    {
        Assert.Null(SnippetMatcher.Match(ReadOnlySpan<char>.Empty, [Gmail]));
        Assert.Null(SnippetMatcher.Match("@gm@".AsSpan(), null));
        Assert.Null(SnippetMatcher.Match("@gm@".AsSpan(), Array.Empty<SnippetItem>()));
    }
}
