using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Snippet store contract (docs/Snippets-Logic.md rules 7, 8, 9 and the page
/// rules): exact refusal sentences, the 200-snippet cap, in-place edit, and
/// reorder boundaries.
/// </summary>
public sealed class SnippetStoreTests
{
    [Fact]
    public void Add_ValidSnippet_StartsUnpaused()
    {
        var store = new SnippetStore();

        Assert.Equal(SnippetStore.SaveResult.Added, store.TryAdd("@gm@", "gmail.com"));

        SnippetItem item = Assert.Single(store.Items);
        Assert.Equal("@gm@", item.Trigger);
        Assert.Equal("gmail.com", item.Text);
        Assert.True(item.Enabled);
    }

    [Fact]
    public void Add_DuplicateIgnoringCase_IsRefusedWithTheExactSentence()
    {
        var store = new SnippetStore();
        store.TryAdd("@gm@", "gmail.com");

        SnippetStore.SaveResult result = store.TryAdd("@GM@", "other");

        Assert.Equal(SnippetStore.SaveResult.Duplicate, result);
        Assert.Equal("That trigger is already used.", SnippetStore.Message(result));
        Assert.Single(store.Items);
    }

    [Fact]
    public void Add_BlankTrigger_IsRefused()
    {
        var store = new SnippetStore();

        SnippetStore.SaveResult result = store.TryAdd("   ", "x");

        Assert.Equal(SnippetStore.SaveResult.EmptyTrigger, result);
        Assert.Equal("Type a trigger first.", SnippetStore.Message(result));
    }

    [Fact]
    public void Add_TriggerWithSpace_IsRefused()
    {
        var store = new SnippetStore();

        SnippetStore.SaveResult result = store.TryAdd("gm ail", "x");

        Assert.Equal(SnippetStore.SaveResult.TriggerHasSpaces, result);
        Assert.Equal("A trigger cannot contain spaces.", SnippetStore.Message(result));
    }

    [Fact]
    public void Add_TooLongTriggerAndText_AreRefused()
    {
        var store = new SnippetStore();

        Assert.Equal(
            SnippetStore.SaveResult.TriggerTooLong,
            store.TryAdd(new string('a', SnippetStore.MaxTriggerLength + 1), "x"));
        Assert.Equal(
            "Keep the trigger to 32 characters or fewer.",
            SnippetStore.Message(SnippetStore.SaveResult.TriggerTooLong));

        Assert.Equal(
            SnippetStore.SaveResult.TextTooLong,
            store.TryAdd("aa", new string('x', SnippetStore.MaxTextLength + 1)));
        Assert.Equal(
            "Keep the expansion to 4000 characters or fewer.",
            SnippetStore.Message(SnippetStore.SaveResult.TextTooLong));
    }

    [Fact]
    public void Add_AtTheCap_IsRefused()
    {
        var store = new SnippetStore();
        for (int i = 0; i < SnippetStore.MaxItems; i++)
            store.TryAdd("t" + i, "x");

        SnippetStore.SaveResult result = store.TryAdd("overflow", "x");

        Assert.Equal(SnippetStore.SaveResult.LimitReached, result);
        Assert.Equal("200 snippets is the limit.", SnippetStore.Message(result));
        Assert.Equal(SnippetStore.MaxItems, store.Count);
    }

    [Fact]
    public void Add_BoundaryLengths_AreAccepted()
    {
        // docs/Snippets-Logic.md Section 2 Path 3: one character is a trigger,
        // 32 characters still fit, and a 4000-character expansion is typed in
        // full. The refusal tests above pin Max+1; these pin Max itself.
        var store = new SnippetStore();

        Assert.Equal(SnippetStore.SaveResult.Added, store.TryAdd("@", "at"));
        Assert.Equal(
            SnippetStore.SaveResult.Added,
            store.TryAdd(new string('a', SnippetStore.MaxTriggerLength), "x"));
        Assert.Equal(
            SnippetStore.SaveResult.Added,
            store.TryAdd("big", new string('x', SnippetStore.MaxTextLength)));
    }

    [Fact]
    public void FrozenLimits_AreTheLiterals32_4000_200()
    {
        // The owner-approved numbers, written as literals: a regression to
        // 31/3999/199 (or one more) must fail even if the production constant
        // moves with it.
        var store = new SnippetStore();

        Assert.Equal(
            SnippetStore.SaveResult.Added,
            store.TryAdd(new string('a', 32), new string('x', 4000)));
        Assert.Equal(
            SnippetStore.SaveResult.TriggerTooLong,
            store.TryAdd(new string('b', 33), "x"));
        Assert.Equal(
            SnippetStore.SaveResult.TextTooLong,
            store.TryAdd("c", new string('x', 4001)));

        var capped = new SnippetStore();
        for (int i = 0; i < 200; i++)
            Assert.Equal(SnippetStore.SaveResult.Added, capped.TryAdd("t" + i, "x"));
        Assert.Equal(200, capped.Count);
        Assert.Equal(SnippetStore.SaveResult.LimitReached, capped.TryAdd("overflow", "x"));
    }

    [Fact]
    public void Update_KeepsOrderAndPauseState_AndAllowsItsOwnTrigger()
    {
        var store = new SnippetStore();
        store.TryAdd("@gm@", "gmail.com");
        store.TryAdd("sig", "Best regards,");
        store.Toggle("@gm@");

        SnippetStore.SaveResult result = store.TryUpdate("@gm@", "@gm@", "Gmail");

        Assert.Equal(SnippetStore.SaveResult.Updated, result);
        Assert.Equal("@gm@", store.Items[0].Trigger);
        Assert.Equal("Gmail", store.Items[0].Text);
        Assert.False(store.Items[0].Enabled);
        Assert.Equal("sig", store.Items[1].Trigger);
    }

    [Fact]
    public void Update_ToAnotherSnippetsTrigger_IsADuplicate()
    {
        var store = new SnippetStore();
        store.TryAdd("@gm@", "gmail.com");
        store.TryAdd("sig", "Best regards,");

        SnippetStore.SaveResult result = store.TryUpdate("sig", "@GM@", "x");

        Assert.Equal(SnippetStore.SaveResult.Duplicate, result);
        Assert.Equal("sig", store.Items[1].Trigger);
    }

    [Fact]
    public void Update_MissingSnippet_IsNotFound()
    {
        var store = new SnippetStore();

        Assert.Equal(
            SnippetStore.SaveResult.NotFound,
            store.TryUpdate("gone", "new", "x"));
    }

    [Fact]
    public void MoveUpAndDown_StopAtTheEnds()
    {
        var store = new SnippetStore();
        store.TryAdd("one", "1");
        store.TryAdd("two", "2");
        store.TryAdd("three", "3");

        Assert.True(store.MoveUp("three"));
        Assert.Equal("three", store.Items[1].Trigger);

        Assert.True(store.MoveUp("three"));
        Assert.Equal("three", store.Items[0].Trigger);
        Assert.False(store.MoveUp("three"));

        Assert.True(store.MoveDown("three"));
        Assert.Equal("three", store.Items[1].Trigger);
        Assert.True(store.MoveDown("three"));
        Assert.Equal("three", store.Items[2].Trigger);
        Assert.False(store.MoveDown("three"));
    }

    [Fact]
    public void MoveUpAndDown_SkipTheOtherGroup_AndStopAtTheirOwnEdges()
    {
        // The page draws ON and PAUSED as two groups, so a move only ever
        // swaps with a snippet in the same group (owner decision 2026-11-19).
        var store = new SnippetStore();
        store.TryAdd("a-on", "1");
        store.TryAdd("b-paused", "2");
        store.TryAdd("c-on", "3");
        store.TryAdd("d-on", "4");
        store.Toggle("b-paused");

        // a-on moves past the paused row in stored order, not off the page.
        Assert.True(store.MoveDown("a-on"));
        Assert.Equal("c-on", store.Items[0].Trigger);
        Assert.Equal("a-on", store.Items[2].Trigger);

        // The paused row is alone in its group: neither arrow moves it.
        Assert.False(store.MoveUp("b-paused"));
        Assert.False(store.MoveDown("b-paused"));

        // A group's outer edges are dead, its inner edges are live.
        Assert.False(store.MoveUp("c-on"));
        Assert.False(store.MoveDown("d-on"));
        Assert.True(store.MoveUp("d-on"));
        Assert.Equal("d-on", store.Items[2].Trigger);
    }

    [Fact]
    public void ToggleAndRemove_WorkByTriggerIgnoringCase()
    {
        var store = new SnippetStore();
        store.TryAdd("@gm@", "gmail.com");

        Assert.True(store.Toggle("@GM@"));
        Assert.False(store.Items[0].Enabled);
        Assert.True(store.Remove("@Gm@"));

        Assert.Empty(store.Items);
        Assert.False(store.Toggle("@gm@"));
        Assert.False(store.Remove("@gm@"));
    }

    [Fact]
    public void Load_SanitizesSavedEntries()
    {
        var store = new SnippetStore(
        [
            new SnippetItem("  @gm@  ", "gmail.com", true),
            new SnippetItem("@GM@", "duplicate", true),
            new SnippetItem("   ", "empty", true),
            new SnippetItem("gm ail", "space", true),
            new SnippetItem("sig", null!, true),
        ]);

        Assert.Equal(2, store.Count);
        Assert.Equal("@gm@", store.Items[0].Trigger);
        Assert.Equal("sig", store.Items[1].Trigger);
        Assert.Equal(string.Empty, store.Items[1].Text);
    }

    [Fact]
    public void EndsMidWord_OnlyForLetterOrDigitEndings()
    {
        Assert.True(SnippetStore.EndsMidWord("sig"));
        Assert.True(SnippetStore.EndsMidWord("a1"));
        Assert.False(SnippetStore.EndsMidWord("@gm@"));
        Assert.False(SnippetStore.EndsMidWord(";"));
        Assert.False(SnippetStore.EndsMidWord(""));
    }
}
