# Renders the career logbook's art slots from the Blender scene, headless in the pinned Blender.
#
# Runs CSVM/data/logbook/blender/logbook_scene.py in Blender 5.3 with --background (never a window),
# which builds the lamp-lit scene from primitives and procedural materials and writes each slot's
# <slot>.png.bin at the size and frames CSVM/data/logbook/slots.json gives (PLAN-career-logbook E51).
# The scene draws every slot slots.json lists; -Slots renders some and leaves the other files as they
# are. No image is read, so no original-game picture can enter the set.
#
# The built scene is saved first as CSVM/data/logbook/blender/logbook_scene.blend, every object and
# procedural material named by its slot, so it can be re-rendered or its models reused as 3D assets.
# -Out writes the stills and the .blend elsewhere (a trial render) and still reads the committed slots.json.
#
# Pure ASCII on purpose (CLAUDE.md): PowerShell 5.1 mangles a BOM-less non-ASCII script.
#
# Usage:
#   .\scripts\RenderLogbookArt.ps1                          every slot the scene draws, into CSVM/data/logbook
#   .\scripts\RenderLogbookArt.ps1 -Slots plaque,note -Out Z:\some\scratch -Samples 32
[CmdletBinding()]
param(
    [string[]]$Slots,
    [string]$Out,
    [int]$Samples = 96,
    [int]$Threads = 0,
    [string]$Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$data = Join-Path $root 'CSVM\data\logbook'
$script = Join-Path $data 'blender\logbook_scene.py'
if (-not (Test-Path -LiteralPath $Blender)) { throw "Blender 5.3 not found at $Blender (pass -Blender)" }
$blend = Join-Path $data 'blender\logbook_scene.blend'
if ($Out) { $blend = Join-Path $Out 'logbook_scene.blend' } else { $Out = $data }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$scratch = Join-Path $root '.scratch\logbook-art'
New-Item -ItemType Directory -Force -Path $scratch | Out-Null
$log = Join-Path $scratch 'render.log'
$pyArgs = @('--out', $Out, '--json', (Join-Path $data 'slots.json'), '--samples', $Samples, '--threads', $Threads, '--blend', $blend)
if ($Slots) { $pyArgs += @('--slots', ($Slots -join ',')) }

# Blender writes to stderr; under Stop, PowerShell 5.1 turns a redirected stderr line into a throw.
$ErrorActionPreference = 'Continue'
& $Blender --background --factory-startup --python-exit-code 1 --python $script -- @pyArgs *> $log
$code = $LASTEXITCODE
Get-Content -LiteralPath $log | Where-Object { $_ -match '^LOGBOOK ' }
if ($code -ne 0) {
    Get-Content -LiteralPath $log -Tail 30
    Write-Host "Blender failed (exit $code); full log: $log"
    exit $code
}
