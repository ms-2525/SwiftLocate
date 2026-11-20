using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The confirmation chime for a successful snippet expansion. The bundled
/// mp3 is 1.03 s and peaks at -16.8 dBFS, just under the Windows
/// notification chimes (-9.8 to -12.2 dBFS), so it plays at full volume and
/// needs no attenuation. Any audio failure is silent: the sound must never
/// break an expansion.
/// </summary>
internal static class SnippetSound
{
    private const string RelativePath = @"Assets\snippet expanded.mp3";

    private static MediaPlayer? _player;

    /// <summary>Plays the chime once. Safe from any thread; never throws.</summary>
    public static void Play()
    {
        try
        {
            Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null || dispatcher.HasShutdownStarted)
                return;
            if (dispatcher.CheckAccess())
                PlayOnUi();
            else
                dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(PlayOnUi));
        }
        catch { }
    }

    private static void PlayOnUi()
    {
        try
        {
            string file = Path.Combine(AppContext.BaseDirectory, RelativePath);
            if (!File.Exists(file))
                return;
            // MediaPlayer takes seconds to replay a media it has already
            // finished (or sat on idle), so every chime gets a fresh player.
            Close();
            MediaPlayer player = new() { Volume = 1.0 };
            player.MediaFailed += (_, _) => { if (ReferenceEquals(_player, player)) Close(); };
            _player = player;
            player.Open(new Uri(file, UriKind.Absolute));
            player.Play();
        }
        catch { }
    }

    private static void Close()
    {
        try { _player?.Close(); } catch { }
        _player = null;
    }
}
