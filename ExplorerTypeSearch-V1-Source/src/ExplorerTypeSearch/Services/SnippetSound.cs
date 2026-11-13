using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// The confirmation chime for a successful snippet expansion. The bundled
/// mp3 peaks at -13.5 dBFS, the same level as the Windows notification
/// chimes (Windows Notify Calendar peaks at -12.2 dBFS), so it plays at full
/// volume and needs no attenuation. Any audio failure is silent: the sound
/// must never break an expansion.
/// </summary>
internal static class SnippetSound
{
    private const string RelativePath = @"Assets\snippet expanded.mp3";

    private static MediaPlayer? _player;
    private static bool _opened;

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
            if (_player is null)
            {
                string file = Path.Combine(AppContext.BaseDirectory, RelativePath);
                if (!File.Exists(file))
                    return;
                MediaPlayer player = new() { Volume = 1.0 };
                player.MediaOpened += (_, _) => _opened = true;
                player.MediaFailed += (_, _) =>
                {
                    _opened = false;
                    try { player.Close(); } catch { }
                    _player = null;
                };
                _player = player;
                player.Open(new Uri(file, UriKind.Absolute));
            }
            if (_opened)
                _player.Position = TimeSpan.Zero;
            _player.Play();
        }
        catch { }
    }
}
