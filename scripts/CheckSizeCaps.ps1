#!/usr/bin/env pwsh
# Size cap checker for the types and methods of CSVM/src, CSVM/src/Testing left out.
#
# A type of 1000 lines or more and a method of 100 lines or more needs a row in scripts/SizeCaps.txt
# and may not be longer than its row says. Lowering a cap is free. Raising one, or adding a row,
# needs a line in the message of the commit, or of an earlier one on the branch:
#
#   Size-Cap: GameSession, GameSession.StartSession: <why it has to grow>
#
# -Update writes today's sizes into the file and prints the line to complete. It is also the way out
# of a merge conflict in the file: take either side, then run it.
#
# What counts: every line from the declaration's attributes to its end, comments included, except
# the lines inside a string that spans several, which are shader or script text. The parts of a
# partial type add up. A nested type counts into the outermost one, and its methods carry that
# one's name. Constructors are methods, properties are not. Overloads share a row, held by the
# longest. A cap of "-" marks a data table, which is long on purpose and may grow.
#
# Raised means against -Against, or without it against the commit the branch left main at. The gate
# that calls this hands in the commit's message. Where it cannot read one (an editor, stdin), a
# raise blocks until the line is in a message given by -m or -F.
#
# Pure ASCII on purpose (PROJECT_CONTEXT.md). Only -Update writes. Exit code 1 on a finding.
#
# Usage:
#   ./scripts/CheckSizeCaps.ps1                    the whole scope
#   ./scripts/CheckSizeCaps.ps1 -Update            set the caps to today's sizes
#   ./scripts/CheckSizeCaps.ps1 -Root <path> [-Against <ref>] [-Message <text>]
[CmdletBinding()]
param(
    [string]$Root,
    [string]$Against,
    [string]$Message,
    [switch]$Update
)

$typeLimit = 1000
$methodLimit = 100
$minWhy = 20
$capsName = 'scripts/SizeCaps.txt'
$head = @(
    '# The sizes CheckSizeCaps.ps1 holds: a type of 1000 lines or more, a method of 100 or more.'
    '# Written by CheckSizeCaps.ps1 -Update; its header says what counts and how a cap may grow.'
    '# "-" marks a data table, which may grow; set it by hand.'
)

if (-not $Root) { $Root = Split-Path $PSScriptRoot -Parent }
$Root = (Resolve-Path -LiteralPath $Root).Path
$capsFile = Join-Path $Root $capsName

# git's output lines, or $null when it fails; its stderr never ends a caller running under Stop.
function Get-GitLines {
    param([string[]]$Arguments)
    $ErrorActionPreference = 'Continue'
    $lines = @(git -C $Root @Arguments 2>$null)
    if ($LASTEXITCODE -ne 0) { return $null }
    return ,@($lines | ForEach-Object { [string]$_ })
}

# Name to cap, -1 for a table; an unreadable row is a finding.
function Read-Caps {
    param([string[]]$Lines)
    $caps = @{}
    foreach ($line in $Lines) {
        if ($line -match '^\s*(#|$)') { continue }
        if ($line -match '^(?<name>\w+(\.\w+)?)\s+(?<cap>\d+|-)\s*$') {
            $caps[$Matches['name']] = $(if ($Matches['cap'] -eq '-') { -1 } else { [int]$Matches['cap'] })
        } else {
            $script:findings += ($capsName + ': not a row of a name and a cap: "' + $line.Trim() + '"')
        }
    }
    return $caps
}

# Every size at or over its limit, by name. Two types of one name, or two overloads, give the longer.
function Get-Sizes {
    if (-not ('CsvmSizeScan' -as [type])) { Add-Type -Path (Join-Path $PSScriptRoot 'SizeScan.cs') -IgnoreWarnings }
    $types = New-Object 'System.Collections.Generic.Dictionary[string,CsvmSize]'
    $methods = New-Object 'System.Collections.Generic.List[CsvmSize]'
    $source = Join-Path $Root 'CSVM/src'
    if (Test-Path -LiteralPath $source) {
        $source = (Resolve-Path -LiteralPath $source).Path
        foreach ($file in [IO.Directory]::GetFiles($source, '*.cs', 'AllDirectories')) {
            $rel = $file.Substring($source.Length + 1).Replace('\', '/')
            if ($rel.StartsWith('Testing/')) { continue }
            [CsvmSizeScan]::Read([IO.File]::ReadAllText($file), 'CSVM/src/' + $rel, $types, $methods)
        }
    }
    $sizes = @{}
    $all = @($types.Values | Where-Object { $_.Lines -ge $typeLimit }) + @($methods | Where-Object { $_.Lines -ge $methodLimit })
    foreach ($size in $all) {
        if (-not $sizes.ContainsKey($size.Name) -or $sizes[$size.Name].Lines -lt $size.Lines) { $sizes[$size.Name] = $size }
    }
    return $sizes
}

# The commit the caps are compared with: the one named, else where the branch left main.
function Get-Base {
    if ($Against) { return $Against }
    foreach ($ref in 'upstream/main', 'origin/main', 'main') {
        $base = Get-GitLines @('merge-base', 'HEAD', $ref)
        if ($base) { return $base[0] }
    }
    return 'HEAD'
}

# The names the Size-Cap: lines give, in this message and in the commits since the base, which
# during a merge are those of both sides. Only this message's lines are checked for their form.
function Get-Declared {
    param([string]$Base)
    $form = '^Size-Cap: (?<names>\w+(?:\.\w+)?(?:, ?\w+(?:\.\w+)?)*): (?<why>\S.*\S)\s*$'
    $names = @()
    foreach ($line in ($Message -split "`r?`n")) {
        if ($line -notmatch '^\s*size[- ]?caps?\s*[:=]') { continue }
        if ($line -cmatch $form -and $Matches['why'].Length -ge $minWhy) {
            $names += $Matches['names'] -split ', ?'
        } else {
            $script:findings += ('not a Size-Cap line with a reason of ' + $minWhy + ' characters or more: "' + $line.Trim() + '"')
        }
    }
    $range = @('HEAD', "^$Base")
    if (Get-GitLines @('rev-parse', '-q', '--verify', 'MERGE_HEAD')) { $range = @('MERGE_HEAD') + $range }
    foreach ($line in (Get-GitLines (@('log', '--format=%B') + $range))) {
        if ($line -cmatch $form) { $names += $Matches['names'] -split ', ?' }
    }
    return $names
}

function Format-Cap {
    param([int]$Cap)
    if ($Cap -lt 0) { return '-' }
    return [string]$Cap
}

# The caps file to compare with, or $null. A base from before the file leaves the branch's last commit.
function Get-OldCaps {
    param([string]$Base)
    foreach ($commit in $Base, 'HEAD') {
        $old = Get-GitLines @('show', "${commit}:$capsName")
        if ($null -ne $old) { return ,$old }
    }
    return $null
}

# What is raised or new against the old file, by name.
function Get-Raised {
    param([hashtable]$Caps, [string]$Base)
    $old = Get-OldCaps -Base $Base
    if ($null -eq $old) { return @() }
    $was = Read-Caps -Lines $old
    return @($Caps.Keys | Where-Object {
        -not $was.ContainsKey($_) -or ($was[$_] -ge 0 -and ($Caps[$_] -lt 0 -or $Caps[$_] -gt $was[$_]))
    } | Sort-Object)
}

$script:findings = @()
$base = Get-Base
$listed = Test-Path -LiteralPath $capsFile -PathType Leaf
if (-not $listed -and -not $Update) {
    # A tree from before the caps has nothing to hold; one that dropped the file has.
    if ($null -eq (Get-OldCaps -Base $base)) { exit 0 }
    Write-Output ($capsName + ' is gone. Restore it, or run ./scripts/CheckSizeCaps.ps1 -Update.')
    exit 1
}
$caps = @{}
if ($listed) { $caps = Read-Caps -Lines ([IO.File]::ReadAllText($capsFile) -split "`r?`n") }
$sizes = Get-Sizes

if ($Update) {
    $new = @{}
    foreach ($name in $sizes.Keys) {
        $new[$name] = $(if ($caps.ContainsKey($name) -and $caps[$name] -lt 0) { -1 } else { $sizes[$name].Lines })
    }
    $names = [string[]]@($new.Keys)
    [Array]::Sort($names, [StringComparer]::Ordinal)
    $rows = @($names | ForEach-Object { $_ + ' ' + (Format-Cap $new[$_]) })
    [IO.File]::WriteAllText($capsFile, ((($head + $rows) -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
    Write-Output ('{0}: {1} rows' -f $capsName, $rows.Count)
    $declared = @(Get-Declared -Base $base)
    $open = @(Get-Raised -Caps $new -Base $base | Where-Object { $declared -cnotcontains $_ })
    if ($open.Count) {
        Write-Output 'Raised or new, so the commit message needs this line with the reason:'
        Write-Output ('Size-Cap: ' + ($open -join ', ') + ': <why>')
    }
    exit 0
}

foreach ($size in ($sizes.Values | Sort-Object Place)) {
    if (-not $caps.ContainsKey($size.Name)) {
        $script:findings += ('{0}  {1} has {2} lines and no row in {3}' -f $size.Place, $size.Name, $size.Lines, $capsName)
    } elseif ($caps[$size.Name] -ge 0 -and $size.Lines -gt $caps[$size.Name]) {
        $script:findings += ('{0}  {1} has {2} lines, cap {3}' -f $size.Place, $size.Name, $size.Lines, $caps[$size.Name])
    }
}
foreach ($name in ($caps.Keys | Where-Object { -not $sizes.ContainsKey($_) } | Sort-Object)) {
    $script:findings += ('{0}: {1} is gone or under the limit, so its row goes too' -f $capsName, $name)
}
$byFile = $script:findings.Count

$declared = @(Get-Declared -Base $base)
$open = @(Get-Raised -Caps $caps -Base $base | Where-Object { $declared -cnotcontains $_ })
foreach ($name in $open) {
    $script:findings += ('{0}: {1} is raised or new, at {2}, and no message says why' -f $capsName, $name, (Format-Cap $caps[$name]))
}

if ($script:findings.Count -eq 0) {
    Write-Output 'all types and methods within their size caps'
    exit 0
}
foreach ($finding in $script:findings) { Write-Output $finding }
Write-Output ''
if ($byFile) { Write-Output 'Make it shorter, or run ./scripts/CheckSizeCaps.ps1 -Update and say why it has to grow.' }
if ($script:findings.Count -gt $byFile) {
    $names = if ($open.Count) { $open -join ', ' } else { '<type or method>, <...>' }
    Write-Output 'The reason goes on one line of the commit message, given by -m or -F:'
    Write-Output ('  Size-Cap: ' + $names + ': <why it has to grow>')
}
exit 1
