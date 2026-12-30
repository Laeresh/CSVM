<#
.SYNOPSIS
    Downloads the Poly Haven photos the model generators bake from, where they are missing.

.DESCRIPTION
    The generators (coal_town.py, setpieces.py, harbour.py, fort.py, ruins.py, derelicts.py, farms.py, airfield.py, sortie.py, cargo_hull.py, zeppelin.py) read the 1K diffuse
    and OpenGL normal of each asset in CSVM/data/generated_models/MATERIALS.md's table, all CC0, from
    <data-root>/build-inputs/polyhaven. The folder is git-ignored and outside .scratch, so no cleanup sweeps it; a
    lost folder is fetched again here in about a minute. An existing file is kept.

.PARAMETER Root
    The data root (default: CSVM_DATA_ROOT, else the repo root).
#>
param([string]$Root = $(if ($env:CSVM_DATA_ROOT) { $env:CSVM_DATA_ROOT } else { Split-Path $PSScriptRoot -Parent }))

$ErrorActionPreference = 'Stop'
$table = Join-Path (Split-Path $PSScriptRoot -Parent) 'CSVM/data/generated_models/MATERIALS.md'
$assets = Get-Content $table | ForEach-Object { if ($_ -match '^\| ([a-z0-9_]+) \| https://polyhaven\.com/') { $Matches[1] } }
if (-not $assets) { throw "no assets read from $table" }
$folder = Join-Path $Root 'build-inputs/polyhaven'
$fetched = 0
foreach ($asset in $assets) {
    New-Item -ItemType Directory -Force (Join-Path $folder $asset) | Out-Null
    foreach ($kind in 'diff_1k', 'nor_gl_1k') {
        $file = Join-Path $folder "$asset/$kind.jpg"
        if (Test-Path $file) { continue }
        Invoke-WebRequest -UseBasicParsing -UserAgent 'texture-fetch/1.0' -OutFile $file `
            -Uri "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/$asset/${asset}_$kind.jpg"
        $fetched++
    }
}
Write-Host "FetchPhotos: $($assets.Count) assets in $folder, $fetched file(s) fetched"
