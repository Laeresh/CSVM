#!/usr/bin/env pwsh
# What a commit may carry under CSVM/data/paint_jobs: paint jobs the game ships for its factions.
#
# No original game art may enter git, and a paint job is painted on top of it. So a shipped job holds
# the painter's own files and nothing else: job.json and images/<sha-256>.png.bin. Each picture is
# named in job.json, its name is the hash of its bytes, and it has no chunk but header, pixels and
# end, so no preview, text or whole skin travels along. An item's source picture stays with the author.
#
# The decoded pictures are the unit tests' part (CSVM/src/Mech3/Paint/ShippedPaintCheck.cs), and only the
# painter, with the game's files at hand, compares them with the original skins. Nothing here sees
# a copied skin that was painted in as paint: look at a job before committing it.
#
# Pure ASCII on purpose (PROJECT_CONTEXT.md). Files are READ only; nothing here writes.
#
# Usage:
#   ./scripts/CheckPaintJobs.ps1                 this tree
#   ./scripts/CheckPaintJobs.ps1 -Root <path>    another worktree
[CmdletBinding()]
param([string]$Root)

if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
if (-not $Root) { $Root = (Get-Location).Path }
$folder = 'CSVM/data/paint_jobs/'

# The names of the chunks in a PNG, with a last entry of '?' where bytes follow the end or it breaks off.
function Get-PngChunks {
    param([byte[]]$Bytes)
    $names = @()
    $at = 8
    while ($at + 12 -le $Bytes.Length) {
        $length = ([long]$Bytes[$at] * 16777216) + ([long]$Bytes[$at + 1] * 65536) + ([long]$Bytes[$at + 2] * 256) + $Bytes[$at + 3]
        $name = [Text.Encoding]::ASCII.GetString($Bytes, $at + 4, 4)
        $names += $name
        $at += 12 + $length
        if ($name -ceq 'IEND') { break }
    }
    if ($at -ne $Bytes.Length) { $names += '?' }
    return $names
}

# Tracked plus untracked-not-ignored: the files a commit from this tree could carry.
$files = @(git -C $Root -c core.quotePath=false ls-files --cached --others --exclude-standard -- $folder 2>$null |
    Sort-Object -Unique | Where-Object { Test-Path -LiteralPath (Join-Path $Root $_) -PathType Leaf })
$faults = @()
$sha = [Security.Cryptography.SHA256]::Create()
$named = @{}
foreach ($f in $files) {
    if ($f -notmatch '^CSVM/data/paint_jobs/([^/]+)/job\.json$') { continue }
    $id = $Matches[1]
    $text = [IO.File]::ReadAllText((Join-Path $Root $f))
    $named[$id] = @([regex]::Matches($text, '"file":\s*"([^"]*)"') | ForEach-Object { $_.Groups[1].Value })
    try { $job = $text | ConvertFrom-Json } catch { $faults += ($f + '  is not JSON'); continue }
    if ($job.PSObject.Properties['factions']) { $faults += ($f + '  repaints factions as a player''s job does') }
    foreach ($plane in @($job.planes.PSObject.Properties)) {
        foreach ($item in @($plane.Value.items)) {
            if ($item -and ($item.PSObject.Properties['image'] -or $item.PSObject.Properties['data'])) {
                $faults += ($f + '  ' + $plane.Name + ' has an item with the picture or the fields it was made from')
                break
            }
        }
    }
}
foreach ($f in $files) {
    if ($f -match '^CSVM/data/paint_jobs/[^/]+/job\.json$') { continue }
    if ($f -cnotmatch '^CSVM/data/paint_jobs/([^/]+)/images/([0-9a-f]{64})\.png\.bin$') {
        $faults += ($f + '  is no file of a shipped paint job')
        continue
    }
    $id = $Matches[1]
    $name = $Matches[2]
    $bytes = [IO.File]::ReadAllBytes((Join-Path $Root $f))
    $hash = -join ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') })
    if ($hash -cne $name) { $faults += ($f + '  is not the picture its name is the hash of') }
    if ($named[$id] -cnotcontains $name) { $faults += ($f + '  is not named in the job.json beside it') }
    if (@(Get-PngChunks -Bytes $bytes | Where-Object { @('IHDR', 'IDAT', 'IEND') -cnotcontains $_ }).Count -gt 0) {
        $faults += ($f + '  holds more than its pixels')
    }
}

if ($faults.Count -eq 0) {
    Write-Output 'the shipped paint jobs hold the painter''s files alone'
    exit 0
}
foreach ($x in $faults) { Write-Output $x }
Write-Output ''
Write-Output 'Ship a job with Assign in the paint editor, which writes these files. Copy none in by hand.'
exit 1
