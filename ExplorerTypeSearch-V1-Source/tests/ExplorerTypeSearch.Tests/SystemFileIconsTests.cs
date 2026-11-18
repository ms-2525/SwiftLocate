using System.Windows.Media;
using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// System-icon contract (owner requirement 2026-09-10: rows show the icon
/// Explorer itself shows, via SHGetFileInfo — no hand-kept extension
/// table). Pins: every lookup returns a usable frozen icon, extension
/// results are shared instances (extraction happens once per type), and
/// the lookup never throws on junk input (it degrades to blank upstream).
/// Shell-dependent by nature — these assert SHAPE (non-null, cached,
/// frozen), never which exact pixels Windows assigns a type.
/// </summary>
public sealed class SystemFileIconsTests
{
    [Fact]
    public void Folder_ReturnsIcon()
    {
        Assert.NotNull(SystemFileIcons.Lookup("Documents", @"C:\Docs", isFolder: true));
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("report.xlsx")]
    [InlineData("slides.pptx")]
    [InlineData("paper.pdf")]
    [InlineData("photo.png")]
    [InlineData("backup.zip")]
    [InlineData("song.mp3")]
    [InlineData("film.mkv")]
    [InlineData("app.cs")]
    public void KnownExtension_ReturnsIcon_WithoutDiskAccess(string fileName)
    {
        // No such file exists: the registered TYPE icon must resolve purely
        // from the registry (SHGFI_USEFILEATTRIBUTES).
        Assert.NotNull(SystemFileIcons.Lookup(fileName, @"C:\NoSuchDir\" + fileName, isFolder: false));
    }

    [Theory]
    [InlineData("file.unknownext123")]
    [InlineData("noextension")]
    [InlineData("")]
    public void UnknownOrMissingExtension_ReturnsGenericIcon_NeverNull(string fileName)
    {
        Assert.NotNull(SystemFileIcons.Lookup(fileName, null, isFolder: false));
    }

    [Fact]
    public void NullName_NeverThrows_ReturnsGenericIcon()
    {
        Assert.NotNull(SystemFileIcons.Lookup(null, null, isFolder: false));
    }

    [Fact]
    public void ExtensionLookup_IsCached_SameInstance()
    {
        var first = SystemFileIcons.Lookup("a.txt", null, isFolder: false);
        var second = SystemFileIcons.Lookup("b.txt", null, isFolder: false);

        Assert.NotNull(first);
        Assert.Same(first, second);
    }

    [Fact]
    public void TryGetCached_AnswersOnlyFromTheCache_SoTheUiThreadNeverCallsTheShell()
    {
        var looked = SystemFileIcons.Lookup("a.csv", null, isFolder: false);

        Assert.Same(looked, SystemFileIcons.TryGetCached("other.CSV", @"C:\x\other.CSV", isFolder: false));
        Assert.Same(SystemFileIcons.Lookup("d", @"C:\d", isFolder: true),
            SystemFileIcons.TryGetCached("e", @"C:\e", isFolder: true));
        // A per-file type is never answered with the type icon: the real file
        // may carry its own glyph, so an unseen path goes to the worker.
        Assert.Null(SystemFileIcons.TryGetCached("tool.exe", @"C:\NoSuchDir\never-seen-tool.exe", isFolder: false));
        Assert.Null(SystemFileIcons.TryGetCached("x.zz-never-seen-ext", null, isFolder: false));
    }

    [Fact]
    public void ExtensionLookup_IsCaseInsensitive()
    {
        var lower = SystemFileIcons.Lookup("report.xlsx", null, isFolder: false);
        var upper = SystemFileIcons.Lookup("REPORT.XLSX", null, isFolder: false);

        Assert.NotNull(lower);
        Assert.Same(lower, upper);
    }

    [Fact]
    public void FolderIcon_IsCached_SameInstance()
    {
        var first = SystemFileIcons.Lookup("A", @"C:\A", isFolder: true);
        var second = SystemFileIcons.Lookup("B", @"D:\B", isFolder: true);

        Assert.NotNull(first);
        Assert.Same(first, second);
    }

    [Fact]
    public void RealExeByPath_ReturnsOwnIcon()
    {
        // A file with its OWN icon resolves by path, like Explorer — the
        // test host itself always exists.
        string exe = Environment.ProcessPath ?? typeof(object).Assembly.Location;

        Assert.NotNull(SystemFileIcons.Lookup("testhost.exe", exe, isFolder: false));
    }

    [Fact]
    public async Task Request_ResolvesOnTheIconWorker_SoTheUiThreadNeverWaits()
    {
        // Owner report 2026-11-17: a slow shell icon froze typing. The request
        // must run OFF the calling thread and hand back a frozen source.
        var done = new TaskCompletionSource<ImageSource?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        int caller = Environment.CurrentManagedThreadId;
        bool offCaller = false;

        SystemFileIcons.Request("notes.txt", null, isFolder: false, icon =>
        {
            offCaller = Environment.CurrentManagedThreadId != caller;
            done.TrySetResult(icon);
        });

        ImageSource? icon = await done.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.NotNull(icon);
        Assert.True(icon!.IsFrozen);
        Assert.True(offCaller);
    }

    [Fact]
    public void ReturnedIcons_AreFrozen_ShareableAcrossThreads()
    {
        var icon = SystemFileIcons.Lookup("notes.txt", null, isFolder: false);

        Assert.NotNull(icon);
        Assert.True(icon!.IsFrozen);
    }
}
