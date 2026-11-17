using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ExplorerTypeSearch.Services;
using ExplorerTypeSearch.UI;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Performance contracts that used to be incidental. Each one pins a property
/// that is invisible in a screenshot but is the difference between a warm
/// keystroke and a cold one, so a future "cleanup" cannot quietly undo it.
/// </summary>
[Collection("LoggerSerial")]
public sealed class PerformanceContractTests : IDisposable
{
    public void Dispose() => TestTeardown.DrainLogger();

    private static void RunOnSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                TestApplication.Ensure();
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "STA thread hung.");
        Assert.True(error is null, error?.ToString());
    }

    /// <summary>
    /// Every theme brush in the design dictionaries is frozen. An unfrozen
    /// brush registers a change-notification handler per element that uses
    /// it, so assigning one to a row subscribes that row to the brush — per
    /// row, per keystroke. A frozen brush also keeps the token shareable
    /// across threads, which background icon extraction depends on.
    /// The app's resource root is a merge list (App.xaml), so the walk has to
    /// include every merged dictionary.
    /// </summary>
    [Fact]
    public void ThemeBrushes_AreFrozen()
    {
        RunOnSta(() =>
        {
            var brushes = new List<(string Key, Brush Brush)>();
            foreach ((object key, object value) in Flatten(System.Windows.Application.Current!.Resources))
            {
                if (value is Brush brush)
                    brushes.Add((key.ToString() ?? "?", brush));
            }

            Assert.NotEmpty(brushes);
            var unfrozen = brushes
                .Where(pair => !pair.Brush.IsFrozen)
                .Select(pair => pair.Key)
                .ToList();

            Assert.True(
                unfrozen.Count == 0,
                "These theme brushes are not frozen and will register change "
                + "handlers on every row that uses them: " + string.Join(", ", unfrozen));
        });
    }

    private static IEnumerable<(object Key, object Value)> Flatten(ResourceDictionary dictionary)
    {
        foreach (object key in dictionary.Keys)
            yield return (key, dictionary[key]);
        foreach (ResourceDictionary merged in dictionary.MergedDictionaries)
            foreach ((object key, object value) in Flatten(merged))
                yield return (key, value);
    }

    /// <summary>
    /// A row whose text matches nothing carries plain text, not one Run per
    /// part. Microsoft documents that an explicit Run is more expensive than
    /// plain text, and most rows in a result list match nothing.
    /// <para>
    /// Note on the assertion: setting <see cref="TextBlock.Text"/> still leaves
    /// ONE inline behind (WPF materialises a single internal Run for it). The
    /// contract is therefore "fewer inlines than parts" — with two parts the
    /// highlighted path allocates two Runs, the plain path allocates one.
    /// </para>
    /// </summary>
    [Fact]
    public void UnmatchedText_UsesPlainText_NotRuns()
    {
        RunOnSta(() =>
        {
            var text = new TextBlock();
            HighlightPartsBehavior.SetGapBrush(text, Brushes.White);

            // Two adjacent non-match parts: they must rejoin into one plain
            // string instead of one Run per part.
            HighlightPartsBehavior.SetParts(text,
            [
                new MatchHighlighter.NamePart("report", false),
                new MatchHighlighter.NamePart(".pdf", false),
            ]);

            Assert.Equal("report.pdf", text.Text);
            Assert.True(
                text.Inlines.Count < 2,
                $"Expected plain text (fewer inlines than the 2 parts), but got {text.Inlines.Count} inline(s).");
        });
    }

    /// <summary>
    /// A matched row still highlights: the runs are the mechanism, so this
    /// guards the fast path above from swallowing real highlights.
    /// </summary>
    [Fact]
    public void MatchedText_StillSplitsIntoRuns()
    {
        RunOnSta(() =>
        {
            var text = new TextBlock();
            HighlightPartsBehavior.SetGapBrush(text, Brushes.White);

            HighlightPartsBehavior.SetParts(text,
            [
                new MatchHighlighter.NamePart("re", true),
                new MatchHighlighter.NamePart("port", false),
            ]);

            Assert.Equal(2, text.Inlines.Count);
            var runs = text.Inlines.OfType<System.Windows.Documents.Run>().ToList();
            Assert.Equal("re", runs[0].Text);
            Assert.Equal("port", runs[1].Text);
        });
    }

    /// <summary>
    /// A key event is a value type. It is built inside the low-level hook
    /// callback, where an allocation could trigger a GC while the callback is
    /// holding up the system-wide input chain — and the documented failure mode
    /// there is that Windows removes the hook silently and permanently.
    /// </summary>
    [Fact]
    public void KeyboardEvent_IsAValueType_SoTheHookNeverAllocates()
    {
        Assert.True(typeof(KeyboardEvent).IsValueType,
            "KeyboardEvent must stay a struct: a reference type allocates per keystroke inside the hook callback.");
    }

    /// <summary>
    /// A cached per-file icon is served without touching the disk again. The
    /// lookup is the hot path for rows carrying an exe/lnk/ico glyph, and the
    /// existence probe it used to do first is a syscall per row.
    /// </summary>
    [Fact]
    public void CachedPerFileIcon_IsServedWithoutDiskAccess()
    {
        using var fixture = new TempFolder();
        string exe = fixture.Write("tool.exe", "not a real exe");

        ImageSource? first = SystemFileIcons.Lookup("tool.exe", exe, isFolder: false);
        Assert.NotNull(first);

        // Delete the file. A cached answer must still come back: the lookup is
        // allowed to serve a stale icon (the row is still showing that path)
        // rather than pay a syscall on every repaint.
        File.Delete(exe);

        ImageSource? second = SystemFileIcons.Lookup("tool.exe", exe, isFolder: false);
        Assert.Same(first, second);
    }

    /// <summary>Scratch directory with the files a test writes.</summary>
    private sealed class TempFolder : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(), "swiftlocate-perf-" + Guid.NewGuid().ToString("N"));

        public string Write(string name, string content)
        {
            Directory.CreateDirectory(_root);
            string path = Path.Combine(_root, name);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, recursive: true); } catch { }
        }
    }
}
