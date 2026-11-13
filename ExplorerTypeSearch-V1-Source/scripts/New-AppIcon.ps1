$ErrorActionPreference = 'Stop'
# Generates assets/app.ico: dark rounded tile (popup-theme #232323) with the
# light-blue (#72B4FF) match-highlight magnifier. Multi-size PNG-compressed
# ICO (16/24/32/48/64/256) so the exe, taskbar and tray all pick a crisp
# size. Re-runnable: overwrites the same file. Requires only .NET GDI+
# (built into Windows PowerShell 5.1) — no external tools.
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'assets\app.ico'

Add-Type -AssemblyName System.Drawing

function New-TileImage([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)
        $u = $size / 256.0

        # Dark rounded tile, near full-bleed so 16px stays readable.
        $tile = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0x23, 0x23, 0x23))
        try {
            $tx = 8.0 * $u
            $tw = 240.0 * $u
            $rect = New-Object System.Drawing.RectangleF($tx, $tx, $tw, $tw)
            $r = 54.0 * $u
            $path = New-Object System.Drawing.Drawing2D.GraphicsPath
            try {
                $d = 2 * $r
                $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
                $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
                $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
                $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
                $path.CloseFigure()
                $g.FillPath($tile, $path)
            }
            finally { $path.Dispose() }
        }
        finally { $tile.Dispose() }

        # Magnifier ring + handle in the match-highlight blue.
        $accentColor = [System.Drawing.Color]::FromArgb(0x72, 0xB4, 0xFF)
        $accentWidth = 27.0 * $u
        $accent = New-Object System.Drawing.Pen($accentColor, $accentWidth)
        $accent.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $accent.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        try {
            $ringXY = 45.0 * $u
            $ringWH = 126.0 * $u
            $g.DrawEllipse($accent, $ringXY, $ringXY, $ringWH, $ringWH)
            $hx1 = 150.0 * $u
            $hx2 = 205.0 * $u
            $g.DrawLine($accent, $hx1, $hx1, $hx2, $hx2)
        }
        finally { $accent.Dispose() }
    }
    finally { $g.Dispose() }
    return $bmp
}

$pngs = @()
foreach ($size in @(16, 24, 32, 48, 64, 256)) {
    $bmp = New-TileImage $size
    try {
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngs += ,@($size, $ms.ToArray())
        $ms.Dispose()
    }
    finally { $bmp.Dispose() }
}

$fs = [System.IO.File]::Create($out)
try {
    $w = New-Object System.IO.BinaryWriter($fs)
    try {
        $w.Write([UInt16]0)            # ICONDIR reserved
        $w.Write([UInt16]1)            # type = icon
        $w.Write([UInt16]$pngs.Count)  # count
        $offset = 6 + 16 * $pngs.Count
        foreach ($entry in $pngs) {
            $size = $entry[0]; $bytes = $entry[1]
            $w.Write([Byte]($size -band 0xFF))  # width (0 = 256)
            $w.Write([Byte]($size -band 0xFF))  # height
            $w.Write([Byte]0)                   # colour table entry
            $w.Write([Byte]0)                   # reserved
            $w.Write([UInt16]1)                 # planes
            $w.Write([UInt16]32)                # bit depth
            $w.Write([UInt32]$bytes.Length)
            $w.Write([UInt32]$offset)
            $offset += $bytes.Length
        }
        foreach ($entry in $pngs) { $w.Write($entry[1]) }
    }
    finally { $w.Dispose() }
}
finally { $fs.Dispose() }

# Validate: the file must parse back as an icon.
$icon = New-Object System.Drawing.Icon($out)
try {
    Write-Output "Wrote $out ($((Get-Item $out).Length) bytes, sizes: 16/24/32/48/64/256)"
}
finally { $icon.Dispose() }
