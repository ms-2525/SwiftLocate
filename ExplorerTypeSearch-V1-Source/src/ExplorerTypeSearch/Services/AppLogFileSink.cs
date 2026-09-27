using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// File sink for <see cref="AppLogger"/>: appends JSONL (one event per line)
/// to <c>log.md</c>. Unpackaged builds (zip/portable/dev) keep it in the exe
/// folder so the owner can hand that one file to an agent; MSIX-packaged
/// builds write <c>%LocalAppData%\SwiftLocate\logs</c> because the package
/// folder is read-only. A failed open falls through to the fallback
/// directory (LocalAppData logs by default). Runs ONLY on the logger's
/// background drain thread — never on the hook or UI threads. All I/O is
/// exception-swallowed: a broken disk must never take down the app.
/// </summary>
public sealed class AppLogFileSink : IAppLogSink, IDisposable
{
    private const long MaxBytesPerFile = 5L * 1024 * 1024;

    /// <summary>Owner-facing log file name (exe folder). Do not rename without updating tests.</summary>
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

    /// <summary>LocalAppData logs directory, or null when it cannot be read. Never throws.</summary>
    public static string? TryLocalAppDataLogsDirectory()
    {
        try
        {
            string baseDir = Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir))
                return null;
            return Path.Combine(baseDir, "SwiftLocate", "logs");
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Directory of the running exe for unpackaged builds; LocalAppData
    /// <c>logs</c> for MSIX-packaged builds (the package folder is
    /// read-only), else LocalAppData, else temp. Never throws.
    /// </summary>
    public static string ResolveDirectory()
    {
        bool packaged = false;
        try { packaged = PackageIdentity.IsPackaged(); } catch { }
        if (packaged)
        {
            string? packagedDir = TryLocalAppDataLogsDirectory();
            if (packagedDir is not null)
                return packagedDir;
        }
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
        return TryLocalAppDataLogsDirectory() ?? Path.GetTempPath();
    }

    /// <summary>
    /// Production sink: the resolved directory plus the LocalAppData logs
    /// fallback when a write fails (e.g. a read-only exe folder). Never
    /// throws (falls back to temp).
    /// </summary>
    public static AppLogFileSink CreateDefault()
    {
        try { return new AppLogFileSink(ResolveDirectory(), TryLocalAppDataLogsDirectory()); }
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

    /// <summary>One open attempt in one directory. Never throws.</summary>
    private bool TryOpen_NoThrow(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, FileName);
            int n = 1;
            while (n < 100 && File.Exists(path) && new FileInfo(path).Length > MaxBytesPerFile)
            {
                path = Path.Combine(directory, $"log-{n}.md");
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
