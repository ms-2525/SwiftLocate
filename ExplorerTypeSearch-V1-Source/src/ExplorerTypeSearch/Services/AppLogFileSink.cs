using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// File sink for <see cref="AppLogger"/>: appends JSONL (one event per line)
/// to <c>log.md</c>. Single home (owner request 2026-09-28): every build
/// writes beside the config (<c>%LocalAppData%\SwiftLocate\log.md</c>,
/// next to <c>settings.json</c>) — never beside the exe, so a TFM/publish
/// move cannot strand the diagnostics in a deleted folder.
/// A failed open falls through to the temp fallback instead of dropping.
/// Runs ONLY on the logger's background drain thread — never on the hook or
/// UI threads. All I/O is exception-swallowed: a broken disk must never
/// take down the app.
/// </summary>
public sealed class AppLogFileSink : IAppLogSink, IDisposable
{
    private const long MaxBytesPerFile = 5L * 1024 * 1024;

    /// <summary>
    /// 3-file ring (owner request 2026-11-20): <c>log.md</c> is the live file,
    /// <c>log-1.md</c> the previous one, <c>log-2.md</c> the oldest. On
    /// rotation the oldest is deleted, the other two shift down one name and
    /// a fresh <c>log.md</c> starts — never more than 15 MB total.
    /// </summary>
    private const int MaxFiles = 3;

    /// <summary>Owner-facing log file name (app-data folder, beside the config). Do not rename without updating tests.</summary>
    public const string FileName = "log.md";

    private readonly string _directory;
    private readonly string? _fallbackDirectory;
    private readonly object _gate = new();
    private StreamWriter? _writer;

    /// <summary>Sink with no fallback (explicit-dir construction; tests).</summary>
    public AppLogFileSink(string directory)
        : this(directory, null)
    {
    }

    /// <summary>
    /// Sink that retries <paramref name="fallbackDirectory"/> when the
    /// primary directory cannot be opened. A blank or identical fallback
    /// counts as absent.
    /// </summary>
    public AppLogFileSink(string directory, string? fallbackDirectory)
    {
        _directory = string.IsNullOrWhiteSpace(directory)
            ? Path.GetTempPath()
            : directory;
        _fallbackDirectory = string.IsNullOrWhiteSpace(fallbackDirectory)
            || string.Equals(fallbackDirectory, _directory, StringComparison.OrdinalIgnoreCase)
                ? null
                : fallbackDirectory;
    }

    /// <summary>
    /// Single app-data home for every build (owner request 2026-09-28): the
    /// folder that already holds <c>settings.json</c>. Null when LocalAppData
    /// is unreadable. Never throws.
    /// </summary>
    public static string? TryAppDataDirectory()
    {
        try
        {
            string baseDir = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir))
                return null;
            return Path.Combine(baseDir, "SwiftLocate");
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The single log home (<see cref="TryAppDataDirectory"/>), else temp
    /// when LocalAppData is unreadable. Never throws.
    /// </summary>
    public static string ResolveDirectory() =>
        TryAppDataDirectory() ?? Path.GetTempPath();

    /// <summary>
    /// Production sink: the single log home plus a temp fallback when it
    /// cannot be opened (LocalAppData itself unreachable — vanishingly rare;
    /// normal operation always lands in the one home). Never throws (falls
    /// back to temp).
    /// </summary>
    public static AppLogFileSink CreateDefault()
    {
        try { return new AppLogFileSink(ResolveDirectory(), Path.GetTempPath()); }
        catch
        {
            try { return new AppLogFileSink(Path.GetTempPath()); }
            catch { return new AppLogFileSink("."); }
        }
    }

    public void Emit(AppLogEvent e)
    {
        try
        {
            lock (_gate)
            {
                EnsureOpen_NoThrow();
                if (_writer is null) return;
                _writer.WriteLine(e.ToJsonLine());
                if (_writer.BaseStream.Length > MaxBytesPerFile)
                    CloseWriter_NoThrow();
            }
        }
        catch { }
    }

    private void EnsureOpen_NoThrow()
    {
        if (_writer != null) return;
        if (TryOpen_NoThrow(_directory)) return;
        if (_fallbackDirectory is not null)
            TryOpen_NoThrow(_fallbackDirectory);
    }

    /// <summary>
    /// Ring rotation before a fresh open: an oversize <c>log.md</c> makes the
    /// oldest file go, the rest shift down one name, and the caller then
    /// opens a new <c>log.md</c>. Failures are swallowed (a file held open by
    /// another program), which only means the oversize file keeps appending.
    /// </summary>
    private static void RollIfOversize_NoThrow(string directory, string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length <= MaxBytesPerFile)
                return;

            string Slot(int i) => Path.Combine(directory, $"log-{i}.md");

            string oldest = Slot(MaxFiles - 1);
            if (File.Exists(oldest))
                File.Delete(oldest);
            for (int i = MaxFiles - 1; i >= 2; i--)
            {
                if (File.Exists(Slot(i - 1)))
                    File.Move(Slot(i - 1), Slot(i));
            }
            File.Move(path, Slot(1));
        }
        catch { }
    }

    /// <summary>
    /// One open attempt in one directory. Never throws.
    /// </summary>
    private bool TryOpen_NoThrow(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, FileName);
            RollIfOversize_NoThrow(directory, path);
            bool fresh = !File.Exists(path) || new FileInfo(path).Length == 0;
            _writer = new StreamWriter(
                new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                AutoFlush = true,
            };
            if (fresh)
            {
                _writer.WriteLine("# SwiftLocate diagnostics");
                _writer.WriteLine();
                _writer.WriteLine("One JSON object per line. No file paths or personal names. Give this file to an AI agent.");
                _writer.WriteLine();
            }
            return true;
        }
        catch
        {
            _writer = null;
            return false;
        }
    }

    private void CloseWriter_NoThrow()
    {
        try { _writer?.Flush(); } catch { }
        try { _writer?.Dispose(); } catch { }
        _writer = null;
    }

    public void Dispose()
    {
        try
        {
            lock (_gate) { CloseWriter_NoThrow(); }
        }
        catch { }
    }
}
