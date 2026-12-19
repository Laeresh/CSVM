<#
.SYNOPSIS
    Runs zeppelin duels one after another through RunProbe.ps1 and writes a Markdown and CSV table under .scratch/duels/.

.DESCRIPTION
    Each pair is one `--zeppelin-duel=<a>,<b>,<range>,<cap>` run on the hidden desktop: a broadside pass on the empty stage
    until a hull dies or the cap runs out (docs/cli.md). A hull is a class name (a file under CSVM/data/zeppelins/) or an
    original as `<chapter>/<mission>:<record>` (WorldSpec.OriginalZeppelins); two originals must share a mission. The runs go
    sequentially, so only one engine holds memory at a time. A scratch report for tuning, never a gate.

    -Pairs runs the pairs given, as an array or one string split by semicolons (-Hulls too). Otherwise -Hulls is crossed with itself: every hull meets itself (the mirror match) and every
    later hull, once per unordered pair. With neither, every class meets itself.

.EXAMPLE
    .\scripts\ZeppelinDuels.ps1 -Pairs 'imperial,imperial','liberty,C1/M04:piratezep'

.EXAMPLE
    .\scripts\ZeppelinDuels.ps1 -Hulls imperial,liberty,hercules -RangeM 1000

.EXAMPLE
    pwsh -NoProfile -File scripts/ZeppelinDuels.ps1 -Pairs 'echo,echo;C1/MP3:multiplayer1zep,C1/MP3:multiplayer2zep'
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string[]]$Pairs = @(),
    [string[]]$Hulls = @(),
    [int]$RangeM = 500,
    [int]$CapS = 300,
    [int]$TimeoutSec = 600,
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root (".scratch\duels\" + (Get-Date -Format "yyyyMMdd-HHmmss")) }
New-Item -ItemType Directory -Force $OutDir | Out-Null

# pwsh -File hands an array over as one string, so a pair list may also be one string split by semicolons.
$Pairs = @($Pairs | ForEach-Object { $_ -split ';' } | Where-Object { $_ })
$Hulls = @($Hulls | ForEach-Object { $_ -split ';' } | Where-Object { $_ })
if ($Pairs.Count -eq 0) {
    if ($Hulls.Count -eq 0) {
        $Hulls = Get-ChildItem (Join-Path $root "CSVM\data\zeppelins\*.json") | Where-Object { $_.BaseName -ne "rules" } | ForEach-Object { $_.BaseName }
        $Pairs = $Hulls | ForEach-Object { "$_,$_" }
    } else {
        $Pairs = for ($i = 0; $i -lt $Hulls.Count; $i++) { for ($j = $i; $j -lt $Hulls.Count; $j++) { "$($Hulls[$i]),$($Hulls[$j])" } }
    }
}

$rows = @()
$n = 0
foreach ($pair in $Pairs) {
    $n++
    $safe = ($pair -replace '[^A-Za-z0-9_,]', '_') -replace ',', '-vs-'
    $log = Join-Path $OutDir "$safe.log"
    $started = Get-Date
    # Headless draws nothing, so with the duel's frame sleep at zero a run takes about 30% less wall time.
    & (Join-Path $PSScriptRoot "RunProbe.ps1") -TimeoutSec $TimeoutSec -EngineArgs '--headless', '--log-file', $log "--zeppelin-duel=$pair,$RangeM,$CapS" *> $null
    $wall = [int]((Get-Date) - $started).TotalSeconds
    $line = if (Test-Path $log) { Select-String -Path $log -Pattern "duel-result " | Select-Object -Last 1 } else { $null }
    $row = [ordered]@{ pair = $pair; wall_s = $wall }
    if ($line) {
        foreach ($m in [regex]::Matches($line.Line, '(\w+)=(\S+)')) { $row[$m.Groups[1].Value] = $m.Groups[2].Value }
    } else {
        $row["winner"] = "no-result"
    }
    $rows += [pscustomobject]$row
    Write-Host ("[{0}/{1}] {2}: winner {3}, ttk {4}, {5} s wall" -f $n, $Pairs.Count, $pair, $row["winner"], $row["ttk"], $wall)
}

$cols = "pair", "winner", "ttk", "t", "a_dead", "b_dead", "a_engines_dead", "b_engines_dead", "a_health", "b_health", "a_gun_m", "b_gun_m", "a_bounced", "b_bounced", "a_lost", "b_lost", "a_first", "b_first", "wall_s"
$rows | Select-Object $cols | Export-Csv -Encoding utf8 (Join-Path $OutDir "duels.csv")
$md = @("# Zeppelin duels, $RangeM m broadside pass, cap $CapS s", "", ("| " + ($cols -join " | ") + " |"), ("|" + ((1..$cols.Count | ForEach-Object { "---" }) -join "|") + "|"))
foreach ($r in $rows) { $md += "| " + (($cols | ForEach-Object { "$($r.$_)" -replace '\|', '/' }) -join " | ") + " |" }
Set-Content -Encoding utf8 -Path (Join-Path $OutDir "duels.md") -Value $md
Write-Host "table: $(Join-Path $OutDir 'duels.md')"
