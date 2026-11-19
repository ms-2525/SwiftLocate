using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Snippets-page controller contract (docs/Snippets-Logic.md § 7 and the
/// exact refusal sentences in rules 7–8): open, add, edit, pause, reorder,
/// delete, the master switch, and one persist per change.
/// </summary>
public sealed class SnippetsControllerTests
{
    private sealed class FakeView : ISnippetView
    {
        public bool IsVisible { get; private set; }
        public int Shows;
        public int Hides;
        public int Focuses;
        public readonly List<SnippetPageState> States = new();
        public readonly List<(string Trigger, string Text)> Drafts = new();

        public void ShowAt(double left, double top, double width, double height, double monitorScale)
        {
            Shows++;
            IsVisible = true;
        }

        public void Hide()
        {
            Hides++;
            IsVisible = false;
        }

        public void Render(SnippetPageState state) => States.Add(state);

        public void SetDraft(string trigger, string text) => Drafts.Add((trigger, text));

        public void FocusTrigger() => Focuses++;

        public SnippetPageState Last => States[^1];

        public event Action<string, string>? Submitted;
        public event EventHandler? AddRequested;
        public event EventHandler? EditCancelled;
        public event Action<string>? EditRequested;
        public event Action<string>? RemoveRequested;
        public event Action<string>? MoveUpRequested;
        public event Action<string>? MoveDownRequested;
        public event Action<string>? ToggleRequested;
        public event Action<bool>? EnabledChanged;
        public event EventHandler? DismissRequested;

        public void RaiseSubmitted(string trigger, string text) => Submitted?.Invoke(trigger, text);
        public void RaiseAdd() => AddRequested?.Invoke(this, EventArgs.Empty);
        public void RaiseEdit(string trigger) => EditRequested?.Invoke(trigger);
        public void RaiseCancel() => EditCancelled?.Invoke(this, EventArgs.Empty);
        public void RaiseRemove(string trigger) => RemoveRequested?.Invoke(trigger);
        public void RaiseMoveUp(string trigger) => MoveUpRequested?.Invoke(trigger);
        public void RaiseMoveDown(string trigger) => MoveDownRequested?.Invoke(trigger);
        public void RaiseToggle(string trigger) => ToggleRequested?.Invoke(trigger);
        public void RaiseEnabled(bool enabled) => EnabledChanged?.Invoke(enabled);
        public void RaiseDismiss() => DismissRequested?.Invoke(this, EventArgs.Empty);
    }

    private sealed class FakeExpander : ISnippetExpander
    {
        public int Starts;
        public int Disposed;
        public int ExternalClicks;
        public bool? Enabled;
        public IReadOnlyList<SnippetItem>? Items;

        public void Start() => Starts++;
        public void SetEnabled(bool enabled) => Enabled = enabled;
        public void SetSnippets(IReadOnlyList<SnippetItem>? items) => Items = items;
        public void NotifyExternalClick() => ExternalClicks++;
        public void Dispose() => Disposed++;
    }

    private sealed class Ctx
    {
        public SnippetsController Controller = null!;
        public FakeView View = null!;
        public FakeExpander Expander = null!;
        public SnippetSettings Settings = null!;
        public int[] Writes = new int[1];

        public SnippetItem[] SavedItems => Settings.Items.ToArray();
    }

    private static Ctx Build(params SnippetItem[] seed) => Build(null, seed);

    private static Ctx Build(Func<string, bool>? triggerReserved, params SnippetItem[] seed)
    {
        var ctx = new Ctx();
        ctx.View = new FakeView();
        ctx.Expander = new FakeExpander();
        ctx.Settings = new SnippetSettings();
        ctx.Controller = new SnippetsController(
            () => ctx.View,
            () => new GlobalSearchPlacement(0, 0, 1920, 1080, 1.0),
            new SnippetStore(seed),
            ctx.Settings,
            ctx.Expander,
            () => ctx.Writes[0]++,
            triggerReserved);
        return ctx;
    }

    [Fact]
    public void Open_ShowsThePageAndClearsTheForm()
    {
        Ctx ctx = Build();

        ctx.Controller.Open();

        Assert.Equal(1, ctx.View.Shows);
        Assert.Equal(string.Empty, ctx.View.Drafts[^1].Trigger);
        Assert.Equal(string.Empty, ctx.View.Drafts[^1].Text);
        Assert.False(ctx.View.Last.Enabled);
        Assert.False(ctx.View.Last.AddFormOpen);
        Assert.Empty(ctx.View.Last.Items);
    }

    /// <summary>
    /// One size for both pages (owner request 2026-11-19): the Snippets page
    /// is Global Search's size, read from the same constants so a later resize
    /// of one can never leave the other behind.
    /// </summary>
    [Fact]
    public void PageSize_IsGlobalSearchsSize()
    {
        Assert.Equal(GlobalSearchController.BaseWidth, SnippetsController.BaseWidth);
        Assert.Equal(GlobalSearchController.BaseHeight, SnippetsController.BaseHeight);
    }

    [Fact]
    public void BeginAdd_OpensTheFormAndFocusesTheTrigger()
    {
        Ctx ctx = Build();
        ctx.Controller.Open();

        ctx.View.RaiseAdd();

        Assert.True(ctx.View.Last.AddFormOpen);
        Assert.Null(ctx.View.Last.EditingTrigger);
        Assert.Equal(1, ctx.View.Focuses);
        Assert.Equal(string.Empty, ctx.View.Drafts[^1].Trigger);
    }

    [Fact]
    public void Add_ValidSnippet_SavesPersistsAndMatchesIt()
    {
        Ctx ctx = Build();
        ctx.Controller.Open();
        ctx.View.RaiseAdd();

        ctx.View.RaiseSubmitted("@gm@", "gmail.com");

        Assert.Equal(1, ctx.Controller.Count);
        Assert.Equal(new SnippetItem("@gm@", "gmail.com", true), ctx.SavedItems[0]);
        Assert.Equal(1, ctx.Writes[0]);
        Assert.Single(ctx.Expander.Items!);
        Assert.Null(ctx.View.Last.Error);
        Assert.Null(ctx.View.Last.Warning);
        Assert.False(ctx.View.Last.AddFormOpen);
        Assert.Equal(string.Empty, ctx.View.Drafts[^1].Trigger);
    }

    [Fact]
    public void Add_LetterTrigger_PaintsTheMidWordWarning()
    {
        Ctx ctx = Build();
        ctx.Controller.Open();

        ctx.View.RaiseSubmitted("sig", "Best regards,");

        Assert.Equal(SnippetStore.MidWordWarning, ctx.View.Last.Warning);
        Assert.Equal(1, ctx.Controller.Count);
    }

    [Fact]
    public void Add_Duplicate_ShowsTheExactSentenceAndKeepsTheForm()
    {
        Ctx ctx = Build(new SnippetItem("@gm@", "gmail.com", true));
        ctx.Controller.Open();
        ctx.View.RaiseAdd();
        int draftsBefore = ctx.View.Drafts.Count;

        ctx.View.RaiseSubmitted("@GM@", "other");

        Assert.Equal("That trigger is already used.", ctx.View.Last.Error);
        Assert.Equal(1, ctx.Controller.Count);
        Assert.Equal(0, ctx.Writes[0]);
        Assert.Equal(draftsBefore, ctx.View.Drafts.Count);
        Assert.True(ctx.View.Last.AddFormOpen);
    }

    [Fact]
    public void Add_AWordAFolderAliasOwns_ShowsTheExactSentenceAndKeepsTheForm()
    {
        // The Alias page and this page refuse the same word (rule 19), each
        // with its own sentence, so the owner always knows which page to fix.
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        Ctx ctx = Build(aliases.Has);
        ctx.Controller.Open();
        ctx.View.RaiseAdd();

        ctx.View.RaiseSubmitted("@od", "OneDrive");

        Assert.Equal(
            "That word is a folder alias — pick a different trigger.",
            ctx.View.Last.Error);
        Assert.Equal(0, ctx.Controller.Count);
        Assert.Equal(0, ctx.Writes[0]);
        Assert.True(ctx.View.Last.AddFormOpen);
    }

    [Fact]
    public void Add_TheSnippetShape_IsStillAllowedWhenAliasesExist()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        Ctx ctx = Build(aliases.Has);
        ctx.Controller.Open();
        ctx.View.RaiseAdd();

        ctx.View.RaiseSubmitted("@gm@", "gmail.com");

        Assert.Null(ctx.View.Last.Error);
        Assert.Equal(1, ctx.Controller.Count);
    }

    [Fact]
    public void PageState_CarriesTheAliasPredicateForTheLiveHint()
    {
        var aliases = new FolderAliases([new FolderAliasEntry("od", @"D:\OneDrive")]);
        Func<string, bool> owner = aliases.Has;
        Ctx ctx = Build(owner);
        ctx.Controller.Open();

        Assert.Same(owner, ctx.View.Last.AliasOwner);

        Ctx plain = Build();
        plain.Controller.Open();
        Assert.Null(plain.View.Last.AliasOwner);
        Assert.Null(plain.View.Last.ListOwner);
    }

    [Fact]
    public void PageState_CarriesTheListPredicateForTheLiveHint()
    {
        var lists = new ListAliases();
        Assert.Equal(ListAliases.AddListResult.Added, lists.TryAddList("myexe"));
        var ctx = new Ctx();
        ctx.View = new FakeView();
        ctx.Expander = new FakeExpander();
        ctx.Settings = new SnippetSettings();
        ctx.Controller = new SnippetsController(
            () => ctx.View,
            () => new GlobalSearchPlacement(0, 0, 1920, 1080, 1.0),
            new SnippetStore([]),
            ctx.Settings,
            ctx.Expander,
            () => ctx.Writes[0]++,
            null,
            lists.Has);
        ctx.Controller.Open();

        Assert.NotNull(ctx.View.Last.ListOwner);
        Assert.True(ctx.View.Last.ListOwner!("@myexe"));
        Assert.False(ctx.View.Last.ListOwner!("@od"));
        Assert.Null(ctx.View.Last.AliasOwner);
    }

    [Fact]
    public void Edit_LoadsTheRowAndSavesInPlace()
    {
        Ctx ctx = Build(
            new SnippetItem("@gm@", "gmail.com", true),
            new SnippetItem("sig", "Best regards,", false));
        ctx.Controller.Open();

        ctx.View.RaiseEdit("sig");

        Assert.Equal("sig", ctx.View.Drafts[^1].Trigger);
        Assert.Equal("Best regards,", ctx.View.Drafts[^1].Text);
        Assert.Equal("sig", ctx.View.Last.EditingTrigger);

        ctx.View.RaiseSubmitted("sig", "Kind regards,");

        Assert.Equal("Kind regards,", ctx.SavedItems[1].Text);
        Assert.Equal("@gm@", ctx.SavedItems[0].Trigger);
        Assert.False(ctx.SavedItems[1].Enabled);
        Assert.Null(ctx.View.Last.EditingTrigger);
        Assert.Null(ctx.View.Last.Error);
    }

    [Fact]
    public void Edit_SavingItsOwnTrigger_IsAllowed()
    {
        Ctx ctx = Build(new SnippetItem("@gm@", "gmail.com", true));
        ctx.Controller.Open();
        ctx.View.RaiseEdit("@gm@");

        ctx.View.RaiseSubmitted("@gm@", "Gmail");

        Assert.Null(ctx.View.Last.Error);
        Assert.Equal("Gmail", ctx.SavedItems[0].Text);
    }

    [Fact]
    public void CancelEdit_ClearsTheFormAndLeavesTheSnippetUntouched()
    {
        Ctx ctx = Build(new SnippetItem("@gm@", "gmail.com", true));
        ctx.Controller.Open();
        ctx.View.RaiseEdit("@gm@");

        ctx.View.RaiseCancel();

        Assert.Equal(string.Empty, ctx.View.Drafts[^1].Trigger);
        Assert.Null(ctx.View.Last.EditingTrigger);
        Assert.False(ctx.View.Last.AddFormOpen);
        Assert.Equal(1, ctx.Controller.Count);
        Assert.Equal("gmail.com", ctx.View.Last.Items[0].Text);
    }

    [Fact]
    public void PauseReorderAndRemove_EachPersistOnce()
    {
        Ctx ctx = Build(
            new SnippetItem("one", "1", true),
            new SnippetItem("two", "2", true),
            new SnippetItem("three", "3", true));
        ctx.Controller.Open();

        ctx.View.RaiseToggle("three");
        Assert.False(ctx.SavedItems[2].Enabled);
        Assert.Equal(1, ctx.Writes[0]);

        // Reordering stays inside a row's own group (owner decision 2026-11-19).
        ctx.View.RaiseMoveDown("one");
        Assert.Equal("two", ctx.SavedItems[0].Trigger);
        Assert.Equal("one", ctx.SavedItems[1].Trigger);
        Assert.Equal(2, ctx.Writes[0]);

        ctx.View.RaiseMoveUp("one");
        Assert.Equal("one", ctx.SavedItems[0].Trigger);
        Assert.Equal(3, ctx.Writes[0]);

        // Alone in its group: neither arrow moves it, so nothing is saved.
        ctx.View.RaiseMoveUp("three");
        ctx.View.RaiseMoveDown("three");
        Assert.Equal("three", ctx.SavedItems[2].Trigger);
        Assert.Equal(3, ctx.Writes[0]);

        ctx.View.RaiseRemove("two");
        Assert.Equal(2, ctx.SavedItems.Count());
        Assert.Equal(4, ctx.Writes[0]);
        Assert.Equal(2, ctx.Expander.Items!.Count());
    }

    [Fact]
    public void MasterSwitch_PersistsAndAppliesToTheExpander()
    {
        Ctx ctx = Build();
        ctx.Controller.Open();
        Assert.False(ctx.Expander.Enabled);

        ctx.View.RaiseEnabled(true);

        Assert.True(ctx.Settings.Enabled);
        Assert.True(ctx.Expander.Enabled);
        Assert.Equal(1, ctx.Writes[0]);
        Assert.True(ctx.View.Last.Enabled);
    }

    [Fact]
    public void Start_StartsTheExpanderOnly()
    {
        Ctx ctx = Build();

        ctx.Controller.Start();

        Assert.Equal(1, ctx.Expander.Starts);
    }

    [Fact]
    public void NotifyExternalClick_ForwardsToTheExpander()
    {
        // docs/Snippets-Logic.md Rule 5: a mouse click clears the typed tail.
        Ctx ctx = Build(new SnippetItem("@gm@", "gmail.com", true));

        ctx.Controller.NotifyExternalClick();

        Assert.Equal(1, ctx.Expander.ExternalClicks);
    }

    [Fact]
    public void MasterOn_WithZeroSnippets_InstallsTheListener_AndFiresNothing()
    {
        // docs/Snippets-Logic.md Path 2, second half: master ON with an empty
        // list installs the listener (Enabled + empty items) and there is
        // nothing to match, so nothing can ever fire.
        Ctx ctx = Build();
        ctx.Controller.Open();

        ctx.View.RaiseEnabled(true);

        Assert.True(ctx.Settings.Enabled);
        Assert.True(ctx.Expander.Enabled);
        Assert.Empty(ctx.Expander.Items!);
        Assert.Equal(0, ctx.Controller.Count);
    }

    [Fact]
    public void Close_HidesAndClearsEditing()
    {
        Ctx ctx = Build(new SnippetItem("@gm@", "gmail.com", true));
        ctx.Controller.Open();
        ctx.View.RaiseEdit("@gm@");

        ctx.View.RaiseDismiss();

        Assert.Equal(1, ctx.View.Hides);
        ctx.Controller.Open();
        Assert.Null(ctx.View.Last.EditingTrigger);
    }

    [Fact]
    public void Submit_TooLongTrigger_ShowsTheExactSentence()
    {
        Ctx ctx = Build();
        ctx.Controller.Open();

        ctx.View.RaiseSubmitted(new string('a', SnippetStore.MaxTriggerLength + 1), "x");

        Assert.Equal("Keep the trigger to 32 characters or fewer.", ctx.View.Last.Error);
        Assert.Equal(0, ctx.Controller.Count);
    }

    [Fact]
    public void Submit_InvalidInput_ShowsTheExactSentenceAndSavesNothing()
    {
        // The view renders whatever error string the controller passes
        // (pinned by SnippetWindowRenderTests), and the store owns the
        // sentences (pinned by SnippetStoreTests). This pins the wiring
        // between them for every sentence, not just the too-long trigger.
        static string SubmitError(string trigger, string text)
        {
            Ctx ctx = Build();
            ctx.Controller.Open();
            ctx.View.RaiseSubmitted(trigger, text);
            Assert.Equal(0, ctx.Controller.Count);
            Assert.Equal(0, ctx.Writes[0]);
            return ctx.View.Last.Error!;
        }

        Assert.Equal("Type a trigger first.", SubmitError("   ", "x"));
        Assert.Equal("A trigger cannot contain spaces.", SubmitError("gm ail", "x"));
        Assert.Equal("A trigger cannot contain spaces.", SubmitError("gm\tx", "x"));
        Assert.Equal(
            "Keep the expansion to 4000 characters or fewer.",
            SubmitError("ok", new string('x', SnippetStore.MaxTextLength + 1)));
    }

    [Fact]
    public void Submit_AtTheCap_ShowsTheExactSentence()
    {
        var seed = Enumerable.Range(0, SnippetStore.MaxItems)
            .Select(i => new SnippetItem("t" + i, "x", true))
            .ToArray();
        Ctx ctx = Build(seed);
        ctx.Controller.Open();

        ctx.View.RaiseSubmitted("overflow", "x");

        Assert.Equal("200 snippets is the limit.", ctx.View.Last.Error);
        Assert.Equal(SnippetStore.MaxItems, ctx.Controller.Count);
        Assert.Equal(0, ctx.Writes[0]);
    }

    // ---- the built-in @recent word (docs/Recent-Logic.md rule 10) ----

    [Theory]
    [InlineData("@recent")]
    [InlineData("@RECENT")]
    [InlineData("@recent~")]
    public void Submit_RefusesTheBuiltInRecentTrigger(string trigger)
    {
        Ctx ctx = Build();
        ctx.Controller.Open();
        ctx.Controller.BeginAdd();

        ctx.Controller.Submit(trigger, "anything");

        Assert.Equal(RecentScope.TriggerReservedSentence, ctx.View.Last.Error);
        Assert.Empty(ctx.SavedItems);
        Assert.Equal(0, ctx.Writes[0]);
    }

    [Fact]
    public void Submit_AllowsTriggersThatMerelyStartWithRecent()
    {
        Ctx ctx = Build();
        ctx.Controller.Open();
        ctx.Controller.BeginAdd();

        ctx.Controller.Submit("@recent2", "x");

        Assert.Null(ctx.View.Last.Error);
        Assert.Equal("@recent2", ctx.SavedItems.Single().Trigger);
    }

    [Fact]
    public void Submit_EditingALegacyRecentSnippet_StillSavesItsText()
    {
        // A hand-edited older file may already carry this trigger. The built-in
        // only governs new saves; editing the TEXT must never be blocked.
        Ctx ctx = Build(new SnippetItem("@recent", "old", true));
        ctx.Controller.Open();
        ctx.Controller.BeginEdit("@recent");

        ctx.Controller.Submit("@recent", "new");

        Assert.Null(ctx.View.Last.Error);
        Assert.Equal("new", ctx.SavedItems.Single().Text);
    }
}
