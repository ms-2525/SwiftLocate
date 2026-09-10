using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// File sink for <see cref="AppLogger"/>: appends JSONL (one event per line)
/// under %LocalAppData%\ExplorerTypeSearch\logs\ets-yyyyMMdd.log.
/// Runs ONLY on the logger's background drain thread — never on the hook or
/// UI threads. All I/O is exception-swallowed: a broken disk must never take
/// down the app (the logger also guards and counts sink errors).
/// </summary>
public sealed class AppLogFileSink : IAppLogSink, IDisposable
{
    private const long MaxBytesPerFile = 5L * 1024 * 1024;

    private readonly string _directory;
    private readonly object _gate = new();
    private StreamWriter? _writer;
    private string? _openDay;

    public AppLogFileSink(string directory)
    {
        _directory = string.IsNullOrWhiteSpace(directory)
            ? Path.GetTempPath()
            : directory;
    }

    /// <summary>Production sink location. Never throws (falls back to temp).</summary>
    public static AppLogFileSink CreateDefault()
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ExplorerTypeSearch", "logs");
            return new AppLogFileSink(dir);
        }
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
            }
        }
        catch { }
    }

    private void EnsureOpen_NoThrow()
    {
        try
        {
            string day = DateTime.UtcNow.ToString("yyyyMMdd");
            if (_writer != null && _openDay == day) return;
            CloseWriter_NoThrow();

            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, $"ets-{day}.log");
            int n = 1;
            while (n < 100 && File.Exists(path) && new FileInfo(path).Length > MaxBytesPerFile)
            {
                path = Path.Combine(_directory, $"ets-{day}-{n}.log");
                n++;
            }
            _writer = new StreamWriter(
                new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                AutoFlush = true,
            };
            _openDay = day;
        }
        catch
        {
            _writer = null;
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
