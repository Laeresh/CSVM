# Crops the career map's ground out of the Natural Earth raster into CSVM/data/.
#
# Reads Natural Earth's "Cross Blended Hypso with Shaded Relief" 1:10m raster (HYP_LR_SR.tif, or
# HYP_HR_SR.tif, with its .tfw world file beside it), crops two plain latitude/longitude windows
# without reprojecting (the map page maps the nation polygons and port pins linearly into the
# same windows), scales them and writes them as JPEG under names Godot does not import, plus
# career_map_ground.json naming the source, its terms and each image's window. The raster stays
# on the machine that has it; only the crops are committed. The output is byte-identical for the
# same raster.
#
# Pure ASCII on purpose (CLAUDE.md): PowerShell 5.1 mangles a BOM-less non-ASCII script.
#
# Usage:
#   .\scripts\CropCareerMapGround.ps1 -Raster 'Z:\CSVM\tmp\naturalearth\HYP_LR_SR.tif'
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Raster,
    [int]$Quality = 85,
    [string]$OutDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $OutDir) { $OutDir = Join-Path $root 'CSVM\data' }

# Each window in whole degrees: west, east, south, north, and the output width.
$Windows = @(
    @{ Name = 'mainland'; File = 'career_map_mainland.jpg.bin'; West = -135; East = -60; South = 22; North = 55; Width = 2048 },
    @{ Name = 'hawaii'; File = 'career_map_hawaii.jpg.bin'; West = -179; East = -151; South = 11; North = 32; Width = 512 }
)

Add-Type -AssemblyName System.Drawing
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
        $outH = [int][Math]::Round($ch * $win.Width / $cw)
        $dst = New-Object System.Drawing.Bitmap($win.Width, $outH, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
        try {
            $g = [System.Drawing.Graphics]::FromImage($dst)
            $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            # Mirror at the crop's edge, so the filter does not darken the border with transparent black.
            $attrs = New-Object System.Drawing.Imaging.ImageAttributes
            $attrs.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
            $g.DrawImage($src, (New-Object System.Drawing.Rectangle(0, 0, $win.Width, $outH)), $x0, $y0, $cw, $ch, [System.Drawing.GraphicsUnit]::Pixel, $attrs)
            $g.Dispose()
            $out = Join-Path $OutDir $win.File
            $dst.Save($out, $jpeg, $params)
        }
        finally { $dst.Dispose() }
        $images += ('    "{0}": {{ "file": "{1}", "width": {2}, "height": {3}, "west": {4}, "east": {5}, "south": {6}, "north": {7} }}' -f
            $win.Name, $win.File, $win.Width, $outH, $win.West, $win.East, $win.South, $win.North)
        Write-Host ("Wrote {0}: {1}x{2} from {3}x{4} source pixels, {5} bytes" -f $out, $win.Width, $outH, $cw, $ch, (Get-Item -LiteralPath $out).Length)
    }
}
finally { $src.Dispose() }

$sb = New-Object Text.StringBuilder
[void]$sb.Append("{`n")
[void]$sb.Append('  "_about": "The career map page''s ground: crops of Natural Earth''s Cross Blended Hypso with Shaded Relief raster, 1:10m (')
[void]$sb.Append([IO.Path]::GetFileName($path))
[void]$sb.Append(', naturalearthdata.com), cut by scripts/CropCareerMapGround.ps1 as plain latitude/longitude windows with no reprojection, JPEG at quality ')
[void]$sb.Append($Quality.ToString($inv))
[void]$sb.Append('. Natural Earth is public domain: no permission is needed to use, modify or distribute it. Each window is in degrees, west longitudes negative. Read by src/UI/Menu/Original/CareerMapPage.cs.",')
[void]$sb.Append("`n")
[void]$sb.Append('  "images": {' + "`n")
[void]$sb.Append(($images -join ",`n"))
[void]$sb.Append("`n  }`n}`n")
$header = Join-Path $OutDir 'career_map_ground.json'
[IO.File]::WriteAllText($header, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
Write-Host "Wrote $header"
