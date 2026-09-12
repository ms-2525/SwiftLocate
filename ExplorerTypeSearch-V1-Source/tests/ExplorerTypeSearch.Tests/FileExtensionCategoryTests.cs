using ExplorerTypeSearch.Services;
using Xunit;

namespace ExplorerTypeSearch.Tests;

/// <summary>
/// Extension → pill-category contract (preview.html parity, owner table
/// 2026-09-11). Pins every category's representative extensions, the
/// overlap resolutions (folder wins; ".url" → Shortcut; ".html" → Web),
/// case-insensitivity, and the pill/label derivations.
/// </summary>
public sealed class FileExtensionCategoryTests
{
    [Theory]
    [InlineData("plan.xlsx", FileCategory.Excel)]
    [InlineData("data.CSV", FileCategory.Excel)]
    [InlineData("report.docx", FileCategory.Word)]
    [InlineData("notes.odt", FileCategory.Word)]
    [InlineData("deck.pptx", FileCategory.PowerPoint)]
    [InlineData("slides.key", FileCategory.PowerPoint)]
    [InlineData("India.pdf", FileCategory.Pdf)]
    [InlineData("readme.txt", FileCategory.Text)]
    [InlineData("Indian Notes.md", FileCategory.Text)]
    [InlineData("app.cs", FileCategory.Code)]
    [InlineData("view.xaml", FileCategory.Code)]
    [InlineData("photo.jpg", FileCategory.Image)]
    [InlineData("icon.svg", FileCategory.Image)]
    [InlineData("song.mp3", FileCategory.Audio)]
    [InlineData("clip.mp4", FileCategory.Video)]
    [InlineData("backup.zip", FileCategory.Archive)]
    [InlineData("setup.exe", FileCategory.Executable)]
    [InlineData("run.bat", FileCategory.Executable)]
    [InlineData("link.lnk", FileCategory.Shortcut)]
    [InlineData("data.db", FileCategory.Database)]
    [InlineData("page.mhtml", FileCategory.Web)]
    [InlineData("lib.dll", FileCategory.System)]
    [InlineData("app.ini", FileCategory.System)]
    [InlineData("font.woff2", FileCategory.Font)]
    [InlineData("mystery.xyz", FileCategory.Other)]
    [InlineData("noextension", FileCategory.Other)]
    public void Classify_MapsExtension_ToCategory(string name, FileCategory expected)
    {
        Assert.Equal(expected, FileExtensionCategory.Classify(name, false));
    }

    [Fact]
    public void Classify_Folder_WinsOverExtension()
    {
        Assert.Equal(FileCategory.Folder, FileExtensionCategory.Classify("backup.zip", true));
    }

    [Fact]
    public void Classify_Overlap_UrlIsShortcut_HtmlIsWeb()
    {
        Assert.Equal(FileCategory.Shortcut, FileExtensionCategory.Classify("site.url", false));
        Assert.Equal(FileCategory.Web, FileExtensionCategory.Classify("page.html", false));
        Assert.Equal(FileCategory.Web, FileExtensionCategory.Classify("page.htm", false));
    }

    [Fact]
    public void Classify_NullOrEmpty_IsOther()
    {
        Assert.Equal(FileCategory.Other, FileExtensionCategory.Classify(null, false));
        Assert.Equal(FileCategory.Other, FileExtensionCategory.Classify(string.Empty, false));
    }

    [Theory]
    [InlineData("India.pdf", false, "PDF")]
    [InlineData("report.DOCX", false, "DOCX")]
    [InlineData("Indian Notes.md", false, "MD")]
    [InlineData("noextension", false, "FILE")]
    [InlineData("anything", true, "FOLDER")]
    public void PillText_DerivesCaption(string? name, bool isFolder, string expected)
    {
        Assert.Equal(expected, FileExtensionCategory.PillText(name, isFolder));
    }

    [Theory]
    [InlineData("India.pdf", false, "PDF Document")]
    [InlineData("report.docx", false, "Microsoft Word Document")]
    [InlineData("plan.xlsx", false, "Microsoft Excel Workbook")]
    [InlineData("deck.pptx", false, "Microsoft PowerPoint Presentation")]
    [InlineData("Indian Notes.md", false, "Markdown Document")]
    [InlineData("readme.txt", false, "Text Document")]
    [InlineData("docs", true, "File folder")]
    [InlineData("mystery.xyz", false, "File")]
    [InlineData("app.cs", false, "Code File")]
    [InlineData("photo.jpg", false, "Image")]
    [InlineData("song.mp3", false, "Audio File")]
    [InlineData("clip.mp4", false, "Video File")]
    [InlineData("backup.zip", false, "Compressed Archive")]
    [InlineData("setup.exe", false, "Application")]
    [InlineData("link.lnk", false, "Shortcut")]
    [InlineData("data.db", false, "Database File")]
    [InlineData("page.html", false, "Web Document")]
    [InlineData("lib.dll", false, "System File")]
    [InlineData("font.woff2", false, "Font File")]
    public void TypeLabel_DerivesMetaLine(string? name, bool isFolder, string expected)
    {
        Assert.Equal(expected, FileExtensionCategory.TypeLabel(name, isFolder));
    }
}
