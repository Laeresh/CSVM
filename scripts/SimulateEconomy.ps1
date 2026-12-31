<#
.SYNOPSIS
    Simulates the career economy over 20 careers of 52 weeks for six kinds of gang, and prints the money curve and the
    ledger by category. With -Set, prints the changed tunes' table under the current one's, over the same seeds.

.DESCRIPTION
    Runs CareerSimulationTests.TheReport_ComparesTheTunes. The careers run on the real CareerState; flying is an outcome
    model whose assumptions are in CSVM.Tests/CareerSimulation.cs. No tune in the game changes.

.PARAMETER Set
    Tunes to change, by property name in CareerTunes or one of its records: a number, true or false, a min..max pair, or a comma list of them.

.PARAMETER Terms
    The term the changed gangs spend every negotiation point on; the current ones spend them on the fee.

.PARAMETER Plan
    Numbers of the pirate economy to lay over the changed gangs, by EconomyPlan property name, in -Set's form.

.PARAMETER NoBuild
    Run the tests as last built.

.EXAMPLE
    .\scripts\SimulateEconomy.ps1 -Plan 'Letter=true;FameWages=0.01'

.EXAMPLE
    .\scripts\SimulateEconomy.ps1 -Set 'SellRate=0.3;AirRaceMaxStake=2000;FeeBands=1100..1900,2200..3800,3700..6000,5600..9000,7500..12000'
#>
param(
    [string]$Set = "",
    [ValidateSet("Fee", "Salvage", "Expenses", "NoQuestions")][string]$Terms = "Fee",
    [string]$Plan = "",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$scratch = Join-Path $root ".scratch"
New-Item -ItemType Directory -Force $scratch | Out-Null
$report = Join-Path $scratch "economy-report.txt"
if (Test-Path $report) { Remove-Item $report }

$testArgs = @("test", (Join-Path $root "CSVM.Tests"), "--filter", "FullyQualifiedName~CareerSimulationTests.TheReport_ComparesTheTunes")
if ($NoBuild) { $testArgs += "--no-build" }
$env:CSVM_TUNES = $Set
$env:CSVM_TERMS = $Terms
$env:CSVM_PLAN = $Plan
$env:CSVM_ECONOMY_REPORT = $report
try {
    $log = & dotnet @testArgs 2>&1
    $code = $LASTEXITCODE
}
finally {
    $env:CSVM_TUNES = $null
    $env:CSVM_TERMS = $null
    $env:CSVM_PLAN = $null
    $env:CSVM_ECONOMY_REPORT = $null
}

if ($code -ne 0 -or -not (Test-Path $report)) {
    $log | Out-String | Write-Host
    Write-Error "The simulation did not finish (exit $code)."
    exit 1
}

Get-Content $report
Write-Host "Written to $report"
