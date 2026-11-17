using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Injection-plan contract (docs/Snippets-Logic.md rules 4 and 11): one
/// Backspace per typed trigger character, then Unicode events, with line
/// breaks as Enter and tabs as Tab. The plan is pure; tests never call
/// SendInput.
/// </summary>
public sealed class SnippetInjectorTests
{
    private const ushort VkBack = 0x08;
    private const ushort VkTab = 0x09;
    private const ushort VkReturn = 0x0D;

    [Fact]
    public void GmailTrigger_IsFourBackspacesThenTheExpansion()
    {
        IReadOnlyList<SnippetInjector.InjectionKey> plan =
            SnippetInjector.BuildPlan("@gm@", "gmail.com");

        Assert.Equal(8 + (9 * 2), plan.Count);
        Assert.Equal(new SnippetInjector.InjectionKey(VkBack, 0, 0), plan[0]);
        Assert.Equal(new SnippetInjector.InjectionKey(VkBack, 0, SnippetInjector.KeyUp), plan[1]);
        Assert.Equal(
            new SnippetInjector.InjectionKey(0, 'g', SnippetInjector.Unicode),
            plan[8]);
        Assert.Equal(
            new SnippetInjector.InjectionKey(0, 'g', SnippetInjector.Unicode | SnippetInjector.KeyUp),
            plan[9]);
    }

    [Fact]
    public void LineBreakBecomesEnter_AndTabBecomesTab()
    {
        IReadOnlyList<SnippetInjector.InjectionKey> plan =
            SnippetInjector.BuildPlan("xx", "a\r\nb\tc");

        Assert.Equal(4 + (5 * 2), plan.Count);
        Assert.Equal(new SnippetInjector.InjectionKey(0, 'a', SnippetInjector.Unicode), plan[4]);
        Assert.Equal(new SnippetInjector.InjectionKey(VkReturn, 0, 0), plan[6]);
        Assert.Equal(new SnippetInjector.InjectionKey(VkReturn, 0, SnippetInjector.KeyUp), plan[7]);
        Assert.Equal(new SnippetInjector.InjectionKey(VkTab, 0, 0), plan[10]);
    }

    [Fact]
    public void EmptyExpansion_DeletesOnlyTheTrigger()
    {
        IReadOnlyList<SnippetInjector.InjectionKey> plan =
            SnippetInjector.BuildPlan("@gm@", "");

        Assert.Equal(8, plan.Count);
        Assert.All(plan, key => Assert.Equal(VkBack, key.VirtualKey));
    }

    [Fact]
    public void FullLengthExpansion_IsTypedInFull()
    {
        // docs/Snippets-Logic.md Section 2 Path 3: a 4000-character expansion
        // is typed in full — one Backspace per trigger character, then two
        // events per expansion character.
        string text = new string('x', SnippetStore.MaxTextLength);
        IReadOnlyList<SnippetInjector.InjectionKey> plan =
            SnippetInjector.BuildPlan("@", text);

        Assert.Equal(2 + (SnippetStore.MaxTextLength * 2), plan.Count);
    }

    [Fact]
    public void Emoji_IsOneBackspace_AndTwoUnicodeCodeUnits()
    {
        IReadOnlyList<SnippetInjector.InjectionKey> plan =
            SnippetInjector.BuildPlan("😀", "x");

        Assert.Equal(2 + (1 * 2), plan.Count);

        IReadOnlyList<SnippetInjector.InjectionKey> emoji =
            SnippetInjector.BuildPlan("x", "😀");

        Assert.Equal(2 + (2 * 2), emoji.Count);
    }

    [Fact]
    public void OtherControlCharacters_AreSkipped()
    {
        IReadOnlyList<SnippetInjector.InjectionKey> plan =
            SnippetInjector.BuildPlan("", "a\u0001b");

        Assert.Equal(4, plan.Count);
        Assert.Equal('a', plan[0].ScanCode);
        Assert.Equal('b', plan[2].ScanCode);
    }
}
