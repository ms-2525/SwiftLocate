using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// Everything x64 host: locate, IPC-up?, one-shot start, manual index
/// rebuild, and the status enum live here and nowhere else. Query P/Invoke
/// stays on <see cref="EverythingSearchService"/>. The popup only paints.
/// </summary>
public enum EverythingHostStatus
{
    NotInstalled = 0,
    InstalledStopped = 1,
    Running = 2,
}

/// <summary>
/// Who asked the host to start. Launch is silent (no popup). Search is the
/// typed-query path. Menu is the lens-menu Everything row clicked while the
/// engine is stopped (explicit user action, owner decision 2026-09-16 —
/// always allowed, still deduped by the in-flight start). Launch means at
/// most one start at SwiftLocate launch; Search at most one more if IPC is
/// down when a typed search begins; Menu never starts when NotInstalled.
/// </summary>
public enum EverythingStartTrigger
{
    Launch = 0,
    Search = 1,
    Menu = 2,
}

/// <summary>
/// Status/host seam. Production is <see cref="EverythingHostService"/>.
/// Tests substitute a fake so locate/start/IPC never touch the live indexer.
/// </summary>
public interface IEverythingHost
{
    EverythingHostStatus Probe();
    Task<EverythingHostStatus> EnsureRunningAsync(
        EverythingStartTrigger trigger, CancellationToken cancellationToken);

    /// <summary>
    /// Fast engine repair behind the lens-menu Everything row (owner decision
    /// 2026-09-15, replaces the too-slow full-DB rebuild): quietly exits the
    /// RUNNING Everything and starts it again, so a stalled change monitor
    /// catches up without the user touching Everything. Never starts a
    /// process when Everything is not running — that click is a silent
    /// no-op. Fail-soft: returns false instead of throwing. True means the
    /// engine exited and its IPC is back up.
    /// </summary>
    Task<bool> RestartAsync();
}

/// <summary>
/// Disk/IPC/process seam for <see cref="EverythingHostService"/>. Live
/// production uses the official-installer registry + Everything SDK ping.
/// Tests inject a fake so the matrix never needs a real Everything.exe.
/// </summary>
public interface IEverythingHostEnvironment
{
    bool IsIpcUp();
    bool IsDatabaseLoaded();
    IReadOnlyList<string> InstallRecordPaths();
    string ProgramFilesFallbackPath { get; }
    string ProgramFilesX86Path { get; }
    bool FileExists(string path);
    bool Is64BitImage(string path);
    bool TryStartHidden(string exePath);

    /// <summary>
    /// Quietly asks the running Everything to exit (<c>Everything.exe
    /// -exit</c>, hidden). True when the exit command was launched — not that
    /// the process is gone; the service polls IPC for that. Tests fake it so
    /// a test run never touches the live indexer.
    /// </summary>
    bool TryExit(string exePath);
}

/// <summary>
/// Single owner for Everything x64 presence, IPC, one-shot <c>-startup</c>,
/// and the quiet <c>-exit</c> restart repair. Fail-soft: a failed start,
/// exit, or restart never throws to the caller. Fail-closed: an unreadable
/// status is <see cref="EverythingHostStatus.NotInstalled"/>. Never logs exe
/// paths, folder paths, or query text.
/// </summary>
public sealed class EverythingHostService : IEverythingHost
{
    public const string UnavailableSentence = "Everything x64 is not installed. Need x64.";

    public static readonly IEverythingHost AlwaysReady = new AlwaysReadyHost();

    private const uint EverythingErrorIpc = 2;
    private const ushort ImageFileMachineAmd64 = 0x8664;
    private const ushort ImageFileMachineArm64 = 0xAA64;
    private static readonly TimeSpan DefaultIpcWait = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    private readonly IEverythingHostEnvironment _env;
    private readonly TimeSpan _ipcWait;
    private readonly object _gate = new();
    private Task<EverythingHostStatus>? _inFlight;
    private bool _launchAttempted;
    private bool _searchAttemptedThisDown;
    private int _startCount;
    private string? _cachedX64Path;
    private Task<bool>? _restartInFlight;

    public EverythingHostService()
        : this(new LiveEverythingHostEnvironment(), DefaultIpcWait)
    {
    }

    public EverythingHostService(IEverythingHostEnvironment env, TimeSpan? ipcWaitTimeout = null)
    {
        _env = env ?? throw new ArgumentNullException(nameof(env));
        _ipcWait = ipcWaitTimeout is { } t && t > TimeSpan.Zero ? t : DefaultIpcWait;
    }

    public static string MenuSubtitle(EverythingHostStatus status) => status switch
    {
        EverythingHostStatus.Running => "Running · Click to restart Everything",
        EverythingHostStatus.InstalledStopped => "Not running · Click to start",
        _ => "Not installed · Need x64",
    };

    public static bool IsRunning(EverythingHostStatus status) =>
        status == EverythingHostStatus.Running;

    /// <summary>
    /// PE machine == 64-bit (AMD64 or ARM64). Unreadable files fail closed
    /// as not-64-bit. No paths in the return; callers already have the path.
    /// </summary>
    public static bool Is64BitPeFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        if (!TryReadPeMachine(path, out ushort machine))
            return false;
        return machine is ImageFileMachineAmd64 or ImageFileMachineArm64;
    }

    public EverythingHostStatus Probe()
    {
        try
        {
            if (_env.IsIpcUp())
                return EverythingHostStatus.Running;
            return LocateX64Path() is null
                ? EverythingHostStatus.NotInstalled
                : EverythingHostStatus.InstalledStopped;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            return EverythingHostStatus.NotInstalled;
        }
    }

    public async Task<EverythingHostStatus> EnsureRunningAsync(
        EverythingStartTrigger trigger, CancellationToken cancellationToken)
    {
        try
        {
            var status = Probe();
            if (status == EverythingHostStatus.Running)
            {
                lock (_gate) { _searchAttemptedThisDown = false; }
                return status;
            }

            if (status != EverythingHostStatus.InstalledStopped)
                return status;

            var joined = JoinOrStart(trigger, status);
            var result = await AwaitStart(joined, cancellationToken).ConfigureAwait(false);
            if (result == EverythingHostStatus.Running)
            {
                lock (_gate) { _searchAttemptedThisDown = false; }
                return result;
            }

            // Launch in-flight failed: a typed search may start once more.
            if (trigger == EverythingStartTrigger.Search
                && result == EverythingHostStatus.InstalledStopped)
            {
                joined = JoinOrStart(trigger, result);
                result = await AwaitStart(joined, cancellationToken).ConfigureAwait(false);
                if (result == EverythingHostStatus.Running)
                    lock (_gate) { _searchAttemptedThisDown = false; }
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            return Probe();
        }
    }

    /// <summary>
    /// Fast engine repair (lens-menu Everything row, owner decision
    /// 2026-09-15 — replaces the too-slow full-DB rebuild). Probe first: a
    /// not-running / missing Everything is a silent no-op and NEVER a process
    /// start from this action. The running instance is asked to exit
    /// (<c>-exit</c>, hidden), the service waits bounded for IPC to drop,
    /// then reuses the silent <c>-startup</c> path. Concurrent clicks share
    /// one in-flight restart. Fail-soft.
    /// </summary>
    public Task<bool> RestartAsync()
    {
        lock (_gate)
        {
            if (_restartInFlight is { IsCompleted: false })
                return _restartInFlight;
            _restartInFlight = RestartCoreAsync();
            return _restartInFlight;
        }
    }

    private async Task<bool> RestartCoreAsync()
    {
        try
        {
            if (Probe() != EverythingHostStatus.Running)
            {
                AppLogger.EverythingRestart("not-running");
                return false;
            }

            string? exePath = LocateX64Path();
            bool exitRequested = exePath is not null
                && await Task.Run(() => _env.TryExit(exePath)).ConfigureAwait(false);
            if (!exitRequested)
            {
                AppLogger.EverythingRestart("fail");
                return false;
            }

            if (!await WaitForIpcDownAsync().ConfigureAwait(false))
            {
                AppLogger.EverythingRestart("no-exit");
                return false;
            }

            var status = await StartAndWaitAsync().ConfigureAwait(false);
            if (status != EverythingHostStatus.Running)
            {
                AppLogger.EverythingRestart("fail");
                return false;
            }

            lock (_gate) { _searchAttemptedThisDown = false; }
            AppLogger.EverythingRestart("ok");
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            AppLogger.EverythingRestart("fail");
            return false;
        }
    }

    /// <summary>
    /// Bounded wait until the SDK ping reports IPC down (the exit landed).
    /// False means Everything still answered within the window — the caller
    /// fails soft instead of starting a second instance.
    /// </summary>
    private async Task<bool> WaitForIpcDownAsync()
    {
        var deadline = DateTime.UtcNow + _ipcWait;
        while (DateTime.UtcNow < deadline)
        {
            if (!_env.IsIpcUp())
                return true;
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
                break;
            var delay = remaining < PollInterval ? remaining : PollInterval;
            await Task.Delay(delay).ConfigureAwait(false);
        }

        return !_env.IsIpcUp();
    }

    private Task<EverythingHostStatus> JoinOrStart(
        EverythingStartTrigger trigger, EverythingHostStatus current)
    {
        lock (_gate)
        {
            if (_inFlight is { IsCompleted: false })
                return _inFlight;

            bool canStart = trigger switch
            {
                EverythingStartTrigger.Launch => !_launchAttempted,
                // An explicit user click is always allowed; the in-flight
                // check above still dedupes a burst into one start.
                EverythingStartTrigger.Menu => true,
                _ => !_searchAttemptedThisDown,
            };
            if (!canStart)
                return Task.FromResult(current);

            if (trigger == EverythingStartTrigger.Launch)
                _launchAttempted = true;
            else if (trigger == EverythingStartTrigger.Search)
                _searchAttemptedThisDown = true;

            _inFlight = StartAndWaitAsync();
            return _inFlight;
        }
    }

    private static async Task<EverythingHostStatus> AwaitStart(
        Task<EverythingHostStatus> pending, CancellationToken cancellationToken)
    {
        if (pending.IsCompleted)
            return pending.Result;
        try
        {
            return await pending.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Abandon THIS wait; never kill a start already in flight.
            throw;
        }
    }

    private async Task<EverythingHostStatus> StartAndWaitAsync()
    {
        string? exePath;
        try
        {
            exePath = LocateX64Path();
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            return EverythingHostStatus.NotInstalled;
        }

        if (exePath is null)
        {
            AppLogger.EverythingHost(nameof(EverythingHostStatus.NotInstalled), "refuse", _startCount);
            return EverythingHostStatus.NotInstalled;
        }

        bool started;
        try
        {
            started = _env.TryStartHidden(exePath);
        }
        catch (Exception ex)
        {
            AppLogger.EverythingHost(nameof(EverythingHostStatus.InstalledStopped), "fail", _startCount);
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            return EverythingHostStatus.InstalledStopped;
        }

        if (!started)
        {
            AppLogger.EverythingHost(nameof(EverythingHostStatus.InstalledStopped), "fail", _startCount);
            return EverythingHostStatus.InstalledStopped;
        }

        int starts = Interlocked.Increment(ref _startCount);
        AppLogger.EverythingHost(nameof(EverythingHostStatus.InstalledStopped), "start", starts);

        var deadline = DateTime.UtcNow + _ipcWait;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (_env.IsDatabaseLoaded() || _env.IsIpcUp())
                    return EverythingHostStatus.Running;
            }
            catch (Exception ex)
            {
                AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
                return EverythingHostStatus.InstalledStopped;
            }

            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
                break;
            var delay = remaining < PollInterval ? remaining : PollInterval;
            try { await Task.Delay(delay).ConfigureAwait(false); }
            catch (Exception ex)
            {
                AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
                break;
            }
        }

        AppLogger.EverythingHost(nameof(EverythingHostStatus.InstalledStopped), "timeout", _startCount);
        return Probe();
    }

    private string? LocateX64Path()
    {
        if (!string.IsNullOrEmpty(_cachedX64Path)
            && IsUsableX64(_cachedX64Path))
            return _cachedX64Path;

        foreach (string candidate in EnumerateCandidates())
        {
            if (IsUsableX64(candidate))
            {
                _cachedX64Path = candidate;
                return candidate;
            }
        }

        _cachedX64Path = null;
        return null;
    }

    private IEnumerable<string> EnumerateCandidates()
    {
        foreach (string path in _env.InstallRecordPaths())
        {
            if (!string.IsNullOrWhiteSpace(path))
                yield return path;
        }

        string fallback = _env.ProgramFilesFallbackPath;
        if (!string.IsNullOrWhiteSpace(fallback))
            yield return fallback;
    }

    private bool IsUsableX64(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path))
                return false;
            if (IsUnderProgramFilesX86(path))
                return false;
            if (!_env.FileExists(path))
                return false;
            return _env.Is64BitImage(path);
        }
        catch
        {
            return false;
        }
    }

    private bool IsUnderProgramFilesX86(string path)
    {
        string x86 = _env.ProgramFilesX86Path;
        if (string.IsNullOrWhiteSpace(x86))
            return false;
        try
        {
            string full = Path.GetFullPath(path);
            string root = Path.GetFullPath(x86)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    internal static bool TryReadPeMachine(string path, out ushort machine)
    {
        machine = 0;
        try
        {
            using var fs = File.OpenRead(path);
            if (fs.Length < 0x40)
                return false;
            Span<byte> dos = stackalloc byte[0x40];
            if (fs.Read(dos) < 0x40)
                return false;
            if (dos[0] != (byte)'M' || dos[1] != (byte)'Z')
                return false;
            int peOffset = BitConverter.ToInt32(dos.Slice(0x3C, 4));
            if (peOffset < 0 || peOffset > fs.Length - 6)
                return false;
            fs.Position = peOffset;
            Span<byte> pe = stackalloc byte[6];
            if (fs.Read(pe) < 6)
                return false;
            if (pe[0] != (byte)'P' || pe[1] != (byte)'E' || pe[2] != 0 || pe[3] != 0)
                return false;
            machine = BitConverter.ToUInt16(pe.Slice(4, 2));
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class AlwaysReadyHost : IEverythingHost
    {
        public EverythingHostStatus Probe() => EverythingHostStatus.Running;

        public Task<EverythingHostStatus> EnsureRunningAsync(
            EverythingStartTrigger trigger, CancellationToken cancellationToken) =>
            Task.FromResult(EverythingHostStatus.Running);

        // The fake pretends Everything is healthy and accepts the restart;
        // no test using this default may touch a live indexer.
        public Task<bool> RestartAsync() => Task.FromResult(true);
    }
}

/// <summary>
/// Production disk/IPC/process adapter. Registry view is 64-bit only
/// (Wow6432Node / Program Files (x86) are ignored). IPC ping uses
/// Everything_IsDBLoaded / GetLastError — not a query.
/// </summary>
public sealed class LiveEverythingHostEnvironment : IEverythingHostEnvironment
{
    private const uint EverythingErrorIpc = 2;

    public string ProgramFilesFallbackPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Everything",
            "Everything.exe");

    public string ProgramFilesX86Path =>
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

    public bool FileExists(string path)
    {
        try { return !string.IsNullOrWhiteSpace(path) && File.Exists(path); }
        catch { return false; }
    }

    public bool Is64BitImage(string path) => EverythingHostService.Is64BitPeFile(path);

    public bool IsIpcUp()
    {
        try
        {
            // GetMajorVersion is the SDK's documented "is IPC up?" ping.
            // IsDBLoaded was avoided: a live 1.4 host crashed the process
            // inside that export during wait-for-IPC (log: start, then silent
            // death, no CLR unhandled line).
            uint major = Native.Everything_GetMajorVersion();
            if (major > 0)
                return true;
            return Native.Everything_GetLastError() != EverythingErrorIpc;
        }
        catch
        {
            return false;
        }
    }

    public bool IsDatabaseLoaded() => IsIpcUp();

    public IReadOnlyList<string> InstallRecordPaths()
    {
        var paths = new List<string>();
        try
        {
            using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            TryAddAppPaths(hive, paths);
            TryAddUninstall(hive, paths);
            TryAddVoidtools(hive, paths);
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
        }

        return paths;
    }

    public bool TryStartHidden(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return false;
        try
        {
            if (!EverythingHostService.Is64BitPeFile(exePath))
                return false;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "-startup",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
            };
            using var process = Process.Start(psi);
            return process is not null;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            return false;
        }
    }

    /// <summary>
    /// Quiet exit command (<c>Everything.exe -exit</c>, hidden) against the
    /// running host. A missing/old DLL (PE guard) or a failed spawn fails
    /// soft as false — the caller paints nothing. The spawned launcher is
    /// transient; the service waits on IPC, never on this process.
    /// </summary>
    public bool TryExit(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return false;
        try
        {
            if (!EverythingHostService.Is64BitPeFile(exePath))
                return false;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "-exit",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
            };
            using var process = Process.Start(psi);
            return process is not null;
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
            return false;
        }
    }

    private static void TryAddAppPaths(RegistryKey hive, List<string> paths)
    {
        try
        {
            using var key = hive.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Everything.exe");
            AddCandidate(paths, key?.GetValue(null) as string);
            string? folder = key?.GetValue("Path") as string;
            if (!string.IsNullOrWhiteSpace(folder))
                AddCandidate(paths, Path.Combine(folder, "Everything.exe"));
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
        }
    }

    private static void TryAddUninstall(RegistryKey hive, List<string> paths)
    {
        try
        {
            using var key = hive.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Everything");
            AddCandidate(paths, key?.GetValue("DisplayIcon") as string);
            string? loc = key?.GetValue("InstallLocation") as string;
            if (!string.IsNullOrWhiteSpace(loc))
                AddCandidate(paths, Path.Combine(loc, "Everything.exe"));
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
        }
    }

    private static void TryAddVoidtools(RegistryKey hive, List<string> paths)
    {
        try
        {
            using var key = hive.OpenSubKey(@"SOFTWARE\voidtools\Everything");
            string? loc = key?.GetValue("InstallLocation") as string;
            if (!string.IsNullOrWhiteSpace(loc))
                AddCandidate(paths, Path.Combine(loc, "Everything.exe"));
        }
        catch (Exception ex)
        {
            AppLogger.Unexpected("everything-host", AppLogger.ErrorCategory(ex));
        }
    }

    private static void AddCandidate(List<string> paths, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;
        string trimmed = raw.Trim().Trim('"');
        int comma = trimmed.LastIndexOf(',');
        if (comma > 2)
        {
            string suffix = trimmed[(comma + 1)..].Trim();
            if (suffix.Length > 0 && suffix.All(char.IsDigit))
                trimmed = trimmed[..comma].Trim().Trim('"');
        }

        try
        {
            if (Directory.Exists(trimmed))
                trimmed = Path.Combine(trimmed, "Everything.exe");
        }
        catch { }

        if (paths.Exists(p => string.Equals(p, trimmed, StringComparison.OrdinalIgnoreCase)))
            return;
        paths.Add(trimmed);
    }

    private static class Native
    {
        private const string Dll = "Everything64.dll";

        [DllImport(Dll)]
        public static extern uint Everything_GetMajorVersion();

        [DllImport(Dll)]
        public static extern uint Everything_GetLastError();
    }
}
