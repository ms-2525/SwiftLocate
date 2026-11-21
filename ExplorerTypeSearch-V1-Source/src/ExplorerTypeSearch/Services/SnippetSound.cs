using System.IO;
using System.Media;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The confirmation chime for a successful snippet expansion. The bundled
/// wav is 1.03 s and peaks at -16.8 dBFS, just under the Windows
/// notification chimes (-9.8 to -12.2 dBFS), so it plays at full volume and
/// needs no attenuation.
/// </summary>
internal static class SnippetSound
{
    private const string RelativePath = @"Assets\snippet expanded.wav";

    // One pre-loaded SoundPlayer: WinMM's PlaySound starts in milliseconds.
    // The old WPF MediaPlayer opened a fresh MP3 per chime and that open cost
    // ~2 s (owner report 2026-11-21), so the sound landed after the expansion.
    private static readonly Lazy<SoundPlayer?> Player = new(CreatePlayer);

    /// <summary>Plays the chime once. Safe from any thread; never throws.</summary>
    public static void Play()
    {
        try { Player.Value?.Play(); } catch { }
    }

    private static SoundPlayer? CreatePlayer()
    {
        try
        {
            string file = Path.Combine(AppContext.BaseDirectory, RelativePath);
            if (!File.Exists(file))
                return null;
            var player = new SoundPlayer(file);
            player.Load();
            return player;
        }
        catch
        {
            return null;
        }
    }
}
