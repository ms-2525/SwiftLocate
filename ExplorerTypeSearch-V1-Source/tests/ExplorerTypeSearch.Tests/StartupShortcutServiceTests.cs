using System.IO;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Covers the tray / lens "Start on login" logic against a throwaway temp
/// folder — never the real user Startup folder.
/// </summary>
public sealed class StartupShortcutServiceTests : IDisposable
{
    private readonly string _dir;

    public StartupShortcutServiceTests()
    {
        _dir = Path.Combine(
            Path.GetTempPath(),
            "ets-startup-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private string MakeExeStub(string name = "SwiftLocate.exe")
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, "stub");
        return path;
    }

    [Fact]
    public void Enable_CreatesOneShortcut_AndRewritesTarget()
    {
        string first = MakeExeStub("first.exe");
        string second = MakeExeStub("second.exe");
        string lnk = Path.Combine(_dir, StartupShortcutService.ShortcutFileName);

        Assert.True(StartupShortcutService.Enable(_dir, first));
        Assert.True(File.Exists(lnk));
        Assert.Equal(first, ReadShortcutTarget(lnk), ignoreCase: true);

        // Enabling again must not duplicate, and must retarget THIS exe
        // (Debug/Release/publish switch — ONE EXE RULE).
        Assert.True(StartupShortcutService.Enable(_dir, second));
        Assert.Single(Directory.GetFiles(_dir, "*.lnk"));
        Assert.Equal(second, ReadShortcutTarget(lnk), ignoreCase: true);
        Assert.Equal(
            Path.GetDirectoryName(second),
            ReadShortcutWorkingDirectory(lnk),
            ignoreCase: true);
    }

    [Fact]
    public void Disable_RemovesShortcut_AndToleratesAMissingOne()
    {
        string lnk = Path.Combine(_dir, StartupShortcutService.ShortcutFileName);

        Assert.True(StartupShortcutService.Enable(_dir, MakeExeStub()));
        Assert.True(File.Exists(lnk));

        Assert.True(StartupShortcutService.Disable(_dir));
        Assert.False(File.Exists(lnk));

        Assert.True(StartupShortcutService.Disable(_dir));
    }

    [Fact]
    public void Enable_FailsGracefullyOnBadInputs()
    {
        Assert.False(StartupShortcutService.Enable(null, "x"));
        Assert.False(StartupShortcutService.Enable(_dir, null));
        Assert.False(StartupShortcutService.Enable(_dir, Path.Combine(_dir, "missing.exe")));
        Assert.False(StartupShortcutService.Disable(null));
    }

    [Fact]
    public void ShortcutFileName_IsSwiftLocate()
    {
        Assert.Equal("SwiftLocate.lnk", StartupShortcutService.ShortcutFileName);
        Assert.EndsWith(
            StartupShortcutService.ShortcutFileName,
            StartupShortcutService.ShortcutPath,
            StringComparison.OrdinalIgnoreCase);
    }

    private static string ReadShortcutTarget(string lnkPath)
    {
        dynamic shortcut = OpenShortcut(lnkPath);
        return (string)shortcut.TargetPath;
    }

    private static string ReadShortcutWorkingDirectory(string lnkPath)
    {
        dynamic shortcut = OpenShortcut(lnkPath);
        return (string)shortcut.WorkingDirectory;
    }

    private static object OpenShortcut(string lnkPath)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("WScript.Shell ProgID missing.");
        dynamic shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("WScript.Shell create failed.");
        return shell.CreateShortcut(lnkPath);
    }
}
