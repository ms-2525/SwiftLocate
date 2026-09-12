using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// File sink for <see cref="AppLogger"/>: appends JSONL (one event per line)
/// to <c>log.md</c> in the exe folder so the owner can hand that one file
/// to an agent. Falls back to %LocalAppData% then temp if the exe folder
/// is unreadable. Runs ONLY on the logger's background drain thread —
/// never on the hook or UI threads. All I/O is exception-swallowed: a
/// broken disk must never take down the app.
/// </summary>
public sealed class AppLogFileSink : IAppLogSink, IDisposable
{
    private const long MaxBytesPerFile = 5L * 1024 * 1024;

    /// <summary>Owner-facing log file name (exe folder). Do not rename without updating tests.</summary>
    public const string FileName = "log.md";

    private readonly string _directory;
    private readonly object _gate = new();
    private StreamWriter? _writer;

    public AppLogFileSink(string directory)
    {
        _directory = string.IsNullOrWhiteSpace(directory)
            ? Path.GetTempPath()
            : directory;
    }

    /// <summary>Directory of the running exe, else LocalAppData logs, else temp. Never throws.</summary>
    public static string ResolveDirectory()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                string? dir = Path.GetDirectoryName(exe);
                if (!string.IsNullOrEmpty(dir))
                    return dir;
            }
        }
        catch { }
        try
        {
            string baseDir = AppContext.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(baseDir))
                return baseDir;
        }
        catch { }
        try
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SwiftLocate", "logs");
        }
        catch
        {
            return Path.GetTempPath();
        }
    }

    /// <summary>Production sink location. Never throws (falls back to temp).</summary>
    public static AppLogFileSink CreateDefault()
    {
        try { return new AppLogFileSink(ResolveDirectory()); }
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
        try
        {
            if (_writer != null) return;
            Directory.CreateDirectory(_directory);
            string path = Path.Combine(_directory, FileName);
            int n = 1;
            while (n < 100 && File.Exists(path) && new FileInfo(path).Length > MaxBytesPerFile)
            {
                path = Path.Combine(_directory, $"log-{n}.md");
                n++;
            }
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
