<#
.SYNOPSIS
    Prints what a career save earned and spent by ledger category, and each flier's kills and crashes a sortie, to check the
    economy simulation (SimulateEconomy.ps1) against careers people played. It only reads the saves.

.DESCRIPTION
    A save whose cash its ledger does not explain was edited. Its spending is no evidence of what a player can afford, so
    its table is marked EDITED CASH.

.PARAMETER Path
    The save files. Default every career of this user.
#>
param(
    [string[]]$Path = @(Get-ChildItem (Join-Path $env:APPDATA "Godot\app_userdata\CSVM\Careers") -Filter *.json | ForEach-Object FullName)
)

$ErrorActionPreference = "Stop"
# CareerTunes' StartingCash, PrivateerStart.Cash and NotoriousStart.Cash.
$starts = @(6000, 3000, 40000)
foreach ($file in $Path) {
    $save = [IO.File]::ReadAllText((Resolve-Path $file).ProviderPath) | ConvertFrom-Json
    $entries = @($save.ledger.entries)
    $moved = [long]($entries | Measure-Object cash -Sum).Sum
    $start = $save.ledger.cash - $moved
    $mark = if ($starts -contains $start) { "" } else { "  EDITED CASH: the ledger leaves a start of $start" }
    Write-Output ("{0}: day {1}, cash {2}, debt {3}{4}" -f $save.name, $save.day, $save.ledger.cash, $save.ledger.debt, $mark)

    $entries | Where-Object { $_.cash -ne 0 } | Group-Object category | ForEach-Object {
        [pscustomobject]@{ Category = $_.Name; Cash = [long]($_.Group | Measure-Object cash -Sum).Sum; Entries = $_.Count }
    } | Sort-Object Cash -Descending | Format-Table -AutoSize | Out-String | ForEach-Object { $_.Trim("`r", "`n") }

    $save.crew.members | Where-Object { $_.sorties -gt 0 } | ForEach-Object {
        [pscustomobject]@{
            Flier = $_.name; Role = $_.role; Sorties = $_.sorties
            KillsPerSortie = [math]::Round([double]$_.kills / $_.sorties, 1)
            CrashedPercent = [math]::Round(100.0 * [double]$_.crashes / $_.sorties)
        }
    } | Format-Table -AutoSize | Out-String | ForEach-Object { $_.Trim("`r", "`n") }
    Write-Output ""
}
