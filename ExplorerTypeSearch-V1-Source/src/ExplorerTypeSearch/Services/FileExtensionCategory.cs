using System.IO;

namespace ExplorerTypeSearch.Services;

/// <summary>
/// File-extension → pill-category mapping for result rows (preview.html
/// parity, owner-confirmed 2026-09-11 with the full 18-category table).
/// Pure string logic, zero UI: the VIEW maps <see cref="FileCategory"/> to
/// brushes via XAML triggers (colors live in App.xaml tokens) and binds
/// <see cref="PillText"/> / <see cref="TypeLabel"/> — the split DECISION
/// lives here so it is unit-testable without WPF. One concept = one owner:
/// category rules change here, never in XAML.
/// Overlap resolutions (an extension listed in two owner rows): folders
/// always win over any extension; ".url" → Shortcut (not Web — Explorer
/// shows the shortcut arrow); ".html"/".htm" → Web (not Code — they render
/// as documents for this user). Never throws, never returns empty strings.
/// </summary>
public enum FileCategory
{
    Excel,
    Word,
    PowerPoint,
    Pdf,
    Folder,
    Text,
    Code,
    Image,
    Audio,
    Video,
    Archive,
    Executable,
    Shortcut,
    Database,
    Web,
    System,
    Font,
    Other,
}

public static class FileExtensionCategory
{
    /// <summary>
    /// Classifies one result row. <paramref name="isFolder"/> wins over any
    /// extension (a folder named "x.zip" is still a folder). Extension match
    /// is case-insensitive; missing/unknown extensions → <see cref="FileCategory.Other"/>.
    /// </summary>
    public static FileCategory Classify(string? fileName, bool isFolder)
    {
        if (isFolder)
            return FileCategory.Folder;
        return ClassifyExtension(Path.GetExtension(fileName ?? string.Empty));
    }

    /// <summary>
    /// Pill caption: "FOLDER" for folders, upper-cased extension WITHOUT its
    /// dot ("PDF", "DOCX") for files, "FILE" when there is no extension.
    /// </summary>
    public static string PillText(string? fileName, bool isFolder)
    {
        if (isFolder)
            return "FOLDER";
        var ext = Path.GetExtension(fileName ?? string.Empty);
        // Trailing-dot names ("file.") yield extension "." — never emit an
        // empty pill (class contract: never returns empty strings).
        string pill = ext.TrimStart('.').ToUpperInvariant();
        return pill.Length == 0 ? "FILE" : pill;
    }

    /// <summary>
    /// Second-line meta label ("PDF Document", "File folder", …). Markdown
    /// files report "Markdown Document", other text reports "Text Document".
    /// </summary>
    public static string TypeLabel(string? fileName, bool isFolder)
    {
        if (isFolder)
            return "File folder";
        var category = ClassifyExtension(Path.GetExtension(fileName ?? string.Empty));
        if (category == FileCategory.Text)
        {
            var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
            if (ext is ".md" or ".markdown")
                return "Markdown Document";
            return "Text Document";
        }
        return category switch
        {
            FileCategory.Excel => "Microsoft Excel Workbook",
            FileCategory.Word => "Microsoft Word Document",
            FileCategory.PowerPoint => "Microsoft PowerPoint Presentation",
            FileCategory.Pdf => "PDF Document",
            FileCategory.Code => "Code File",
            FileCategory.Image => "Image",
            FileCategory.Audio => "Audio File",
            FileCategory.Video => "Video File",
            FileCategory.Archive => "Compressed Archive",
            FileCategory.Executable => "Application",
            FileCategory.Shortcut => "Shortcut",
            FileCategory.Database => "Database File",
            FileCategory.Web => "Web Document",
            FileCategory.System => "System File",
            FileCategory.Font => "Font File",
            _ => "File",
        };
    }

    private static FileCategory ClassifyExtension(string ext)
    {
        return ext.ToLowerInvariant() switch
        {
            ".xlsx" or ".xls" or ".xlsm" or ".xlsb" or ".xltx" or ".xltm" or ".xlt"
                or ".xlam" or ".xla" or ".csv" or ".ods" or ".fods" or ".numbers"
                => FileCategory.Excel,
            ".docx" or ".doc" or ".docm" or ".dotx" or ".dotm" or ".dot"
                or ".odt" or ".rtf" or ".pages"
                => FileCategory.Word,
            ".pptx" or ".ppt" or ".pptm" or ".potx" or ".potm" or ".pot"
                or ".ppsx" or ".ppsm" or ".pps" or ".odp" or ".key"
                => FileCategory.PowerPoint,
            ".pdf" => FileCategory.Pdf,
            ".txt" or ".md" or ".markdown" or ".log" or ".text" or ".rst"
                => FileCategory.Text,
            ".cs" or ".cpp" or ".c" or ".h" or ".hpp" or ".java" or ".py"
                or ".js" or ".ts" or ".jsx" or ".tsx" or ".css" or ".scss"
                or ".json" or ".xml" or ".yaml" or ".yml" or ".sql" or ".php"
                or ".rb" or ".go" or ".rs" or ".swift" or ".kt" or ".vue"
                or ".xaml" or ".axaml"
                => FileCategory.Code,
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp"
                or ".svg" or ".ico" or ".tif" or ".tiff" or ".heic"
                or ".raw" or ".cr2" or ".nef" or ".arw"
                => FileCategory.Image,
            ".mp3" or ".wav" or ".flac" or ".aac" or ".m4a" or ".ogg"
                or ".wma" or ".opus" or ".aiff"
                => FileCategory.Audio,
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv" or ".webm"
                or ".m4v" or ".mpeg" or ".mpg" or ".3gp" or ".flv"
                => FileCategory.Video,
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" or ".bz2"
                or ".xz" or ".cab" or ".iso" or ".jar" or ".war"
                => FileCategory.Archive,
            ".exe" or ".msi" or ".msix" or ".appx" or ".com" or ".bat"
                or ".cmd" or ".scr"
                => FileCategory.Executable,
            ".lnk" or ".url" or ".website" => FileCategory.Shortcut,
            ".db" or ".sqlite" or ".sqlite3" or ".mdb" or ".accdb"
                or ".dbf" or ".sqlitedb"
                => FileCategory.Database,
            ".html" or ".htm" or ".mhtml" or ".mht" or ".webarchive"
                => FileCategory.Web,
            ".dll" or ".sys" or ".drv" or ".ocx" or ".cpl" or ".ini"
                or ".inf" or ".reg"
                => FileCategory.System,
            ".ttf" or ".otf" or ".woff" or ".woff2" or ".fon"
                => FileCategory.Font,
            _ => FileCategory.Other,
        };
    }
}
