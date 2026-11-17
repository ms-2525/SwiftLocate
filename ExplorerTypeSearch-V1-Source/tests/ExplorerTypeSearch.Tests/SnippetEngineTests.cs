using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Snippet engine contract (docs/Snippets-Logic.md Section 6): the literal
/// walkthrough rows for a normal expansion, Backspace rebuild, empty
/// expansion, self-overlap, paused snippets, and the post-expansion cooldown.
/// </summary>
public sealed class SnippetEngineTests
{
    private static SnippetEngine Engine(params SnippetItem[] items)
    {
        var engine = new SnippetEngine();
        engine.SetItems(items);
        return engine;
    }

    private static SnippetExpansion? TypeAll(SnippetEngine engine, string text)
    {
        SnippetExpansion? fired = null;
        foreach (char c in text)
        {
            SnippetExpansion? step = engine.Type(c);
            if (step is not null)
                fired = step;
        }
        return fired;
    }

    [Fact]
    public void TypesGmailTrigger_ExpandsOnce()
    {
        SnippetEngine engine = Engine(new SnippetItem("@gm@", "gmail.com", true));

        SnippetExpansion? fired = TypeAll(engine, "@gm@");

        Assert.NotNull(fired);
        Assert.Equal("@gm@", fired!.Value.Trigger);
        Assert.Equal("gmail.com", fired.Value.Text);
        Assert.Equal(0, engine.BufferLength);
    }

    [Fact]
    public void BackspaceRebuild_StillFires()
    {
        SnippetEngine engine = Engine(new SnippetItem("@gm@", "gmail.com", true));

        Assert.Null(TypeAll(engine, "@gmxx"));
        engine.Backspace();
        engine.Backspace();
        SnippetExpansion? fired = engine.Type('@');

        Assert.NotNull(fired);
        Assert.Equal("gmail.com", fired!.Value.Text);
    }

    [Fact]
    public void SingleCharacterTrigger_FiresOnTheFirstKey()
    {
        // docs/Snippets-Logic.md Section 2 Path 3: a one-character trigger
        // fires the moment it is typed.
        SnippetEngine engine = Engine(new SnippetItem("@", "at", true));

        SnippetExpansion? fired = engine.Type('@');

        Assert.NotNull(fired);
        Assert.Equal("@", fired!.Value.Trigger);
        Assert.Equal("at", fired.Value.Text);
    }

    [Fact]
    public void FullLengthTrigger_FiresOnTheLastCharacter()
    {
        // 32 characters still fit (MaxTriggerLength itself), so the full
        // match fires exactly once, on the last character.
        string trigger = new string('a', SnippetStore.MaxTriggerLength);
        SnippetEngine engine = Engine(new SnippetItem(trigger, "x", true));

        SnippetExpansion? fired = TypeAll(engine, trigger);

        Assert.NotNull(fired);
        Assert.Equal(trigger, fired!.Value.Trigger);
    }

    [Fact]
    public void MultiLineExpansion_IsReturnedVerbatim()
    {
        SnippetEngine engine = Engine(new SnippetItem("sig", "Best regards,\nMayan", true));

        SnippetExpansion? fired = TypeAll(engine, "sig");

        Assert.NotNull(fired);
        Assert.Equal("Best regards,\nMayan", fired!.Value.Text);
    }

    [Fact]
    public void Row3_TypingSignature_ExpandsOnTheG_AndNeverAgain()
    {
        // docs/Snippets-Logic.md Section 6 row 3: the letter trigger fires on
        // the 'g' (Bucket 2 — warned, never blocked), so continuing to type
        // "signature" yields the expansion plus "nature", and exactly ONE
        // expansion is produced.
        SnippetEngine engine = Engine(new SnippetItem("sig", "Best regards,", true));

        var fired = new List<SnippetExpansion>();
        foreach (char c in "signature")
        {
            SnippetExpansion? step = engine.Type(c);
            if (step is not null)
                fired.Add(step.Value);
        }

        Assert.Single(fired);
        Assert.Equal("sig", fired[0].Trigger);
        Assert.Equal("Best regards,", fired[0].Text);
    }

    [Fact]
    public void Row15_ClearingTheBuffer_LeavesNoTailToMatch()
    {
        // docs/Snippets-Logic.md Section 6 row 15: a modifier-held keystroke
        // clears the tail (the host calls Clear() for Ctrl/Alt/Win), so the
        // trigger typed before it can never fire, and nothing fires after.
        SnippetEngine engine = Engine(new SnippetItem("@gm@", "gmail.com", true));

        Assert.Null(TypeAll(engine, "@gm"));
        engine.Clear();               // the host's modifier-held / context-change path
        SnippetExpansion? fired = engine.Type('@');

        Assert.Null(fired);
        Assert.Equal(1, engine.BufferLength);
    }

    [Fact]
    public void EmptyExpansion_IsAllowed()
    {
        SnippetEngine engine = Engine(new SnippetItem("zz", "", true));

        SnippetExpansion? fired = TypeAll(engine, "zz");

        Assert.NotNull(fired);
        Assert.Equal(string.Empty, fired!.Value.Text);
    }

    [Fact]
    public void SelfOverlappingExpansion_FiresOnce()
    {
        SnippetEngine engine = Engine(new SnippetItem("aa", "aaa", true));

        SnippetExpansion? fired = TypeAll(engine, "aa");

        Assert.NotNull(fired);
        Assert.Equal("aaa", fired!.Value.Text);
        Assert.Equal(0, engine.BufferLength);
    }

    [Fact]
    public void Cooldown_DropsCharactersRightAfterAnExpansion()
    {
        long now = 1000;
        var engine = new SnippetEngine(() => now);
        engine.SetItems([new SnippetItem("aa", "x", true)]);

        Assert.Null(engine.Type('a'));
        Assert.NotNull(engine.Type('a'));
        Assert.Null(engine.Type('a'));
        Assert.Equal(0, engine.BufferLength);

        now += SnippetEngine.CooldownMs;
        Assert.Null(engine.Type('a'));
        Assert.NotNull(engine.Type('a'));
    }

    [Fact]
    public void PausedAndMissingTriggers_NeverFire()
    {
        SnippetEngine engine = Engine(new SnippetItem("@gm@", "gmail.com", false));

        Assert.Null(TypeAll(engine, "@gm@"));

        engine.SetItems(null);
        Assert.Null(TypeAll(engine, "@gm@"));
    }

    [Fact]
    public void Clear_StopsATriggerSpanningTwoContexts()
    {
        SnippetEngine engine = Engine(new SnippetItem("@gm@", "gmail.com", true));

        TypeAll(engine, "@gm");
        engine.Clear();

        Assert.Null(engine.Type('@'));
    }
}
