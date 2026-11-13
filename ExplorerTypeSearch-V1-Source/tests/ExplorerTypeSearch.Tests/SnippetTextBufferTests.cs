using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Typing-buffer contract (docs/Snippets-Logic.md rule 5): append, Backspace,
/// and the 32-character cap that mirrors the longest accepted trigger.
/// </summary>
public sealed class SnippetTextBufferTests
{
    [Fact]
    public void AppendAndBackspace_TrackTheTypedTail()
    {
        var buffer = new SnippetTextBuffer();
        buffer.Append('@');
        buffer.Append('g');
        buffer.Append('m');

        Assert.Equal(3, buffer.Length);
        Assert.Equal("@gm", buffer.Text.ToString());

        buffer.Backspace();
        Assert.Equal("@g", buffer.Text.ToString());
    }

    [Fact]
    public void Cap_DropsTheOldestCharacter()
    {
        var buffer = new SnippetTextBuffer();
        for (int i = 0; i < SnippetStore.MaxTriggerLength + 3; i++)
            buffer.Append((char)('a' + (i % 26)));

        Assert.Equal(SnippetStore.MaxTriggerLength, buffer.Length);
    }

    [Fact]
    public void Clear_ForgetsEverything()
    {
        var buffer = new SnippetTextBuffer();
        buffer.Append('x');
        buffer.Clear();

        Assert.Equal(0, buffer.Length);

        buffer.Backspace();
        Assert.Equal(0, buffer.Length);
    }
}
