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

    [Theory]
    [InlineData("a.xls", FileCategory.Excel)]
    [InlineData("a.xlsm", FileCategory.Excel)]
    [InlineData("a.xlsb", FileCategory.Excel)]
    [InlineData("a.xltx", FileCategory.Excel)]
    [InlineData("a.xltm", FileCategory.Excel)]
    [InlineData("a.xlt", FileCategory.Excel)]
    [InlineData("a.xlam", FileCategory.Excel)]
    [InlineData("a.xla", FileCategory.Excel)]
    [InlineData("a.ods", FileCategory.Excel)]
    [InlineData("a.fods", FileCategory.Excel)]
    [InlineData("a.numbers", FileCategory.Excel)]
    [InlineData("a.doc", FileCategory.Word)]
    [InlineData("a.docm", FileCategory.Word)]
    [InlineData("a.dotx", FileCategory.Word)]
    [InlineData("a.dotm", FileCategory.Word)]
    [InlineData("a.dot", FileCategory.Word)]
    [InlineData("a.rtf", FileCategory.Word)]
    [InlineData("a.pages", FileCategory.Word)]
    [InlineData("a.ppt", FileCategory.PowerPoint)]
    [InlineData("a.pptm", FileCategory.PowerPoint)]
    [InlineData("a.potx", FileCategory.PowerPoint)]
    [InlineData("a.potm", FileCategory.PowerPoint)]
    [InlineData("a.pot", FileCategory.PowerPoint)]
    [InlineData("a.ppsx", FileCategory.PowerPoint)]
    [InlineData("a.ppsm", FileCategory.PowerPoint)]
    [InlineData("a.pps", FileCategory.PowerPoint)]
    [InlineData("a.odp", FileCategory.PowerPoint)]
    [InlineData("a.log", FileCategory.Text)]
    [InlineData("a.text", FileCategory.Text)]
    [InlineData("a.rst", FileCategory.Text)]
    [InlineData("a.markdown", FileCategory.Text)]
    [InlineData("a.cpp", FileCategory.Code)]
    [InlineData("a.c", FileCategory.Code)]
    [InlineData("a.h", FileCategory.Code)]
    [InlineData("a.hpp", FileCategory.Code)]
    [InlineData("a.java", FileCategory.Code)]
    [InlineData("a.py", FileCategory.Code)]
    [InlineData("a.js", FileCategory.Code)]
    [InlineData("a.ts", FileCategory.Code)]
    [InlineData("a.jsx", FileCategory.Code)]
    [InlineData("a.tsx", FileCategory.Code)]
    [InlineData("a.css", FileCategory.Code)]
    [InlineData("a.scss", FileCategory.Code)]
    [InlineData("a.json", FileCategory.Code)]
    [InlineData("a.xml", FileCategory.Code)]
    [InlineData("a.yaml", FileCategory.Code)]
    [InlineData("a.yml", FileCategory.Code)]
    [InlineData("a.sql", FileCategory.Code)]
    [InlineData("a.php", FileCategory.Code)]
    [InlineData("a.rb", FileCategory.Code)]
    [InlineData("a.go", FileCategory.Code)]
    [InlineData("a.rs", FileCategory.Code)]
    [InlineData("a.swift", FileCategory.Code)]
    [InlineData("a.kt", FileCategory.Code)]
    [InlineData("a.vue", FileCategory.Code)]
    [InlineData("a.axaml", FileCategory.Code)]
    [InlineData("a.png", FileCategory.Image)]
    [InlineData("a.jpeg", FileCategory.Image)]
    [InlineData("a.gif", FileCategory.Image)]
    [InlineData("a.bmp", FileCategory.Image)]
    [InlineData("a.webp", FileCategory.Image)]
    [InlineData("a.ico", FileCategory.Image)]
    [InlineData("a.tif", FileCategory.Image)]
    [InlineData("a.tiff", FileCategory.Image)]
    [InlineData("a.heic", FileCategory.Image)]
    [InlineData("a.raw", FileCategory.Image)]
    [InlineData("a.cr2", FileCategory.Image)]
    [InlineData("a.nef", FileCategory.Image)]
    [InlineData("a.arw", FileCategory.Image)]
    [InlineData("a.wav", FileCategory.Audio)]
    [InlineData("a.flac", FileCategory.Audio)]
    [InlineData("a.aac", FileCategory.Audio)]
    [InlineData("a.m4a", FileCategory.Audio)]
    [InlineData("a.ogg", FileCategory.Audio)]
    [InlineData("a.wma", FileCategory.Audio)]
    [InlineData("a.opus", FileCategory.Audio)]
    [InlineData("a.aiff", FileCategory.Audio)]
    [InlineData("a.mkv", FileCategory.Video)]
    [InlineData("a.avi", FileCategory.Video)]
    [InlineData("a.mov", FileCategory.Video)]
    [InlineData("a.wmv", FileCategory.Video)]
    [InlineData("a.webm", FileCategory.Video)]
    [InlineData("a.m4v", FileCategory.Video)]
    [InlineData("a.mpeg", FileCategory.Video)]
    [InlineData("a.mpg", FileCategory.Video)]
    [InlineData("a.3gp", FileCategory.Video)]
    [InlineData("a.flv", FileCategory.Video)]
    [InlineData("a.rar", FileCategory.Archive)]
    [InlineData("a.7z", FileCategory.Archive)]
    [InlineData("a.tar", FileCategory.Archive)]
    [InlineData("a.gz", FileCategory.Archive)]
    [InlineData("a.bz2", FileCategory.Archive)]
    [InlineData("a.xz", FileCategory.Archive)]
    [InlineData("a.cab", FileCategory.Archive)]
    [InlineData("a.iso", FileCategory.Archive)]
    [InlineData("a.jar", FileCategory.Archive)]
    [InlineData("a.war", FileCategory.Archive)]
    [InlineData("a.msi", FileCategory.Executable)]
    [InlineData("a.msix", FileCategory.Executable)]
    [InlineData("a.appx", FileCategory.Executable)]
    [InlineData("a.com", FileCategory.Executable)]
    [InlineData("a.cmd", FileCategory.Executable)]
    [InlineData("a.scr", FileCategory.Executable)]
    [InlineData("a.sqlite", FileCategory.Database)]
    [InlineData("a.sqlite3", FileCategory.Database)]
    [InlineData("a.mdb", FileCategory.Database)]
    [InlineData("a.accdb", FileCategory.Database)]
    [InlineData("a.dbf", FileCategory.Database)]
    [InlineData("a.sqlitedb", FileCategory.Database)]
    [InlineData("a.mht", FileCategory.Web)]
    [InlineData("a.webarchive", FileCategory.Web)]
    [InlineData("a.sys", FileCategory.System)]
    [InlineData("a.drv", FileCategory.System)]
    [InlineData("a.ocx", FileCategory.System)]
    [InlineData("a.cpl", FileCategory.System)]
    [InlineData("a.inf", FileCategory.System)]
    [InlineData("a.reg", FileCategory.System)]
    [InlineData("a.ttf", FileCategory.Font)]
    [InlineData("a.otf", FileCategory.Font)]
    [InlineData("a.woff", FileCategory.Font)]
    [InlineData("a.fon", FileCategory.Font)]
    public void Classify_EveryMappedExtension(string name, FileCategory expected)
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

    [Fact]
    public void TypeLabel_MarkdownLongExtension()
    {
        Assert.Equal("Markdown Document", FileExtensionCategory.TypeLabel("notes.markdown", false));
    }

    [Fact]
    public void PillText_TrailingDot_IsFile_NeverEmpty()
    {
        Assert.Equal("FILE", FileExtensionCategory.PillText("file.", false));
        Assert.False(string.IsNullOrEmpty(FileExtensionCategory.PillText("file.", false)));
    }

    [Fact]
    public void NullName_FileVsFolder()
    {
        Assert.Equal("FILE", FileExtensionCategory.PillText(null, false));
        Assert.Equal("FOLDER", FileExtensionCategory.PillText(null, true));
        Assert.Equal("File", FileExtensionCategory.TypeLabel(null, false));
        Assert.Equal("File folder", FileExtensionCategory.TypeLabel(null, true));
        Assert.Equal(FileCategory.Folder, FileExtensionCategory.Classify(null, true));
        Assert.Equal(FileCategory.Other, FileExtensionCategory.Classify(null, false));
    }

    [Fact]
    public void Classify_WebsiteIsShortcut_TarGzUsesLastSuffix()
    {
        Assert.Equal(FileCategory.Shortcut, FileExtensionCategory.Classify("x.website", false));
        Assert.Equal(FileCategory.Archive, FileExtensionCategory.Classify("a.tar.gz", false));
        Assert.Equal("GZ", FileExtensionCategory.PillText("a.tar.gz", false));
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
