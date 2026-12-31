# Regenerates one vegetation model with its comparison renders, headless in the pinned Blender.
#
# Runs CSVM/data/vegetation_models/<Species>.py in Blender 5.3 with --background (never a window,
# never Godot), which writes CSVM/data/vegetation_models/<Chapter>/<Species>.glb.bin, a forest
# species' clump tiles beside it (<Species>.clump.png.bin, .clump.side.png.bin, .clump.json) and, unless
# -NoRender, the model beside the original card into .scratch/vegetation/. The card is read from
# <data root>/extracted: $env:CSVM_DATA_ROOT, else this tree, else the main checkout (a worktree
# has no extracted/). Pipeline and conventions: docs/tooling.md, "Vegetation models".
#
# -Folder city_models runs a city generator from CSVM/data/city_models instead (docs/tooling.md,
# "City models"); it writes its own files and prints CITY lines. -Folder generated_models runs a
# generator of the generated worlds' models from CSVM/data/generated_models (docs/tooling.md, "Farm-town
# models" and "Coal-town models"): -Species farm_town, coal_town, farms, setpieces, sortie, cargo_hull or zeppelin, whose lines
# start with that name in capitals, airfield, whose lines are COAL_TOWN's, harbour or ruins, whose lines are SETPIECES', or fort, whose lines are SORTIE's. -Species zeppelin builds the class -Class names ("Zeppelin classes"), or the class
# file -Class gives the path of, into .scratch/zeppelin_scratch/; -Fins <form>
# builds it with another fin form into .scratch/zeppelin_fins/ instead of models/, -Flak with every turret a flak
# turret into .scratch/zeppelin_flak/. -PaintOnly (cargo_hull and zeppelin) draws the canvas lines and paint masks
# again off the model file, with no bake. -MountsOnly (zeppelin) writes the class's mounts file alone, for another engine
# or turret on a baked hull, and -Kit bakes the part kit. -Species hinge_box writes the model-animation test fixture. All but farm_town
# and hinge_box read the Poly Haven photos named in its MATERIALS.md.
# -Panes runs farm_town, coal_town, farms or airfield for the lit windows alone: each lit model's
# <model>.panes.json, with no texture, bake or model file written and no photos read.
# -Folder ordnance_models -Species glidebomb writes the career glidebomb's model (ORDNANCE lines).
# -Folder cockpit_models -Species instruments writes the cockpit compass and horizon (COCKPIT lines).
#
# Pure ASCII on purpose (CLAUDE.md): PowerShell 5.1 mangles a BOM-less non-ASCII script.
#
# Usage:
#   .\scripts\MakeVegetationModel.ps1 -Species firtree1                  the generator's first chapter
#   .\scripts\MakeVegetationModel.ps1 -Species firtree1 -Chapter C1 -NoRender
#   .\scripts\MakeVegetationModel.ps1 -Folder city_models -Species c5 -NoRender
#   .\scripts\MakeVegetationModel.ps1 -Folder generated_models -Species zeppelin -Class chicago -NoRender
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Species,
    [string]$Chapter,
    [switch]$NoRender,
    [string]$Class,
    [string]$Fins,
    [switch]$Flak,
    [switch]$PaintOnly,
    [switch]$MountsOnly,
    [switch]$Kit,
    [switch]$Panes,
    [ValidateSet('vegetation_models', 'city_models', 'generated_models', 'ordnance_models', 'cockpit_models')][string]$Folder = 'vegetation_models',
    [string]$Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$script = Join-Path $root "CSVM\data\$Folder\$Species.py"
if (-not (Test-Path -LiteralPath $script)) { throw "No generator at $script" }
if (-not (Test-Path -LiteralPath $Blender)) { throw "Blender 5.3 not found at $Blender (pass -Blender)" }

$dataRoot = $env:CSVM_DATA_ROOT
if (-not $dataRoot) {
    $dataRoot = $root
    if (-not (Test-Path -LiteralPath (Join-Path $root 'extracted'))) {
        $common = git -C $root rev-parse --path-format=absolute --git-common-dir 2>$null
        if ($common) { $dataRoot = Split-Path -Parent $common }
    }
}

$scratch = Join-Path $root '.scratch\vegetation'
New-Item -ItemType Directory -Force -Path $scratch | Out-Null
$pyArgs = @('--data-root', $dataRoot)
if ($Chapter) { $pyArgs += @('--chapter', $Chapter) }
if ($Panes) { $pyArgs += '--panes' }
elseif (-not $NoRender) { $pyArgs += @('--render', $scratch) }
if ($Class) { $pyArgs += @('--class', $Class) }
if ($Fins) { $pyArgs += @('--fins', $Fins) }
if ($Flak) { $pyArgs += @('--flak') }
if ($PaintOnly) { $pyArgs += @('--paint-only') }
if ($MountsOnly) { $pyArgs += @('--mounts-only') }
if ($Kit) { $pyArgs += @('--kit') }
$log = Join-Path $scratch "$Species$(if ($Class) { "_$([IO.Path]::GetFileNameWithoutExtension($Class))" }).log"

# Blender writes to stderr; under Stop, PowerShell 5.1 turns a redirected stderr line into a throw.
$ErrorActionPreference = 'Continue'
& $Blender --background --factory-startup --python-exit-code 1 --python $script -- @pyArgs *> $log
$code = $LASTEXITCODE
Get-Content -LiteralPath $log | Where-Object { $_ -match '^(VEG|CITY|FARM_TOWN|COAL_TOWN|FARMS|SETPIECES|SORTIE|CARGO_HULL|ZEPPELIN|HINGE_BOX|ORDNANCE|COCKPIT) ' }
if ($code -ne 0) {
    Get-Content -LiteralPath $log -Tail 30
    Write-Host "Blender failed (exit $code); full log: $log"
    exit $code
}
