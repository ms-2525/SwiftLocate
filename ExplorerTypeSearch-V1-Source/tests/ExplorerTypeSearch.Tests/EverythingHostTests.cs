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

        public bool IsIpcUp() => IpcUp;
        public bool IsDatabaseLoaded() => DbLoaded;
        public IReadOnlyList<string> InstallRecordPaths() => Records;
        public string ProgramFilesFallbackPath => Fallback;
        public string ProgramFilesX86Path => X86Root;
        public bool FileExists(string path) => Files.Contains(path);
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

    [Theory]
    [InlineData(EverythingHostStatus.Running, "Running")]
    [InlineData(EverythingHostStatus.InstalledStopped, "Not running")]
    [InlineData(EverythingHostStatus.NotInstalled, "Not installed · Need x64")]
    public void MenuSubtitle_MatchesConfirmedCopy(EverythingHostStatus status, string subtitle)
    {
        Assert.Equal(subtitle, EverythingHostService.MenuSubtitle(status));
        Assert.Equal(
            status == EverythingHostStatus.Running,
            EverythingHostService.IsRunning(status));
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
