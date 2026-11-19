using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ExplorerTypeSearch.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;

namespace ExplorerTypeSearch.UI;

/// <summary>
/// Sole row-icon presenter for every surface that lists paths: the Explorer
/// search popup, Global Search's rows/pages, and the folder panel. It owns the
/// one shared size and icon column (and the flat-glyph fallback), so no surface
/// can drift in spacing. The icon SOURCE is the caller's documented policy:
/// whole-disk rows use the REAL Explorer image from <see cref="SystemFileIcons"/>
/// (folder icon for folders, registered type icon for files), while the curated
/// lists keep their defined folder colours (Favourites pink, Recent grey, the
/// folder panel's Open yellow). Never throws. <c>SearchPopup.xaml</c> binds the
/// same SystemFileIcons source at the same tokens; change the size or column
/// here and there together.
/// </summary>
internal static class FileIconView
{
    /// <summary>
    /// One real-icon slot: preferred shell image, flat-glyph fallback.
    /// A synchronous convenience for callers that are not painting a long
    /// list (management pages, curated rows).
    /// </summary>
    public static Border CreateSlot(
        string? fileName, string? fullPath, bool isFolder,
        Geometry? fallbackGeometry = null, Brush? fallbackBrush = null)
    {
        Border slot = CreateEmptySlot();
        FillSlot(slot, fileName, fullPath, isFolder, fallbackGeometry, fallbackBrush);
        return slot;
    }

    /// <summary>
    /// One row slot with no icon yet: same width and column as
    /// <see cref="CreateSlot"/>, so the text is laid out exactly where it will
    /// stay once the icon lands. Row lists paint this first (see
    /// <see cref="IconReveal"/>) and fill it later.
    /// </summary>
    public static Border CreateEmptySlot()
    {
        double size = AppTheme.Double("ResultIconSize", 24);
        return NewSlot(size);
    }

    /// <summary>
    /// Fills a slot made by <see cref="CreateEmptySlot"/>: the real shell
    /// image when the lookup answers, else the caller's flat glyph. Safe to
    /// call twice. Never throws.
    /// </summary>
    public static void FillSlot(
        Border slot, string? fileName, string? fullPath, bool isFolder,
        Geometry? fallbackGeometry = null, Brush? fallbackBrush = null)
    {
        if (slot is null)
            return;
        ImageSource? source = null;
        try { source = SystemFileIcons.Lookup(fileName, fullPath, isFolder); } catch { }
        ApplySlot(slot, source, fallbackGeometry, fallbackBrush);
    }

    /// <summary>
    /// Applies an already-resolved icon (or the flat glyph when null) to a slot
    /// made by <see cref="CreateEmptySlot"/>. The icon worker calls this on the
    /// UI thread after a slow shell lookup, so the fill itself never blocks.
    /// Safe to call twice. Never throws.
    /// </summary>
    internal static void ApplySlot(
        Border? slot, ImageSource? source,
        Geometry? fallbackGeometry = null, Brush? fallbackBrush = null)
    {
        if (slot is null)
            return;
        double size = AppTheme.Double("ResultIconSize", 24);
        try
        {
            if (source is not null)
            {
                var image = new Image
                {
                    Source = source,
                    Width = size,
                    Height = size,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                // The 32px shell source downscaled to row size stays crisp with
                // LowQuality and costs no costly resampling on every re-render.
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.LowQuality);
                slot.Child = image;
                return;
            }
        }
        catch { }
        slot.Child = Glyph(fallbackGeometry, fallbackBrush, size);
    }

    /// <summary>One curated-folder slot: the caller's defined section colour.</summary>
    public static Border CreateGlyphSlot(Geometry? geometry, Brush? brush)
    {
        double size = AppTheme.Double("ResultIconSize", 24);
        var slot = NewSlot(size);
        slot.Child = Glyph(geometry, brush, size);
        return slot;
    }

    /// <summary>
    /// One OUTLINE glyph slot in the same size and column as every other row
    /// icon — the command row's gear, which is drawn as a line like the gear
    /// button and never as a filled folder or file.
    /// </summary>
    public static Border CreateStrokeGlyphSlot(Geometry? geometry, Brush? brush)
    {
        double size = AppTheme.Double("ResultIconSize", 24);
        var slot = NewSlot(size);
        slot.Child = new Path
        {
            Data = geometry ?? Geometry.Empty,
            Stroke = brush ?? Brushes.Gray,
            StrokeThickness = 1.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return slot;
    }

    private static Border NewSlot(double size)
    {
        // Left-aligned 24px icon in a 36px column: the right gap is the
        // shared ResultIconMargin, exactly the popup's icon column.
        double gap = AppTheme.Thickness(
            "ResultIconMargin", new Thickness(0, 0, 12, 0)).Right;
        return new Border { Width = size + gap };
    }

    private static Path Glyph(Geometry? geometry, Brush? brush, double size) => new()
    {
        Data = geometry ?? Geometry.Empty,
        Fill = brush ?? Brushes.Gray,
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
