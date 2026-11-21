using System.Media;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// The shipped chime must stay a wav the production SoundPlayer can preload;
/// an mp3 renamed to .wav would throw at Load and silence the chime.
/// </summary>
public sealed class SnippetSoundTests
{
    [Fact]
    public void ShippedChimeIsALoadableWav()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "Assets", "snippet expanded.wav");
        Assert.True(File.Exists(file), file);
        using var player = new SoundPlayer(file);
        player.Load();
    }
}
