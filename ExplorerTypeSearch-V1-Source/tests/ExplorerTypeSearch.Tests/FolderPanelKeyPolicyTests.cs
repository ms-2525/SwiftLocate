using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The panel's keyboard routing table: while the panel owns the keyboard it
/// consumes chars, Up/Down, Enter and Esc (Esc clears text first, then
/// releases); everything else — modified keys, other keys, or not owning —
/// passes through exactly as today. Both sides pinned: the hook-side vk
/// proxy and the dispatcher-side exact decision.
/// </summary>
public sealed class FolderPanelKeyPolicyTests
{
    private static KeyboardEvent Key(int vk) => KeyboardEvent.FromVirtualKey(vk);

    private static (char?, bool, bool) Printable(char c) => (c, true, false);

    private static (char?, bool, bool) NonPrintable() => (null, false, false);

    /// <summary>
    /// Test-local composition of the two dispatcher-side owners. Production
    /// composes them inline (it samples <c>Translate()</c> only when it
    /// must), so no combined helper lives in the production policy.
    /// </summary>
    private static FolderPanelKeyAction Decide(
        bool ownsKeyboard,
        bool hasText,
        KeyboardEvent e,
        (char? Character, bool IsPrintable, bool IsModified) translated,
        bool editorOpen = false) =>
        FolderPanelKeyPolicy.DecideWithoutText(ownsKeyboard, hasText, e, editorOpen)
            ?? FolderPanelKeyPolicy.DecideChar(translated);

    // ---- dispatcher side ----

    [Fact]
    public void Decide_NotOwning_AlwaysPasses()
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(false, false, Key(0x47), Printable('g')));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(false, true, Key(0x1B), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(false, false, Key(0x26), NonPrintable()));
    }

    [Theory]
    [InlineData(0x47, 'g')]
    [InlineData(0x30, '0')]
    [InlineData(0x20, ' ')]
    public void Decide_UnmodifiedPrintableChar_Appends(int vk, char expected)
    {
        var action = Decide(true, false, Key(vk), Printable(expected));
        Assert.Equal(FolderPanelKeyAction.AppendChar, action);
    }

    [Fact]
    public void Decide_NonPrintableChar_Passes()
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(true, false, Key(0x47), NonPrintable()));
    }

    [Theory]
    [InlineData(0x26, FolderPanelKeyAction.MoveUp)]
    [InlineData(0x28, FolderPanelKeyAction.MoveDown)]
    [InlineData(0x0D, FolderPanelKeyAction.Confirm)]
    public void Decide_NavigationKeys_Act(int vk, FolderPanelKeyAction expected)
    {
        Assert.Equal(expected,
            Decide(true, false, Key(vk), NonPrintable()));
        Assert.Equal(expected,
            Decide(true, true, Key(vk), NonPrintable()));
    }

    [Fact]
    public void Decide_Esc_ClearsTextFirst_ThenReleases()
    {
        Assert.Equal(FolderPanelKeyAction.ClearText,
            Decide(true, true, Key(0x1B), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.Release,
            Decide(true, false, Key(0x1B), NonPrintable()));
    }

    [Theory]
    [InlineData(0x47)]
    [InlineData(0x26)]
    [InlineData(0x28)]
    [InlineData(0x0D)]
    [InlineData(0x1B)]
    public void Decide_ModifiedKeys_PassThrough(int vk)
    {
        foreach (var e in new[]
        {
            KeyboardEvent.FromVirtualKey(vk, ctrl: true),
            KeyboardEvent.FromVirtualKey(vk, alt: true),
            KeyboardEvent.FromVirtualKey(vk, win: true),
        })
        {
            Assert.Equal(FolderPanelKeyAction.PassThrough,
                Decide(true, true, e, Printable('x')));
        }
    }

    [Theory]
    [InlineData(0x09)] // Tab must never be trapped
    [InlineData(0x70)] // F-keys
    [InlineData(0x21)] // PgUp
    public void Decide_OtherKeys_PassThrough(int vk)
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(true, true, Key(vk), NonPrintable()));
    }

    [Fact]
    public void DecideWithoutText_NavigationKeys_DecidedWithoutTranslate()
    {
        Assert.Equal(FolderPanelKeyAction.MoveUp,
            FolderPanelKeyPolicy.DecideWithoutText(true, false, Key(0x26)));
        Assert.Equal(FolderPanelKeyAction.MoveDown,
            FolderPanelKeyPolicy.DecideWithoutText(true, false, Key(0x28)));
        Assert.Equal(FolderPanelKeyAction.Confirm,
            FolderPanelKeyPolicy.DecideWithoutText(true, false, Key(0x0D)));
        Assert.Equal(FolderPanelKeyAction.ClearText,
            FolderPanelKeyPolicy.DecideWithoutText(true, true, Key(0x1B)));
        Assert.Equal(FolderPanelKeyAction.Release,
            FolderPanelKeyPolicy.DecideWithoutText(true, false, Key(0x1B)));
    }

    [Theory]
    [InlineData(0x47)]
    [InlineData(0x30)]
    [InlineData(0x20)]
    [InlineData(0xBC)]
    public void DecideWithoutText_PossibleCharacters_NeedTranslate(int vk)
    {
        Assert.Null(FolderPanelKeyPolicy.DecideWithoutText(true, false, Key(vk)));
    }

    [Theory]
    [InlineData(0x09)]
    [InlineData(0x70)]
    public void DecideWithoutText_NeverCharacters_PassThrough(int vk)
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideWithoutText(true, true, Key(vk)));
    }

    [Fact]
    public void DecideWithoutText_NotOwningOrModified_Passes()
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideWithoutText(false, false, Key(0x47)));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideWithoutText(
                true, true, KeyboardEvent.FromVirtualKey(0x47, ctrl: true)));
    }

    [Fact]
    public void DecideChar_PrintableUnmodified_Appends()
    {
        Assert.Equal(FolderPanelKeyAction.AppendChar,
            FolderPanelKeyPolicy.DecideChar(('g', true, false)));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideChar((null, false, false)));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideChar(('g', true, true)));
    }

    [Fact]
    public void Decide_EditorOpen_Esc_Cancels_RegardlessOfText()
    {
        Assert.Equal(FolderPanelKeyAction.CancelEditor,
            Decide(true, true, Key(0x1B), NonPrintable(), editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.CancelEditor,
            Decide(true, false, Key(0x1B), NonPrintable(), editorOpen: true));
    }

    [Fact]
    public void Decide_EditorOpen_ExactCtrlV_Pastes()
    {
        var paste = KeyboardEvent.FromVirtualKey(0x56, ctrl: true);
        Assert.Equal(FolderPanelKeyAction.PasteFromClipboard,
            Decide(true, false, paste, NonPrintable(), editorOpen: true));
        // Outside the prompt Ctrl+V still passes (the dialog keeps it).
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(true, false, paste, NonPrintable(), editorOpen: false));
        // Inexact chords pass even in the prompt.
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(true, false,
                KeyboardEvent.FromVirtualKey(0x56, ctrl: true, alt: true),
                NonPrintable(), editorOpen: true));
    }

    [Fact]
    public void Decide_EditorOpen_CharsUpDownEnter_RouteAsUsual()
    {
        Assert.Equal(FolderPanelKeyAction.AppendChar,
            Decide(true, false, Key(0x47), Printable('g'), editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.MoveDown,
            Decide(true, false, Key(0x28), NonPrintable(), editorOpen: true));
        // Enter submits the prompt (controller branches on editorOpen).
        Assert.Equal(FolderPanelKeyAction.Confirm,
            Decide(true, false, Key(0x0D), NonPrintable(), editorOpen: true));
    }

    [Fact]
    public void Decide_EditorOpen_BackspaceEdits_DeleteClears_ClosedPromptPassesBoth()
    {
        Assert.Equal(FolderPanelKeyAction.EditorBackspace,
            Decide(true, false, Key(0x08), NonPrintable(), editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.EditorClearAll,
            Decide(true, false, Key(0x2E), NonPrintable(), editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            Decide(true, false, Key(0x08), NonPrintable(), editorOpen: false));
        Assert.Equal(FolderPanelKeyAction.DeleteChar,
            Decide(true, false, Key(0x2E), NonPrintable(), editorOpen: false));
        Assert.Equal(FolderPanelKeyAction.DeleteWordBackward,
            Decide(true, false, KeyboardEvent.FromVirtualKey(0x08, ctrl: true),
                NonPrintable(), editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.DeleteWordForward,
            Decide(true, false, KeyboardEvent.FromVirtualKey(0x2E, ctrl: true),
                NonPrintable(), editorOpen: true));
    }

    [Fact]
    public void DecideOnHook_EditorOpen_Esc_Swallows_AndCtrlV_Swallows()
    {
        // Esc swallowed even on empty text (the dispatcher cancels the
        // prompt); without the prompt empty-Esc still passes natively.
        Assert.Equal(FolderPanelKeyAction.CancelEditor,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x1B, false, false, false), true, false, editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.PasteFromClipboard,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x56, true, false, false), true, false, editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x56, true, false, false), true, false, editorOpen: false));
    }

    [Fact]
    public void DecideOnHook_EditorOpen_BackspaceDelete_Swallow_ClosedPromptPasses()
    {
        // While the prompt is open the hook must swallow both (the dialog
        // would navigate up / delete a file); the dispatcher consumes them.
        Assert.Equal(FolderPanelKeyAction.EditorBackspace,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x08, false, false, false), true, false, editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.EditorClearAll,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x2E, false, false, false), true, false, editorOpen: true));
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x08, false, false, false), true, false, editorOpen: false));
        Assert.Equal(FolderPanelKeyAction.DeleteChar,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x2E, false, false, false), true, false, editorOpen: false));
        Assert.Equal(FolderPanelKeyAction.DeleteWordBackward,
            FolderPanelKeyPolicy.DecideOnHook(
                new KeyPress(0x08, true, false, false), true, false, editorOpen: true));
    }

    // ---- hook side ----

    [Fact]
    public void DecideOnHook_NotOwning_AlwaysPasses()
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x47, false, false, false), false, false));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x1B, false, false, false), false, true));
    }

    [Theory]
    [InlineData(0x41)]
    [InlineData(0x5A)]
    [InlineData(0x30)]
    [InlineData(0x39)]
    [InlineData(0x20)]
    [InlineData(0x60)]
    [InlineData(0xBC)]
    public void DecideOnHook_TypingKeys_Swallow(int vk)
    {
        Assert.Equal(FolderPanelKeyAction.AppendChar,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, false, false), true, false));
    }

    [Theory]
    [InlineData(0x26, FolderPanelKeyAction.MoveUp)]
    [InlineData(0x28, FolderPanelKeyAction.MoveDown)]
    [InlineData(0x0D, FolderPanelKeyAction.Confirm)]
    public void DecideOnHook_NavigationKeys_Swallow(int vk, FolderPanelKeyAction expected)
    {
        Assert.Equal(expected,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, false, false), true, false));
    }

    [Fact]
    public void Backspace_WhileOwning_EditsTheFilter_EvenWhenEmpty()
    {
        // The file-name box still has Windows focus. Backspace must stay in
        // the filter, including the extra press after the last letter is gone.
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            Decide(true, true, Key(0x08), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            Decide(true, false, Key(0x08), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            Decide(true, true, KeyboardEvent.FromVirtualKey(0x08, shift: true), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x08, false, false, false), true, true));
        Assert.Equal(FolderPanelKeyAction.BackspaceQuery,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x08, false, false, false), true, false));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            Decide(false, true, Key(0x08), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.DeleteWordBackward,
            Decide(true, true, KeyboardEvent.FromVirtualKey(0x08, ctrl: true), NonPrintable()));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x08, false, false, false), false, true));
    }

    [Fact]
    public void DecideOnHook_Esc_SwallowsOnlyWithText()
    {
        // With text the panel clears it (swallow); on empty text the dialog
        // keeps its native Esc while the dispatcher still hands the keyboard
        // back via Release.
        Assert.Equal(FolderPanelKeyAction.ClearText,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x1B, false, false, false), true, true));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(0x1B, false, false, false), true, false));
    }

    [Theory]
    [InlineData(0x47)]
    [InlineData(0x26)]
    [InlineData(0x0D)]
    [InlineData(0x1B)]
    public void DecideOnHook_ModifiedKeys_PassThrough(int vk)
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, true, false, false), true, true));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, true, false), true, true));
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, false, true), true, true));
    }

    [Theory]
    [InlineData(0x09)]
    [InlineData(0x70)]
    [InlineData(0x21)]
    public void DecideOnHook_OtherKeys_PassThrough(int vk)
    {
        Assert.Equal(FolderPanelKeyAction.PassThrough,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, false, false), true, true));
    }

    [Theory]
    [InlineData(0x25, FolderPanelKeyAction.MoveLeft)]
    [InlineData(0x27, FolderPanelKeyAction.MoveRight)]
    [InlineData(0x24, FolderPanelKeyAction.MoveHome)]
    [InlineData(0x23, FolderPanelKeyAction.MoveEnd)]
    [InlineData(0x2E, FolderPanelKeyAction.DeleteChar)]
    public void TextKeys_MoveOrEdit_AndAreSwallowed(int vk, FolderPanelKeyAction expected)
    {
        Assert.Equal(expected, Decide(true, true, Key(vk), NonPrintable()));
        Assert.Equal(expected,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, false, false), true, true));
        Assert.Equal(expected,
            FolderPanelKeyPolicy.DecideOnHook(new KeyPress(vk, false, false, false), true, false));
    }

}
