# Converts the fan atlas's nation borders into CSVM/data/career_nations.json.
#
# Reads the "Borders & Affiliations" folder of "An Atlas of Shattered States"
# (Crimson Skies Timeline.kmz), keeps the North American, Central American and Caribbean nations
# in $Keep plus the Kingdom of Hawaii, simplifies each ring with Douglas-Peucker and writes the
# rings as [lon, lat] degrees. The KMZ stays on the machine that has it; only the output is
# committed. The output is byte-identical for the same KMZ (sorted nations, fixed decimals).
#
# Pure ASCII on purpose (CLAUDE.md): PowerShell 5.1 mangles a BOM-less non-ASCII script.
#
# Usage:
#   .\scripts\ConvertCareerNations.ps1 -Kmz 'Z:\CSVM\tmp\Crimson Skies Timeline.kmz'
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Kmz,
    # Degrees. About 5 km, under a pixel on a full-page map of the continent.
    [double]$Tolerance = 0.05,
    [string]$Out
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $Out) { $Out = Join-Path $root 'CSVM\data\career_nations.json' }

$Keep = @(
    'Alaska', 'Appalachian Territory', 'Arixo', 'Atlantic Coalition', 'British Honduras',
    'Canal Zone Inc', 'Colorado Free State', 'Columbia', 'Confederation of Dixie', 'Costa Rica',
    'Cuba', 'Dominican Republic', 'El Salvador', 'Empire State', 'Estados Unidos de Mexico',
    'French Louisiana', 'Guatemala', 'Haiti', 'Honduras', 'Industrial States of America',
    'Jamaica', 'Kingdom of Hawaii', 'Lakota Territory', 'Maritime Provinces', 'Nation of Hollywood',
    'Nation of Hollywood - Pacifica Warzone', 'Navajo Nation', 'Newfoundland', 'Nicaragua',
    'Northumberland Association (Ontario)', 'Pacifica', 'Panama', "People's Collective",
    'Protectorate of Ontario', 'Puerto Rico', 'Republic of Texas', 'Republique de Quebec', 'Utah'
)

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Kmz).Path)
try {
    $entry = $zip.GetEntry('doc.kml')
    if (-not $entry) { throw "No doc.kml in $Kmz" }
    $reader = New-Object IO.StreamReader($entry.Open(), [Text.Encoding]::UTF8)
    try { $kml = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
}
finally { $zip.Dispose() }

$folder = $kml.SelectSingleNode("//*[local-name()='Folder'][*[local-name()='name']='Borders & Affiliations']")
if (-not $folder) { throw "No 'Borders & Affiliations' folder in $Kmz" }

function Get-SegmentDistance($p, $a, $b) {
    $dx = $b[0] - $a[0]; $dy = $b[1] - $a[1]
    $len2 = $dx * $dx + $dy * $dy
    $t = 0.0
    if ($len2 -gt 0) { $t = [Math]::Max(0.0, [Math]::Min(1.0, (($p[0] - $a[0]) * $dx + ($p[1] - $a[1]) * $dy) / $len2)) }
    $ex = $a[0] + $t * $dx - $p[0]; $ey = $a[1] + $t * $dy - $p[1]
    return [Math]::Sqrt($ex * $ex + $ey * $ey)
}

# Iterative Douglas-Peucker over a closed ring (first point == last); planar degrees, which is
# accurate enough at a tolerance this coarse.
function Get-Simplified($pts) {
    $keepIdx = New-Object 'bool[]' $pts.Count
    $keepIdx[0] = $true; $keepIdx[$pts.Count - 1] = $true
    $stack = New-Object System.Collections.Stack
    $stack.Push(@(0, ($pts.Count - 1)))
    while ($stack.Count -gt 0) {
        $span = $stack.Pop(); $lo = $span[0]; $hi = $span[1]
        $best = -1; $bestD = $Tolerance
        for ($i = $lo + 1; $i -lt $hi; $i++) {
            $d = Get-SegmentDistance $pts[$i] $pts[$lo] $pts[$hi]
            if ($d -gt $bestD) { $best = $i; $bestD = $d }
        }
        if ($best -ge 0) { $keepIdx[$best] = $true; $stack.Push(@($lo, $best)); $stack.Push(@($best, $hi)) }
    }
    $out = @()
    for ($i = 0; $i -lt $pts.Count - 1; $i++) { if ($keepIdx[$i]) { $out += , $pts[$i] } }
    return , $out
}

$inv = [Globalization.CultureInfo]::InvariantCulture

# Three decimals through integer milli-degrees: 'F3' rounds differently on .NET Framework
# (PowerShell 5.1) and .NET (PowerShell 7), and the file must not depend on the shell.
function Format-Degrees([double]$v) {
    $m = [long][Math]::Round($v * 1000.0)
    $sign = ''
    if ($m -lt 0) { $sign = '-'; $m = -$m }
    return $sign + [Math]::Floor($m / 1000).ToString($inv) + '.' + ($m % 1000).ToString('000', $inv)
}
$nations = @{}
foreach ($pm in $folder.SelectNodes("*[local-name()='Placemark']")) {
    $name = $pm.SelectSingleNode("*[local-name()='name']").InnerText.Trim()
    if ($Keep -notcontains $name) { continue }
    if ($pm.SelectNodes(".//*[local-name()='innerBoundaryIs']").Count -gt 0) { throw "$name has a hole, which the lookup does not read" }
    # A name also labels point placemarks (the atlas's capitals); only polygons make rings.
    foreach ($c in $pm.SelectNodes(".//*[local-name()='outerBoundaryIs']//*[local-name()='coordinates']")) {
        if (-not $nations.ContainsKey($name)) { $nations[$name] = New-Object System.Collections.ArrayList }
        $pts = @($c.InnerText.Trim() -split '\s+' | ForEach-Object {
                $f = $_ -split ','
                , @([double]::Parse($f[0], $inv), [double]::Parse($f[1], $inv))
            })
        if ($pts[0][0] -ne $pts[-1][0] -or $pts[0][1] -ne $pts[-1][1]) { $pts += , $pts[0] }
        $ring = Get-Simplified $pts
        # A sliver under the tolerance (Pacifica has three of about 0.1 degree) no map can show.
        if ($ring.Count -lt 3) { Write-Host "Dropped a ring of $name below the tolerance ($($pts.Count) points)"; continue }
        [void]$nations[$name].Add($ring)
    }
}
$missing = @($Keep | Where-Object { -not $nations.ContainsKey($_) })
if ($missing.Count -gt 0) { throw "Not in the KMZ: $($missing -join ', ')" }

$sb = New-Object Text.StringBuilder
[void]$sb.Append("{`n")
[void]$sb.Append('  "_about": "Nation borders of the fan atlas An Atlas of Shattered States (Crimson Skies Timeline.kmz), converted from the KMZ by scripts/ConvertCareerNations.ps1 with a Douglas-Peucker tolerance of ')
[void]$sb.Append($Tolerance.ToString($inv))
[void]$sb.Append(' degrees. Each nation is a list of rings, each ring [lon, lat] points in degrees without the closing point. Read by src/Session/Career/CareerNations.cs.",')
[void]$sb.Append("`n")
[void]$sb.Append('  "nations": {')
$names = [string[]]$nations.Keys
[Array]::Sort($names, [StringComparer]::Ordinal)
$first = $true
foreach ($name in $names) {
    if (-not $first) { [void]$sb.Append(',') }
    $first = $false
    [void]$sb.Append("`n    `"" + $name.Replace('\', '\\').Replace('"', '\"') + '": [')
    $rings = @($nations[$name] | ForEach-Object {
            '[' + (($_ | ForEach-Object { '[' + (Format-Degrees $_[0]) + ',' + (Format-Degrees $_[1]) + ']' }) -join ',') + ']'
        })
    [void]$sb.Append("`n      " + ($rings -join ",`n      ") + "`n    ]")
}
[void]$sb.Append("`n  }`n}`n")
[IO.File]::WriteAllText($Out, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
$points = 0; foreach ($n in $names) { foreach ($r in $nations[$n]) { $points += $r.Count } }
Write-Host ("Wrote {0}: {1} nations, {2} points, {3} bytes" -f $Out, $names.Count, $points, (Get-Item -LiteralPath $Out).Length)
