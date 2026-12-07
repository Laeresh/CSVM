#!/usr/bin/env pwsh
# The format gate: dotnet format on a tree, then a build that blocks on any StyleCop warning dotnet
# format could not fix. Land.ps1 runs it on the merged tree before main moves; it is not a pre-tool
# hook, so dotnet test, git commit and RunTests.ps1 neither format nor rebuild.
#
# THE BUILD IS A REBUILD ON PURPOSE. Analyzer warnings are emitted only when the compiler runs,
# and an incremental build of an up-to-date project skips CoreCompile, so a plain build would
# report a clean tree whenever nothing changed since the last build.
#
# A CLEAN PASS IS REMEMBERED. It writes a stamp keyed on the content of CSVM/, .editorconfig and
# Directory.Build.props (TreeStampCore.ps1), and a tree carrying that key, in any worktree, passes
# at once without formatting or building. Any edit to those inputs moves the key.
#
# dotnet format WRITES to the tree; the caller (Land.ps1) commits what it changed.
#
# Pure ASCII on purpose (PROJECT_CONTEXT.md).
#
# Exit codes: 0 clean (files may have been formatted); 1 the build failed; 2 StyleCop warnings remain.
#
# Usage:
#   ./scripts/FormatBeforeTests.ps1 -Root <tree>     format and check that tree (default: this one)
#   ./scripts/FormatBeforeTests.ps1 -SelfTest
[CmdletBinding()]
param(
    [string]$Root,
    [switch]$SelfTest,
    # A session started before the gate left the hooks still calls it with -Command; that call passes.
    [string]$Command
)

$scriptRoot = $PSScriptRoot
if (-not $scriptRoot) { $scriptRoot = (Get-Location).Path }
. (Join-Path $scriptRoot 'TreeStampCore.ps1')

function Invoke-SelfTest {
    $base = Join-Path ([IO.Path]::GetTempPath()) ('csvm-formatgate-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    $script:passed = 0
    $script:failed = 0
    function Assert-Row {
        param([string]$Name, [bool]$Condition)
        if ($Condition) { Write-Host ('  PASS  ' + $Name); $script:passed++ }
        else { Write-Host ('  FAIL  ' + $Name); $script:failed++ }
    }
    $self = Join-Path $scriptRoot 'FormatBeforeTests.ps1'
    $repoRoot = Split-Path $scriptRoot -Parent
    try {
        # No harness runs the gate before a shell command; Land.ps1 is its caller.
        foreach ($hook in @('.claude/settings.json', '.codex/hooks/pre-tool-use.ps1', '.pi/extensions/hooks.ts')) {
            $text = Get-Content -Raw -LiteralPath (Join-Path $repoRoot $hook)
            Assert-Row ('hooks    ' + $hook + ' does not call the format gate') ($text -notmatch 'FormatBeforeTests')
        }
        $land = Get-Content -Raw -LiteralPath (Join-Path $scriptRoot 'Land.ps1')
        Assert-Row 'land     Land.ps1 calls the format gate' ($land -match 'FormatBeforeTests\.ps1')

        & $self -Command 'dotnet test CSVM.Tests' | Out-Null
        Assert-Row 'entry    an old hook call with -Command passes untouched' ($LASTEXITCODE -eq 0)

        New-Item -ItemType Directory -Path (Join-Path $base 'CSVM') -Force | Out-Null
        git -C $base init -q 2>&1 | Out-Null
        & $self -Root $base | Out-Null
        Assert-Row 'tree     a tree with no CSVM.csproj passes' ($LASTEXITCODE -eq 0)

        # A project that cannot build: the gate reaches the build only when no stamp answers first.
        [IO.File]::WriteAllText((Join-Path $base 'CSVM/CSVM.csproj'), 'not a project', (New-Object System.Text.UTF8Encoding($false)))
        & $self -Root $base 2>$null | Out-Null
        Assert-Row 'tree     a build that fails exits 1' ($LASTEXITCODE -eq 1)
        Set-TreeStamp -Root $base -Kind 'format' -Key (Get-TreeKey -Root $base -Paths $FormatKeyPaths) -Fields @{ tree = $base }
        & $self -Root $base | Out-Null
        Assert-Row 'stamp    a stamped tree passes without formatting or building' ($LASTEXITCODE -eq 0)
    }
    finally {
        if (Test-Path -LiteralPath $base) { Remove-Item -LiteralPath $base -Recurse -Force -ErrorAction SilentlyContinue }
    }
    Write-Host ''
    Write-Host ('{0} passed, {1} failed' -f $passed, $failed)
    if ($failed -gt 0) { exit 1 }
    exit 0
}

if ($SelfTest) { Invoke-SelfTest }
if ($Command) { exit 0 }
if (-not $Root) { $Root = [string](git rev-parse --show-toplevel 2>$null) }
$proj = Join-Path $Root 'CSVM/CSVM.csproj'
if (-not $Root -or -not (Test-Path -LiteralPath $proj)) { exit 0 }

if (Get-TreeStamp -Root $Root -Kind 'format' -Key (Get-TreeKey -Root $Root -Paths $FormatKeyPaths)) {
    Write-Host 'format gate: this content already passed'
    exit 0
}

# Gaming mode's priority, affinity and build arguments apply; off, the gate still yields the CPU.
# Both are inherited by dotnet and its children.
. (Join-Path $scriptRoot 'GamingModeCore.ps1')
$gaming = Get-GamingMode
$me = [System.Diagnostics.Process]::GetCurrentProcess()
if ($gaming) {
    $me.PriorityClass = [System.Diagnostics.ProcessPriorityClass]$gaming.priority
    $me.ProcessorAffinity = [IntPtr][int64]$gaming.AffinityMask
} elseif ($GamingOnWindows) {
    $me.PriorityClass = [System.Diagnostics.ProcessPriorityClass]::BelowNormal
}

$null = dotnet format $proj --verbosity quiet
$buildOutput = @(dotnet build $proj --verbosity quiet --nologo -t:Rebuild @(Get-GamingDotnetArgs $gaming -Build) 2>&1)
$buildOk = ($LASTEXITCODE -eq 0)
$remaining = @($buildOutput | Select-String -Pattern 'SA\d{4}' | Where-Object { $_.Line -notmatch 'SA0001' } | ForEach-Object { $_.Line })
if ($remaining.Count -gt 0) {
    foreach ($line in $remaining) { [Console]::Error.WriteLine($line) }
    [Console]::Error.WriteLine('StyleCop warnings dotnet format could not auto-fix remain above (SA0001 excluded); fix them by hand, then retry.')
    exit 2
}
if (-not $buildOk) {
    $buildOutput | ForEach-Object { [Console]::Error.WriteLine("$_") }
    [Console]::Error.WriteLine('format gate: the build failed.')
    exit 1
}
# Keyed after the run, because dotnet format writes.
Set-TreeStamp -Root $Root -Kind 'format' -Key (Get-TreeKey -Root $Root -Paths $FormatKeyPaths) -Fields @{ time = (Get-Date).ToString('s'); tree = $Root }
exit 0
