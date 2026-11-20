$ErrorActionPreference = 'Stop'
# Generates assets/app.ico: the popup tile (#1E1E20) carrying the
# MatchHighlight blue (#72B4FF) "window + lens" mark -- an Explorer window
# outline with the magnifier ring sitting inside it. Both colours are tokens
# from src/ExplorerTypeSearch/UI/Design/Tokens.xaml (PopupBackground,
# MatchHighlight), plus the PopupBorder hairline (#1FFFFFFF) that lifts the
# tile off a dark shell. The mark is one drawing in a 256x256 space, scaled
# to every size. Multi-size PNG-compressed ICO (16/24/32/48/64/256) so the
# exe, taskbar and tray all pick a crisp size. Re-runnable: overwrites the
# same file. Requires only .NET GDI+ (built into Windows PowerShell 5.1) —
# no external tools.
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'assets\app.ico'

Add-Type -AssemblyName System.Drawing

# Rounded rectangle path. GDI+ has no rounded-rect primitive, so the four
# corners are quarter arcs of radius $r.
function New-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-TileImage([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.Clear([System.Drawing.Color]::Transparent)
        $u = $size / 256.0

        # Two drawings, because a plated icon can never fill the box:
        #  - 16/20 px is the notification area, where every neighbouring icon
        #    is a bare mark. A #27272A plate is nearly the taskbar's own
        #    colour, so keeping it there shrinks the blue to ~11 of 16 px and
        #    the icon reads smaller than the flat glyphs beside it.
        #  - 24 px and up is the taskbar, Start and Alt+Tab, where a plate is
        #    the Windows convention and the app's surface is legible.
        $bare = $size -le 20

        if (-not $bare) {
            $tilePath = New-RoundedPath (8 * $u) (8 * $u) (240 * $u) (240 * $u) (54 * $u)
            $tile = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0x27, 0x27, 0x2A))
            $hair = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0x1F, 0xFF, 0xFF, 0xFF), 1.0)
            try {
                $g.FillPath($tile, $tilePath)
                # A fixed 1px edge: a real .ico never scales a hairline down to
                # a sub-pixel, which is what made the tile vanish on a dark
                # taskbar.
                $g.DrawPath($hair, $tilePath)
            }
            finally {
                $tile.Dispose()
                $hair.Dispose()
                $tilePath.Dispose()
            }
        }

        $accentColor = [System.Drawing.Color]::FromArgb(0x72, 0xB4, 0xFF)

        if ($bare) {
            # Mark spans 4..252 of 256, i.e. the full 16 px box.
            $fX = 17.0; $fY = 17.0; $fW = 222.0; $fH = 222.0; $fR = 48.0; $fStroke = 26.0
            $cx = 128.0; $cy = 124.0; $ringR = 46.0; $ringStroke = 24.0
            $hx1 = 160.5; $hy1 = 156.5; $hx2 = 196.0; $hy2 = 192.0; $hStroke = 24.0
        }
        else {
            $fX = 36.0; $fY = 41.0; $fW = 184.0; $fH = 174.0; $fR = 35.0; $fStroke = 23.0
            $cx = 128.0; $cy = 123.0; $ringR = 44.0; $ringStroke = 21.0
            $hx1 = 156.8; $hy1 = 154.5; $hx2 = 183.2; $hy2 = 180.9; $hStroke = 21.0
        }

        # Window outline.
        $framePath = New-RoundedPath ($fX * $u) ($fY * $u) ($fW * $u) ($fH * $u) ($fR * $u)
        $framePen = New-Object System.Drawing.Pen($accentColor, ($fStroke * $u))
        try { $g.DrawPath($framePen, $framePath) }
        finally { $framePen.Dispose(); $framePath.Dispose() }

        # Magnifier ring.
        $ringPen = New-Object System.Drawing.Pen($accentColor, ($ringStroke * $u))
        try {
            $d = 2 * $ringR * $u
            $g.DrawEllipse($ringPen, (($cx - $ringR) * $u), (($cy - $ringR) * $u), $d, $d)
        }
        finally { $ringPen.Dispose() }

        # Magnifier handle.
        $handlePen = New-Object System.Drawing.Pen($accentColor, ($hStroke * $u))
        $handlePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
        $handlePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
        try { $g.DrawLine($handlePen, ($hx1 * $u), ($hy1 * $u), ($hx2 * $u), ($hy2 * $u)) }
        finally { $handlePen.Dispose() }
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
