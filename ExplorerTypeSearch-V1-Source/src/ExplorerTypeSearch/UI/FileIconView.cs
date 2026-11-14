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
    /// <summary>One real-icon slot: preferred shell image, flat-glyph fallback.</summary>
    public static Border CreateSlot(
        string? fileName, string? fullPath, bool isFolder,
        Geometry? fallbackGeometry = null, Brush? fallbackBrush = null)
    {
        double size = AppTheme.Double("ResultIconSize", 24);
        var slot = NewSlot(size);
        ImageSource? source = SystemFileIcons.Lookup(fileName, fullPath, isFolder);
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
            return slot;
        }
        slot.Child = Glyph(fallbackGeometry, fallbackBrush, size);
        return slot;
    }

    /// <summary>One curated-folder slot: the caller's defined section colour.</summary>
    public static Border CreateGlyphSlot(Geometry? geometry, Brush? brush)
    {
        double size = AppTheme.Double("ResultIconSize", 24);
        var slot = NewSlot(size);
        slot.Child = Glyph(geometry, brush, size);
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
