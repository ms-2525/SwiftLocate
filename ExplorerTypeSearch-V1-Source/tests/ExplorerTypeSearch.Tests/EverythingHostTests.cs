using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Everything x64 host: locate, IPC-up, one-shot start. External-system
/// carve-out: voidtools internals are not tested — only OUR handling of
/// IPC up/down, missing exe, 32-bit, start failure, and timeout.
/// </summary>
[Collection("LoggerSerial")]
public sealed class EverythingHostTests : IDisposable
{
    private readonly string _dir;

    public EverythingHostTests()
    {
        _dir = Path.Combine(
            Path.GetTempPath(),
            "ets-everything-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private sealed class FakeEnv : IEverythingHostEnvironment
    {
        public bool IpcUp;
        public bool DbLoaded;
        public readonly List<string> Records = new();
        public string Fallback = string.Empty;
        public string X86Root = @"C:\Program Files (x86)\";
        public readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> X64 = new(StringComparer.OrdinalIgnoreCase);
        public int StartCalls;
        public string? LastStarted;
        public bool StartResult = true;
        public Action? OnStart;
        public Exception? StartThrows;

        /// <summary>Next N IsIpcUp calls throw (stale-index / IPC failure).</summary>
        public int FailIpcCalls;
        /// <summary>IsDatabaseLoaded always throws (DB-health failure).</summary>
        public Exception? DbThrows;
        /// <summary>InstallRecordPaths throws after this many good calls.</summary>
        public int SucceedRecordCalls = int.MaxValue;
        private int _recordCalls;
        /// <summary>FileExists answers true this many times, then false.</summary>
        public int SucceedFileExistsCalls = int.MaxValue;
        private int _fileExistsCalls;
        /// <summary>FileExists always throws (unreadable FS layer).</summary>
        public bool FileExistsThrows;

        public bool IsIpcUp()
        {
            if (FailIpcCalls > 0)
            {
                FailIpcCalls--;
                throw new IOException("ipc down");
            }
            return IpcUp;
        }
        public bool IsDatabaseLoaded() => DbThrows is not null ? throw DbThrows : DbLoaded;
        public IReadOnlyList<string> InstallRecordPaths()
        {
            if (++_recordCalls > SucceedRecordCalls)
                throw new IOException("records unreadable");
            return Records;
        }
        public string ProgramFilesFallbackPath => Fallback;
        public string ProgramFilesX86Path => X86Root;
        public bool FileExists(string path)
        {
            if (FileExistsThrows)
                throw new IOException("fs unreadable");
            return ++_fileExistsCalls <= SucceedFileExistsCalls && Files.Contains(path);
        }
        public bool Is64BitImage(string path) => X64.Contains(path);

        public bool TryStartHidden(string exePath)
        {
            if (StartThrows is not null)
                throw StartThrows;
            StartCalls++;
            LastStarted = exePath;
            OnStart?.Invoke();
            return StartResult;
        }

        /// <summary>
        /// Quiet exit (Everything row): calls + last path + outcome. OnExit
        /// lets a test flip IpcUp false (the exit landed).
        /// </summary>
        public int ExitCalls;
        public string? LastExitedPath;
        public bool ExitResult = true;
        public Exception? ExitThrows;
        public Action? OnExit;

        public bool TryExit(string exePath)
        {
            if (ExitThrows is not null)
                throw ExitThrows;
            ExitCalls++;
            LastExitedPath = exePath;
            OnExit?.Invoke();
            return ExitResult;
        }

        public void AddX64(string path)
        {
            Files.Add(path);
            X64.Add(path);
        }

        public void AddX86(string path) => Files.Add(path);
    }

    private static EverythingHostService Host(FakeEnv env, int timeoutMs = 200) =>
        new(env, TimeSpan.FromMilliseconds(timeoutMs));

    [Theory]
    [InlineData(false, false, EverythingHostStatus.NotInstalled)]
    [InlineData(false, true, EverythingHostStatus.InstalledStopped)]
    [InlineData(true, true, EverythingHostStatus.Running)]
    [InlineData(true, false, EverythingHostStatus.Running)]
    public void Probe_StatusMatrix(bool ipcUp, bool hasX64, EverythingHostStatus expected)
    {
        var env = new FakeEnv { IpcUp = ipcUp };
        if (hasX64)
        {
            string exe = @"C:\Program Files\Everything\Everything.exe";
            env.AddX64(exe);
            env.Fallback = exe;
        }

        Assert.Equal(expected, Host(env).Probe());
    }

    [Fact]
    public void Probe_32BitOnly_IsNotInstalled()
    {
        var env = new FakeEnv();
        string exe = @"D:\Tools\Everything\Everything.exe";
        env.AddX86(exe);
        env.Records.Add(exe);
        Assert.Equal(EverythingHostStatus.NotInstalled, Host(env).Probe());
    }

    [Fact]
    public void Probe_ProgramFilesX86_IsIgnoredEvenIfMarked64()
    {
        var env = new FakeEnv { X86Root = @"C:\Program Files (x86)" };
        string exe = @"C:\Program Files (x86)\Everything\Everything.exe";
        env.AddX64(exe);
        env.Records.Add(exe);
        Assert.Equal(EverythingHostStatus.NotInstalled, Host(env).Probe());
    }

    [Fact]
    public async Task Probe_InstallRecordWinsAnyFolder_ThenFallback()
    {
        var env = new FakeEnv();
        string custom = @"D:\Apps\Everything\Everything.exe";
        string fallback = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(custom);
        env.AddX64(fallback);
        env.Records.Add(custom);
        env.Fallback = fallback;

        var host = Host(env);
        Assert.Equal(EverythingHostStatus.InstalledStopped, host.Probe());

        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };
        Assert.Equal(
            EverythingHostStatus.Running,
            await host.EnsureRunningAsync(EverythingStartTrigger.Search, CancellationToken.None));
        Assert.Equal(custom, env.LastStarted);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_SkipsWhenAlreadyRunning()
    {
        var env = new FakeEnv { IpcUp = true, DbLoaded = true };
        env.AddX64(@"C:\Program Files\Everything\Everything.exe");
        env.Fallback = @"C:\Program Files\Everything\Everything.exe";
        var host = Host(env);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Launch, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.Running, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_StartsOnceWhenStopped()
    {
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };
        var host = Host(env);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Launch, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.Running, status);
        Assert.Equal(1, env.StartCalls);
        Assert.Equal(exe, env.LastStarted);
    }

    [Fact]
    public async Task EnsureRunning_Refuses32Bit_DoesNotStart()
    {
        var env = new FakeEnv();
        string exe = @"D:\Everything\Everything.exe";
        env.AddX86(exe);
        env.Records.Add(exe);
        var host = Host(env);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.NotInstalled, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_StartFailure_StaysStopped()
    {
        var env = new FakeEnv { StartResult = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 50);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.InstalledStopped, status);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_StartThrows_FailSoft()
    {
        var env = new FakeEnv { StartThrows = new IOException("denied") };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 50);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Launch, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.InstalledStopped, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_Timeout_DoesNotThrow()
    {
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 40);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.InstalledStopped, status);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_KeystrokeBurst_StartsOnce()
    {
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };
        var host = Host(env);

        var tasks = Enumerable.Range(0, 8)
            .Select(_ => host.EnsureRunningAsync(
                EverythingStartTrigger.Search, CancellationToken.None));
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.Equal(EverythingHostStatus.Running, r));
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_LaunchThenSearch_AtMostTwoStartsWhenLaunchFails()
    {
        var env = new FakeEnv { StartResult = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 40);

        var launch = await host.EnsureRunningAsync(
            EverythingStartTrigger.Launch, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.InstalledStopped, launch);
        Assert.Equal(1, env.StartCalls);

        env.StartResult = true;
        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };
        var search = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.Running, search);
        Assert.Equal(2, env.StartCalls);

        var burst = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.Running, burst);
        Assert.Equal(2, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_MenuTrigger_StartsWhenStopped()
    {
        // Owner decision 2026-09-16: the lens-menu Everything row click
        // starts a stopped engine (explicit user action).
        var env = new FakeEnv { IpcUp = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };

        var status = await Host(env).EnsureRunningAsync(
            EverythingStartTrigger.Menu, CancellationToken.None);

        Assert.Equal(EverythingHostStatus.Running, status);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_MenuTrigger_DoesNotConsumeSearchOneShot()
    {
        var env = new FakeEnv { StartResult = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 40);

        var search = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.InstalledStopped, search);
        Assert.Equal(1, env.StartCalls);

        env.StartResult = true;
        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };
        var menu = await host.EnsureRunningAsync(
            EverythingStartTrigger.Menu, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.Running, menu);
        Assert.Equal(2, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_MenuTrigger_RepeatClicksEachRetry()
    {
        // Explicit clicks are always allowed: a failed start does not burn
        // the menu trigger (unlike the one-shot Search trigger).
        var env = new FakeEnv { StartResult = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 40);

        Assert.Equal(
            EverythingHostStatus.InstalledStopped,
            await host.EnsureRunningAsync(EverythingStartTrigger.Menu, CancellationToken.None));
        Assert.Equal(
            EverythingHostStatus.InstalledStopped,
            await host.EnsureRunningAsync(EverythingStartTrigger.Menu, CancellationToken.None));
        Assert.Equal(2, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_MenuTrigger_NotInstalled_NeverStarts()
    {
        var env = new FakeEnv { IpcUp = false };

        var status = await Host(env).EnsureRunningAsync(
            EverythingStartTrigger.Menu, CancellationToken.None);

        Assert.Equal(EverythingHostStatus.NotInstalled, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_AfterRunningThenStopped_StartsOncePerDownEpisode()
    {
        var env = new FakeEnv { IpcUp = true, DbLoaded = true };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env);

        Assert.Equal(
            EverythingHostStatus.Running,
            await host.EnsureRunningAsync(EverythingStartTrigger.Launch, CancellationToken.None));
        Assert.Equal(0, env.StartCalls);

        env.IpcUp = false;
        env.DbLoaded = false;
        env.OnStart = () => { env.IpcUp = true; env.DbLoaded = true; };

        Assert.Equal(
            EverythingHostStatus.Running,
            await host.EnsureRunningAsync(EverythingStartTrigger.Search, CancellationToken.None));
        Assert.Equal(1, env.StartCalls);

        env.IpcUp = false;
        env.DbLoaded = false;
        Assert.Equal(
            EverythingHostStatus.Running,
            await host.EnsureRunningAsync(EverythingStartTrigger.Search, CancellationToken.None));
        Assert.Equal(2, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_StillDown_DoesNotStartAgain()
    {
        var env = new FakeEnv { StartResult = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 40);

        Assert.Equal(
            EverythingHostStatus.InstalledStopped,
            await host.EnsureRunningAsync(EverythingStartTrigger.Search, CancellationToken.None));
        Assert.Equal(1, env.StartCalls);

        Assert.Equal(
            EverythingHostStatus.InstalledStopped,
            await host.EnsureRunningAsync(EverythingStartTrigger.Search, CancellationToken.None));
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_CancelledWait_DoesNotPreventInFlightStart()
    {
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        env.OnStart = () => started.TrySetResult();
        var host = Host(env, timeoutMs: 2000);

        using var cts = new CancellationTokenSource();
        var first = host.EnsureRunningAsync(EverythingStartTrigger.Search, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        env.IpcUp = true;
        env.DbLoaded = true;
        var second = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.Running, second);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public void Probe_BlankRecord_Skipped_FallsBackToValid()
    {
        // A blank install-record line is skipped, never probed as a path.
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Records.Add(string.Empty);
        env.Records.Add(exe);

        Assert.Equal(EverythingHostStatus.InstalledStopped, Host(env).Probe());
    }

    [Fact]
    public void Probe_RecordedButMissingFile_Skipped()
    {
        // A recorded path whose file is gone counts as nothing — without a
        // fallback the engine is NotInstalled, not "stopped".
        var env = new FakeEnv();
        env.Records.Add(@"D:\Old\Everything\Everything.exe");

        Assert.Equal(EverythingHostStatus.NotInstalled, Host(env).Probe());
    }

    [Fact]
    public void Probe_EnvThrowsOnce_FailSoft_ThenRecovers()
    {
        // A throwing IPC probe fails soft (NotInstalled, never a crash) and
        // the next probe works normally once the environment recovers.
        var env = new FakeEnv { FailIpcCalls = 1 };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env);

        Assert.Equal(EverythingHostStatus.NotInstalled, host.Probe());
        Assert.Equal(EverythingHostStatus.InstalledStopped, host.Probe());
    }

    [Fact]
    public async Task EnsureRunning_EnvThrowsOnce_ReturnsProbeVerdictWithoutStart()
    {
        // A throwing environment inside Ensure is contained by Probe's own
        // fail-soft: no launch is attempted, the probe verdict is returned,
        // nothing propagates to the caller.
        var env = new FakeEnv { FailIpcCalls = 1 };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;

        var status = await Host(env).EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.NotInstalled, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_LocateThrowsMidStart_FailSoftWithoutStart()
    {
        // Install records become unreadable between Probe and start (the
        // cached path fails revalidation, re-enumeration throws): no launch
        // is attempted, verdict is NotInstalled.
        var env = new FakeEnv { SucceedRecordCalls = 1, SucceedFileExistsCalls = 2 };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 50);

        Assert.Equal(EverythingHostStatus.InstalledStopped, host.Probe());
        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.NotInstalled, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_DbPollThrows_StaysStopped()
    {
        // The database-health read dies while waiting for IPC: the start is
        // abandoned as InstalledStopped, never reported Running.
        var env = new FakeEnv { DbThrows = new IOException("db unreadable") };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 50);

        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.InstalledStopped, status);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_FileVanishesMidStart_RefusesWithoutStart()
    {
        // The exe disappears between Probe and start (uninstall racing the
        // app): refuse to launch, verdict NotInstalled.
        var env = new FakeEnv { SucceedFileExistsCalls = 2 };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        var host = Host(env, timeoutMs: 50);

        Assert.Equal(EverythingHostStatus.InstalledStopped, host.Probe());
        var status = await host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);
        Assert.Equal(EverythingHostStatus.NotInstalled, status);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task EnsureRunning_SearchJoinsFailedLaunch_RetriesOnceAndRecovers()
    {
        // A Search request arriving while a Launch start is still polling
        // joins it (no second process); when the launch times out, the
        // Search retries exactly once — and recovers when the engine answers.
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnStart = () =>
        {
            if (env.StartCalls >= 2)
            {
                env.IpcUp = true;
                env.DbLoaded = true;
            }
        };
        var host = Host(env, timeoutMs: 500);

        var launch = host.EnsureRunningAsync(
            EverythingStartTrigger.Launch, CancellationToken.None);
        var search = host.EnsureRunningAsync(
            EverythingStartTrigger.Search, CancellationToken.None);

        Assert.Equal(EverythingHostStatus.InstalledStopped, await launch);
        Assert.Equal(EverythingHostStatus.Running, await search);
        Assert.Equal(2, env.StartCalls);
    }

    [Fact]
    public void Probe_EmptyX86Root_SkipsX86Check()
    {
        // No x86 program-files known: nothing is excluded, the x64 record wins.
        var env = new FakeEnv { X86Root = string.Empty };
        string exe = @"D:\Tools\Everything\Everything.exe";
        env.AddX64(exe);
        env.Records.Add(exe);

        Assert.Equal(EverythingHostStatus.InstalledStopped, Host(env).Probe());
    }

    [Fact]
    public void Probe_UnparseableRecordPath_Skipped()
    {
        // A record with illegal characters never matches anything and never
        // throws out of Probe — the valid record still wins.
        var env = new FakeEnv();
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Records.Add("C:\\bad\0path\\Everything.exe");
        env.Records.Add(exe);

        Assert.Equal(EverythingHostStatus.InstalledStopped, Host(env).Probe());
    }

    [Theory]
    [InlineData("tiny.bin", 0)]
    [InlineData("zeros.bin", 1)]
    [InlineData("badsig.bin", 2)]
    [InlineData("badoffset.bin", 3)]
    public void Is64BitPeFile_RejectsMalformedHeaders(string file, int kind)
    {
        // Too short for a DOS header / no MZ magic / wrong PE signature /
        // PE offset past end-of-file: never detected as x64, never throws.
        string path = Path.Combine(_dir, file);
        switch (kind)
        {
            case 0:
                File.WriteAllBytes(path, new byte[] { (byte)'M', (byte)'Z' });
                break;
            case 1:
                File.WriteAllBytes(path, new byte[0x80]);
                break;
            case 3:
                var truncated = new byte[0x80];
                truncated[0] = (byte)'M';
                truncated[1] = (byte)'Z';
                BitConverter.GetBytes(0x1000).CopyTo(truncated, 0x3C);
                File.WriteAllBytes(path, truncated);
                break;
            default:
                var bytes = new byte[0x80];
                bytes[0] = (byte)'M';
                bytes[1] = (byte)'Z';
                BitConverter.GetBytes(0x40).CopyTo(bytes, 0x3C);
                bytes[0x40] = (byte)'X';
                bytes[0x41] = (byte)'X';
                File.WriteAllBytes(path, bytes);
                break;
        }

        Assert.False(EverythingHostService.Is64BitPeFile(path));
    }

    [Fact]
    public void Probe_FileLayerThrows_FailClosed()
    {
        // An unreadable file layer fails each candidate closed: without a
        // usable path the verdict is NotInstalled, never a crash.
        var env = new FakeEnv { FileExistsThrows = true };
        env.Records.Add(@"C:\Program Files\Everything\Everything.exe");
        env.Fallback = @"C:\Program Files\Everything\Everything.exe";

        Assert.Equal(EverythingHostStatus.NotInstalled, Host(env).Probe());
    }

    [Fact]
    public void LiveEnvironment_ReadOnlyProbes_NeverThrow()
    {
        // The REAL environment adapter's read-only probes (registry reads,
        // PE header sniff, path queries) must never throw, whatever the box
        // looks like. Process-spawning (TryStartHidden) is deliberately NOT
        // exercised here — the live suite owns real starts.
        var env = new LiveEverythingHostEnvironment();

        var exception = Record.Exception(() =>
        {
            _ = env.IsIpcUp();
            _ = env.IsDatabaseLoaded();
            _ = env.InstallRecordPaths();
            Assert.False(string.IsNullOrWhiteSpace(env.ProgramFilesFallbackPath));
            Assert.False(string.IsNullOrWhiteSpace(env.ProgramFilesX86Path));
            string self = typeof(EverythingHostTests).Assembly.Location;
            Assert.True(env.FileExists(self));
            Assert.Equal(EverythingHostService.Is64BitPeFile(self), env.Is64BitImage(self));
            Assert.False(env.FileExists("C:\\ets-definitely-missing-\\nope.exe"));
        });
        Assert.Null(exception);
    }

    [Theory]
    [InlineData(EverythingHostStatus.Running, "Running · Click to restart Everything")]
    [InlineData(EverythingHostStatus.InstalledStopped, "Not running · Click to start")]
    [InlineData(EverythingHostStatus.NotInstalled, "Not installed · Need x64")]
    public void MenuSubtitle_MatchesConfirmedCopy(EverythingHostStatus status, string subtitle)
    {
        Assert.Equal(subtitle, EverythingHostService.MenuSubtitle(status));
        Assert.Equal(
            status == EverythingHostStatus.Running,
            EverythingHostService.IsRunning(status));
    }

    [Fact]
    public async Task Restart_Running_ExitsThenStarts_ReturnsTrue()
    {
        var env = new FakeEnv { IpcUp = true };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnExit = () => env.IpcUp = false;
        env.OnStart = () => env.IpcUp = true;

        Assert.True(await Host(env).RestartAsync());

        Assert.Equal(1, env.ExitCalls);
        Assert.Equal(exe, env.LastExitedPath);
        Assert.Equal(1, env.StartCalls);
        Assert.Equal(exe, env.LastStarted);
    }

    [Theory]
    [InlineData(false, false)] // NotInstalled: no x64 install recorded.
    [InlineData(false, true)]  // InstalledStopped: x64 present, IPC down.
    public async Task Restart_NotRunning_IsNoOp_NeverExitsOrStarts(
        bool ipcUp, bool hasX64)
    {
        // "Do nothing" (owner decision 2026-09-15): the row must never
        // launch Everything — a stopped engine is left exactly as it is.
        var env = new FakeEnv { IpcUp = ipcUp };
        if (hasX64)
        {
            string exe = @"C:\Program Files\Everything\Everything.exe";
            env.AddX64(exe);
            env.Fallback = exe;
        }

        Assert.False(await Host(env).RestartAsync());
        Assert.Equal(0, env.ExitCalls);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task Restart_ExitThrows_FailsSoft_NeverStarts()
    {
        var env = new FakeEnv { IpcUp = true, ExitThrows = new IOException("spawn failed") };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;

        Assert.False(await Host(env).RestartAsync());
        Assert.Equal(0, env.ExitCalls);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task Restart_IpcNeverDrops_ReturnsFalse_NeverDoubleStarts()
    {
        // The exit command launched but the IPC ping never went quiet: the
        // service must NOT start a second instance on top of a live one.
        var env = new FakeEnv { IpcUp = true };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;

        Assert.False(await Host(env, 150).RestartAsync());
        Assert.Equal(1, env.ExitCalls);
        Assert.Equal(0, env.StartCalls);
    }

    [Fact]
    public async Task Restart_StartFails_ReturnsFalse()
    {
        var env = new FakeEnv { IpcUp = true, StartResult = false };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnExit = () => env.IpcUp = false;

        Assert.False(await Host(env).RestartAsync());
        Assert.Equal(1, env.ExitCalls);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public async Task Restart_ConcurrentClicks_ShareOneInFlightRestart()
    {
        using var holdExit = new ManualResetEventSlim(false);
        var env = new FakeEnv { IpcUp = true };
        string exe = @"C:\Program Files\Everything\Everything.exe";
        env.AddX64(exe);
        env.Fallback = exe;
        env.OnExit = () => { holdExit.Wait(); env.IpcUp = false; };
        env.OnStart = () => env.IpcUp = true;
        var host = Host(env);

        Task<bool> first = host.RestartAsync();
        Task<bool> second = host.RestartAsync();
        Assert.Same(first, second);
        holdExit.Set();

        Assert.True(await first);
        Assert.Equal(1, env.ExitCalls);
        Assert.Equal(1, env.StartCalls);
    }

    [Fact]
    public void UnavailableSentence_IsNeedX64()
    {
        Assert.Equal(
            "Everything x64 is not installed. Need x64.",
            EverythingHostService.UnavailableSentence);
    }

    [Fact]
    public void Is64BitPeFile_ReadsMachineType()
    {
        string amd = Path.Combine(_dir, "amd64.exe");
        string x86 = Path.Combine(_dir, "x86.exe");
        string junk = Path.Combine(_dir, "junk.bin");
        WritePe(amd, 0x8664);
        WritePe(x86, 0x14C);
        File.WriteAllText(junk, "not a pe");

        Assert.True(EverythingHostService.Is64BitPeFile(amd));
        Assert.False(EverythingHostService.Is64BitPeFile(x86));
        Assert.False(EverythingHostService.Is64BitPeFile(junk));
        Assert.False(EverythingHostService.Is64BitPeFile(Path.Combine(_dir, "missing.exe")));
        Assert.False(EverythingHostService.Is64BitPeFile(null!));
    }

    private static void WritePe(string path, ushort machine)
    {
        var bytes = new byte[0x80];
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        BitConverter.GetBytes(0x40).CopyTo(bytes, 0x3C);
        bytes[0x40] = (byte)'P';
        bytes[0x41] = (byte)'E';
        BitConverter.GetBytes(machine).CopyTo(bytes, 0x44);
        File.WriteAllBytes(path, bytes);
    }
}
