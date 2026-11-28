# Cuts the career map's paper sheets out of the Natural Earth raster into CSVM/data/: the 4:3 map
# page's mainland and Hawaii, and the logbook chart's one wide sheet.
#
# Reads Natural Earth's "Cross Blended Hypso with Shaded Relief and Water" 1:10m raster
# (HYP_LR_SR_W.tif, with its .tfw world file beside it) and crops two plain latitude/longitude windows
# without reprojecting (the map page maps the nation polygons and port pins linearly into the same
# windows). Each crop is scaled to its own width and height, so a degree of longitude may be drawn
# shorter than a degree of latitude, and toned a little toward aged paper, its water staying blue.
# It is laid on a sheet with a paper margin, a neatline round the map, and a ragged,
# outlined deckle edge. The sheet is a JPEG; its shape is a sibling mask PNG, white where the paper
# is, which the renderer takes as the JPEG's alpha. The deckle comes from a seeded generator, so
# the output is byte-identical for the same raster. career_map_ground.json names the source, its
# terms and each sheet's window and margin. The raster stays on the machine that has it.
#
# Pure ASCII on purpose (CLAUDE.md): PowerShell 5.1 mangles a BOM-less non-ASCII script.
#
# Usage:
#   .\scripts\CropCareerMapGround.ps1 -Raster 'Z:\CSVM\tmp\naturalearth\HYP_LR_SR_W.tif'
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Raster,
    [int]$Quality = 85,
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) { $OutDir = Join-Path $root 'CSVM\data' }

# Each window in whole degrees, the map's size in image pixels (twice the page's authored size),
# the paper margin round it, the deckle's deepest bite into that margin and the deckle's seed.
$Windows = @(
    @{ Name = 'mainland'; File = 'career_map_mainland.jpg.bin'; Mask = 'career_map_mainland.mask.png.bin'
        West = -135; East = -55; South = 15; North = 58; Width = 1536; Height = 1100; Margin = 20; Bite = 12; Seed = 1931 },
    @{ Name = 'hawaii'; File = 'career_map_hawaii.jpg.bin'; Mask = 'career_map_hawaii.mask.png.bin'
        West = -179; East = -151; South = 11; North = 32; Width = 288; Height = 232; Margin = 12; Bite = 7; Seed = 1898 },
    # The logbook's 16:9 chart: one sheet, Hawaii in its true place.
    @{ Name = 'chart'; File = 'career_map_chart.jpg.bin'; Mask = 'career_map_chart.mask.png.bin'
        West = -179; East = -57; South = 9; North = 55; Width = 2060; Height = 1036; Margin = 20; Bite = 12; Seed = 1937 }
)

# The raster's channels are scaled by this tone, toward the margin's aged paper.
$Tone = @(0.97, 0.94, 0.86)
Add-Type -AssemblyName System.Drawing
$Paper = [System.Drawing.Color]::FromArgb(240, 227, 194)
$Ink = [System.Drawing.Color]::FromArgb(84, 58, 38)

# A linear congruential generator in 64-bit integers, identical under PowerShell 5.1 and 7.
$script:rng = [long]0
function Next-Unit {
    $script:rng = ($script:rng * [long]1103515245 + [long]12345) % [long]2147483648
    return [double]$script:rng / 2147483648.0
}

# The deckle's outline: the sheet's edge walked clockwise in 4-pixel steps, each point bitten in
# by a depth that wanders between 1 and the bite, plus a pixel of jitter for the paper's fibres.
function Get-Deckle([int]$w, [int]$h, [int]$bite, [int]$seed) {
    $script:rng = [long]$seed
    $depth = $bite / 2.0
    $points = New-Object System.Collections.Generic.List[System.Drawing.PointF]
    $sides = @(
        @{ N = [int]($w / 4); At = { param($t, $d) New-Object System.Drawing.PointF(($t * 4), $d) } },
        @{ N = [int]($h / 4); At = { param($t, $d) New-Object System.Drawing.PointF(($w - $d), ($t * 4)) } },
        @{ N = [int]($w / 4); At = { param($t, $d) New-Object System.Drawing.PointF(($w - $t * 4), ($h - $d)) } },
        @{ N = [int]($h / 4); At = { param($t, $d) New-Object System.Drawing.PointF($d, ($h - $t * 4)) } }
    )
    foreach ($side in $sides) {
        for ($t = 0; $t -lt $side.N; $t++) {
            $depth = [Math]::Min($bite, [Math]::Max(1.0, $depth + ((Next-Unit) - 0.5) * 3.0))
            $d = [Math]::Min($bite, [Math]::Max(0.5, $depth + ((Next-Unit) - 0.5) * 2.0))
            $points.Add((& $side.At $t $d))
        }
    }
    return , $points.ToArray()
}

$inv = [Globalization.CultureInfo]::InvariantCulture
$path = (Resolve-Path -LiteralPath $Raster).Path
$tfw = [IO.Path]::ChangeExtension($path, '.tfw')
if (-not (Test-Path -LiteralPath $tfw)) { throw "No world file $tfw beside the raster" }
# The world file: pixel width, two rotations, pixel height (negative), then the top-left pixel's centre.
$w = @(Get-Content -LiteralPath $tfw | Where-Object { $_.Trim() } | ForEach-Object { [double]::Parse($_.Trim(), $inv) })
if ($w[1] -ne 0 -or $w[2] -ne 0) { throw "The raster is rotated, which a plain window crop cannot read" }
$left = $w[4] - $w[0] / 2; $top = $w[5] - $w[3] / 2

$src = New-Object System.Drawing.Bitmap($path)
try {
    $jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
    $params = New-Object System.Drawing.Imaging.EncoderParameters(1)
    $params.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]$Quality)
    $images = @()
    foreach ($win in $Windows) {
        $x0 = [int][Math]::Round(($win.West - $left) / $w[0]); $x1 = [int][Math]::Round(($win.East - $left) / $w[0])
        $y0 = [int][Math]::Round(($win.North - $top) / $w[3]); $y1 = [int][Math]::Round(($win.South - $top) / $w[3])
        $cw = $x1 - $x0; $ch = $y1 - $y0
        $m = $win.Margin
        $sw = $win.Width + 2 * $m; $sh = $win.Height + 2 * $m
        $deckle = Get-Deckle $sw $sh $win.Bite $win.Seed

        $dst = New-Object System.Drawing.Bitmap($sw, $sh, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $g = [System.Drawing.Graphics]::FromImage($dst)
            $g.Clear($Paper)
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            # Mirror at the crop's edge, so the filter does not darken the border with transparent black.
            $attrs = New-Object System.Drawing.Imaging.ImageAttributes
            $attrs.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
            $tint = New-Object System.Drawing.Imaging.ColorMatrix
            $tint.Matrix00 = $Tone[0]; $tint.Matrix11 = $Tone[1]; $tint.Matrix22 = $Tone[2]
            $attrs.SetColorMatrix($tint)
            $g.DrawImage($src, (New-Object System.Drawing.Rectangle($m, $m, $win.Width, $win.Height)), $x0, $y0, $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel, $attrs)
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Default
            $neat = New-Object System.Drawing.Pen($Ink, 2)
            $g.DrawRectangle($neat, ($m - 1), ($m - 1), ($win.Width + 1), ($win.Height + 1))
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.DrawPolygon((New-Object System.Drawing.Pen($Ink, 4)), $deckle)
            $g.Dispose()
            $out = Join-Path $OutDir $win.File
            $dst.Save($out, $jpeg, $params)
        }
        finally { $dst.Dispose() }

        $mask = New-Object System.Drawing.Bitmap($sw, $sh, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $g = [System.Drawing.Graphics]::FromImage($mask)
            $g.Clear([System.Drawing.Color]::Black)
            $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
            $g.FillPolygon([System.Drawing.Brushes]::White, $deckle)
            $g.Dispose()
            $maskOut = Join-Path $OutDir $win.Mask
            $mask.Save($maskOut, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $mask.Dispose() }

        $images += ('    "{0}": {{ "file": "{1}", "mask": "{2}", "width": {3}, "height": {4}, "margin": {5}, "west": {6}, "east": {7}, "south": {8}, "north": {9} }}' -f
            $win.Name, $win.File, $win.Mask, $sw, $sh, $m, $win.West, $win.East, $win.South, $win.North)
        Write-Host ("Wrote {0}: {1}x{2} from {3}x{4} source pixels, {5} bytes; mask {6} bytes" -f $out, $sw, $sh, $cw, $ch,
            (Get-Item -LiteralPath $out).Length, (Get-Item -LiteralPath $maskOut).Length)
    }
}
finally { $src.Dispose() }

$sb = New-Object Text.StringBuilder
[void]$sb.Append("{`n")
[void]$sb.Append('  "_about": "The career map''s paper sheets (the 4:3 page''s mainland and hawaii, the logbook''s chart): crops of Natural Earth''s Cross Blended Hypso with Shaded Relief and Water raster, 1:10m (')
[void]$sb.Append([IO.Path]::GetFileName($path))
[void]$sb.Append(', naturalearthdata.com), cut by scripts/CropCareerMapGround.ps1 as plain latitude/longitude windows with no reprojection, toned toward paper, JPEG at quality ')
[void]$sb.Append($Quality.ToString($inv))
[void]$sb.Append(', each with a mask PNG giving its deckled shape. Natural Earth is public domain: no permission is needed to use, modify or distribute it. Each window is in degrees, west longitudes negative; width and height are the whole sheet in pixels, the map inset by the margin on every side. Read by src/UI/Menu/Original/CareerMapPage.cs.",')
[void]$sb.Append("`n")
[void]$sb.Append('  "images": {' + "`n")
[void]$sb.Append(($images -join ",`n"))
[void]$sb.Append("`n  }`n}`n")
$header = Join-Path $OutDir 'career_map_ground.json'
[IO.File]::WriteAllText($header, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
Write-Host "Wrote $header"
